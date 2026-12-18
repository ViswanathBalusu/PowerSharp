// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The safe-to-break flags of shaping (chapter 12 sections 3.4 and 6.10.1, step 7; FR-LYT-140, FR-LYT-150): which cluster boundaries of
/// a shaped item line breaking may cut without shaping the two parts again.
/// </summary>
/// <remarks>
/// <para>
/// Every stage that looks at more than one glyph at a time records the glyphs it looked at, its window, when it is done with them
/// (<see cref="Mark"/>): the matched sequences of contextual lookups with their backtrack and lookahead, ligature components, pairs,
/// cursive neighbours, the glyph a mark attaches to, the pairs of the legacy <c>kern</c> table and the base of a mark placed by fallback
/// positioning. Every glyph in the window whose cluster is not the smallest cluster of the window, that is every glyph after a cluster
/// boundary inside the window, gets <see cref="GlyphProperties.UnsafeToConcat"/>, and <see cref="GlyphProperties.UnsafeToBreak"/> as well
/// when the stage applied. The properties travel with the glyphs through substitution; glyphs that later join one cluster (a ligature)
/// lose the boundary between them anyway. <see cref="Finish"/> gives every glyph of a final cluster the flags of any of its glyphs, so
/// the flags of a glyph speak of the boundary before its cluster.
/// </para>
/// <para>
/// The guarantee (FR-LYT-150): when the first glyph of a cluster (in logical order) has no <see cref="GlyphFlags.UnsafeToBreak"/>,
/// shaping the text before the cluster and the text from the cluster on as two items, with the same request (with the script given, or
/// detected for the whole item), gives the same glyphs, clusters and positions as the whole item, cut at that glyph. It holds because a
/// lookup that applies at the same glyphs in the whole item and in a part has the same effect, and a lookup whose window crossed the
/// boundary is the only kind that can see a difference. It assumes that clusters grow in logical order while the stages run, which is
/// true of the default shaper; a script shaper that reorders glyphs marks the reordered range itself. Both parts must stay within the
/// shaping limits: text shaped without layout features because a limit was exceeded has every boundary unsafe (<see cref="MarkAll"/>).
/// </para>
/// <para>
/// <see cref="GlyphFlags.UnsafeToConcat"/> is set where shaping looked across the boundary, whether or not anything applied: joining the
/// text on one side of it with other text could change the glyphs on the other side. It is a superset of
/// <see cref="GlyphFlags.UnsafeToBreak"/>. Lookups that look past the end of the item are not recorded: the flags only describe
/// boundaries inside the item.
/// </para>
/// </remarks>
internal static class SafeToBreak
{
    private const GlyphProperties Break = GlyphProperties.UnsafeToBreak | GlyphProperties.UnsafeToConcat;

    /// <summary>
    /// Records the window of a stage: the glyphs from <paramref name="start"/> to <paramref name="end"/> (exclusive), counted as
    /// <see cref="ShapingBuffer.MoveTo"/> counts them (the output written so far, then the input from the cursor on; outside a substitution
    /// pass simply the glyph indexes).
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    /// <param name="start">The first glyph of the window.</param>
    /// <param name="end">The glyph after the last.</param>
    /// <param name="applied"><see langword="true"/> when the stage applied, which makes the boundaries unsafe to break.</param>
    public static void Mark(ShapingBuffer buffer, int start, int end, bool applied)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        start = Math.Max(start, 0);
        end = Math.Min(end, buffer.BacktrackLength + buffer.LookaheadLength);
        if (end - start < 2)
        {
            return;
        }

        int smallest = int.MaxValue;
        for (int k = start; k < end; k++)
        {
            smallest = Math.Min(smallest, Glyph(buffer, k).Cluster);
        }

        GlyphProperties flags = applied ? Break : GlyphProperties.UnsafeToConcat;
        for (int k = start; k < end; k++)
        {
            ref GlyphInfo glyph = ref Glyph(buffer, k);
            if (glyph.Cluster != smallest)
            {
                glyph.Properties |= flags;
            }
        }
    }

    /// <summary>
    /// Ends the flags of an item, after the clusters are final (<see cref="ShapingBuffer.MakeClustersMonotonic"/>): every glyph of a
    /// cluster gets the flags of any glyph of it, and the glyphs of the first cluster none, since nothing lies before them in the item.
    /// </summary>
    /// <param name="buffer">The finished buffer, in logical order.</param>
    public static void Finish(ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Span<GlyphInfo> info = buffer.Info;
        int start = 0;
        while (start < info.Length)
        {
            int end = start + 1;
            GlyphProperties flags = info[start].Properties & Break;
            while (end < info.Length && info[end].Cluster == info[start].Cluster)
            {
                flags |= info[end].Properties & Break;
                end++;
            }

            if (start == 0)
            {
                flags = GlyphProperties.None;
            }

            for (int k = start; k < end; k++)
            {
                info[k].Properties = (info[k].Properties & ~Break) | flags;
            }

            start = end;
        }
    }

    /// <summary>
    /// Makes every cluster boundary of an item unsafe to break and to concatenate: the item was shaped without layout features because
    /// it exceeded a shaping limit (FR-LYT-153), and its parts, shaped again, need not exceed it.
    /// </summary>
    /// <param name="buffer">The finished buffer, in logical order.</param>
    public static void MarkAll(ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Span<GlyphInfo> info = buffer.Info;
        for (int k = 0; k < info.Length; k++)
        {
            info[k].Properties = info.Length > 0 && info[k].Cluster != info[0].Cluster ? info[k].Properties | Break : info[k].Properties & ~Break;
        }
    }

    private static ref GlyphInfo Glyph(ShapingBuffer buffer, int position)
    {
        int backtrack = buffer.BacktrackLength;
        return ref position < backtrack ? ref buffer.GetBacktrack(position) : ref buffer.Info[buffer.Index + position - backtrack];
    }
}
