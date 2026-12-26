// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>A cluster at its place on the line.</summary>
/// <param name="Index">The index of the cluster; for the hyphen at the end of a line that of the cluster after the content.</param>
/// <param name="LeftPt">The left edge in points from the left edge of the text area.</param>
/// <param name="AdvancePt">The width with character spacing, tab width and justification.</param>
internal readonly record struct PlacedCluster(int Index, double LeftPt, double AdvancePt);

/// <summary>A line at its place in the column. The places of its clusters are computed when they are asked for.</summary>
internal sealed class AlignedLine
{
    private readonly BrokenParagraph _paragraph;
    private readonly BrokenLine _line;
    private readonly double[]? _extraPt;
    private readonly double _origin;
    private readonly double _shift;
    private PlacedCluster[]? _clusters;

    internal AlignedLine(BrokenParagraph paragraph, BrokenLine line, double leftPt, double widthPt, VisualSegment[] segments, double[]? extraPt)
        : this(paragraph, line, leftPt, 0, widthPt, segments, extraPt)
    {
    }

    private AlignedLine(BrokenParagraph paragraph, BrokenLine line, double origin, double shift, double widthPt, VisualSegment[] segments, double[]? extraPt)
    {
        _paragraph = paragraph;
        _line = line;
        _origin = origin;
        _shift = shift;
        _extraPt = extraPt;
        WidthPt = widthPt;
        Segments = segments;
    }

    /// <summary>Gets the left edge in points from the left of the column.</summary>
    internal double LeftPt => _shift == 0 ? _origin : _origin + _shift;

    /// <summary>Gets the width in points.</summary>
    internal double WidthPt { get; }

    /// <summary>Gets the runs of the line from left to right.</summary>
    internal VisualSegment[] Segments { get; }

    /// <summary>Gets the number of clusters, with the hyphen.</summary>
    internal int ClusterCount => _line.ContentEndCluster - _line.FirstCluster + (_line.Hyphen is null ? 0 : 1);

    /// <summary>Gets the clusters from left to right, for those who ask after the layout.</summary>
    internal PlacedCluster[] Clusters
    {
        get
        {
            if (Volatile.Read(ref _clusters) is { } known)
            {
                return known;
            }

            // Threads that ask at the same time compute equal places.
            var clusters = new PlacedCluster[ClusterCount];
            Place(clusters);
            Volatile.Write(ref _clusters, clusters);
            return clusters;
        }
    }

    /// <summary>Gets the line moved to the right.</summary>
    internal AlignedLine Shift(double shift)
    {
        return new AlignedLine(_paragraph, _line, _origin, shift, WidthPt, Segments, _extraPt);
    }

    /// <summary>Writes the clusters from left to right.</summary>
    internal void Place(Span<PlacedCluster> placed)
    {
        int next = 0;
        double pen = _origin;
        foreach (VisualSegment segment in Segments)
        {
            if (segment.IsHyphen)
            {
                placed[next++] = new PlacedCluster(segment.FirstCluster, At(pen), _line.Hyphen!.AdvancePt);
                pen += _line.Hyphen.AdvancePt;
                continue;
            }

            for (int i = 0; i < segment.ClusterCount; i++)
            {
                int index = segment.IsRightToLeft ? segment.FirstCluster + segment.ClusterCount - 1 - i : segment.FirstCluster + i;
                LayoutCluster cluster = _paragraph.Clusters[index];
                double advance = cluster.Kind == LayoutClusterKind.Tab ? LineAligner.GetTabWidth(_line, index) : cluster.AdvancePt;
                advance += _extraPt?[index - _line.FirstCluster] ?? 0;
                placed[next++] = new PlacedCluster(index, At(pen), advance);
                pen += advance;
            }
        }
    }

    private double At(double pen)
    {
        return _shift == 0 ? pen : pen + _shift;
    }
}

/// <summary>Places the content of lines within their areas (chapter 12 section 6.11.8, FR-LYT-202, FR-LYT-206, FR-LYT-212).</summary>
internal static class LineAligner
{
    /// <summary>Aligns a line and gives every cluster its place.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="line">One of its lines.</param>
    /// <param name="columnWidth">The width of the text area in points.</param>
    /// <param name="profile">The compatibility profile.</param>
    /// <param name="isHighQuality">Whether the letters of a justified line take a part of its space (FR-LYT-204); the width of the line does not depend on it.</param>
    internal static AlignedLine Align(BrokenParagraph paragraph, BrokenLine line, float columnWidth, LayoutCompatibility profile, bool isHighQuality = false)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(line);
        Justification justification = Justifier.Justify(paragraph, line, profile, isHighQuality);
        LayoutParagraphStyle style = paragraph.Paragraph.Source.Style;
        double width = line.WidthPt + justification.TotalPt;
        double available = line.Area.WidthPt;

        // Punctuation that hangs behind the end does not move the line towards the start.
        double taken = line.OverhangPt > 0 ? Math.Min(width, available) : width;
        double start = line.Area.StartPt + ((available - taken) * GetPosition(style, justification));
        double left = style.RightToLeft ? columnWidth - start - width : start;
        VisualSegment[] segments = VisualOrder.Order(paragraph, line);
        return new AlignedLine(paragraph, line, left, width, segments, justification.ExtraPt);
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
