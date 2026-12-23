// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>The character at a point of a <see cref="TextLayout"/>.</summary>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="Start">The offset of the character (grapheme cluster) in the paragraph of the presentation.</param>
/// <param name="Length">The number of UTF-16 code units that belong together there; 0 on an empty line.</param>
/// <param name="IsTrailing">Whether the point is nearer to the end of the character than to its start.</param>
/// <param name="IsInside">Whether the point is on the text and not beside it.</param>
public readonly record struct TextHitTestResult(int ParagraphIndex, int LineIndex, int Start, int Length, bool IsTrailing, bool IsInside)
{
    /// <summary>Gets the offset at which a caret stands that is set at the point.</summary>
    public int CaretOffset => IsTrailing ? Start + Length : Start;
}

/// <summary>A place on a line where a caret can stand: a boundary between two characters (grapheme clusters), or an end of the line (FR-LYT-312).</summary>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="Offset">The offset in the paragraph of the presentation, in UTF-16 code units.</param>
/// <param name="X">The position on the line in points, in the frame of the layout.</param>
/// <param name="Top">The top of the line.</param>
/// <param name="Bottom">The bottom of the line.</param>
/// <param name="IsRightToLeft">Whether the character that gives the place runs from right to left.</param>
public readonly record struct TextCaret(int ParagraphIndex, int LineIndex, int Offset, float X, float Top, float Bottom, bool IsRightToLeft);

/// <content>Hit testing and caret positions (chapter 12 FR-LYT-312).</content>
public sealed partial class TextLayout
{
    // Two edges that rounding took apart are one place.
    private const float SamePlace = 0.01f;

    /// <summary>Finds the character at a point, or the nearest one on the nearest line.</summary>
    /// <param name="point">The point in the frame of the layout.</param>
    /// <returns>The character (grapheme cluster) in offsets of the presentation; the default when the body has no paragraph.</returns>
    public TextHitTestResult HitTest(PointF point)
    {
        if (Lines.Count == 0)
        {
            return default;
        }

        int index = FindLine(point);
        LayoutLine line = Lines[index];
        bool inside = point.Y >= line.Bounds.Top && point.Y < line.Bounds.Bottom && point.X >= line.Bounds.Left && point.X < line.Bounds.Right;
        GraphemeBox? found = null;
        double distance = double.PositiveInfinity;
        foreach (GraphemeBox box in GraphemeBoxes.Get(_content[index]))
        {
            double away = Math.Max(0, Math.Max(box.Left - point.X, point.X - box.Right));
            if (away < distance)
            {
                found = box;
                distance = away;
            }
        }

        if (found is not { } hit)
        {
            return new TextHitTestResult(line.ParagraphIndex, index, line.Start, 0, false, false);
        }

        bool right = point.X >= (hit.Left + hit.Right) / 2;
        return new TextHitTestResult(line.ParagraphIndex, index, hit.Start, hit.Length, right != hit.IsRightToLeft, inside);
    }

    /// <summary>
    /// Gets the places of a line where a caret can stand, in the order of their offsets: at every boundary of a character, also behind the spaces that hang over the
    /// end of the line. Where text of both directions meets, one offset has two places: first the end of the character before it, then the start of the one after it.
    /// </summary>
    /// <param name="line">The index of the line in <see cref="Lines"/>.</param>
    /// <returns>The places; one for an empty line.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="line"/> is not the index of a line.</exception>
    public IReadOnlyList<TextCaret> GetCarets(int line)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, _content.Length);
        LayoutLine at = Lines[line];
        LineContent content = _content[line];
        List<GraphemeBox> boxes = GraphemeBoxes.Get(content);
        bool rightToLeft = content.Paragraph.Paragraph.Source.Style.RightToLeft;
        GraphemeBoxes.AddHangingSpaces(boxes, content, at.Bounds, rightToLeft);
        var result = new List<TextCaret>((2 * boxes.Count) + 1);
        if (boxes.Count == 0)
        {
            result.Add(new TextCaret(at.ParagraphIndex, line, at.Start, rightToLeft ? at.Bounds.Right : at.Bounds.Left, at.Bounds.Top, at.Bounds.Bottom, rightToLeft));
            return result.AsReadOnly();
        }

        boxes.Sort(static (first, second) => first.Start.CompareTo(second.Start));
        foreach (GraphemeBox box in boxes)
        {
            Add(box.Start, box.IsRightToLeft ? box.Right : box.Left, box.IsRightToLeft);
            Add(box.Start + box.Length, box.IsRightToLeft ? box.Left : box.Right, box.IsRightToLeft);
        }

        return result.AsReadOnly();

        void Add(int offset, double x, bool isRightToLeft)
        {
            if (result.Count == 0 || result[^1].Offset != offset || Math.Abs(result[^1].X - x) >= SamePlace)
            {
                result.Add(new TextCaret(at.ParagraphIndex, line, offset, (float)x, at.Bounds.Top, at.Bounds.Bottom, isRightToLeft));
            }
        }
    }

    /// <summary>Gets the place of a caret at an offset. An offset inside of a character stands for its start.</summary>
    /// <param name="paragraph">The index of the paragraph.</param>
    /// <param name="offset">The offset in the paragraph of the presentation, in UTF-16 code units; one behind the end stands for the end.</param>
    /// <param name="afterPrevious">
    /// Whether the caret stands behind the character before the offset instead of in front of the one after it. That differs where a line breaks and where text of both
    /// directions meets.
    /// </param>
    /// <returns>The place, or <see langword="null"/> when no line of the paragraph is laid out.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative.</exception>
    public TextCaret? GetCaret(int paragraph, int offset, bool afterPrevious = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        TextCaret? best = null;
        for (int i = 0; i < Lines.Count; i++)
        {
            if (Lines[i].ParagraphIndex != paragraph || (best is not null && Lines[i].Start > offset))
            {
                continue;
            }

            // Of several places at one offset the last one is in front of the character that follows.
            foreach (TextCaret caret in GetCarets(i))
            {
                if (best is not { } old || (caret.Offset <= offset && (caret.Offset > old.Offset || (caret.Offset == old.Offset && !afterPrevious))))
                {
                    best = caret;
                }
            }
        }

        return best;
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
}

/// <summary>The place of a character (grapheme cluster) on a line.</summary>
/// <param name="Start">The offset of its first code unit in the paragraph of the presentation.</param>
/// <param name="Length">The number of its code units.</param>
/// <param name="Left">The left edge in points in the frame of the layout.</param>
/// <param name="Right">The right edge.</param>
/// <param name="IsRightToLeft">Whether it runs from right to left.</param>
internal readonly record struct GraphemeBox(int Start, int Length, double Left, double Right, bool IsRightToLeft);

/// <summary>
/// Finds the places of characters from those of the shaped clusters: a ligature is shared evenly between its characters, and a character that is shaped as several
/// clusters is one box. A field is one box, because its characters are not in the presentation.
/// </summary>
internal static class GraphemeBoxes
{
    /// <summary>Gets the boxes of the content of a line, from left to right.</summary>
    internal static List<GraphemeBox> Get(TextLayout.LineContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        ItemizedParagraph paragraph = content.Paragraph.Paragraph;
        var boxes = new List<GraphemeBox>(content.Aligned.Clusters.Length);
        List<int> starts = GetStarts(paragraph.Text, content.Line.Start, content.Line.ContentEnd);
        var parts = new List<(int Start, int End)>();
        foreach (PlacedCluster placed in content.Aligned.Clusters)
        {
            // A hyphen that the layout added is no text.
            if (placed.Index >= content.Line.ContentEndCluster)
            {
                continue;
            }

            LayoutCluster cluster = content.Paragraph.Clusters[placed.Index];
            bool rightToLeft = content.IsRightToLeft(placed.Index);
            Split(starts, cluster, content.Line.ContentEnd, parts);
            double width = placed.AdvancePt / parts.Count;
            for (int i = 0; i < parts.Count; i++)
            {
                (int start, int end) = parts[rightToLeft ? parts.Count - 1 - i : i];
                (int offset, int length) = paragraph.GetModelRange(start, end - start);
                double left = placed.LeftPt + (i * width);
                if (boxes.Count > 0 && boxes[^1] is { } last && last.Start == offset && last.Length == length)
                {
                    boxes[^1] = last with { Right = left + width };
                }
                else
                {
                    boxes.Add(new GraphemeBox(offset, length, left, left + width, rightToLeft));
                }
            }
        }

        return boxes;
    }

    /// <summary>Adds the white space behind the content of a line, which the layout does not place.</summary>
    internal static void AddHangingSpaces(List<GraphemeBox> boxes, TextLayout.LineContent content, RectangleF line, bool rightToLeft)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        ArgumentNullException.ThrowIfNull(content);
        double pen = rightToLeft ? line.Left : line.Right;
        for (int i = content.Line.ContentEndCluster; i < content.Line.EndCluster; i++)
        {
            LayoutCluster cluster = content.Paragraph.Clusters[i];
            if (cluster.Kind != LayoutClusterKind.Space)
            {
                break;
            }

            (int offset, int length) = content.GetModelRange(i);
            if (boxes.Count > 0 && boxes[^1].Start == offset && boxes[^1].Length == length)
            {
                // A space at the end of a field belongs to the box of the field.
                continue;
            }

            double next = rightToLeft ? pen - cluster.AdvancePt : pen + cluster.AdvancePt;
            boxes.Add(new GraphemeBox(offset, length, Math.Min(pen, next), Math.Max(pen, next), rightToLeft));
            pen = next;
        }
    }

    private static List<int> GetStarts(string text, int start, int end)
    {
        var starts = new List<int>();
        for (int i = start; i < end; i += GraphemeEnumerator.NextBoundary(text.AsSpan(i), 0))
        {
            starts.Add(i);
        }

        return starts;
    }

    /// <summary>Cuts the text of a cluster into characters. A cluster that begins inside of a character stands for the whole of it.</summary>
    private static void Split(List<int> starts, LayoutCluster cluster, int lineEnd, List<(int Start, int End)> parts)
    {
        parts.Clear();
        int index = starts.BinarySearch(cluster.Start);
        for (index = index >= 0 ? index : Math.Max(0, ~index - 1); index < starts.Count && (starts[index] < cluster.End || parts.Count == 0); index++)
        {
            parts.Add((starts[index], index + 1 < starts.Count ? starts[index + 1] : lineEnd));
        }

        if (parts.Count == 0)
        {
            parts.Add((cluster.Start, cluster.End));
        }
    }
}
#pragma warning restore PSR003
