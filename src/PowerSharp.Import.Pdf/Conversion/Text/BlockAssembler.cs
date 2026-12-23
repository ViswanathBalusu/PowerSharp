// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>
/// Makes the blocks of the text boxes of groups of lines. Groups that the structure does not know are cut where the page has gaps (spec 31 section 6.5 steps 4 and 5);
/// paragraphs of the structure that follow each other down the page are one block.
/// </summary>
/// <param name="grouping">What one text box holds.</param>
/// <param name="detectBullets">Whether bullets and numbers become the format of their paragraphs.</param>
internal sealed class BlockAssembler(TextGrouping grouping, bool detectBullets)
{
    // A gap of section 6.5 step 4, for lines of the usual height; items of one list can be farther apart.
    private const double MaxGap = 1.8;
    private const double MaxItemGap = 4;

    // Boxes of tightly set lines share up to this part of the smaller one.
    private const double MaxOverlap = 0.5;

    private readonly List<TextParagraph> _open = [];
    private double _left;
    private double _right;

    /// <summary>Gets the number of lines that have blocks of their own because it is not clear what belongs together.</summary>
    public int Separate { get; private set; }

    /// <summary>Adds a group.</summary>
    /// <param name="group">The group.</param>
    /// <param name="rest">What tables left of lines.</param>
    /// <param name="isTaken">Whether a table of the structure stands here instead of the group.</param>
    /// <returns>The blocks that are complete now.</returns>
    public IReadOnlyList<TextBlock> Add(TextGroup group, IReadOnlyDictionary<TextLine, IReadOnlyList<TextLine>> rest, bool isTaken)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(rest);
        List<TextBlock> blocks = [];
        TextLine[] lines = [.. group.Lines.SelectMany(Left)];
        if (!group.IsParagraph || isTaken)
        {
            blocks.AddRange(Finish());
        }

        if (group.Label is { } label && Left(label).Count == 0)
        {
            group = group with { Label = null };
        }

        IReadOnlyList<IReadOnlyList<TextLine>> regions = XyCut.Cut(lines, out int separate);
        if (!group.IsParagraph)
        {
            Separate += group.Frame.IsInvisible || grouping == TextGrouping.Lines ? 0 : separate;
            blocks.AddRange(regions.SelectMany(CreateBlocks));
            return blocks;
        }

        int labeled = group.Label is null ? -1 : FindLabeled(regions, group.Label);
        if (group.Label is not null && labeled < 0)
        {
            // What it stands in front of is in a table.
            regions = [[group.Label], .. regions];
        }

        for (int i = 0; i < regions.Count; i++)
        {
            IReadOnlyList<TextLine> region = i == labeled ? [TextLine.Join([group.Label!, regions[i][0]]), .. regions[i].Skip(1)] : regions[i];
            bool hasLabel = i == labeled;
            foreach (IReadOnlyList<TextLine> part in ParagraphBuilder.SplitBreaks(region))
            {
                var paragraph = new TextParagraph(part) { Element = group.Element, HasLabel = hasLabel, ItemLevel = hasLabel ? group.Level : null };
                hasLabel = false;
                if (grouping == TextGrouping.Lines)
                {
                    blocks.AddRange(part.Select((line, k) => ParagraphBuilder.Assemble(
                        [new TextParagraph([line]) { Element = group.Element, HasLabel = k == 0 && paragraph.HasLabel, ItemLevel = k == 0 ? paragraph.ItemLevel : null }], detectBullets, separatesLists: true)[0]));
                    continue;
                }

                double left = part.Min(static line => line.Start);
                double right = part.Max(static line => line.End);
                if (_open.Count != 0 && !Follows(paragraph, left, right))
                {
                    blocks.AddRange(Finish());
                }

                (_left, _right) = _open.Count == 0 ? (left, right) : (Math.Min(_left, left), Math.Max(_right, right));
                _open.Add(paragraph);
            }
        }

        return blocks;

        IReadOnlyList<TextLine> Left(TextLine line)
        {
            return rest.TryGetValue(line, out IReadOnlyList<TextLine>? parts) ? parts : [line];
        }
    }

    /// <summary>Ends the block that is open.</summary>
    /// <returns>Its blocks: none when nothing is open, and more than one when a list starts anew.</returns>
    public IReadOnlyList<TextBlock> Finish()
    {
        if (_open.Count == 0)
        {
            return [];
        }

        IReadOnlyList<TextBlock> blocks = Assemble([.. _open]);
        _open.Clear();
        return blocks;
    }

    private static bool IsTitle(StructureElement? element)
    {
        return element?.Kind == StructureKind.Title || element is { Kind: StructureKind.Heading, Level: 1 };
    }

    // The region whose first line has the label in front of it.
    private static int FindLabeled(IReadOnlyList<IReadOnlyList<TextLine>> regions, TextLine label)
    {
        int best = -1;
        double least = double.PositiveInfinity;
        for (int i = 0; i < regions.Count; i++)
        {
            TextLine first = regions[i][0];
            double distance = first.IsRightToLeft ? label.Start - first.End : first.Start - label.End;
            if (Math.Abs(first.Baseline - label.Baseline) <= LineBuilder.BaselineTolerance * Math.Max(first.Size, label.Size) && Math.Abs(distance) < least)
            {
                (best, least) = (i, Math.Abs(distance));
            }
        }

        return best;
    }

    private static StructureElement? FindList(StructureElement? element)
    {
        StructureElement? list = null;
        for (StructureElement? next = element?.Find(StructureKind.List); next is not null; next = next.Parent?.Find(StructureKind.List))
        {
            list = next;
        }

        return list;
    }

    // Whether a paragraph goes on down the page below the open ones.
    private bool Follows(TextParagraph next, double left, double right)
    {
        TextParagraph previous = _open[^1];
        TextLine last = previous.Lines[^1];
        TextLine first = next.Lines[0];
        if (last.Frame != first.Frame || left >= _right || right <= _left || first.Baseline <= last.Baseline || first.Top < last.Bottom - (MaxOverlap * Math.Min(last.Bottom - last.Top, first.Bottom - first.Top)))
        {
            return false;
        }

        if ((IsTitle(previous.Element) || IsTitle(next.Element)) && !ReferenceEquals(previous.Element, next.Element))
        {
            return false;
        }

        double gap = (first.Top - last.Bottom) / Math.Max(first.Size, last.Size);
        return gap < MaxGap || (gap < MaxItemGap && FindList(previous.Element) is { } list && ReferenceEquals(list, FindList(next.Element)));
    }

    private IEnumerable<TextBlock> CreateBlocks(IReadOnlyList<TextLine> region)
    {
        return grouping == TextGrouping.Lines ? region.Select(line => ParagraphBuilder.Build([line], detectBullets)) : Assemble(ParagraphBuilder.Split(region));
    }

    private IReadOnlyList<TextBlock> Assemble(IReadOnlyList<TextParagraph> paragraphs)
    {
        IReadOnlyList<TextBlock> blocks = ParagraphBuilder.Assemble(paragraphs, detectBullets, separatesLists: true);
        return grouping == TextGrouping.Blocks ? blocks : [.. blocks.SelectMany(static block => block.Paragraphs).Select(ParagraphBuilder.Separate)];
    }
}
