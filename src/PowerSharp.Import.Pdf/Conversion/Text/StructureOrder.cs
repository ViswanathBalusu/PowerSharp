// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>Lines of one direction that belong together.</summary>
/// <param name="Frame">The direction.</param>
/// <param name="Lines">The lines from the top to the bottom, without the label.</param>
/// <param name="Element">The structure element whose text they are; <see langword="null"/> for text that the structure does not have.</param>
internal sealed record TextGroup(TextFrame Frame, IReadOnlyList<TextLine> Lines, StructureElement? Element = null)
{
    /// <summary>Gets a value that tells whether the lines are one paragraph, or one item of a list, because the structure says so.</summary>
    public bool IsParagraph => Element?.Kind is StructureKind.Title or StructureKind.Heading or StructureKind.Paragraph or StructureKind.ListItem or StructureKind.TableHeader or StructureKind.TableData;

    /// <summary>Gets the label of a list item, which is on the first line, or <see langword="null"/>.</summary>
    public TextLine? Label { get; init; }

    /// <summary>Gets all lines.</summary>
    public IEnumerable<TextLine> All => Label is null ? Lines : Lines.Prepend(Label);

    /// <summary>Gets the level of a list item from 0.</summary>
    public int Level { get; init; }
}

/// <summary>
/// Separates and orders the text of a page as its structure elements do (spec 31 section 6.7, FR-IMP-313, T31.21.02). Text that the structure does not have comes last.
/// </summary>
/// <param name="structure">The structure.</param>
/// <param name="builder">Makes lines of glyphs.</param>
internal sealed class StructureOrder(StructureTree structure, LineBuilder builder)
{
    private const int MaxLevel = 8;

    private readonly Dictionary<MarkedContentScope, (StructureElement? Block, bool IsLabel)> _blocks = new(ReferenceEqualityComparer.Instance);

    /// <summary>Makes the lines of glyphs, those of each paragraph on their own.</summary>
    /// <param name="frames">The glyphs of each direction.</param>
    /// <returns>The groups in the order of the structure.</returns>
    public List<TextGroup> Build(IEnumerable<FramedGlyphs> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        List<TextGroup> tagged = [];
        List<TextGroup> rest = [];
        foreach (FramedGlyphs frame in frames)
        {
            foreach (IGrouping<StructureElement?, GlyphBox> part in frame.Glyphs.GroupBy(glyph => FindBlock(glyph.Mark.Scope).Block))
            {
                if (part.Key is not { } element)
                {
                    rest.Add(new TextGroup(frame.Frame, builder.Build(frame.Frame, [.. part])));
                }
                else if (element.Kind == StructureKind.ListItem)
                {
                    tagged.Add(BuildItem(frame.Frame, element, part));
                }
                else
                {
                    tagged.Add(new TextGroup(frame.Frame, builder.Build(frame.Frame, [.. part]), element));
                }
            }
        }

        IReadOnlyDictionary<StructureElement, int> numbers = structure.Order(tagged.Select(static group => group.Element!));
        return [.. tagged.Where(static group => group.Lines.Count != 0).OrderBy(group => numbers[group.Element!]), .. rest.Where(static group => group.Lines.Count != 0)];
    }

    // The nearest element whose text is a paragraph; what only groups others when there is none.
    private (StructureElement? Block, bool IsLabel) FindBlock(MarkedContentScope? scope)
    {
        if (scope is null)
        {
            return default;
        }

        if (_blocks.TryGetValue(scope, out (StructureElement? Block, bool IsLabel) known))
        {
            return known;
        }

        StructureElement? element = structure.Find(scope);
        bool isLabel = false;
        while (element is { Kind: StructureKind.Inline or StructureKind.Label or StructureKind.ListBody, Parent: { } parent })
        {
            isLabel |= element.Kind == StructureKind.Label && parent.Kind == StructureKind.ListItem;
            element = parent;
        }

        // Many programs put the text of an item into a paragraph of its own. The first one goes on the line of the label.
        if (element is { Kind: StructureKind.Paragraph, Parent: { Kind: StructureKind.ListBody, Parent: { Kind: StructureKind.ListItem } item } body } && body.GetPlace(element.Reference) == 0)
        {
            element = item;
        }

        return _blocks[scope] = (element is { Kind: StructureKind.Artifact } ? null : element, isLabel);
    }

    // The label can be far away from the text, but they are one line.
    private TextGroup BuildItem(TextFrame frame, StructureElement item, IEnumerable<GlyphBox> glyphs)
    {
        ILookup<bool, GlyphBox> parts = glyphs.ToLookup(glyph => FindBlock(glyph.Mark.Scope).IsLabel);
        IReadOnlyList<TextLine> label = parts.Contains(true) ? builder.Build(frame, [.. parts[true]]) : [];
        IReadOnlyList<TextLine> body = parts.Contains(false) ? builder.Build(frame, [.. parts[false]]) : [];
        int level = -1;
        for (StructureElement? list = item.Parent; list is not null && list.Kind is not (StructureKind.TableData or StructureKind.TableHeader); list = list.Parent)
        {
            level += list.Kind == StructureKind.List ? 1 : 0;
        }

        var group = new TextGroup(frame, body, item) { Level = Math.Clamp(level, 0, MaxLevel) };
        if (label.Count == 0)
        {
            return group;
        }

        if (label.Count == 1 && body.Count != 0 && Math.Abs(label[0].Baseline - body[0].Baseline) <= LineBuilder.BaselineTolerance * Math.Max(label[0].Size, body[0].Size))
        {
            return group with { Label = label[0] };
        }

        return group with { Lines = [.. label.Concat(body).OrderBy(static line => line.Baseline)] };
    }
}
