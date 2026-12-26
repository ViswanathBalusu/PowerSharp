// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Pictures;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>
/// Builds the paragraphs of a text body from the records of a text: it joins the characters, the runs, the special information, the fields and the
/// links (FR-PPT-091 to FR-PPT-111). The work is linear in the characters and records of the text.
/// </summary>
internal sealed class TextBodyFiller
{
    /// <summary>The name of the preserved record that keeps a <c>TextBookmarkAtom</c>.</summary>
    internal const string BookmarkRecordName = "TextBookmarkAtom";

    private readonly TextMappingContext _context;
    private readonly PptLimits _limits;
    private readonly TextInteractiveMapper? _links;
    private readonly Func<int, ImageReference?>? _pictures;

    /// <summary>Initializes the filler of a load.</summary>
    /// <param name="context">The context of the mappers.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="links">The mapper of links, or <see langword="null"/> to read none.</param>
    /// <param name="pictures">Gives the picture bullet of an index, or <see langword="null"/>.</param>
    internal TextBodyFiller(TextMappingContext context, PptLimits limits, TextInteractiveMapper? links = null, Func<int, ImageReference?>? pictures = null)
    {
        _context = context;
        _limits = limits;
        _links = links;
        _pictures = pictures;
    }

    /// <summary>Makes a text that came from another record fit for a run: its line and paragraph separators become spaces.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, in which other characters that a run cannot hold are U+FFFD.</returns>
    internal static string ToRunText(string text)
    {
        return string.Create(text.Length, text, static (target, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                bool pair = (char.IsHighSurrogate(c) && i + 1 < source.Length && char.IsLowSurrogate(source[i + 1]))
                    || (char.IsLowSurrogate(c) && i > 0 && char.IsHighSurrogate(source[i - 1]));
                target[i] = c is '\r' or '\n' or '\v' or '\u2028' or '\u2029'
                    ? ' '
                    : (c < ' ' && c != '\t') || c >= '\uFFFE' || (char.IsSurrogate(c) && !pair) ? '\uFFFD' : c;
            }
        });
    }

    /// <summary>Fills a body whose paragraphs were not written yet.</summary>
    /// <param name="body">The body.</param>
    /// <param name="source">The text.</param>
    /// <param name="page">The page.</param>
    /// <param name="styles">The levels of the master of the page.</param>
    /// <param name="extensions">The properties of PP9 to PP11, or <see langword="null"/>.</param>
    internal void Fill(TextBody body, TextSource source, TextPageContext page, TextStyleTable styles, TextExtensions? extensions = null)
    {
        _context.Offset = source.Offset;
        _context.Body = body;
        string text = source.Characters is { } atom ? TextDecoder.Decode(source.Reader, atom, _limits, _context.Reporter) : string.Empty;
        TextStyleRuns runs = ReadRuns(source, text.Length);
        Span<TextLevelState> levels = stackalloc TextLevelState[StyleTextPropReader.LevelCount];
        styles[(PptTextType)source.TextType].CopyTo(levels);
        if (source.Ruler is { } ruler && TextRuler.Read(TextAtomCursor.ToSpan(ruler.Reader.Body(ruler.Record))) is { } values)
        {
            TextRulerMapper.Apply(values, body.ListStyle, levels);
        }

        foreach (RecordEntry bookmark in source.Bookmarks)
        {
            body.Preserved.Add(PreservedPayload.CreateRecord(
                PreservedAnchor.PartLevel, BookmarkRecordName, TextAtomCursor.ToSpan(source.Reader.Body(bookmark))));
        }

        if (extensions?.Style11 is { } smartTags)
        {
            body.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, TextExtensionMapper.Style11RecordName, smartTags));
        }

        var state = new State
        {
            Text = text,
            Runs = runs,
            Info = source.SpecialInfo is { } info ? SpecialInfoMapper.Read(TextAtomCursor.ToSpan(source.Reader.Body(info)), text.Length) : [],
            Meta = MetaCharacterMapper.Read(source, text.Length),
            Clicks = _links?.Read(source, text.Length, mouseOver: false) ?? [],
            Hovers = _links?.Read(source, text.Length, mouseOver: true) ?? [],
            Extensions = extensions,
        };
        if (extensions is not null)
        {
            Assign(state, extensions);
        }

        int old = body.Paragraphs.Count;
        while (state.Position <= text.Length)
        {
            _ = body.AddParagraph(ReadParagraph(state, page, levels));
        }

        for (int i = old - 1; i >= 0; i--)
        {
            body.RemoveParagraphAt(i);
        }
    }

    private static void Assign(State state, TextExtensions extensions)
    {
        IReadOnlyList<TextCharacterRun> characters = state.Runs.Characters;
        state.Items9 = StyleTextProp9Mapper.Assign(characters.Count, run => characters[run].Properties.StyleGroup, extensions.Style9.Count);
        if (extensions.Style10.Count > 0)
        {
            int[] items = state.Items9;
            state.Items10 = StyleTextProp9Mapper.Assign(
                characters.Count, run => items[run] >= 0 ? extensions.Style9[items[run]].RunId : 0, extensions.Style10.Count);
        }
    }

    private static bool Contains(List<TextLink> links, ref int index, int position)
    {
        while (index < links.Count && links[index].End <= position)
        {
            index++;
        }

        return index < links.Count && links[index].Begin <= position;
    }

    private static int NextEdge(List<TextLink> links, int index, int position)
    {
        return index >= links.Count ? int.MaxValue : links[index].Begin > position ? links[index].Begin : links[index].End;
    }

    private TextStyleRuns ReadRuns(TextSource source, int length)
    {
        ReadOnlySpan<byte> style = source.Style is { } record ? TextAtomCursor.ToSpan(source.Reader.Body(record)) : [];
        TextStyleRuns runs = StyleTextPropReader.Read(style, length);
        if (source.Style is null && source.MasterLevels is { } levels)
        {
            runs = StyleTextPropReader.ReadMasterLevels(TextAtomCursor.ToSpan(source.Reader.Body(levels)), length);
        }

        if (runs.IsRepaired)
        {
            DocumentReports.Report(
                _context.Reporter, DiagnosticDescriptors.TextStyleRunsDoNotCover, (source.Style ?? source.MasterLevels)?.Offset ?? source.Offset, "text runs");
        }

        return runs;
    }

    private Paragraph ReadParagraph(State state, TextPageContext page, ReadOnlySpan<TextLevelState> levels)
    {
        var paragraph = new Paragraph();
        IReadOnlyList<TextParagraphRun> paragraphs = state.Runs.Paragraphs;
        while (paragraphs[state.ParagraphRun].End <= state.Position && state.ParagraphRun < paragraphs.Count - 1)
        {
            state.ParagraphRun++;
        }

        TextParagraphRun format = paragraphs[state.ParagraphRun];
        if (format.IndentLevel > 0)
        {
            paragraph.Level = format.IndentLevel;
        }

        TextLevelState level = levels[format.IndentLevel];
        TextPFExceptionMapper.Apply(format.Properties, paragraph.Properties, ref level, _context);
        state.MoveTo(state.Position);
        if (state.Items9 is { } items && items[state.CharacterRun] is >= 0 and int item)
        {
            StyleTextProp9Mapper.Apply(state.Extensions!.Style9[item].Paragraph, paragraph.Properties, level.HasBullet, _pictures);
        }

        bool needsEnd = true;
        while (true)
        {
            int position = state.Position;
            state.MoveTo(position);
            RunProperties properties = CreateProperties(state, position);
            if (position == state.Text.Length || state.Text[position] == '\r')
            {
                if (needsEnd)
                {
                    TextRange.CopyRunFormat(properties, paragraph.EndProperties, samePart: true);
                }

                state.Position++;
                return paragraph;
            }

            if (state.MetaIndex < state.Meta.Count && state.Meta[state.MetaIndex].Position == position)
            {
                if (MetaCharacterMapper.Create(state.Meta[state.MetaIndex], properties, page, _context) is { } field)
                {
                    paragraph.InsertItem(paragraph.Items.Count, field);
                    needsEnd = field is TextField;
                }

                state.MetaIndex++;
                state.Position++;
            }
            else if (TextValidation.IsLineBreak(state.Text[position]))
            {
                _ = paragraph.AppendLineBreak(properties);
                state.Position++;
                needsEnd = true;
            }
            else
            {
                int end = FindRunEnd(state, position);
                _ = paragraph.AppendRun(ToRunText(state.Text[position..end]), properties);
                state.Position = end;
                needsEnd = false;
            }
        }
    }

    private static int FindRunEnd(State state, int position)
    {
        int end = Math.Min(state.Text.Length, state.Runs.Characters[state.CharacterRun].End);
        end = Math.Min(end, NextEdge(state.Clicks, state.Click, position));
        end = Math.Min(end, NextEdge(state.Hovers, state.Hover, position));
        end = Math.Min(end, state.MetaIndex < state.Meta.Count ? state.Meta[state.MetaIndex].Position : int.MaxValue);
        end = Math.Min(end, state.InfoRun < state.Info.Count ? state.Info[state.InfoRun].End : int.MaxValue);
        end = Math.Min(end, position + TextLimits.MaxRunLength);
        int stop = state.Text.AsSpan(position, end - position).IndexOfAny('\r', '\v', '\u2028');
        if (stop >= 0)
        {
            return position + stop;
        }

        // A run boundary of the file may lie inside a surrogate pair, which a run of the model cannot.
        return end < state.Text.Length && char.IsLowSurrogate(state.Text[end]) && char.IsHighSurrogate(state.Text[end - 1]) ? end + 1 : end;
    }

    private RunProperties CreateProperties(State state, int position)
    {
        var properties = new RunProperties();
        TextCFExceptionMapper.Apply(state.Runs.Characters[state.CharacterRun].Properties, properties, _context);
        if (state.Items10 is { } items && items[state.CharacterRun] is >= 0 and int item)
        {
            state.Extensions!.Style10[item].Apply(properties, _context);
        }

        if (state.InfoRun < state.Info.Count)
        {
            SpecialInfoMapper.Apply(state.Info[state.InfoRun].Info, properties);
        }

        if (position < state.Text.Length)
        {
            if (Contains(state.Clicks, ref state.Click, position))
            {
                properties.ClickHyperlink = state.Clicks[state.Click].Link;
            }

            if (Contains(state.Hovers, ref state.Hover, position))
            {
                properties.HoverHyperlink = state.Hovers[state.Hover].Link;
            }
        }

        return properties;
    }

    /// <summary>The position in the text and in the lists that describe it, all of which only move forward.</summary>
    private sealed class State
    {
        internal int Click;
        internal int Hover;

        internal required string Text { get; init; }

        internal required TextStyleRuns Runs { get; init; }

        internal required List<TextSpecialInfoRun> Info { get; init; }

        internal required List<MetaCharacter> Meta { get; init; }

        internal required List<TextLink> Clicks { get; init; }

        internal required List<TextLink> Hovers { get; init; }

        internal TextExtensions? Extensions { get; init; }

        internal int[]? Items9 { get; set; }

        internal int[]? Items10 { get; set; }

        internal int Position { get; set; }

        internal int ParagraphRun { get; set; }

        internal int CharacterRun { get; private set; }

        internal int InfoRun { get; private set; }

        internal int MetaIndex { get; set; }

        internal void MoveTo(int position)
        {
            while (CharacterRun < Runs.Characters.Count - 1 && Runs.Characters[CharacterRun].End <= position)
            {
                CharacterRun++;
            }

            while (InfoRun < Info.Count && Info[InfoRun].End <= position)
            {
                InfoRun++;
            }

            while (MetaIndex < Meta.Count && Meta[MetaIndex].Position < position)
            {
                MetaIndex++;
            }
        }
    }
}
