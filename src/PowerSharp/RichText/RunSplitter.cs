// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <summary>A place between or inside the items of a paragraph.</summary>
/// <param name="Index">The index of the item, or the number of items for the end of the paragraph.</param>
/// <param name="Inside">The offset strictly inside the text of that item, which is a run; 0 for the place in front of it.</param>
internal readonly record struct ItemPlace(int Index, int Inside);

/// <summary>
/// Finds the items that a stretch of agent text covers and splits the runs at its ends (FR-TXT-214, FR-TXT-244): both halves carry every
/// declared property and all preserved content.
/// </summary>
internal static class RunSplitter
{
    /// <summary>Finds the place of an offset where a stretch of text starts: behind the items without text that lie at the offset.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="offset">A boundary offset in the agent text of the paragraph.</param>
    /// <returns>The place.</returns>
    internal static ItemPlace FindStart(Paragraph paragraph, int offset)
    {
        _ = AgentText.TryGetItemOffset(paragraph, offset, out int index, out int inside);
        return new ItemPlace(index, inside);
    }

    /// <summary>Finds the place of an offset where a stretch of text ends: in front of the items without text that lie at the offset.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="offset">A boundary offset in the agent text of the paragraph.</param>
    /// <returns>The place.</returns>
    internal static ItemPlace FindEnd(Paragraph paragraph, int offset)
    {
        IReadOnlyList<InlineItem> items = paragraph.Items;
        int start = 0;
        for (int i = 0; i < items.Count; i++)
        {
            int length = items[i].AgentLength;
            if (offset < start + length || offset == start)
            {
                return new ItemPlace(i, offset - start);
            }

            start += length;
        }

        return new ItemPlace(items.Count, 0);
    }

    /// <summary>
    /// Splits the runs that a non-empty stretch of text covers in part, so that the stretch is made of whole items. The caller holds a change
    /// batch and has checked that the paragraph has room for two more items.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="from">The start of the stretch in the agent text of the paragraph.</param>
    /// <param name="to">Its end.</param>
    /// <param name="mustSplit">Tells whether a run at an end has to be split; one that does not stays outside or inside the result as a whole.</param>
    /// <param name="state">What the reader kept for the body.</param>
    /// <returns>The index of the first item and the index behind the last one.</returns>
    internal static (int First, int End) Isolate(Paragraph paragraph, int from, int to, Func<Run, bool> mustSplit, TextEditReadState state)
    {
        ItemPlace start = FindStart(paragraph, from);
        ItemPlace end = FindEnd(paragraph, to);
        int first = start.Index;
        int stop = end.Index;
        if (end.Inside > 0)
        {
            var run = (Run)paragraph.Items[end.Index];
            if (mustSplit(run))
            {
                _ = paragraph.SplitRun(end.Index, end.Inside, state);
            }

            stop++;
        }

        if (start.Inside > 0)
        {
            var run = (Run)paragraph.Items[start.Index];
            if (mustSplit(run))
            {
                _ = paragraph.SplitRun(start.Index, start.Inside, state);
                first++;
                stop++;
            }
        }

        return (first, stop);
    }

    /// <summary>Gives a run new text as an edit does: the proofing marks of the old text go (FR-TXT-212). Text that stays the same changes nothing.</summary>
    /// <param name="run">The run.</param>
    /// <param name="text">The text, valid and within the limit.</param>
    internal static void SetText(Run run, string text)
    {
        if (string.Equals(run.Text, text, StringComparison.Ordinal))
        {
            return;
        }

        run.Text = text;
        run.Properties.Dirty = null;
        run.Properties.SpellingError = null;
    }

    /// <summary>Gets the run properties of an item that has them: a run, a line break or a field.</summary>
    /// <param name="item">The item, or <see langword="null"/>.</param>
    /// <returns>The properties, or <see langword="null"/>.</returns>
    internal static RunProperties? PropertiesOf(InlineItem? item)
    {
        return item switch
        {
            Run run => run.Properties,
            LineBreak lineBreak => lineBreak.Properties,
            TextField field => field.Properties,
            _ => null,
        };
    }
}
