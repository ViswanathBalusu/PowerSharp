// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// The team-authored template of a new chart workbook (spec 16 section 5.13.11, FR-CHM-279): the part names, content types and relationship types
/// that <see cref="WorkbookPackageWriter"/> writes, and the model of the template, which is one worksheet <c>Sheet1</c> whose data range is
/// covered by a table <c>Table1</c>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create"/> makes the empty workbook and <see cref="AddDataTable"/> adds the table over the range that the data API of section 6.8
/// has filled. The names of the table columns come from the header cells by the rules of SR-CHM-127 (an empty header is <c>Column</c> and its
/// position, a repeated header gets the next free number appended), and a header cell whose text differs from the column name is set to it, so
/// that the header text and <c>x:tableColumn@name</c> stay equal.
/// </para>
/// </remarks>
internal static class NewWorkbookTemplate
{
    /// <summary>The name of the worksheet of the template.</summary>
    internal const string SheetName = "Sheet1";

    /// <summary>The name of the table of the template.</summary>
    internal const string TableName = "Table1";

    /// <summary>The part name of the workbook part.</summary>
    internal const string WorkbookPartName = "/xl/workbook.xml";

    /// <summary>The part name of the styles part.</summary>
    internal const string StylesPartName = "/xl/styles.xml";

    /// <summary>The part name of the shared-strings part.</summary>
    internal const string SharedStringsPartName = "/xl/sharedStrings.xml";

    /// <summary>The relationship ID of the workbook part in the package relationships.</summary>
    internal const string WorkbookRelationshipId = "rId1";

    /// <summary>The content type of the workbook part of a new workbook: Xlsx.</summary>
    internal const string WorkbookContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    /// <summary>The content type of a worksheet part.</summary>
    internal const string WorksheetContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    /// <summary>The content type of a table part.</summary>
    internal const string TableContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml";

    /// <summary>The content type of the styles part.</summary>
    internal const string StylesContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    /// <summary>The content type of the shared-strings part.</summary>
    internal const string SharedStringsContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";

    /// <summary>The prefix of the Transitional relationship types.</summary>
    internal const string RelationshipTypePrefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>The Transitional namespace of the relationship attributes (<c>r:</c>).</summary>
    internal const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The relationship type of the workbook part, from the package.</summary>
    internal const string OfficeDocumentType = RelationshipTypePrefix + "officeDocument";

    /// <summary>The relationship type of a worksheet, from the workbook part.</summary>
    internal const string WorksheetType = RelationshipTypePrefix + "worksheet";

    /// <summary>The relationship type of the styles part, from the workbook part.</summary>
    internal const string StylesType = RelationshipTypePrefix + "styles";

    /// <summary>The relationship type of the shared-strings part, from the workbook part.</summary>
    internal const string SharedStringsType = RelationshipTypePrefix + "sharedStrings";

    /// <summary>The relationship type of a table, from a worksheet part.</summary>
    internal const string TableType = RelationshipTypePrefix + "table";

    /// <summary>Gets the part name of a worksheet.</summary>
    /// <param name="number">The one-based position of the worksheet in the workbook.</param>
    /// <returns>For example <c>/xl/worksheets/sheet1.xml</c>.</returns>
    internal static string WorksheetPartName(int number)
    {
        return "/xl/worksheets/sheet" + number.ToString(CultureInfo.InvariantCulture) + ".xml";
    }

    /// <summary>Gets the part name of a table.</summary>
    /// <param name="number">The one-based number of the table, counted over the workbook in worksheet order.</param>
    /// <returns>For example <c>/xl/tables/table1.xml</c>.</returns>
    internal static string TablePartName(int number)
    {
        return "/xl/tables/table" + number.ToString(CultureInfo.InvariantCulture) + ".xml";
    }

    /// <summary>Makes the workbook of the template without data: one worksheet named <c>Sheet1</c>.</summary>
    /// <param name="options">The options of the workbook.</param>
    /// <param name="dateSystem">The date system of the workbook; <c>date1904</c> is written only for <see cref="DateSystem.Excel1904"/> (SR-CHM-122).</param>
    /// <param name="timeProvider">
    /// The clock of the create options (<c>CreateOptions.TimeProvider</c>), which <c>TODAY</c> and <c>NOW</c> read when a recalculation names none
    /// (spec 16 section 6.12.6), or <see langword="null"/> for <see cref="TimeProvider.System"/>. It is not read here.
    /// </param>
    /// <returns>The workbook, which has no source package.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dateSystem"/> is not a member of <see cref="DateSystem"/>.</exception>
    internal static ChartWorkbook Create(ChartWorkbookOptions options, DateSystem dateSystem = DateSystem.Excel1900, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var workbook = new ChartWorkbook(options)
        {
            DateSystem = dateSystem,
            TimeProvider = timeProvider ?? TimeProvider.System,
        };
        _ = workbook.AddWorksheet(SheetName);
        return workbook;
    }

    /// <summary>
    /// Adds a table over a data range of a worksheet: the first row of the range is the header, and the table is named <c>Table1</c>, or
    /// <c>Table</c> and the smallest free number (SR-CHM-127).
    /// </summary>
    /// <param name="sheet">The worksheet that holds the data.</param>
    /// <param name="firstRow">The zero-based first row: the header row.</param>
    /// <param name="firstColumn">The zero-based first column.</param>
    /// <param name="lastRow">The zero-based last row, after <paramref name="firstRow"/>: a table keeps at least one data row (FR-CHM-283).</param>
    /// <param name="lastColumn">The zero-based last column, not before <paramref name="firstColumn"/>.</param>
    /// <returns>The table, which is also in <see cref="Worksheet.Tables"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A row or a column is outside the grid, <paramref name="lastRow"/> is not after <paramref name="firstRow"/> or <paramref name="lastColumn"/> is before <paramref name="firstColumn"/>.</exception>
    /// <exception cref="ArgumentException">The range overlaps a table of the worksheet.</exception>
    internal static SpreadsheetTable AddDataTable(Worksheet sheet, int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        SpreadsheetGrid.CheckRow(firstRow, nameof(firstRow));
        SpreadsheetGrid.CheckColumn(firstColumn, nameof(firstColumn));
        SpreadsheetGrid.CheckRow(lastRow, nameof(lastRow));
        SpreadsheetGrid.CheckColumn(lastColumn, nameof(lastColumn));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lastRow, firstRow, nameof(lastRow));
        ArgumentOutOfRangeException.ThrowIfLessThan(lastColumn, firstColumn, nameof(lastColumn));
        foreach (SpreadsheetTable existing in sheet.Tables)
        {
            CellRange other = existing.Range;
            if (firstRow <= other.End.Row && lastRow >= other.Start.Row && firstColumn <= other.End.Column && lastColumn >= other.Start.Column)
            {
                throw new ArgumentException("The range overlaps the table " + existing.Name + ".", nameof(sheet));
            }
        }

        string[] columns = NameColumns(sheet, firstRow, firstColumn, lastColumn);
        string name = FreeTableName(sheet.Workbook);
        var range = new CellRange(
            new CellReference(firstRow, firstColumn, RowAbsolute: false, ColumnAbsolute: false, sheet.Name),
            new CellReference(lastRow, lastColumn, RowAbsolute: false, ColumnAbsolute: false, sheet.Name));
        var table = new SpreadsheetTable(name, name, range, headerRowCount: 1, totalsRowCount: 0, columns);
        sheet.AddTable(table);
        sheet.Workbook.Source?.Changes?.MarkTablesChanged(sheet);
        return table;
    }

    /// <summary>Writes a number or an error as the text of a header cell, the way a cell value is read as text.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text, or <see langword="null"/> for an empty value.</returns>
    internal static string? HeaderText(CellValue value)
    {
        switch (value.Kind)
        {
            case CellValueKind.Text:
                return value.Text;
            case CellValueKind.Number:
                return NumberText(value.Number);
            case CellValueKind.Boolean:
                return value.Boolean ? "TRUE" : "FALSE";
            case CellValueKind.Error:
                return WorkbookPackageWriter.ErrorLiteral(value);
            default:
                return null;
        }
    }

    // The shortest text that round-trips, in the invariant form of xsd:double.
    private static string NumberText(double number)
    {
        Span<char> buffer = stackalloc char[32];
        return InvariantFormat.TryFormat(number, DoubleField.XsdDouble, buffer, out int written) ? new string(buffer[..written]) : "0";
    }

    // The names Excel gives the columns of a new table: the text of the header cell; Column and the position for an empty one; the text with the
    // next free number from 2 on for a name that an earlier column has (compared without regard to case).
    internal static string[] NameColumns(Worksheet sheet, int headerRow, int firstColumn, int lastColumn)
    {
        string[] names = new string[lastColumn - firstColumn + 1];
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < names.Length; i++)
        {
            Cell header = sheet[headerRow, firstColumn + i];
            string? text = HeaderText(header.Value);
            string name = string.IsNullOrEmpty(text) ? "Column" + (i + 1).ToString(CultureInfo.InvariantCulture) : text;
            if (!used.Add(name))
            {
                int number = 2;
                string candidate;
                do
                {
                    candidate = name + number.ToString(CultureInfo.InvariantCulture);
                    number++;
                }
                while (!used.Add(candidate));

                name = candidate;
            }

            names[i] = name;
            if (header.Value.Kind != CellValueKind.Text || !string.Equals(header.Value.Text, name, StringComparison.Ordinal))
            {
                header.SetValue(name);
            }
        }

        return names;
    }

    // Table1, Table2, ...: the first name that no table of the workbook has, as name or as display name.
    private static string FreeTableName(ChartWorkbook workbook)
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Worksheet sheet in workbook.Worksheets)
        {
            foreach (SpreadsheetTable table in sheet.Tables)
            {
                _ = taken.Add(table.Name);
                _ = taken.Add(table.DisplayName);
            }
        }

        for (int number = 1; ; number++)
        {
            string candidate = "Table" + number.ToString(CultureInfo.InvariantCulture);
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }
}
