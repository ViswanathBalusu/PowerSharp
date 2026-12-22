// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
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
    internal static IReadOnlyList<TextDecoration> Build(IReadOnlyList<LayoutLine> lines, IReadOnlyList<TextLayout.LineContent> content, TextLayoutRules rules)
    {
        var result = new List<TextDecoration>();
        var cells = new List<Cell>();
        for (int i = 0; i < lines.Count; i++)
        {
            Collect(content[i], cells);
            AddHighlights(result, lines[i], i, cells, rules);
            AddUnderlines(result, lines[i], i, cells, rules);
            AddStrikes(result, lines[i], i, cells);
        }

        return result.AsReadOnly();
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
                cluster.Kind is LayoutClusterKind.Space or LayoutClusterKind.Tab));
        }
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

                Add(result, TextDecorationKind.Underline, line, lineIndex, style.StyleKey, path);
            }
        }
    }

    private static void AddStrikes(List<TextDecoration> result, LayoutLine line, int lineIndex, List<Cell> cells)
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
            StrikeGeometry.Add(path, style.Strike, first.Left, cells[end - 1].Right, baseline, StrikeMetrics.Get(first.Item.Face, first.Coordinates, size));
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

    private static void Add(List<TextDecoration> result, TextDecorationKind kind, LayoutLine line, int lineIndex, int styleKey, PathBuilder path)
    {
        var outline = path.ToPath();
        if (outline.SubpathCount > 0)
        {
            result.Add(new TextDecoration(kind, line.ParagraphIndex, lineIndex, styleKey, outline));
        }
    }

    private readonly record struct Cell(LayoutItem Item, VariationCoordinates Coordinates, float FontScale, float Left, float Right, bool IsSpace);
}
#pragma warning restore PSR003
