// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The structure elements of a text (FR-SCN-404, FR-SCN-406, spec 24 section 6.17): a heading for a title, <c>P</c> for a paragraph, and
/// <c>L</c>, <c>LI</c>, <c>Lbl</c> and <c>LBody</c> for paragraphs with bullets or numbers, nested by their levels.
/// </summary>
/// <remarks>
/// <para>
/// A title, a text of one paragraph and bent text are one element around everything that the shape draws; the caller opens it with the tag of
/// <see cref="GetWholeTag"/>. In other texts every paragraph has its own element, and the fill and the line of the shape are artifacts.
/// </para>
/// <para>
/// The body of an item stays open for the lists of deeper levels in it. A paragraph without a bullet ends all lists; so does a change between bullets
/// and numbers for lists of the same level. Paragraphs that show only white space are artifacts and end nothing.
/// </para>
/// <para>
/// The language of an element is that of its first text. A run in another language says so itself (<see cref="GlyphRun.Language"/>), from which exports
/// mark it.
/// </para>
/// </remarks>
internal sealed class TextStructureTagger
{
    private readonly DisplayListBuilder _builder;
    private readonly TextBody _body;
    private readonly string _defaultLanguage;
    private readonly bool _hasBlocks;
    private readonly HashSet<int> _visible = [];
    private readonly HashSet<int> _labeled = [];
    private readonly Stack<OpenList> _lists = [];
    private string _language = string.Empty;
    private int? _blockDepth;
    private int? _readingIndex;

    private TextStructureTagger(ElementContext element, SceneText text)
    {
        _builder = element.Builder;
        _body = text.Body;
        _defaultLanguage = _builder.Info.Language ?? string.Empty;
        _hasBlocks = element.Structure == ElementStructure.Blocks;

        // The paragraphs in cells are ordered in their cell.
        _readingIndex = element.Shape is Table ? null : element.ReadingIndex;
        if (!_hasBlocks)
        {
            return;
        }

        foreach (PositionedGlyphRun run in text.Layout.GlyphRuns)
        {
            if (IsVisible(run.Run.SourceText))
            {
                _ = _visible.Add(run.ParagraphIndex);
            }
        }

        foreach (PositionedInlineObject placed in text.Layout.InlineObjects)
        {
            _ = _visible.Add(placed.ParagraphIndex);
        }

        foreach (PositionedBullet bullet in text.Layout.Bullets)
        {
            _ = _labeled.Add(bullet.ParagraphIndex);
        }
    }

    /// <summary>Gets a value indicating whether an item is open whose text has not begun.</summary>
    internal bool AwaitsLabel { get; private set; }

    /// <summary>Gets the tagger of a text, or <see langword="null"/> when its shape is no part of the structure.</summary>
    internal static TextStructureTagger? Of(ElementContext element, SceneText text)
    {
        return element.Structure == ElementStructure.None ? null : new TextStructureTagger(element, text);
    }

    /// <summary>Tells whether a text shows more than white space.</summary>
    internal static bool HasVisibleText(TextBody body)
    {
        return body.Paragraphs.Any(IsVisible);
    }

    /// <summary>Gets the tag of a text that is one element, or <see langword="null"/> when its paragraphs have elements of their own.</summary>
    internal static StructureTag? GetWholeTag(ElementContext element, TextBody body)
    {
        string? language = GetLanguage(body, element.Builder.Info.Language);
        if (element.Shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.CenteredTitle })
        {
            return new StructureTag(StructureRole.H1 + element.Page.Options.TitleHeadingLevel - 1, language: language, readingOrder: element.ReadingIndex);
        }

        if (body.GetEffective().Warp is { Preset: not (TextWarpPreset.NoShape or TextWarpPreset.Unknown) })
        {
            // The outlines of bent text come before its searchable glyphs.
            return new StructureTag(StructureRole.P, actualText: AgentText.GetText(body), language: language, readingOrder: element.ReadingIndex);
        }

        Paragraph[] visible = [.. body.Paragraphs.Where(IsVisible).Take(2)];
        return visible.Length == 1 && !visible[0].GetEffective().Bullet.IsVisible ? new StructureTag(StructureRole.P, language: language, readingOrder: element.ReadingIndex) : null;
    }

    /// <summary>Closes the elements that end before a paragraph and opens its own.</summary>
    internal void Enter(int paragraph)
    {
        if (!_hasBlocks)
        {
            return;
        }

        CloseBlock();
        AwaitsLabel = false;
        if (!_visible.Contains(paragraph))
        {
            _blockDepth = _builder.ScopeDepth;
            _builder.BeginArtifact(ArtifactKind.Layout);
            return;
        }

        Paragraph source = _body.Paragraphs[paragraph];
        _language = GetLanguage(source, _defaultLanguage) ?? _defaultLanguage;
        if (!_labeled.Contains(paragraph))
        {
            while (_lists.TryPop(out OpenList? list))
            {
                _builder.CloseScopesTo(list.Depth);
            }

            _blockDepth = _builder.ScopeDepth;
            Begin(new StructureTag(StructureRole.P, language: OrNull(_language), readingOrder: _readingIndex++));
            return;
        }

        EffectiveParagraphProperties values = source.GetEffective();
        EnterItem(paragraph, values.Level, values.Bullet.Scheme is not null);
        AwaitsLabel = true;
    }

    /// <summary>Opens what holds the highlights below the first line of an item: they are drawn before its label.</summary>
    internal void OpenHighlights()
    {
        _builder.BeginArtifact(ArtifactKind.Layout);
    }

    /// <summary>Opens the element of the bullet or the number.</summary>
    internal void OpenLabel()
    {
        Begin(StructureRole.Lbl);
    }

    /// <summary>Opens the element of the text of an item, which stays open for deeper lists.</summary>
    internal void OpenBody()
    {
        AwaitsLabel = false;
        Begin(StructureRole.LBody, _language);
    }

    private void EnterItem(int paragraph, int level, bool isNumbered)
    {
        while (_lists.TryPeek(out OpenList? inner) && (inner.Level > level || (inner.Level == level && inner.IsNumbered != isNumbered)))
        {
            _builder.CloseScopesTo(inner.Depth);
            _ = _lists.Pop();
        }

        if (_lists.TryPeek(out OpenList? list) && list.Level == level)
        {
            _builder.CloseScopesTo(list.Depth + 1);
        }
        else
        {
            // A list in the item of another one is ordered there.
            int? index = _lists.Count == 0 ? _readingIndex++ : null;
            _lists.Push(new OpenList(level, isNumbered, _builder.ScopeDepth));
            Begin(new StructureTag(StructureRole.L, readingOrder: index, listNumbering: ListNumberings.Of(_body, paragraph, _labeled, _visible)));
        }

        Begin(StructureRole.LI);
    }

    private void CloseBlock()
    {
        if (_blockDepth is { } depth)
        {
            _builder.CloseScopesTo(depth);
            _blockDepth = null;
        }
    }

    private void Begin(StructureRole role, string? language = null)
    {
        Begin(new StructureTag(role, language: OrNull(language)));
    }

    private void Begin(StructureTag tag)
    {
        _builder.BeginTag(_builder.AddTag(tag));
    }

    private static string? OrNull(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>Gets the language of the first visible text of a body.</summary>
    private static string? GetLanguage(TextBody body, string? fallback)
    {
        return body.Paragraphs.FirstOrDefault(IsVisible) is { } first ? GetLanguage(first, fallback) : fallback;
    }

    // A file can hold anything as a language, which a tag refuses.
    private static string? GetLanguage(Paragraph paragraph, string? fallback)
    {
        InlineItem? first = paragraph.Items.FirstOrDefault(static item => item is Run or TextField && IsVisible(item));
        string? language = first switch
        {
            Run run => run.GetEffective().Language,
            TextField field => field.GetEffective().Language,
            _ => paragraph.GetEffective().DefaultRun.Language,
        };
        return language is not null && LanguageTag.IsWellFormed(language) ? language : fallback;
    }

    private static bool IsVisible(Paragraph paragraph)
    {
        return paragraph.Items.Any(IsVisible);
    }

    private static bool IsVisible(InlineItem item)
    {
        return item switch
        {
            Run run => IsVisible(run.Text),
            LineBreak => false,
            _ => true,
        };
    }

    // A zero-width space is no white space for .NET.
    private static bool IsVisible(string text)
    {
        foreach (char character in text)
        {
            if (!char.IsWhiteSpace(character) && character is not ('\u200B' or '\u2060' or '\uFEFF'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A list that is open.</summary>
    /// <param name="Level">The level of its paragraphs.</param>
    /// <param name="IsNumbered">Whether its labels are numbers.</param>
    /// <param name="Depth">The depth of the scopes around it.</param>
    private sealed record OpenList(int Level, bool IsNumbered, int Depth);
}
