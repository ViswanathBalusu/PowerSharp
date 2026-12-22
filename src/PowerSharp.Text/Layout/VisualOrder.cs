// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Layout;

/// <summary>Clusters of one shaped piece at one bidi level that stand side by side on a line.</summary>
/// <param name="PieceIndex">The index of the piece, or -1 for the hyphen at the end of the line.</param>
/// <param name="FirstCluster">The first cluster in text order; for the hyphen the cluster after the content.</param>
/// <param name="ClusterCount">The number of clusters; 0 for the hyphen.</param>
/// <param name="Level">The bidi level on the line.</param>
internal readonly record struct VisualSegment(int PieceIndex, int FirstCluster, int ClusterCount, byte Level)
{
    /// <summary>Gets a value indicating whether the segment is the hyphen at the end of the line.</summary>
    internal bool IsHyphen => PieceIndex < 0;

    /// <summary>Gets a value indicating whether the first cluster is the rightmost one.</summary>
    internal bool IsRightToLeft => (Level & 1) != 0;
}

/// <summary>Puts the text of a line in the order in which it is seen, from left to right (FR-LYT-206, rules L1 and L2 of UAX #9).</summary>
internal static class VisualOrder
{
    /// <summary>Gets the segments of a line from left to right, without the white space at its end.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="line">One of its lines.</param>
    internal static VisualSegment[] Order(BrokenParagraph paragraph, BrokenLine line)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(line);
        byte[] levels = new byte[line.End - line.Start];
        paragraph.Paragraph.Bidi.GetLineLevels(line.Start, levels.Length, levels);
        var segments = new List<VisualSegment>();
        int index = line.FirstCluster;
        while (index < line.ContentEndCluster)
        {
            LayoutCluster cluster = paragraph.Clusters[index];
            byte level = levels[cluster.Start - line.Start];
            int next = index + 1;
            while (next < line.ContentEndCluster && paragraph.Clusters[next].PieceIndex == cluster.PieceIndex && levels[paragraph.Clusters[next].Start - line.Start] == level)
            {
                next++;
            }

            segments.Add(new VisualSegment(cluster.PieceIndex, index, next - index, level));
            index = next;
        }

        if (line.Hyphen is not null)
        {
            segments.Add(new VisualSegment(-1, line.ContentEndCluster, 0, segments.Count > 0 && line.Hyphen.Item is null ? segments[^1].Level : paragraph.Paragraph.Bidi.ParagraphLevel));
        }

        VisualSegment[] result = [.. segments];
        Reorder(result);
        return result;
    }

    /// <summary>Applies rule L2: from the highest level down to the lowest odd one, every sequence at that level or higher is reversed.</summary>
    private static void Reorder(VisualSegment[] segments)
    {
        int highest = 0;
        int lowestOdd = int.MaxValue;
        foreach (VisualSegment segment in segments)
        {
            highest = Math.Max(highest, segment.Level);
            if (segment.IsRightToLeft)
            {
                lowestOdd = Math.Min(lowestOdd, segment.Level);
            }
        }

        for (int level = highest; level >= lowestOdd; level--)
        {
            int start = 0;
            while (start < segments.Length)
            {
                if (segments[start].Level < level)
                {
                    start++;
                    continue;
                }

                int end = start + 1;
                while (end < segments.Length && segments[end].Level >= level)
                {
                    end++;
                }

                Array.Reverse(segments, start, end - start);
                start = end;
            }
        }
    }
}
