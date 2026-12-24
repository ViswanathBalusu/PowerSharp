// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>What a cell of the local table of a chart holds.</summary>
internal enum LocalCellKind
{
    /// <summary>Nothing, or a number that is not a number.</summary>
    Empty = 0,

    /// <summary>A number, a percentage, an amount of money or a truth value.</summary>
    Number,

    /// <summary>A date, as the serial number of a workbook.</summary>
    Date,

    /// <summary>A time of day or a duration, as a part of a day.</summary>
    Time,

    /// <summary>A text.</summary>
    Text,
}

/// <summary>A cell of the local table of a chart.</summary>
/// <param name="Kind">What it holds.</param>
/// <param name="Number">The number.</param>
/// <param name="Text">The text.</param>
/// <param name="Levels">The levels of a category that has several, the outermost first, or <see langword="null"/>.</param>
internal readonly record struct LocalCell(LocalCellKind Kind, double Number = 0, string? Text = null, IReadOnlyList<string>? Levels = null);

/// <summary>A range of cells that an attribute of a chart names, with rows and columns that count from zero.</summary>
/// <param name="Table">The name of the table, or <see langword="null"/>.</param>
/// <param name="FirstRow">The first row.</param>
/// <param name="FirstColumn">The first column.</param>
/// <param name="LastRow">The last row.</param>
/// <param name="LastColumn">The last column.</param>
internal readonly record struct LocalRange(string? Table, int FirstRow, int FirstColumn, int LastRow, int LastColumn)
{
    /// <summary>Reads a list of ranges, for example <c>local-table.$B$2:.$B$5</c> (OASIS ODF 1.4 Part 3 section 18.3.5).</summary>
    /// <param name="text">The text.</param>
    /// <returns>The ranges, or <see langword="null"/> when the text is no such list.</returns>
    public static IReadOnlyList<LocalRange>? ParseList(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var ranges = new List<LocalRange>();
        int position = 0;
        while (true)
        {
            while (position < text.Length && char.IsWhiteSpace(text[position]))
            {
                position++;
            }

            if (position == text.Length)
            {
                return ranges.Count > 0 ? ranges : null;
            }

            if (!TryReadCell(text, ref position, out string? table, out int row, out int column))
            {
                return null;
            }

            int lastRow = row;
            int lastColumn = column;
            if (position < text.Length && text[position] == ':')
            {
                position++;
                if (!TryReadCell(text, ref position, out _, out lastRow, out lastColumn))
                {
                    return null;
                }
            }

            if (position < text.Length && !char.IsWhiteSpace(text[position]))
            {
                return null;
            }

            ranges.Add(new LocalRange(table, Math.Min(row, lastRow), Math.Min(column, lastColumn), Math.Max(row, lastRow), Math.Max(column, lastColumn)));
        }
    }

    /// <summary>Writes a range of the local table.</summary>
    /// <param name="firstRow">The first row.</param>
    /// <param name="firstColumn">The first column.</param>
    /// <param name="lastRow">The last row.</param>
    /// <param name="lastColumn">The last column.</param>
    /// <returns>The address.</returns>
    public static string Format(int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        string first = LocalTable.Name + "." + CellName(firstRow, firstColumn);
        return firstRow == lastRow && firstColumn == lastColumn ? first : first + ":." + CellName(lastRow, lastColumn);
    }

    private static string CellName(int row, int column)
    {
        return CellReferenceFormatter.ColumnName(column) + (row + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryReadCell(string text, ref int position, out string? table, out int row, out int column)
    {
        table = null;
        row = column = -1;
        int start = position;
        if (position < text.Length && text[position] == '$')
        {
            position++;
        }

        if (position < text.Length && text[position] == '\'')
        {
            var name = new StringBuilder();
            for (position++; position < text.Length; position++)
            {
                if (text[position] == '\'')
                {
                    if (position + 1 >= text.Length || text[position + 1] != '\'')
                    {
                        break;
                    }

                    position++;
                }

                _ = name.Append(text[position]);
            }

            if (position + 1 >= text.Length || text[position + 1] != '.')
            {
                return false;
            }

            table = name.ToString();
            position += 2;
        }
        else
        {
            int dot = -1;
            for (int i = position; i < text.Length && text[i] != ':' && !char.IsWhiteSpace(text[i]); i++)
            {
                dot = text[i] == '.' ? i : dot;
            }

            if (dot >= 0)
            {
                table = dot > position ? text[position..dot] : null;
                position = dot + 1;
            }
            else
            {
                position = start;
            }
        }

        SkipDollar(text, ref position);
        long letters = 0;
        int digits = position;
        while (position < text.Length && char.IsAsciiLetter(text[position]) && letters <= SpreadsheetGrid.MaxColumns)
        {
            letters = (letters * 26) + (char.ToUpperInvariant(text[position]) - 'A' + 1);
            position++;
        }

        if (position == digits)
        {
            return false;
        }

        SkipDollar(text, ref position);
        digits = position;
        long number = 0;
        while (position < text.Length && char.IsAsciiDigit(text[position]) && number <= SpreadsheetGrid.MaxRows)
        {
            number = (number * 10) + (text[position] - '0');
            position++;
        }

        row = (int)number - 1;
        column = (int)letters - 1;
        return position > digits && row is >= 0 and < SpreadsheetGrid.MaxRows && column < SpreadsheetGrid.MaxColumns;
    }

    private static void SkipDollar(string text, ref int position)
    {
        if (position < text.Length && text[position] == '$')
        {
            position++;
        }
    }
}

/// <summary>The table that a chart document has its data in (FR-ODP-272).</summary>
/// <remarks>
/// It becomes the worksheet of the chart, cell by cell, so that a range of the table is the same range of the worksheet. A column whose categories have levels
/// becomes one column for each level, because a worksheet has one value in a cell.
/// </remarks>
internal sealed class LocalTable
{
    /// <summary>The name that programs give the table.</summary>
    public const string Name = "local-table";

    private readonly List<LocalCell[]> _rows;
    private readonly int[] _starts;

    /// <summary>Initializes a table.</summary>
    /// <param name="name">Its name, or <see langword="null"/>.</param>
    /// <param name="rows">The rows, each as long as its last cell with a value.</param>
    /// <param name="headerRows">The number of header rows.</param>
    /// <param name="headerColumns">The number of header columns.</param>
    public LocalTable(string? name, List<LocalCell[]> rows, int headerRows, int headerColumns)
    {
        TableName = name;
        _rows = rows;
        HeaderRows = headerRows;
        HeaderColumns = headerColumns;
        int columns = 0;
        foreach (LocalCell[] row in rows)
        {
            columns = Math.Max(columns, row.Length);
        }

        ColumnCount = columns;
        _starts = new int[columns + 1];
        int[] widths = new int[columns];
        foreach (LocalCell[] row in rows)
        {
            for (int column = 0; column < row.Length; column++)
            {
                widths[column] = Math.Max(widths[column], row[column].Levels?.Count ?? 1);
            }
        }

        for (int column = 0; column < columns; column++)
        {
            _starts[column + 1] = _starts[column] + Math.Max(widths[column], 1);
        }
    }

    /// <summary>Gets the name of the table, or <see langword="null"/>.</summary>
    public string? TableName { get; }

    /// <summary>Gets the number of rows up to the last value.</summary>
    public int RowCount => _rows.Count;

    /// <summary>Gets the number of columns up to the last value.</summary>
    public int ColumnCount { get; }

    /// <summary>Gets the number of header rows.</summary>
    public int HeaderRows { get; }

    /// <summary>Gets the number of header columns.</summary>
    public int HeaderColumns { get; }

    /// <summary>Gets the number of columns of the worksheet.</summary>
    public int SheetColumnCount => _starts[^1];

    /// <summary>Gets a cell; one beyond the table is empty.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>The cell.</returns>
    public LocalCell this[int row, int column] => (uint)row < (uint)_rows.Count && (uint)column < (uint)_rows[row].Length ? _rows[row][column] : default;

    /// <summary>Tells whether a range is one of this table: it names it, or no table.</summary>
    /// <param name="range">The range.</param>
    /// <returns>The answer.</returns>
    public bool Contains(LocalRange range)
    {
        return range.Table is null || range.Table == Name || string.Equals(range.Table, TableName, StringComparison.Ordinal);
    }

    /// <summary>Gets the cells of the worksheet for a range.</summary>
    /// <param name="sheet">The name of the worksheet.</param>
    /// <param name="range">The range.</param>
    /// <returns>The block, or <see langword="null"/> when a column is beyond the worksheet.</returns>
    public DataBlock? ToBlock(string sheet, LocalRange range)
    {
        int last = StartOf(range.LastColumn + 1) - 1;
        return last < SpreadsheetGrid.MaxColumns ? new DataBlock(sheet, range.FirstRow, StartOf(range.FirstColumn), range.LastRow, last) : null;
    }

    /// <summary>Writes the cells to a worksheet.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="cancellation">Cancels the work.</param>
    public void CopyTo(Worksheet sheet, System.Threading.CancellationToken cancellation)
    {
        for (int row = 0; row < _rows.Count; row++)
        {
            cancellation.ThrowIfCancellationRequested();
            LocalCell[] cells = _rows[row];
            for (int column = 0; column < cells.Length; column++)
            {
                LocalCell value = cells[column];
                Cell cell = sheet[row, _starts[column]];
                switch (value.Kind)
                {
                    case LocalCellKind.Number:
                        cell.SetValue(value.Number);
                        break;
                    case LocalCellKind.Date:
                        cell.SetValue(value.Number);
                        cell.SetNumberFormat(value.Number == Math.Floor(value.Number) ? "m/d/yyyy" : "m/d/yyyy h:mm");
                        break;
                    case LocalCellKind.Time:
                        cell.SetValue(value.Number);
                        cell.SetNumberFormat("[h]:mm:ss");
                        break;
                    case LocalCellKind.Text when value.Levels is { } levels:
                        for (int level = 0; level < levels.Count; level++)
                        {
                            sheet[row, _starts[column] + level].SetValue(levels[level].Length == 0 ? null : levels[level]);
                        }

                        break;
                    case LocalCellKind.Text:
                        cell.SetValue(value.Text);
                        break;
                    default:
                        break;
                }
            }
        }
    }

    private int StartOf(int column)
    {
        return column < _starts.Length ? _starts[column] : _starts[^1] + (column - _starts.Length + 1);
    }
}

/// <summary>Reads the <c>table:table</c> of a chart document (FR-ODP-272).</summary>
internal static class LocalTableReader
{
    /// <summary>Reads the table.</summary>
    /// <param name="reader">The reader, on the start tag of <c>table:table</c>. It ends on the node after the element.</param>
    /// <param name="part">The part of the chart.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The table has more cells than <see cref="OdpLimits.MaxChartTableCells"/> (PS0511).</exception>
    public static LocalTable Read(XmlReader reader, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(part);
        string? name = OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "name");
        var table = new Builder(part);
        OdfXmlWalk.ReadChildren(reader, child => table.ReadGroup(child, isHeader: false));
        return new LocalTable(name, table.Rows, table.HeaderRows, table.HeaderColumns);
    }

    private sealed class Builder(OdfPartContext part)
    {
        private long _cells;
        private int _emptyRows;

        public List<LocalCell[]> Rows { get; } = [];

        public int HeaderRows { get; private set; }

        public int HeaderColumns { get; private set; }

        // Rows and columns stand in the table itself or in groups of headers and bodies.
        public void ReadGroup(XmlReader reader, bool isHeader)
        {
            if (OdfNamespaces.Identify(reader.NamespaceURI) != OdfNamespace.Table)
            {
                reader.Skip();
                return;
            }

            switch (reader.LocalName)
            {
                case "table-header-columns" or "table-columns" or "table-column-group" or "table-header-rows" or "table-rows" or "table-row-group":
                    bool inHeader = isHeader || reader.LocalName.StartsWith("table-header", StringComparison.Ordinal);
                    OdfXmlWalk.ReadChildren(reader, child => ReadGroup(child, inHeader));
                    break;
                case "table-column":
                    if (isHeader)
                    {
                        HeaderColumns = Math.Min(HeaderColumns + Repeat(reader, "number-columns-repeated"), SpreadsheetGrid.MaxColumns);
                    }

                    reader.Skip();
                    break;
                case "table-row":
                    ReadRow(reader, isHeader);
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        private void ReadRow(XmlReader reader, bool isHeader)
        {
            part.Scope.Cancellation.ThrowIfCancellationRequested();
            DiagnosticLocation? location = part.Locate(reader);
            int repeat = Repeat(reader, "number-rows-repeated");
            var cells = new List<LocalCell>();
            int empty = 0;
            OdfXmlWalk.ReadChildren(reader, child =>
            {
                if (!OdfNamespaces.IsElement(child, OdfNamespace.Table, "table-cell") && !OdfNamespaces.IsElement(child, OdfNamespace.Table, "covered-table-cell"))
                {
                    child.Skip();
                    return;
                }

                int count = Repeat(child, "number-columns-repeated");
                LocalCell cell = ReadCell(child);
                if (cell.Kind == LocalCellKind.Empty)
                {
                    empty = (int)Math.Min((long)empty + count, SpreadsheetGrid.MaxColumns);
                    return;
                }

                // Empty cells count only when a value follows them.
                Count(empty + (long)count, location);
                for (; empty > 0; empty--)
                {
                    cells.Add(default);
                }

                for (; count > 0; count--)
                {
                    cells.Add(cell);
                }
            });
            if (cells.Count == 0)
            {
                _emptyRows = (int)Math.Min((long)_emptyRows + repeat, SpreadsheetGrid.MaxRows);
            }
            else
            {
                Count(_emptyRows + ((repeat - 1L) * cells.Count), location);
                if ((long)Rows.Count + _emptyRows + repeat > SpreadsheetGrid.MaxRows || cells.Count > SpreadsheetGrid.MaxColumns)
                {
                    part.Document.Limits.RequireChartTableCells(part.Scope.Diagnostics, long.MaxValue, location);
                }

                for (; _emptyRows > 0; _emptyRows--)
                {
                    Rows.Add([]);
                }

                LocalCell[] row = [.. cells];
                for (int i = 0; i < repeat; i++)
                {
                    Rows.Add(row);
                }
            }

            HeaderRows = isHeader ? Math.Min(HeaderRows + repeat, SpreadsheetGrid.MaxRows) : HeaderRows;
        }

        private void Count(long cells, DiagnosticLocation? location)
        {
            _cells += cells;
            part.Document.Limits.RequireChartTableCells(part.Scope.Diagnostics, _cells, location);
        }

        private int Repeat(XmlReader reader, string localName)
        {
            string? text = OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, localName);
            return text is null || !OdfNumber.TryReadInt32(text, part.Scope, "table:" + localName, part.Locate(reader), out int count) ? 1 : Math.Max(count, 1);
        }

        private LocalCell ReadCell(XmlReader reader)
        {
            string? type = OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "value-type");
            string? value = OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, type switch
            {
                "date" => "date-value",
                "time" => "time-value",
                "boolean" => "boolean-value",
                "string" => "string-value",
                _ => "value",
            });
            DiagnosticLocation? location = part.Locate(reader);
            (string text, List<string>? levels) = ReadContent(reader);
            switch (type)
            {
                case "float" or "percentage" or "currency":
                    // A point without a value is written as a number that is none, in several spellings.
                    return OdfNumber.TryParseDouble(value ?? text, out double number) && double.IsFinite(number) ? new LocalCell(LocalCellKind.Number, number) : default;
                case "boolean":
                    return OdfBoolean.TryRead(value, part.Scope, "office:boolean-value", location, out bool flag) ? new LocalCell(LocalCellKind.Number, flag ? 1 : 0) : default;
                case "date":
                    return OdfDateTime.TryRead(value, part.Scope, "office:date-value", location, out OdfDateTime date) && ToSerial(date.Value) is { } serial
                        ? new LocalCell(LocalCellKind.Date, serial)
                        : default;
                case "time":
                    return OdfDuration.TryRead(value, part.Scope, "office:time-value", location, out TimeSpan time) ? new LocalCell(LocalCellKind.Time, time.TotalDays) : default;
                default:
                    text = value is not null && type == "string" ? value : text;
                    return text.Length == 0 && levels is null ? default : new LocalCell(LocalCellKind.Text, 0, text, levels);
            }
        }

        // Workbooks count the days from 1900 on.
        private static double? ToSerial(DateTime date)
        {
            return date.Year < 1900 ? null : DateSerial.FromDateTime(date, DateSystem.Excel1900);
        }

        // The text of a cell, and the levels of a category that LibreOffice writes as a list.
        private (string Text, List<string>? Levels) ReadContent(XmlReader reader)
        {
            var text = new StringBuilder();
            List<string>? levels = null;
            OdfXmlWalk.ReadChildren(reader, child =>
            {
                if (OdfNamespaces.IsElement(child, OdfNamespace.Text, "list"))
                {
                    OdfXmlWalk.ReadChildren(child, item => (levels ??= []).Add(OdfXmlWalk.ReadText(item, part).Trim()));
                }
                else if (OdfNamespaces.IsElement(child, OdfNamespace.Text, "p"))
                {
                    _ = text.Length > 0 ? text.Append('\n') : text;
                    _ = text.Append(OdfXmlWalk.ReadText(child, part));
                }
                else
                {
                    // LibreOffice adds a group with the range of the workbook that a value came from.
                    child.Skip();
                }
            });
            if (levels is { Count: 1 })
            {
                return (levels[0], null);
            }

            return (levels is null ? text.ToString() : string.Join(' ', levels), levels);
        }
    }
}
