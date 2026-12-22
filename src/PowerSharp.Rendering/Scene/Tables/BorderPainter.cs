// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>A border or diagonal to draw, in the space of the table.</summary>
/// <param name="Line">The line.</param>
/// <param name="Style">Its stroke style.</param>
/// <param name="Start">Where it starts.</param>
/// <param name="End">Where it ends.</param>
internal sealed record BorderLine(LineProperties Line, StrokeStyle Style, Vector2 Start, Vector2 End);

/// <summary>Equal borders one after the other on a line of the grid.</summary>
/// <param name="Border">The border.</param>
/// <param name="First">The grid point where the run starts.</param>
/// <param name="Last">The grid point where it ends.</param>
/// <param name="StartExtension">How far it reaches beyond the first point, negative when it ends before it.</param>
/// <param name="EndExtension">How far it reaches beyond the last point.</param>
internal readonly record struct BorderRun(LineProperties Border, int First, int Last, float StartExtension, float EndExtension);

/// <summary>
/// Draws the borders and diagonals of a table (RR-TBL-005 to RR-TBL-007) as measured in PowerPoint 16.0 build 20625: every edge once and centered on its
/// grid line, equal neighbors as one line whose dashes go on.
/// </summary>
internal static class BorderPainter
{
    /// <summary>
    /// Gets the lines in the drawing order: inner vertical, inner horizontal, left and right, top and bottom borders, then the diagonals. In a
    /// right-to-left table the left border of a cell is on its right side and the diagonals are mirrored.
    /// </summary>
    internal static List<BorderLine> GetLines(TableScene scene)
    {
        Table table = scene.Table;
        int rows = table.Rows.Count;
        int columns = table.Columns.Count;
        LineProperties?[][] vertical = NewGrid(columns + 1, rows);
        LineProperties?[][] horizontal = NewGrid(rows + 1, columns);
        for (int row = 0; row < rows; row++)
        {
            scene.Element.Page.CancellationToken.ThrowIfCancellationRequested();
            for (int column = 0; column < columns; column++)
            {
                EffectiveCellFormat format = table.GetEffectiveCellFormat(row, column);
                vertical[column + 1][row] = format.BorderRight.Value;
                horizontal[row + 1][column] = format.BorderBottom.Value;
                if (column == 0)
                {
                    vertical[0][row] = format.BorderLeft.Value;
                }

                if (row == 0)
                {
                    horizontal[0][column] = format.BorderTop.Value;
                }
            }
        }

        bool rightToLeft = table.Options.RightToLeft;
        float[] x = GetGridLines(scene.Content.Layout.ColumnWidths);
        float[] y = GetGridLines(scene.Content.Layout.EffectiveRowHeights);
        if (rightToLeft)
        {
            float width = x[^1];
            x = Array.ConvertAll(x, value => width - value);
        }

        var lines = new List<BorderLine>();
        for (int column = 1; column < columns; column++)
        {
            AddVertical(column);
        }

        for (int row = 1; row < rows; row++)
        {
            AddHorizontal(row);
        }

        AddVertical(0);
        AddVertical(columns);
        AddHorizontal(0);
        AddHorizontal(rows);
        AddDiagonals(scene, rightToLeft, lines);
        return lines;

        void AddVertical(int column)
        {
            foreach (BorderRun run in FindRuns(vertical, horizontal, column))
            {
                Add(run.Border, new Vector2(x[column], y[run.First] - run.StartExtension), new Vector2(x[column], y[run.Last] + run.EndExtension));
            }
        }

        void AddHorizontal(int row)
        {
            foreach (BorderRun run in FindRuns(horizontal, vertical, row))
            {
                // A line runs to the right, also where the columns run to the left.
                var first = new Vector2(x[run.First] + (rightToLeft ? run.StartExtension : -run.StartExtension), y[row]);
                var last = new Vector2(x[run.Last] + (rightToLeft ? -run.EndExtension : run.EndExtension), y[row]);
                Add(run.Border, rightToLeft ? last : first, rightToLeft ? first : last);
            }
        }

        void Add(LineProperties line, Vector2 start, Vector2 end)
        {
            // A piece between two much thicker lines can be cut away.
            if (end.X > start.X || end.Y > start.Y)
            {
                lines.Add(new BorderLine(line, GetStyle(line), start, end));
            }
        }
    }

    /// <summary>
    /// Joins the equal borders of a grid line. A run ends half of the width of the crossing line beyond the grid point. Where another border goes on
    /// behind the point, equal widths meet at the point; otherwise the wider one reaches as far and the narrower one starts there.
    /// </summary>
    /// <param name="along">The borders in this direction: by grid line, then by position.</param>
    /// <param name="across">The borders in the other direction.</param>
    /// <param name="index">The grid line.</param>
    internal static List<BorderRun> FindRuns(LineProperties?[][] along, LineProperties?[][] across, int index)
    {
        LineProperties?[] borders = along[index];
        var runs = new List<BorderRun>();
        for (int first = 0; first < borders.Length;)
        {
            int last = first + 1;
            if (borders[first] is { } border)
            {
                while (last < borders.Length && border.Equals(borders[last]))
                {
                    last++;
                }

                runs.Add(new BorderRun(
                    border,
                    first,
                    last,
                    GetExtension(border, first > 0 ? borders[first - 1] : null, across[first], index),
                    GetExtension(border, last < borders.Length ? borders[last] : null, across[last], index)));
            }

            first = last;
        }

        return runs;
    }

    internal static void Paint(TableScene scene, List<BorderLine> lines)
    {
        PageBuildState page = scene.Element.Page;
        using BuilderScope transform = page.Builder.Transform(scene.ToPage);
        foreach (BorderLine border in lines)
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            var path = new PathBuilder().MoveTo(border.Start).LineTo(border.End).ToPath();
            if (LinePaintMapper.Map(border.Line, page, scene.Element.Ref, scene.ToPage, () => GetBounds(border), () => ToPath(GetBounds(border))) is { } paint)
            {
                LineEmitter.Draw(page.Builder, border.Line, border.Style, paint, [path], !page.Options.DisableLineEndCropping);
            }
        }
    }

    private static void AddDiagonals(TableScene scene, bool rightToLeft, List<BorderLine> lines)
    {
        foreach (CellLayout cell in scene.Content.Layout.Cells)
        {
            EffectiveCellFormat format = scene.Table.GetEffectiveCellFormat(cell.Row, cell.Column);
            var corner = new Vector2((float)cell.Bounds.X.ToPoints(), (float)cell.Bounds.Y.ToPoints());
            SizeF size = TableScene.ToSize(cell.Bounds.Width, cell.Bounds.Height);
            Vector2 topRight = corner + new Vector2(size.Width, 0);
            Vector2 bottomLeft = corner + new Vector2(0, size.Height);
            Vector2 bottomRight = corner + new Vector2(size.Width, size.Height);
            if (format.BorderDiagonalDown.Value is { } down)
            {
                lines.Add(new BorderLine(down, GetStyle(down), rightToLeft ? topRight : corner, rightToLeft ? bottomLeft : bottomRight));
            }

            if (format.BorderDiagonalUp.Value is { } up)
            {
                // PowerPoint draws both diagonals downwards, which an inset line shows.
                lines.Add(new BorderLine(up, GetStyle(up), rightToLeft ? corner : topRight, rightToLeft ? bottomRight : bottomLeft));
            }
        }
    }

    private static float GetExtension(LineProperties border, LineProperties? next, LineProperties?[] crossing, int index)
    {
        float half = Math.Max(index > 0 ? GetWidth(crossing[index - 1]) : 0, index < crossing.Length ? GetWidth(crossing[index]) : 0) / 2;
        if (next is null)
        {
            return half;
        }

        float own = GetWidth(border);
        float other = GetWidth(next);
        return own == other ? 0 : own > other ? half : -half;
    }

    private static float GetWidth(LineProperties? line)
    {
        return line is null ? 0 : GetStyle(line).Width;
    }

    // The width of a line that declares none is the default of a:ln@w, 0.75 pt.
    private static StrokeStyle GetStyle(LineProperties line)
    {
        return StrokeStyleMapper.Map(line.Width is null ? line with { Width = new Length(9525) } : line);
    }

    private static RectangleF GetBounds(BorderLine border)
    {
        float half = Math.Max(border.Style.Width, 0.5f) / 2;
        var min = Vector2.Min(border.Start, border.End);
        var max = Vector2.Max(border.Start, border.End);
        var direction = Vector2.Normalize(max - min);
        var outset = new Vector2(half * direction.Y, half * direction.X);
        return RectangleF.FromEdges(min.X - outset.X, min.Y - outset.Y, max.X + outset.X, max.Y + outset.Y);
    }

    private static Path ToPath(RectangleF box)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(box.Left, box.Top))
            .LineTo(new Vector2(box.Right, box.Top))
            .LineTo(new Vector2(box.Right, box.Bottom))
            .LineTo(new Vector2(box.Left, box.Bottom))
            .Close()
            .ToPath();
    }

    private static LineProperties?[][] NewGrid(int lines, int segments)
    {
        return [.. Enumerable.Range(0, lines).Select(_ => new LineProperties?[segments])];
    }

    private static float[] GetGridLines(IReadOnlyList<Length> sizes)
    {
        float[] lines = new float[sizes.Count + 1];
        Length position = Length.Zero;
        for (int i = 0; i < sizes.Count; i++)
        {
            position += sizes[i];
            lines[i + 1] = (float)position.ToPoints();
        }

        return lines;
    }
}
