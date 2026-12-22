// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>A line of a <see cref="TextLayout"/>.</summary>
/// <param name="ParagraphIndex">The index of the paragraph in <see cref="TextLayoutInput.Paragraphs"/>.</param>
/// <param name="Start">The offset of the first character in the paragraph of the presentation.</param>
/// <param name="Length">The number of UTF-16 code units, with the white space and the line break at the end.</param>
/// <param name="Bounds">The box: the width of the content without the white space at its end, and the height of the line.</param>
/// <param name="BaselinePt">The position of the baseline; with a <c>fontAlgn</c> other than the baseline, the line on which the text is aligned.</param>
/// <param name="AscentPt">How far the text reaches above <paramref name="BaselinePt"/>.</param>
/// <param name="DescentPt">How far the text reaches below <paramref name="BaselinePt"/>.</param>
/// <param name="EndReason">Why the line ends.</param>
public sealed record LayoutLine(int ParagraphIndex, int Start, int Length, RectangleF Bounds, float BaselinePt, float AscentPt, float DescentPt, LineEndReason EndReason);

/// <summary>A glyph run at its place, with what it stands for (RR-LYT-001).</summary>
/// <param name="Run">
/// The glyphs from left to right, with the baseline origin in the frame of the layout. A run with <see cref="IsUpright"/> advances along the
/// line too, but its origin is on the center line of the column.
/// </param>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="Start">The offset of the first character in the paragraph of the presentation.</param>
/// <param name="Length">The number of UTF-16 code units.</param>
/// <param name="Style">The formatting, with the style key of the paint.</param>
public sealed record PositionedGlyphRun(GlyphRun Run, int ParagraphIndex, int LineIndex, int Start, int Length, LayoutRunStyle Style)
{
    /// <summary>Gets a value indicating whether the glyphs of vertical text stand upright instead of lying along the line.</summary>
    public bool IsUpright { get; init; }

    /// <summary>
    /// Gets a value indicating whether the origins of the glyphs are their vertical origins on the center line. Otherwise upright glyphs have the
    /// metrics of horizontal text, and their origins are on their baselines.
    /// </summary>
    public bool HasVerticalMetrics { get; init; }

    /// <summary>Gets the variation instance of the face; the default for a static face.</summary>
    public VariationCoordinates Coordinates { get; init; }

    /// <summary>Gets the vertical stretch of each glyph for equal character heights (<c>normalizeH</c>), or <see langword="null"/>.</summary>
    public IReadOnlyList<GlyphHeightTransform>? HeightTransforms { get; init; }
}

/// <summary>A bullet or number at its place (RR-LYT-012).</summary>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the first line of the paragraph in <see cref="TextLayout.Lines"/>.</param>
/// <param name="Bounds">The box of the picture, or of the advance and the height of the line for a label.</param>
/// <param name="StyleKey">The style key of the color of the bullet.</param>
/// <param name="PictureId">The handle of the picture, or -1 for a label.</param>
/// <param name="GlyphRuns">The glyphs of the label; empty for a picture.</param>
public sealed record PositionedBullet(int ParagraphIndex, int LineIndex, RectangleF Bounds, int StyleKey, int PictureId, IReadOnlyList<PositionedGlyphRun> GlyphRuns);

/// <summary>The character at a point of a <see cref="TextLayout"/>.</summary>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="Start">The offset of the character in the paragraph of the presentation.</param>
/// <param name="Length">The number of UTF-16 code units that belong together there; 0 on an empty line.</param>
/// <param name="IsTrailing">Whether the point is nearer to the end of the character than to its start.</param>
/// <param name="IsInside">Whether the point is on the text and not beside it.</param>
public readonly record struct TextHitTestResult(int ParagraphIndex, int LineIndex, int Start, int Length, bool IsTrailing, bool IsInside)
{
    /// <summary>Gets the offset at which a caret stands that is set at the point.</summary>
    public int CaretOffset => IsTrailing ? Start + Length : Start;
}

/// <summary>The place of characters on a line that belong together, for example a ligature or a letter with its accents.</summary>
/// <param name="Start">The offset of the first character in the paragraph of the presentation.</param>
/// <param name="Length">The number of UTF-16 code units.</param>
/// <param name="Left">The left edge in points in the frame of the layout.</param>
/// <param name="Right">The right edge.</param>
public readonly record struct TextClusterBox(int Start, int Length, float Left, float Right);

/// <summary>
/// The positions of the text of a body (chapter 12 section 3.4). All positions are in points in the frame of the layout: the origin is the corner
/// of the text area inside the insets where the first line of text at the top starts, x runs along the lines to the right and y from line to
/// line. <see cref="FrameTransform"/> leads from there to the text rectangle.
/// </summary>
/// <remarks>The object does not change and can be used from several threads.</remarks>
public sealed class TextLayout
{
    private readonly LineContent[] _content;

    internal TextLayout(LayoutLine[] lines, LineContent[] content, PositionedGlyphRun[] runs, PositionedBullet[] bullets, PositionedInlineObject[] objects, LayoutColumn[] columns, RectangleF bounds, Matrix3x2 frameTransform, OverflowInfo overflow, AutofitResult? autofit)
    {
        _content = content;
        Lines = Array.AsReadOnly(lines);
        GlyphRuns = Array.AsReadOnly(runs);
        Bullets = Array.AsReadOnly(bullets);
        InlineObjects = Array.AsReadOnly(objects);
        Columns = Array.AsReadOnly(columns);
        ContentBounds = bounds;
        FrameTransform = frameTransform;
        Overflow = overflow;
        Autofit = autofit;
    }

    /// <summary>Gets the columns with lines, in reading order.</summary>
    public IReadOnlyList<LayoutColumn> Columns { get; }

    /// <summary>Gets the lines in reading order: column by column, and from line to line. Lines that <see cref="Overflow"/> counts as hidden are not in it.</summary>
    public IReadOnlyList<LayoutLine> Lines { get; }

    /// <summary>Gets the glyph runs, line by line from left to right.</summary>
    public IReadOnlyList<PositionedGlyphRun> GlyphRuns { get; }

    /// <summary>Gets the bullets from top to bottom.</summary>
    public IReadOnlyList<PositionedBullet> Bullets { get; }

    /// <summary>Gets the inline objects, line by line from left to right.</summary>
    public IReadOnlyList<PositionedInlineObject> InlineObjects { get; }

    /// <summary>
    /// Gets the box of the text: from the leftmost to the rightmost content, and from the top of the first line to the end of the last one, which
    /// is what anchoring and autofit measure. Text that is too high for its area reaches out of it, also above it.
    /// </summary>
    public RectangleF ContentBounds { get; }

    /// <summary>
    /// Gets the matrix from the frame of the layout to points from the top left corner of the text rectangle of the shape: the insets and the
    /// direction of the text, the rotation of the body and, for upright text, the one that cancels the rotation of the shape. The place of the rectangle in the shape and the transform of the shape come after it.
    /// </summary>
    public Matrix3x2 FrameTransform { get; }

    /// <summary>Gets whether the text fits its area, and what is hidden or clipped.</summary>
    public OverflowInfo Overflow { get; }

    /// <summary>Gets what the autofit of the body gave, or <see langword="null"/> when it has none.</summary>
    public AutofitResult? Autofit { get; }

    /// <summary>Finds the character at a point, or the nearest one on the nearest line.</summary>
    /// <param name="point">The point in the frame of the layout.</param>
    /// <returns>The character in offsets of the presentation; the default when the body has no paragraph.</returns>
    public TextHitTestResult HitTest(PointF point)
    {
        if (Lines.Count == 0)
        {
            return default;
        }

        int index = FindLine(point);
        LayoutLine line = Lines[index];
        LineContent content = _content[index];
        PlacedCluster[] clusters = content.Aligned.Clusters;
        bool inside = point.Y >= line.Bounds.Top && point.Y < line.Bounds.Bottom && point.X >= line.Bounds.Left && point.X < line.Bounds.Right;
        int found = -1;
        double distance = double.PositiveInfinity;
        for (int i = 0; i < clusters.Length; i++)
        {
            double away = Math.Max(0, Math.Max(clusters[i].LeftPt - point.X, point.X - (clusters[i].LeftPt + clusters[i].AdvancePt)));
            if (clusters[i].Index < content.Line.ContentEndCluster && away < distance)
            {
                found = i;
                distance = away;
            }
        }

        if (found < 0)
        {
            return new TextHitTestResult(line.ParagraphIndex, index, line.Start, 0, false, false);
        }

        PlacedCluster hit = clusters[found];
        (int start, int length) = content.GetModelRange(hit.Index);
        bool right = point.X >= hit.LeftPt + (hit.AdvancePt / 2);
        return new TextHitTestResult(line.ParagraphIndex, index, start, length, right != content.IsRightToLeft(hit.Index), inside);
    }

    /// <summary>Gets the boxes that a range of text covers, for selections and highlights.</summary>
    /// <param name="paragraph">The index of the paragraph.</param>
    /// <param name="start">The offset of the first character in the paragraph of the presentation.</param>
    /// <param name="length">The number of UTF-16 code units.</param>
    /// <returns>One box for each stretch that is seen in one piece, as high as its line.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> or <paramref name="length"/> is negative.</exception>
    public IReadOnlyList<RectangleF> GetRangeRectangles(int paragraph, int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var result = new List<RectangleF>();
        long end = (long)start + length;
        for (int i = 0; i < Lines.Count; i++)
        {
            LayoutLine line = Lines[i];
            if (line.ParagraphIndex != paragraph || length == 0)
            {
                continue;
            }

            double left = double.NaN;
            double right = 0;
            foreach (PlacedCluster cluster in _content[i].Aligned.Clusters)
            {
                bool selected = false;
                if (cluster.Index < _content[i].Line.ContentEndCluster)
                {
                    (int from, int count) = _content[i].GetModelRange(cluster.Index);
                    selected = from < end && from + count > start;
                }

                if (selected)
                {
                    left = double.IsNaN(left) ? cluster.LeftPt : left;
                    right = cluster.LeftPt + cluster.AdvancePt;
                }
                else
                {
                    Flush(line);
                }
            }

            Flush(line);

            void Flush(LayoutLine at)
            {
                if (!double.IsNaN(left))
                {
                    result.Add(new RectangleF((float)left, at.Bounds.Top, (float)(right - left), at.Bounds.Height));
                    left = double.NaN;
                }
            }
        }

        return result.AsReadOnly();
    }

    /// <summary>Gets the places of the characters of a line from left to right, also of spaces, tabs and inline objects.</summary>
    /// <param name="line">The index of the line in <see cref="Lines"/>.</param>
    /// <returns>The places. A hyphen that the layout added has none.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="line"/> is not the index of a line.</exception>
    public IReadOnlyList<TextClusterBox> GetClusterBoxes(int line)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, _content.Length);
        LineContent content = _content[line];
        var result = new List<TextClusterBox>(content.Aligned.Clusters.Length);
        foreach (PlacedCluster cluster in content.Aligned.Clusters)
        {
            if (cluster.Index < content.Line.ContentEndCluster)
            {
                (int start, int length) = content.GetModelRange(cluster.Index);
                result.Add(new TextClusterBox(start, length, (float)cluster.LeftPt, (float)(cluster.LeftPt + cluster.AdvancePt)));
            }
        }

        return result.AsReadOnly();
    }

    /// <summary>
    /// Gets the highlights, underlines and strikethroughs, line by line. A renderer draws the highlights of a line before its glyphs and
    /// the others after them (RR-LYT-007).
    /// </summary>
    /// <param name="compatibility">
    /// Whose rules apply where PowerPoint differs from chapter 12: the profile that laid the text out; <see langword="null"/> for
    /// <see cref="LayoutCompatibility.PowerPoint"/>.
    /// </param>
    /// <returns>The outlines.</returns>
    public IReadOnlyList<TextDecoration> GetDecorations(LayoutCompatibility? compatibility = null)
    {
        return DecorationBuilder.Build(Lines, _content, compatibility ?? LayoutCompatibility.PowerPoint);
    }

    /// <summary>Finds the line at a point, or the nearest one of the nearest column.</summary>
    private int FindLine(PointF point)
    {
        LayoutColumn column = Columns[0];
        float distance = float.PositiveInfinity;
        foreach (LayoutColumn candidate in Columns)
        {
            float away = Math.Max(0, Math.Max(candidate.Bounds.Left - point.X, point.X - candidate.Bounds.Right));
            if (away < distance)
            {
                column = candidate;
                distance = away;
            }
        }

        // Lines that stack to the right go up in the frame.
        int last = column.FirstLine + column.LineCount - 1;
        bool up = Lines[last].Bounds.Y < Lines[column.FirstLine].Bounds.Y;
        for (int i = column.FirstLine; i < last; i++)
        {
            if (up ? point.Y >= Lines[i].Bounds.Top : point.Y < Lines[i].Bounds.Bottom)
            {
                return i;
            }
        }

        return last;
    }

    /// <summary>What a line was made of.</summary>
    internal sealed record LineContent(BrokenParagraph Paragraph, BrokenLine Line, AlignedLine Aligned)
    {
        internal (int Start, int Length) GetModelRange(int cluster)
        {
            LayoutCluster value = Paragraph.Clusters[cluster];
            return Paragraph.Paragraph.GetModelRange(value.Start, value.Length);
        }

        internal bool IsRightToLeft(int cluster)
        {
            foreach (VisualSegment segment in Aligned.Segments)
            {
                if (cluster >= segment.FirstCluster && cluster < segment.FirstCluster + segment.ClusterCount)
                {
                    return segment.IsRightToLeft;
                }
            }

            return false;
        }
    }
}
#pragma warning restore PSR003
