// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Paths;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The decorations of the lines of a layout (chapter 12 section 6.15). PowerPoint draws the underlines of neighbouring runs on one
/// baseline at one place and with one thickness, the average of the runs weighted by their width, whatever their sizes, colors and
/// styles; superscript counts as on the baseline with its full size. Highlights of one color and strikethroughs and underlines of one
/// style key become one outline, so that dash patterns run on.
/// </summary>
internal static class DecorationBuilder
{
    internal static IReadOnlyList<TextDecoration> Build(IReadOnlyList<LayoutLine> lines, IReadOnlyList<TextLayout.LineContent> content, (float Start, float End) frame, LayoutCompatibility profile)
    {
        TextLayoutRules rules = profile.Rules;
        List<TextDecoration>? result = null;
        List<Cell>? cells = null;
        for (int i = 0; i < lines.Count; i++)
        {
            if (!IsDecorated(content[i].Paragraph.Paragraph))
            {
                continue;
            }

            result ??= [];
            cells ??= [];
            Collect(content[i], cells);
            int spaces = rules == TextLayoutRules.PowerPoint ? AddWrappedSpaces(content[i], lines[i], frame, cells) : 0;
            AddHighlights(result, lines[i], i, cells, rules);
            RemoveWrappedSpaces(content[i], cells, spaces);
            AddUnderlines(result, lines[i], i, cells, rules);
            AddStrikes(result, lines[i], i, cells, profile);
        }

        return result is null ? [] : result.AsReadOnly();
    }

    // Most paragraphs have no decoration at all.
    private static bool IsDecorated(ItemizedParagraph paragraph)
    {
        foreach (LayoutItem item in paragraph.Items)
        {
            if (item.Style is { HighlightKey: not null } or { Underline: not UnderlineStyle.None } or { Strike: not StrikeStyle.None })
            {
                return true;
            }
        }

        return false;
    }

    // The clusters of a line from left to right.
    private static void Collect(TextLayout.LineContent content, List<Cell> cells)
    {
        cells.Clear();
        BrokenParagraph paragraph = content.Paragraph;
        foreach (PlacedCluster place in content.Aligned.Clusters)
        {
            // The hyphen at the end of a line has the formatting of the text before it.
            int index = Math.Min(place.Index, content.Line.ContentEndCluster - 1);
            if (index < 0)
            {
                continue;
            }

            LayoutCluster cluster = paragraph.Clusters[index];
            cells.Add(new Cell(
                paragraph.Paragraph.Items[cluster.ItemIndex],
                paragraph.Pieces[cluster.PieceIndex].Synthetic.Coordinates,
                paragraph.FontScale,
                (float)place.LeftPt,
                (float)(place.LeftPt + place.AdvancePt),
                cluster.Kind is LayoutClusterKind.Space or LayoutClusterKind.Tab,
                GetGlyphWidth(paragraph, cluster)));
        }
    }

    /// <summary>
    /// Adds the white space at which a line wraps, which PowerPoint highlights, up to the edge of the shape, but does not underline or strike through. White space before a line
    /// break or the end of the paragraph is not highlighted. Measured in PowerPoint 16.0 build 20625 for each alignment (T11.24.01).
    /// </summary>
    /// <returns>How many cells were added.</returns>
    private static int AddWrappedSpaces(TextLayout.LineContent content, LayoutLine line, (float Start, float End) frame, List<Cell> cells)
    {
        if (content.Line.Reason != LineEndReason.Opportunity || cells.Count == 0)
        {
            return 0;
        }

        BrokenParagraph paragraph = content.Paragraph;
        bool rightToLeft = paragraph.Paragraph.Source.Style.RightToLeft;
        float pen = rightToLeft ? line.Bounds.Left : line.Bounds.Right;
        int count = 0;
        for (int i = content.Line.ContentEndCluster; i < content.Line.EndCluster && paragraph.Clusters[i].Kind == LayoutClusterKind.Space; i++)
        {
            LayoutCluster cluster = paragraph.Clusters[i];
            float next = rightToLeft ? Math.Max(frame.Start, pen - cluster.AdvancePt) : Math.Min(frame.End, pen + cluster.AdvancePt);
            if (rightToLeft ? next >= pen : next <= pen)
            {
                break;
            }

            var cell = new Cell(
                paragraph.Paragraph.Items[cluster.ItemIndex],
                paragraph.Pieces[cluster.PieceIndex].Synthetic.Coordinates,
                paragraph.FontScale,
                Math.Min(pen, next),
                Math.Max(pen, next),
                IsSpace: true,
                GlyphWidth: 0);
            cells.Insert(rightToLeft ? 0 : cells.Count, cell);
            pen = next;
            count++;
        }

        return count;
    }

    private static void RemoveWrappedSpaces(TextLayout.LineContent content, List<Cell> cells, int count)
    {
        cells.RemoveRange(content.Paragraph.Paragraph.Source.Style.RightToLeft ? 0 : cells.Count - count, count);
    }

    // How wide the glyphs of a stacked character are, whose advance is the height of its cell.
    private static float GetGlyphWidth(BrokenParagraph paragraph, LayoutCluster cluster)
    {
        LayoutItem item = paragraph.Paragraph.Items[cluster.ItemIndex];
        if (item.Orientation != LayoutItemOrientation.Stacked || paragraph.Pieces[cluster.PieceIndex].Glyphs is not { } glyphs)
        {
            return 0;
        }

        long width = 0;
        for (int i = cluster.GlyphStart; i < cluster.GlyphStart + cluster.GlyphCount; i++)
        {
            width += glyphs.Positions[i].XAdvance;
        }

        return (float)((double)width * item.GetEmSize(paragraph.FontScale) / glyphs.Face.UnitsPerEm);
    }

    // The center line of the column of vertical text.
    private static float GetCenter(LayoutLine line)
    {
        return line.BaselinePt + ((line.DescentPt - line.AscentPt) / 2);
    }

    /// <summary>
    /// Gets half of the font height of underlined vertical text, which its underline is away from the center line. Characters from a fallback font do
    /// not count beside others, and of several heights PowerPoint takes the smallest.
    /// </summary>
    private static double GetHalfHeight(ReadOnlySpan<Cell> cells)
    {
        double sideways = double.PositiveInfinity;
        double all = double.PositiveInfinity;
        foreach (Cell cell in cells)
        {
            var metrics = FaceLineMetrics.Get(cell.Item.Face);
            double half = (metrics.Ascent + metrics.Descent) / 2 * cell.Item.Style.SizePt * cell.FontScale;
            all = Math.Min(all, half);
            sideways = cell.Item.Orientation == LayoutItemOrientation.Sideways ? Math.Min(sideways, half) : sideways;
        }

        return double.IsFinite(sideways) ? sideways : all;
    }

    private static void AddHighlights(List<TextDecoration> result, LayoutLine line, int lineIndex, List<Cell> cells, TextLayoutRules rules)
    {
        double height = 0;
        foreach (Cell cell in cells)
        {
            var metrics = FaceLineMetrics.Get(cell.Item.Face);
            height = Math.Max(height, (metrics.Ascent + metrics.Descent) * cell.Item.Style.SizePt * cell.FontScale);
        }

        for (int start = 0, end; start < cells.Count; start = end)
        {
            LayoutRunStyle style = cells[start].Item.Style;
            end = start + 1;
            while (end < cells.Count && cells[end].Item.Style.HighlightKey == style.HighlightKey)
            {
                end++;
            }

            if (style.HighlightKey is null)
            {
                continue;
            }

            var path = new PathBuilder();
            HighlightGeometry.Add(path, cells[start].Left, cells[end - 1].Right, line, height, rules);
            Add(result, TextDecorationKind.Highlight, line, lineIndex, style.StyleKey, path);
        }
    }

    private static void AddUnderlines(List<TextDecoration> result, LayoutLine line, int lineIndex, List<Cell> cells, TextLayoutRules rules)
    {
        bool powerPoint = rules == TextLayoutRules.PowerPoint;
        for (int start = 0, end; start < cells.Count; start = end)
        {
            Cell first = cells[start];
            end = start + 1;
            if (first.Item.Style.Underline == UnderlineStyle.None)
            {
                continue;
            }

            while (end < cells.Count && IsSameUnderline(first, cells[end], powerPoint))
            {
                end++;
            }

            double width = 0;
            double position = 0;
            double thickness = 0;
            for (int i = start; i < end; i++)
            {
                Cell cell = cells[i];

                // Superscript is underlined like text of its full size; subscript with its reduced size.
                double size = cell.Item.Style.BaselineShift < 0 ? cell.Item.GetEmSize(cell.FontScale) : (double)cell.Item.Style.SizePt * cell.FontScale;
                var metrics = UnderlineMetrics.Get(cell.Item.Face, cell.Coordinates, size);
                double weight = cell.Right - cell.Left;
                width += weight;
                position += metrics.PositionPt * weight;
                thickness += metrics.ThicknessPt * weight;
            }

            if (width <= 0)
            {
                continue;
            }

            var average = new UnderlineMetrics(position / width, thickness / width);
            float baseline = line.BaselinePt - Lowering(first);
            if (powerPoint && first.Item.Orientation != LayoutItemOrientation.Horizontal)
            {
                // The line is on the right side of the column, which is the upper side in the frame. A single one reaches as far out as the font.
                baseline = (float)(GetCenter(line) - GetHalfHeight(CollectionsMarshal.AsSpan(cells)[start..end]) - average.PositionPt);
            }

            for (int from = start, to; from < end; from = to)
            {
                LayoutRunStyle style = cells[from].Item.Style;
                to = from + 1;
                while (to < end && cells[to].Item.Style.StyleKey == style.StyleKey && cells[to].Item.Style.Underline == style.Underline)
                {
                    to++;
                }

                var path = new PathBuilder();
                for (int word = from, next; word < to; word = next)
                {
                    next = to;
                    if (style.Underline == UnderlineStyle.Words)
                    {
                        if (cells[word].IsSpace)
                        {
                            next = word + 1;
                            continue;
                        }

                        next = word + 1;
                        while (next < to && !cells[next].IsSpace)
                        {
                            next++;
                        }
                    }

                    UnderlineGeometry.Add(path, style.Underline, cells[word].Left, cells[next - 1].Right, baseline, average);
                }

                Add(result, TextDecorationKind.Underline, line, lineIndex, style.StyleKey, path, UnderlineGeometry.IsHairline(style.Underline));
            }
        }
    }

    private static void AddStrikes(List<TextDecoration> result, LayoutLine line, int lineIndex, List<Cell> cells, LayoutCompatibility profile)
    {
        for (int start = 0, end; start < cells.Count; start = end)
        {
            Cell first = cells[start];
            LayoutRunStyle style = first.Item.Style;
            end = start + 1;
            if (style.Strike == StrikeStyle.None)
            {
                continue;
            }

            float size = first.Item.GetEmSize(first.FontScale);
            while (end < cells.Count && cells[end].Item.Style.StyleKey == style.StyleKey && cells[end].Item.GetEmSize(first.FontScale) == size && cells[end].Item.Face == first.Item.Face)
            {
                end++;
            }

            var path = new PathBuilder();
            float baseline = line.BaselinePt - BaselineShift.GetRisePt(style, first.FontScale);
            var metrics = StrikeMetrics.Get(first.Item.Face, first.Coordinates, size);
            if (first.Item.Orientation == LayoutItemOrientation.Stacked)
            {
                // Every character is struck through on its own, across the column.
                float center = GetCenter(line);
                foreach (Cell cell in CollectionsMarshal.AsSpan(cells)[start..end])
                {
                    if (!cell.IsSpace)
                    {
                        float cellBaseline = cell.Left + (float)VerticalLayout.GetCellBaseline(cell.Item.Face, size, profile);
                        StrikeGeometry.AddAcross(path, style.Strike, center - (cell.GlyphWidth / 2), center + (cell.GlyphWidth / 2), cellBaseline, metrics);
                    }
                }
            }
            else
            {
                if (profile.Rules == TextLayoutRules.PowerPoint && first.Item.Orientation != LayoutItemOrientation.Horizontal)
                {
                    // It runs along the center line of the column.
                    baseline = (float)(GetCenter(line) + metrics.PositionPt - (metrics.ThicknessPt / 2));
                }

                StrikeGeometry.Add(path, style.Strike, first.Left, cells[end - 1].Right, baseline, metrics);
            }

            Add(result, TextDecorationKind.Strikethrough, line, lineIndex, style.StyleKey, path);
        }
    }

    private static bool IsSameUnderline(Cell first, Cell other, bool powerPoint)
    {
        LayoutRunStyle style = other.Item.Style;
        return style.Underline != UnderlineStyle.None
            && Lowering(first) == Lowering(other)
            && (powerPoint || (style.StyleKey == first.Item.Style.StyleKey && style.SizePt == first.Item.Style.SizePt));
    }

    // How far the baseline of an underline moves up, which only subscript does: it is negative.
    private static float Lowering(Cell cell)
    {
        return Math.Min(0, BaselineShift.GetRisePt(cell.Item.Style, cell.FontScale));
    }

    private static void Add(List<TextDecoration> result, TextDecorationKind kind, LayoutLine line, int lineIndex, int styleKey, PathBuilder path, bool isHairline = false)
    {
        var outline = path.ToPath();
        if (outline.SubpathCount > 0)
        {
            result.Add(new TextDecoration(kind, line.ParagraphIndex, lineIndex, styleKey, outline) { IsHairline = isHairline });
        }
    }

    private readonly record struct Cell(LayoutItem Item, VariationCoordinates Coordinates, float FontScale, float Left, float Right, bool IsSpace, float GlyphWidth);
}
#pragma warning restore PSR003
