// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Writes the fills and borders of cells of a workbook into cells of a table (spec 31 section 5.4, FR-IMP-443, FR-IMP-444, SR-IMP-107, SR-IMP-108).</summary>
internal sealed class CellFormatMapper
{
    private static readonly Rgb24 s_black = new(0, 0, 0);
    private static readonly Rgb24 s_white = new(255, 255, 255);
    private static readonly RelativeRect s_center = new(Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50));
    private static readonly LineProperties s_noLine = new(fill: Fill.None);

    // The table of section 5.4: width in points, dash, and how strong the line is where two cells share a side.
    private static readonly Dictionary<string, (double Width, PresetLineDash Dash, CompoundLine Compound, int Weight)> s_lines = new(StringComparer.Ordinal)
    {
        ["hair"] = (0.25, PresetLineDash.SystemDot, CompoundLine.Single, 1),
        ["dotted"] = (0.75, PresetLineDash.SystemDot, CompoundLine.Single, 2),
        ["dashDotDot"] = (0.75, PresetLineDash.SystemDashDotDot, CompoundLine.Single, 3),
        ["dashDot"] = (0.75, PresetLineDash.DashDot, CompoundLine.Single, 4),
        ["dashed"] = (0.75, PresetLineDash.Dash, CompoundLine.Single, 5),
        ["thin"] = (0.75, PresetLineDash.Solid, CompoundLine.Single, 6),
        ["mediumDashDotDot"] = (1.5, PresetLineDash.SystemDashDotDot, CompoundLine.Single, 7),
        ["slantDashDot"] = (1.5, PresetLineDash.DashDot, CompoundLine.Single, 8),
        ["mediumDashDot"] = (1.5, PresetLineDash.DashDot, CompoundLine.Single, 9),
        ["mediumDashed"] = (1.5, PresetLineDash.Dash, CompoundLine.Single, 10),
        ["medium"] = (1.5, PresetLineDash.Solid, CompoundLine.Single, 11),
        ["double"] = (2.25, PresetLineDash.Solid, CompoundLine.Double, 12),
        ["thick"] = (2.25, PresetLineDash.Solid, CompoundLine.Single, 13),
    };

    private static readonly Dictionary<string, PresetPattern> s_patterns = new(StringComparer.Ordinal)
    {
        ["gray0625"] = PresetPattern.Percent5,
        ["gray125"] = PresetPattern.Percent10,
        ["lightGray"] = PresetPattern.Percent25,
        ["mediumGray"] = PresetPattern.Percent50,
        ["darkGray"] = PresetPattern.Percent75,
        ["lightHorizontal"] = PresetPattern.LightHorizontal,
        ["lightVertical"] = PresetPattern.LightVertical,
        ["lightDown"] = PresetPattern.LightDownwardDiagonal,
        ["lightUp"] = PresetPattern.LightUpwardDiagonal,
        ["lightGrid"] = PresetPattern.SmallGrid,
        ["lightTrellis"] = PresetPattern.SmallCheckerBoard,
        ["darkHorizontal"] = PresetPattern.DarkHorizontal,
        ["darkVertical"] = PresetPattern.DarkVertical,
        ["darkDown"] = PresetPattern.DarkDownwardDiagonal,
        ["darkUp"] = PresetPattern.DarkUpwardDiagonal,
        ["darkGrid"] = PresetPattern.SmallCheckerBoard,
        ["darkTrellis"] = PresetPattern.Trellis,
    };

    private readonly Workbook _workbook;
    private readonly WorkbookSheet _sheet;
    private readonly int[] _rows;
    private readonly int[] _columns;
    private readonly double _scale;

    /// <summary>Initializes the mapper of one table.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="rows">The rows of the worksheet that the table has.</param>
    /// <param name="columns">The columns of the worksheet that the table has.</param>
    /// <param name="scale">How much larger the table is than the range.</param>
    internal CellFormatMapper(Workbook workbook, WorkbookSheet sheet, int[] rows, int[] columns, double scale)
    {
        _workbook = workbook;
        _sheet = sheet;
        _rows = rows;
        _columns = columns;
        _scale = scale;
    }

    private enum Side
    {
        Left,
        Right,
        Top,
        Bottom,
    }

    /// <summary>Writes the fill and the borders of a cell and of the cells that it covers.</summary>
    /// <param name="table">The table.</param>
    /// <param name="cell">The cell.</param>
    internal void Write(Table table, in ImportedCell cell)
    {
        CellStyle style = StyleOf(cell.Source.Row, cell.Source.Column);
        Fill fill = MapFill(style.Fill);
        int lastRow = cell.Row + cell.RowSpan - 1;
        int lastColumn = cell.Column + cell.ColumnSpan - 1;
        for (int row = cell.Row; row <= lastRow; row++)
        {
            for (int column = cell.Column; column <= lastColumn; column++)
            {
                // The first cell of a merged area has the borders of all of it, the others those at their own sides.
                bool isFirst = row == cell.Row && column == cell.Column;
                CellFormat format = table[row, column].Format;
                format.Fill = fill;
                if (column == cell.Column)
                {
                    format.BorderLeft = MapEdge(row, column, Side.Left);
                }

                if (isFirst || column == lastColumn)
                {
                    format.BorderRight = MapEdge(row, lastColumn, Side.Right);
                }

                if (row == cell.Row)
                {
                    format.BorderTop = MapEdge(row, column, Side.Top);
                }

                if (isFirst || row == lastRow)
                {
                    format.BorderBottom = MapEdge(lastRow, column, Side.Bottom);
                }
            }
        }

        if (style.Border.Diagonal is { } diagonal)
        {
            CellFormat format = table[cell.Row, cell.Column].Format;
            format.BorderDiagonalDown = style.Border.DiagonalDown ? MapLine(diagonal, cell.Source) : null;
            format.BorderDiagonalUp = style.Border.DiagonalUp ? MapLine(diagonal, cell.Source) : null;
        }
    }

    /// <summary>Makes the fill of a cell.</summary>
    internal Fill MapFill(CellFill fill)
    {
        if (fill.Gradient is { } gradient)
        {
            GradientStop[] stops = [.. gradient.Stops.Select(stop => new GradientStop(Ratio.FromFraction(stop.Position), Color(stop.Color, s_white)))];
            if (stops.Length < 2)
            {
                return Fill.Solid(stops[0].Color);
            }

            return gradient.IsPath ? Fill.PathGradient(PathShadeKind.Rectangle, s_center, stops) : Fill.LinearGradient(Angle.FromDegrees(Normalize(gradient.Degree)), stops);
        }

        if (fill.Pattern == "none")
        {
            return Fill.None;
        }

        // A solid fill has its color in the foreground.
        ColorSpec foreground = Color(fill.Foreground, s_black);
        return s_patterns.TryGetValue(fill.Pattern, out PresetPattern pattern) ? Fill.Pattern(pattern, foreground, Color(fill.Background, s_white)) : Fill.Solid(foreground);
    }

    private static double Normalize(double degrees)
    {
        double turn = degrees % 360;
        return turn < 0 ? turn + 360 : turn;
    }

    private ColorSpec Color(WorkbookColor? color, Rgb24 automatic)
    {
        return ColorSpec.FromSrgb(color is { } own ? _workbook.Palette.Resolve(own, automatic) : automatic);
    }

    private CellStyle StyleOf(int row, int column)
    {
        return _workbook.Styles[_sheet.StyleOf(row, column)];
    }

    // Both cells at a side can have a line there. The stronger one is shown, and that of the right or lower cell when they are equally strong.
    private LineProperties MapEdge(int row, int column, Side side)
    {
        (CellBorderLine? own, CellAddress ownPlace) = GetLine(row, column, side);
        (CellBorderLine? other, CellAddress otherPlace) = side switch
        {
            Side.Left => GetLine(row, column - 1, Side.Right),
            Side.Right => GetLine(row, column + 1, Side.Left),
            Side.Top => GetLine(row - 1, column, Side.Bottom),
            _ => GetLine(row + 1, column, Side.Top),
        };
        int ownWeight = Weight(own);
        int otherWeight = Weight(other);
        bool isOwn = ownWeight != otherWeight ? ownWeight > otherWeight : side is Side.Left or Side.Top;
        return (isOwn ? own : other) is { } line ? MapLine(line, isOwn ? ownPlace : otherPlace) : s_noLine;
    }

    private static int Weight(CellBorderLine? line)
    {
        return line is { } own ? Find(own.Style).Weight : 0;
    }

    private static (double Width, PresetLineDash Dash, CompoundLine Compound, int Weight) Find(string style)
    {
        return s_lines.TryGetValue(style, out (double Width, PresetLineDash Dash, CompoundLine Compound, int Weight) line) ? line : s_lines["thin"];
    }

    private (CellBorderLine? Line, CellAddress Place) GetLine(int row, int column, Side side)
    {
        if (row < 0 || column < 0 || row >= _rows.Length || column >= _columns.Length)
        {
            return (null, default);
        }

        var place = new CellAddress(_rows[row], _columns[column]);
        CellBorder border = StyleOf(place.Row, place.Column).Border;
        return (side switch
        {
            Side.Left => border.Left,
            Side.Right => border.Right,
            Side.Top => border.Top,
            _ => border.Bottom,
        }, place);
    }

    private LineProperties MapLine(CellBorderLine line, CellAddress place)
    {
        if (line.Style == "slantDashDot")
        {
            _workbook.Report(DiagnosticDescriptors.WorkbookBorderApproximated, Workbook.Locate(_sheet, place));
        }

        (double width, PresetLineDash dash, CompoundLine compound, _) = Find(line.Style);
        long emu = (long)Math.Round(Length.FromPoints(width).Emu * _scale, MidpointRounding.AwayFromZero);
        return new LineProperties(new Length(Math.Max(1, emu)), LineCap.Flat, compound, fill: Fill.Solid(Color(line.Color, s_black)), dash: LineDash.Preset(dash));
    }
}
