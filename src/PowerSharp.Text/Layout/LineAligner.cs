// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>A cluster at its place on the line.</summary>
/// <param name="Index">The index of the cluster; for the hyphen at the end of a line that of the cluster after the content.</param>
/// <param name="LeftPt">The left edge in points from the left edge of the text area.</param>
/// <param name="AdvancePt">The width with character spacing, tab width and justification.</param>
internal readonly record struct PlacedCluster(int Index, double LeftPt, double AdvancePt);

/// <summary>A line with its horizontal positions.</summary>
/// <param name="LeftPt">The left edge of the content in points from the left edge of the text area.</param>
/// <param name="WidthPt">The width of the content, with justification, the hyphen and hanging punctuation.</param>
/// <param name="Segments">The segments from left to right.</param>
/// <param name="Clusters">The clusters from left to right, those of the segments one after the other; the hyphen has one of its own.</param>
internal sealed record AlignedLine(double LeftPt, double WidthPt, VisualSegment[] Segments, PlacedCluster[] Clusters);

/// <summary>Places the content of lines within their areas (chapter 12 section 6.11.8, FR-LYT-202, FR-LYT-206, FR-LYT-212).</summary>
internal static class LineAligner
{
    /// <summary>Aligns a line and gives every cluster its place.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="line">One of its lines.</param>
    /// <param name="columnWidth">The width of the text area in points.</param>
    /// <param name="profile">The compatibility profile.</param>
    internal static AlignedLine Align(BrokenParagraph paragraph, BrokenLine line, float columnWidth, LayoutCompatibility profile)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(line);
        Justification justification = Justifier.Justify(paragraph, line, profile);
        LayoutParagraphStyle style = paragraph.Paragraph.Source.Style;
        double width = line.WidthPt + justification.TotalPt;
        double available = line.Area.WidthPt;

        // Punctuation that hangs behind the end does not move the line towards the start.
        double taken = line.OverhangPt > 0 ? Math.Min(width, available) : width;
        double start = line.Area.StartPt + ((available - taken) * GetPosition(style, justification));
        double left = style.RightToLeft ? columnWidth - start - width : start;
        VisualSegment[] segments = VisualOrder.Order(paragraph, line);
        return new AlignedLine(left, width, segments, Place(paragraph, line, segments, justification, left));
    }

    /// <summary>Gets where the free space goes: 0 behind the line, 1 before it. Left and right are absolute, also in right-to-left paragraphs.</summary>
    private static double GetPosition(LayoutParagraphStyle style, Justification justification)
    {
        return style.Alignment switch
        {
            LayoutAlignment.Center => 0.5,
            LayoutAlignment.Left => style.RightToLeft ? 1 : 0,
            LayoutAlignment.Right => style.RightToLeft ? 0 : 1,
            _ => justification.IsCentered ? 0.5 : 0,
        };
    }

    private static PlacedCluster[] Place(BrokenParagraph paragraph, BrokenLine line, VisualSegment[] segments, Justification justification, double left)
    {
        int count = line.ContentEndCluster - line.FirstCluster + (line.Hyphen is null ? 0 : 1);
        var placed = new PlacedCluster[count];
        int next = 0;
        double pen = left;
        foreach (VisualSegment segment in segments)
        {
            if (segment.IsHyphen)
            {
                placed[next++] = new PlacedCluster(segment.FirstCluster, pen, line.Hyphen!.AdvancePt);
                pen += line.Hyphen.AdvancePt;
                continue;
            }

            for (int i = 0; i < segment.ClusterCount; i++)
            {
                int index = segment.IsRightToLeft ? segment.FirstCluster + segment.ClusterCount - 1 - i : segment.FirstCluster + i;
                double advance = paragraph.Clusters[index].Kind == LayoutClusterKind.Tab ? GetTabWidth(line, index) : paragraph.Clusters[index].AdvancePt;
                advance += justification.ExtraPt?[index - line.FirstCluster] ?? 0;
                placed[next++] = new PlacedCluster(index, pen, advance);
                pen += advance;
            }
        }

        return placed;
    }

    /// <summary>Gets the width of a tab on its line in points.</summary>
    internal static double GetTabWidth(BrokenLine line, int cluster)
    {
        foreach (LineTab tab in line.Tabs)
        {
            if (tab.ClusterIndex == cluster)
            {
                return tab.AdvancePt;
            }
        }

        return 0;
    }
}
#pragma warning restore PSR003
