// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>A cell shape of a table group.</summary>
/// <param name="Shape">The shape.</param>
/// <param name="Range">The cells of the grid that it covers.</param>
internal sealed record TableCellShape(OfficeArtShape Shape, TableRange Range);

/// <summary>A line shape of a table group: a border along edges of the grid, or a diagonal of a cell.</summary>
/// <param name="Shape">The shape.</param>
/// <param name="Left">The left end in EMU from the left side of the table.</param>
/// <param name="Top">The upper end in EMU from the top of the table.</param>
/// <param name="Right">The right end.</param>
/// <param name="Bottom">The lower end.</param>
internal sealed record TableLineShape(OfficeArtShape Shape, double Left, double Top, double Right, double Bottom);

/// <summary>
/// Reads the group of shapes that a .ppt file has for a table: <c>tableProperties</c> marks the group, <c>tableRowProperties</c> has the heights of the rows, each cell is a rectangle with
/// text and each border a line (FR-PPT-300, FR-PPT-301, FR-PPT-303).
/// </summary>
/// <remarks>The grid has the distinct edges of the cells; edges that are at most one master unit apart are the same one. Every cell of the grid has to have one shape.</remarks>
internal sealed class TableGroupReader
{
    /// <summary>The greatest distance of two edges that count as one: one master unit, rounded up.</summary>
    internal const double EdgeTolerance = 1588;

    private const ushort Line = 20;
    private const int HeightSize = sizeof(int);

    private readonly double[] _columnEdges;
    private readonly double[] _rowEdges;

    private TableGroupReader(double[] columnEdges, double[] rowEdges, List<TableCellShape> cells, List<TableLineShape> lines, DeclaredTransform? transform)
    {
        _columnEdges = columnEdges;
        _rowEdges = rowEdges;
        Cells = cells;
        Lines = lines;
        Transform = transform;
    }

    /// <summary>Gets the cells in the order of the drawing.</summary>
    internal IReadOnlyList<TableCellShape> Cells { get; }

    /// <summary>Gets the borders and diagonals in the order of the drawing.</summary>
    internal IReadOnlyList<TableLineShape> Lines { get; }

    /// <summary>Gets the position and size of the table.</summary>
    internal DeclaredTransform? Transform { get; }

    /// <summary>Gets the edges of the columns in EMU from the left side of the table, one more than there are columns.</summary>
    internal ReadOnlySpan<double> ColumnEdges => _columnEdges;

    /// <summary>Gets the edges of the rows in EMU from the top of the table, one more than there are rows.</summary>
    internal ReadOnlySpan<double> RowEdges => _rowEdges;

    /// <summary>Tells whether a group stands for a table.</summary>
    /// <param name="group">The first shape of the group container.</param>
    /// <returns><see langword="true"/> when the table flag is set.</returns>
    internal static bool IsTable(OfficeArtShape group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return (group.Properties.GetUInt32(PropertyIds.TableProperties, 0) & 1) != 0;
    }

    /// <summary>Reads the grid of a table group. A group whose shapes make no table is reported as PS2225.</summary>
    /// <param name="reader">The reader of the persist object.</param>
    /// <param name="container">The <c>OfficeArtSpgrContainer</c> of the group.</param>
    /// <param name="group">The first shape of the container.</param>
    /// <param name="inGroup">Whether the table is inside another group.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="reporter">Receives the diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when the group stays a group.</returns>
    internal static TableGroupReader? Read(RecordReader reader, in RecordEntry container, OfficeArtShape group, bool inGroup, PptLimits limits, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(limits);
        TableGroupReader? table = TryRead(reader, container, group, inGroup, limits, reporter, out string? problem);
        if (table is null)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.TableGroupCouldNotBeConverted, container.Offset, problem ?? "group without cells");
        }

        return table;
    }

    /// <summary>Creates the table with its grid and merged cells. The cells have no formatting and no text yet.</summary>
    /// <returns>The table.</returns>
    internal Table CreateTable()
    {
        var table = new Table(ToLengths(_columnEdges), ToLengths(_rowEdges)) { DeclaredTransform = Transform };
        foreach (TableCellShape cell in Cells)
        {
            if (cell.Range.CellCount > 1)
            {
                MergeMap.SetArea(table, cell.Range);
            }
        }

        return table;
    }

    /// <summary>Reads the characters of a cell as they are in the file, with a carriage return between paragraphs.</summary>
    /// <param name="reader">The reader of the persist object.</param>
    /// <param name="shape">The shape of the cell.</param>
    /// <returns>The text.</returns>
    internal static string ReadText(RecordReader reader, OfficeArtShape shape)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.ClientTextbox is { } box)
        {
            foreach (RecordEntry record in reader.Children(box))
            {
                switch ((RecordType)record.Header.Type)
                {
                    case RecordType.TextCharsAtom:
                        return Encoding.Unicode.GetString(reader.Body(record).ToArray());
                    case RecordType.TextBytesAtom:
                        return Encoding.Latin1.GetString(reader.Body(record).ToArray());
                    default:
                        break;
                }
            }
        }

        return string.Empty;
    }

    /// <summary>Tells whether a table has the grid, the merged cells and the text of this group, so that it describes the same table (FR-PPT-291).</summary>
    /// <param name="reader">The reader of the persist object.</param>
    /// <param name="table">The table of the DrawingML.</param>
    /// <returns><see langword="true"/> when nobody changed the shapes since the DrawingML was written.</returns>
    internal bool Agrees(RecordReader reader, Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        int columns = _columnEdges.Length - 1;
        int rows = _rowEdges.Length - 1;
        if (table.Columns.Count < columns || table.Rows.Count < rows)
        {
            return false;
        }

        // A column or row that only merged cells cross has no edge in the shapes.
        bool isSameGrid = table.Columns.Count == columns && table.Rows.Count == rows;
        if (CountAreas(table) != Cells.Count || !HasTexts(reader, table))
        {
            return false;
        }

        if (!isSameGrid)
        {
            return true;
        }

        foreach (TableCellShape cell in Cells)
        {
            TableRange range = table.Options.RightToLeft
                ? new TableRange(cell.Range.Row, columns - 1 - cell.Range.LastColumn, cell.Range.RowSpan, cell.Range.ColumnSpan)
                : cell.Range;
            if ((table.GetMergeArea(range.Row, range.Column) ?? new TableRange(range.Row, range.Column, 1, 1)) != range)
            {
                return false;
            }
        }

        return true;
    }

    private static int CountAreas(Table table)
    {
        int count = 0;
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
            {
                count += cell.MergeState.IsContinuation ? 0 : 1;
            }
        }

        return count;
    }

    /// <summary>
    /// Lists the shape of each cell of a table that agrees with this group. The cells of the drawing go row by row from the left, and the columns of a table that runs from right to left
    /// are the other way round there.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The shapes with their cells; a shape without a cell or a cell without a shape ends the list.</returns>
    internal IEnumerable<(OfficeArtShape Shape, TableCell Cell)> Pair(Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        int next = 0;
        foreach (TableRow row in table.Rows)
        {
            for (int i = 0; i < row.Cells.Count; i++)
            {
                TableCell cell = row.Cells[table.Options.RightToLeft ? row.Cells.Count - 1 - i : i];
                if (cell.MergeState.IsContinuation)
                {
                    continue;
                }

                if (next == Cells.Count)
                {
                    yield break;
                }

                yield return (Cells[next++].Shape, cell);
            }
        }
    }

    /// <summary>Tells whether the solid fills of a table that agrees with this group are those of the shapes.</summary>
    /// <param name="table">The table, which has to be on its page.</param>
    /// <param name="page">The page.</param>
    /// <param name="blips">The pictures of the file.</param>
    /// <param name="reporter">Receives the diagnostics of the formatting.</param>
    /// <returns><see langword="true"/> when no cell got another color.</returns>
    internal bool HasFills(Table table, SlideBase page, BlipStoreReader blips, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(page);
        EffectiveTheme theme = page.GetEffectiveTheme();
        foreach ((OfficeArtShape shape, TableCell cell) in Pair(table))
        {
            Fill? fill = FillMapper.Map(new ShapeFormatContext(shape.Properties, shape.ShapeType, false, blips, reporter)).Fill;
            Fill effective = table.GetEffectiveCellFormat(cell.RowIndex, cell.ColumnIndex).Fill.Value;
            if (effective is NoFill)
            {
                effective = table.GetEffectiveTableFormat().Background.Value;
            }

            bool isSame = (fill, effective) switch
            {
                (SolidFill binary, SolidFill modern) => TableStyleBinder.IsSame(Quantization.ToRgb24(theme.Resolve(binary.Color)), Quantization.ToRgb24(theme.Resolve(modern.Color))),
                (SolidFill, NoFill) or (null or NoFill, SolidFill) => false,
                _ => true,
            };
            if (!isSame)
            {
                return false;
            }
        }

        return true;
    }

    private bool HasTexts(RecordReader reader, Table table)
    {
        foreach ((OfficeArtShape shape, TableCell cell) in Pair(table))
        {
            if (!IsSameText(cell.TextBody, ReadText(reader, shape)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSameText(TextBody? body, string text)
    {
        int position = 0;
        for (int i = 0; i < body?.Paragraphs.Count; i++)
        {
            if (i > 0 && !Take("\r"))
            {
                return false;
            }

            foreach (InlineItem item in body.Paragraphs[i].Items)
            {
                bool isSame = item switch
                {
                    Run run => Take(run.Text),
                    LineBreak => Take("\v"),
                    // A field is one character, or the text that it shows where the format has no such field.
                    TextField field => Take("*") || Take(field.CachedText ?? string.Empty),
                    _ => text.Length <= position || position++ >= 0,
                };
                if (!isSame)
                {
                    return false;
                }
            }
        }

        return position == text.Length;

        bool Take(string part)
        {
            if (string.CompareOrdinal(text, position, part, 0, part.Length) != 0)
            {
                return false;
            }

            position += part.Length;
            return true;
        }
    }

    private static TableGroupReader? TryRead(
        RecordReader reader, in RecordEntry container, OfficeArtShape group, bool inGroup, PptLimits limits, DiagnosticsReporter reporter, out string? problem)
    {
        problem = null;
        if (AnchorMapper.MapGroup(reader, group, inGroup) is not { Offset: { } offset, Extent: { } extent, ChildOffset: { } space, ChildExtent: { } size } frame
            || size.Width.Emu <= 0 || size.Height.Emu <= 0)
        {
            problem = "group without a frame";
            return null;
        }

        double scaleX = (double)extent.Width.Emu / size.Width.Emu;
        double scaleY = (double)extent.Height.Emu / size.Height.Emu;
        var boxes = new List<(OfficeArtShape Shape, double Left, double Top, double Right, double Bottom)>();
        var lines = new List<TableLineShape>();
        bool isFirst = true;
        foreach (RecordEntry record in reader.Children(container))
        {
            if (record.Header.Type == (ushort)RecordType.OfficeArtSpgrContainer)
            {
                problem = "group inside a table";
                return null;
            }

            if (record.Header.Type != (ushort)RecordType.OfficeArtSpContainer)
            {
                continue;
            }

            if (isFirst)
            {
                isFirst = false;
                continue;
            }

            if (OfficeArtShape.Read(reader, record, reporter) is not { } shape || shape.Is(OfficeArtShapeFlags.Deleted))
            {
                continue;
            }

            PptLimits.Require(
                reporter, PptLimits.ShapesPerDrawingId, limits.MaxShapesPerDrawing, boxes.Count + lines.Count + 1, new DiagnosticLocation(RecordReader.DefaultPartName, record.Offset));
            if (shape.ChildAnchor is not { } anchor || !AnchorMapper.TryReadChildSpace(reader, anchor, out AnchorBox box))
            {
                problem = "shape without an anchor";
                return null;
            }

            double left = (Math.Min(box.Left, box.Right) - (double)space.X.Emu) * scaleX;
            double top = (Math.Min(box.Top, box.Bottom) - (double)space.Y.Emu) * scaleY;
            double right = (Math.Max(box.Left, box.Right) - (double)space.X.Emu) * scaleX;
            double bottom = (Math.Max(box.Top, box.Bottom) - (double)space.Y.Emu) * scaleY;
            if (shape.ShapeType == Line || shape.Is(OfficeArtShapeFlags.Connector))
            {
                lines.Add(new TableLineShape(shape, left, top, right, bottom));
            }
            else
            {
                boxes.Add((shape, left, top, right, bottom));
            }
        }

        if (boxes.Count == 0)
        {
            return null;
        }

        var xs = new List<double>(2 * boxes.Count);
        var ys = new List<double>(2 * boxes.Count);
        foreach ((_, double left, double top, double right, double bottom) in boxes)
        {
            xs.Add(left);
            xs.Add(right);
            ys.Add(top);
            ys.Add(bottom);
        }

        double[] columns = Merge(xs);
        double[] rows = AddRows(Merge(ys), group.Properties);
        if ((long)(columns.Length - 1) * (rows.Length - 1) > limits.MaxShapesPerDrawing)
        {
            problem = "more cells in the grid than the limits allow";
            return null;
        }

        var cells = new List<TableCellShape>(boxes.Count);
        bool[] used = new bool[(columns.Length - 1) * (rows.Length - 1)];
        int covered = 0;
        foreach ((OfficeArtShape shape, double left, double top, double right, double bottom) in boxes)
        {
            int column = FindEdge(columns, left);
            int row = FindEdge(rows, top);
            int columnEnd = FindEdge(columns, right);
            int rowEnd = FindEdge(rows, bottom);
            if (columnEnd <= column || rowEnd <= row)
            {
                problem = "cell without a size";
                return null;
            }

            var range = new TableRange(row, column, rowEnd - row, columnEnd - column);
            for (int r = row; r < rowEnd; r++)
            {
                for (int c = column; c < columnEnd; c++)
                {
                    ref bool cell = ref used[(r * (columns.Length - 1)) + c];
                    if (cell)
                    {
                        problem = "cells that overlap";
                        return null;
                    }

                    cell = true;
                    covered++;
                }
            }

            cells.Add(new TableCellShape(shape, range));
        }

        if (covered != used.Length)
        {
            problem = "grid with a hole";
            return null;
        }

        cells.Sort(static (a, b) => a.Range.Row != b.Range.Row ? a.Range.Row.CompareTo(b.Range.Row) : a.Range.Column.CompareTo(b.Range.Column));
        return new TableGroupReader(columns, rows, cells, lines, new DeclaredTransform(offset, extent, frame.Rotation, null, null));
    }

    // Edges at most one master unit apart are the first of them.
    private static double[] Merge(List<double> values)
    {
        values.Sort();
        var edges = new List<double>();
        foreach (double value in values)
        {
            if (edges.Count == 0 || value - edges[^1] > EdgeTolerance)
            {
                edges.Add(value);
            }
        }

        return [.. edges];
    }

    // A row that only merged cells cross has a height, but no cell that ends there.
    private static double[] AddRows(double[] edges, OfficeArtProperties properties)
    {
        if (edges.Length < 2 || !properties.TryGetArray(PropertyIds.TableRowProperties, HeightSize, out OfficeArtArray heights) || heights.Count <= edges.Length - 1)
        {
            return edges;
        }

        double[] stated = new double[heights.Count + 1];
        stated[0] = edges[0];
        for (int i = 0; i < heights.Count; i++)
        {
            int height = BinaryPrimitives.ReadInt32LittleEndian(heights[i]);
            if (height <= 0)
            {
                return edges;
            }

            stated[i + 1] = stated[i] + (height * AnchorMapper.EmuPerMasterUnit);
        }

        foreach (double edge in edges)
        {
            if (Math.Abs(stated[FindEdge(stated, edge)] - edge) > EdgeTolerance)
            {
                return edges;
            }
        }

        return stated;
    }

    /// <summary>Finds the edge that is nearest to a position.</summary>
    /// <param name="edges">The edges in ascending order.</param>
    /// <param name="value">The position.</param>
    /// <returns>The index of the edge.</returns>
    internal static int FindEdge(ReadOnlySpan<double> edges, double value)
    {
        int index = edges.BinarySearch(value);
        if (index >= 0)
        {
            return index;
        }

        index = ~index;
        return index == edges.Length || (index > 0 && value - edges[index - 1] <= edges[index] - value) ? index - 1 : index;
    }

    private static Length[] ToLengths(double[] edges)
    {
        var lengths = new Length[edges.Length - 1];
        for (int i = 0; i < lengths.Length; i++)
        {
            lengths[i] = new Length((long)Math.Round(edges[i + 1] - edges[0]) - (long)Math.Round(edges[i] - edges[0]));
        }

        return lengths;
    }
}
