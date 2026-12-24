// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>One shape of a table group: a cell, or the line of a border or a diagonal. The box is in master units on the page.</summary>
/// <param name="Cell">The cell, or <see langword="null"/> for a line.</param>
/// <param name="Line">The line, or <see langword="null"/> for a cell.</param>
/// <param name="Left">The left side.</param>
/// <param name="Top">The upper side.</param>
/// <param name="Right">The right side.</param>
/// <param name="Bottom">The lower side.</param>
/// <param name="IsUp">Whether the line goes from the lower left to the upper right corner.</param>
internal sealed record TablePart(TableCell? Cell, LineProperties? Line, int Left, int Top, int Right, int Bottom, bool IsUp = false);

/// <summary>
/// Plans the shapes that stand for a table in a .ppt file: a group with the table flag and the heights of the rows, a rectangle for each cell and a line for each run of equal borders
/// (FR-PPT-362). The format has no table styles, so cells and lines have the formatting that is in effect.
/// </summary>
/// <remarks>
/// The order is the one of PowerPoint (measured in <c>ppt-round-trip</c>): the cells row by row, the borders between the columns, those between the rows, then the left, right, upper and
/// lower side. The diagonals of cells, which no measured deck has, come last. The space of the group has master units, as PowerPoint writes it.
/// </remarks>
internal sealed class TableGroupWriter
{
    // Edges that are one unit apart would be read as one.
    private const int MinimumSize = 2;

    private readonly Table _table;
    private readonly int[] _x;
    private readonly int[] _y;
    private readonly List<TablePart> _parts = [];

    private TableGroupWriter(Table table, int[] x, int[] y)
    {
        _table = table;
        _x = x;
        _y = y;
    }

    /// <summary>Gets the shapes in the order of the file.</summary>
    internal IReadOnlyList<TablePart> Parts => _parts;

    /// <summary>Gets the frame of the group: the grid, not the size that the frame of the table states.</summary>
    /// <param name="frame">The frame of the table.</param>
    /// <returns>The frame in whole master units.</returns>
    internal ShapeFrame GetFrame(ShapeFrame frame)
    {
        Length left = ToLength(_x[0]);
        Length top = ToLength(_y[0]);
        return new ShapeFrame(left, top, ToLength(_x[^1]) - left, ToLength(_y[^1]) - top, frame.Rotation, false, false);
    }

    /// <summary>Plans the shapes of a table.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The plan.</returns>
    internal static TableGroupWriter Create(Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        ShapeFrame frame = table.GetEffectiveFrame().Value;
        var widths = new Length[table.Columns.Count];
        for (int i = 0; i < widths.Length; i++)
        {
            widths[i] = table.Columns[table.Options.RightToLeft ? widths.Length - 1 - i : i].Width;
        }

        var heights = new Length[table.Rows.Count];
        for (int i = 0; i < heights.Length; i++)
        {
            heights[i] = table.Rows[i].Height;
        }

        var writer = new TableGroupWriter(table, ToEdges(frame.X, widths), ToEdges(frame.Y, heights));
        writer.Plan();
        return writer;
    }

    /// <summary>Sets the properties of the group that make it a table.</summary>
    /// <param name="properties">The properties of the group.</param>
    internal void WriteGroup(OfficeArtPropertyWriter properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        byte[] heights = new byte[sizeof(int) * (_y.Length - 1)];
        for (int i = 0; i < _y.Length - 1; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(heights.AsSpan(i * sizeof(int)), _y[i + 1] - _y[i]);
        }

        properties.Set(PropertyIds.TableProperties, 1u);
        properties.SetArray(PropertyIds.TableRowProperties, sizeof(int), heights);

        // The group cannot be taken apart or put into another one (measured).
        properties.SetBoolean(PropertyIds.ProtectionBooleans, 0, true);
    }

    /// <summary>Writes the space of the children: the place of the table in master units.</summary>
    /// <param name="writer">The writer, in the open atom.</param>
    internal void WriteSpace(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(_x[0]);
        writer.WriteInt32(_y[0]);
        writer.WriteInt32(_x[^1]);
        writer.WriteInt32(_y[^1]);
    }

    /// <summary>Gets the fill that shows in a cell: its own one, or that of the table behind it.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="format">The format of the cell that is in effect.</param>
    /// <returns>The fill.</returns>
    internal static Fill GetFill(TableCell cell, EffectiveCellFormat format)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(format);
        return format.Fill.Value is NoFill && cell.Row?.Table is { } table ? table.GetEffectiveTableFormat().Background.Value : format.Fill.Value;
    }

    private static int[] ToEdges(Length start, Length[] sizes)
    {
        int[] edges = new int[sizes.Length + 1];
        double position = start.Emu;
        edges[0] = ToUnits(position);
        for (int i = 0; i < sizes.Length; i++)
        {
            position += sizes[i].Emu;
            edges[i + 1] = Math.Max(ToUnits(position), edges[i] + MinimumSize);
        }

        return edges;
    }

    private static int ToUnits(double emu)
    {
        return (int)Math.Clamp(Math.Round(emu / AnchorMapper.EmuPerMasterUnit), int.MinValue / 2, int.MaxValue / 2);
    }

    private static Length ToLength(int units)
    {
        return new Length((long)Math.Floor((units * AnchorMapper.EmuPerMasterUnit) + 0.5));
    }

    private void Plan()
    {
        int rows = _table.Rows.Count;
        int columns = _table.Columns.Count;
        bool isMirrored = _table.Options.RightToLeft;
        var vertical = new LineProperties?[rows, columns + 1];
        var horizontal = new LineProperties?[rows + 1, columns];
        var diagonals = new List<TablePart>();
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                TableCell cell = _table[row, column];
                EffectiveCellFormat format = _table.GetEffectiveCellFormat(row, column);
                int place = isMirrored ? columns - 1 - column : column;
                vertical[row, place] ??= isMirrored ? format.BorderRight.Value : format.BorderLeft.Value;
                vertical[row, place + 1] ??= isMirrored ? format.BorderLeft.Value : format.BorderRight.Value;
                horizontal[row, place] ??= format.BorderTop.Value;
                horizontal[row + 1, place] ??= format.BorderBottom.Value;
                if (cell.MergeState.IsContinuation)
                {
                    continue;
                }

                int left = isMirrored ? place - cell.ColumnSpan + 1 : place;
                var part = new TablePart(cell, null, _x[left], _y[row], _x[left + cell.ColumnSpan], _y[row + cell.RowSpan]);
                _parts.Add(part);
                if (format.BorderDiagonalDown.Value is { } down)
                {
                    diagonals.Add(part with { Cell = null, Line = down });
                }

                if (format.BorderDiagonalUp.Value is { } up)
                {
                    diagonals.Add(part with { Cell = null, Line = up, IsUp = true });
                }
            }
        }

        for (int column = 1; column < columns; column++)
        {
            AddVertical(vertical, column);
        }

        for (int row = 1; row < rows; row++)
        {
            AddHorizontal(horizontal, row);
        }

        AddVertical(vertical, 0);
        AddVertical(vertical, columns);
        AddHorizontal(horizontal, 0);
        AddHorizontal(horizontal, rows);
        _parts.AddRange(diagonals);
    }

    private void AddVertical(LineProperties?[,] lines, int column)
    {
        for (int start = 0; start < _y.Length - 1;)
        {
            int end = start + 1;
            while (end < _y.Length - 1 && Equals(lines[end, column], lines[start, column]))
            {
                end++;
            }

            if (lines[start, column] is { } line)
            {
                _parts.Add(new TablePart(null, line, _x[column], _y[start], _x[column], _y[end]));
            }

            start = end;
        }
    }

    private void AddHorizontal(LineProperties?[,] lines, int row)
    {
        for (int start = 0; start < _x.Length - 1;)
        {
            int end = start + 1;
            while (end < _x.Length - 1 && Equals(lines[row, end], lines[row, start]))
            {
                end++;
            }

            if (lines[row, start] is { } line)
            {
                _parts.Add(new TablePart(null, line, _x[start], _y[row], _x[end], _y[row]));
            }

            start = end;
        }
    }
}
