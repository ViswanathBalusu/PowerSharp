// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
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
    private const int StackLimit = 256;

    /// <summary>Gets the segments of a line from left to right, without the white space at its end.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="line">One of its lines.</param>
    internal static VisualSegment[] Order(BrokenParagraph paragraph, BrokenLine line)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(line);
        int length = line.End - line.Start;
        byte[]? rented = null;
        Span<byte> levels = length <= StackLimit ? stackalloc byte[StackLimit] : (rented = ArrayPool<byte>.Shared.Rent(length));
        levels = levels[..length];
        try
        {
            paragraph.Paragraph.Bidi.GetLineLevels(line.Start, length, levels);
            VisualSegment[] result = Cut(paragraph, line, levels);
            Reorder(result);
            return result;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Cuts the content of a line into segments, in text order.</summary>
    private static VisualSegment[] Cut(BrokenParagraph paragraph, BrokenLine line, ReadOnlySpan<byte> levels)
    {
        // Most lines have one piece at one level.
        VisualSegment only = default;
        List<VisualSegment>? segments = null;
        int count = 0;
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

            Add(new VisualSegment(cluster.PieceIndex, index, next - index, level));
            index = next;
        }

        if (line.Hyphen is not null)
        {
            byte last = count == 0 ? (byte)0 : segments is null ? only.Level : segments[^1].Level;
            Add(new VisualSegment(-1, line.ContentEndCluster, 0, count > 0 && line.Hyphen.Item is null ? last : paragraph.Paragraph.Bidi.ParagraphLevel));
        }

        return segments is not null ? [.. segments] : count == 0 ? [] : [only];

        void Add(VisualSegment segment)
        {
            if (count++ == 0)
            {
                only = segment;
                return;
            }

            segments ??= [only];
            segments.Add(segment);
        }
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
