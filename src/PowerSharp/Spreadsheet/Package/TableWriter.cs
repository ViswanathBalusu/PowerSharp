// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Writes table parts (<c>x:table</c>, spec 16 SR-CHM-127, section 5.13.8) and resizes the tables that a data edit grows or shrinks (FR-CHM-283).
/// </summary>
/// <remarks>
/// <para>
/// <b>New tables.</b> A table of a new workbook, or a table that a data edit added to a loaded one, is written with <c>id</c>, <c>name</c>,
/// <c>displayName</c>, <c>ref</c>, <c>headerRowCount</c>, <c>totalsRowCount</c> when there is a totals row, an <c>x:autoFilter</c> over the header
/// and data rows when there is a header, and the columns (<see cref="WriteNew"/>).
/// </para>
/// <para>
/// <b>Resized tables.</b> <see cref="Resize"/> puts a table with the new range in the model: the start stays, at least one data row is kept, the
/// range never overlaps another table, and the column names come from the header cells as Excel generates them (<c>Column</c> and the position for
/// an empty header, the next free number appended to a duplicate). The writer then rewrites the part (<see cref="Rewrite"/>): <c>ref</c>,
/// <c>x:autoFilter@ref</c> (which excludes a totals row), the column list and its <c>count</c>. A kept column keeps its element, with every
/// attribute and child, and gets the name of its header; a new column gets the largest <c>id</c> plus one; a removed column is dropped. Everything
/// else of the part stays as it is, and the writer reports the old and new ranges with PS1622.
/// </para>
/// </remarks>
internal static class TableWriter
{
    private static readonly XName s_autoFilter = XName.Get("autoFilter", SpreadsheetXml.Main);
    private static readonly XName s_tableColumns = XName.Get("tableColumns", SpreadsheetXml.Main);
    private static readonly XName s_tableColumn = XName.Get("tableColumn", SpreadsheetXml.Main);

    /// <summary>Writes the part of a new table.</summary>
    /// <param name="writer">The writer, at the start of the document.</param>
    /// <param name="table">The table.</param>
    /// <param name="id">The <c>id</c> of the table, unique in the workbook.</param>
    internal static void WriteNew(XmlWriter writer, SpreadsheetTable table, int id)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(table);
        CellRange range = table.Range;
        WorkbookPackageWriter.StartRoot(writer, "table", withRelationships: false);
        writer.WriteAttributeString("id", Text(id));
        writer.WriteAttributeString("name", table.Name);
        writer.WriteAttributeString("displayName", table.DisplayName);
        writer.WriteAttributeString("ref", Reference(range));
        writer.WriteAttributeString("headerRowCount", Text(table.HeaderRowCount));
        if (table.TotalsRowCount != 0)
        {
            writer.WriteAttributeString("totalsRowCount", Text(table.TotalsRowCount));
        }

        if (table.HeaderRowCount > 0)
        {
            writer.WriteStartElement("autoFilter", SpreadsheetXml.Main);
            writer.WriteAttributeString("ref", FilterReference(table));
            writer.WriteEndElement();
        }

        writer.WriteStartElement("tableColumns", SpreadsheetXml.Main);
        writer.WriteAttributeString("count", Text(table.Columns.Count));
        for (int i = 0; i < table.Columns.Count; i++)
        {
            writer.WriteStartElement("tableColumn", SpreadsheetXml.Main);
            writer.WriteAttributeString("id", Text(i + 1));
            writer.WriteAttributeString("name", OoxmlValues.EncodeXstring(table.Columns[i]));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    /// <summary>
    /// Resizes a table of a worksheet after a data edit (FR-CHM-283): the start of the range stays and the end moves to the given cell. The new
    /// table takes the place of the old one in <see cref="Worksheet.Tables"/> and the writer rewrites its part.
    /// </summary>
    /// <param name="sheet">The worksheet of the table.</param>
    /// <param name="table">The table, one of <see cref="Worksheet.Tables"/>.</param>
    /// <param name="lastRow">The zero-based last row of the new range; a range that would leave no data row keeps one.</param>
    /// <param name="lastColumn">The zero-based last column of the new range, not before the first column.</param>
    /// <returns>The resized table; <paramref name="table"/> itself when the range does not change.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> or <paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lastRow"/> or <paramref name="lastColumn"/> is outside the grid, or <paramref name="lastColumn"/> is before the first column.</exception>
    /// <exception cref="ArgumentException"><paramref name="table"/> is not a table of <paramref name="sheet"/>, or the new range overlaps another table.</exception>
    internal static SpreadsheetTable Resize(Worksheet sheet, SpreadsheetTable table, int lastRow, int lastColumn)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(table);
        SpreadsheetGrid.CheckRow(lastRow, nameof(lastRow));
        SpreadsheetGrid.CheckColumn(lastColumn, nameof(lastColumn));
        CellReference start = table.Range.Start;
        ArgumentOutOfRangeException.ThrowIfLessThan(lastColumn, start.Column, nameof(lastColumn));
        if (!sheet.Tables.Contains(table))
        {
            throw new ArgumentException("The table is not a table of the worksheet.", nameof(table));
        }

        // A table keeps at least one data row between its header and its totals row.
        lastRow = Math.Max(lastRow, start.Row + table.HeaderRowCount + table.TotalsRowCount);
        if (lastRow == table.Range.End.Row && lastColumn == table.Range.End.Column)
        {
            return table;
        }

        foreach (SpreadsheetTable other in sheet.Tables)
        {
            CellRange range = other.Range;
            if (!ReferenceEquals(other, table)
                && start.Row <= range.End.Row && lastRow >= range.Start.Row && start.Column <= range.End.Column && lastColumn >= range.Start.Column)
            {
                throw new ArgumentException("The new range overlaps the table " + other.Name + ".", nameof(lastRow));
            }
        }

        string[] columns;
        if (table.HeaderRowCount > 0)
        {
            columns = NewWorkbookTemplate.NameColumns(sheet, start.Row, start.Column, lastColumn);
        }
        else
        {
            columns = new string[lastColumn - start.Column + 1];
            for (int i = 0; i < columns.Length; i++)
            {
                columns[i] = i < table.Columns.Count ? table.Columns[i] : "Column" + (i + 1).ToString(CultureInfo.InvariantCulture);
            }
        }

        var end = new CellReference(lastRow, lastColumn, RowAbsolute: false, ColumnAbsolute: false, start.Sheet);
        var resized = new SpreadsheetTable(table.Name, table.DisplayName, new CellRange(start, end), table.HeaderRowCount, table.TotalsRowCount, columns);
        sheet.ReplaceTable(table, resized);
        sheet.Workbook.Source?.Changes?.MarkTablesChanged(sheet);
        return resized;
    }

    /// <summary>Tells whether the model's table differs from the table that its part holds in what the writer writes.</summary>
    /// <param name="original">The table as its part holds it.</param>
    /// <param name="current">The table of the model.</param>
    /// <returns><see langword="true"/> when the part must be rewritten.</returns>
    internal static bool Differs(SpreadsheetTable original, SpreadsheetTable current)
    {
        return original.Range.Start.Row != current.Range.Start.Row
            || original.Range.Start.Column != current.Range.Start.Column
            || original.Range.End.Row != current.Range.End.Row
            || original.Range.End.Column != current.Range.End.Column
            || !original.Columns.SequenceEqual(current.Columns, StringComparer.Ordinal);
    }

    /// <summary>
    /// Rewrites a loaded table part for the model's table (SR-CHM-127): <c>ref</c>, <c>x:autoFilter@ref</c>, the column list and its
    /// <c>count</c>; everything else stays.
    /// </summary>
    /// <param name="root">The <c>x:table</c> element of the part, in Transitional namespaces.</param>
    /// <param name="table">The table of the model.</param>
    internal static void Rewrite(XElement root, SpreadsheetTable table)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(table);
        root.SetAttributeValue("ref", Reference(table.Range));
        if (root.Element(s_autoFilter) is { } filter)
        {
            filter.SetAttributeValue("ref", FilterReference(table));
        }

        XElement? list = root.Element(s_tableColumns);
        if (list is null)
        {
            list = new XElement(s_tableColumns);
            if (root.Element(XName.Get("tableStyleInfo", SpreadsheetXml.Main)) is { } styleInfo)
            {
                styleInfo.AddBeforeSelf(list);
            }
            else if (root.Element(XName.Get("extLst", SpreadsheetXml.Main)) is { } extensions)
            {
                extensions.AddBeforeSelf(list);
            }
            else
            {
                root.Add(list);
            }
        }

        List<XElement> columns = [.. list.Elements(s_tableColumn)];
        int nextId = 1;
        foreach (XElement column in columns)
        {
            if (int.TryParse((string?)column.Attribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
            {
                nextId = Math.Max(nextId, id + 1);
            }
        }

        for (int i = 0; i < table.Columns.Count; i++)
        {
            string name = OoxmlValues.EncodeXstring(table.Columns[i]);
            if (i < columns.Count)
            {
                columns[i].SetAttributeValue("name", name);
                continue;
            }

            XElement added = new(s_tableColumn, new XAttribute("id", Text(nextId++)), new XAttribute("name", name));
            if (list.Elements(s_tableColumn).LastOrDefault() is { } last)
            {
                last.AddAfterSelf(added);
            }
            else
            {
                list.AddFirst(added);
            }
        }

        for (int i = table.Columns.Count; i < columns.Count; i++)
        {
            columns[i].Remove();
        }

        list.SetAttributeValue("count", Text(table.Columns.Count));
    }

    /// <summary>Reports a resized table with PS1622 and its old and new ranges (FR-CHM-283).</summary>
    /// <param name="diagnostics">The reporter of the save.</param>
    /// <param name="partName">The table part.</param>
    /// <param name="table">The table of the model.</param>
    /// <param name="oldRange">The range that the part held.</param>
    internal static void ReportResize(DiagnosticsReporter diagnostics, string partName, SpreadsheetTable table, CellRange oldRange)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        string oldText = Reference(oldRange);
        string newText = Reference(table.Range);
        if (string.Equals(oldText, newText, StringComparison.Ordinal))
        {
            return;
        }

        diagnostics.Report(
            SpreadsheetDiagnostics.TableRangeAdjusted,
            new DiagnosticLocation(PartName: partName, XmlPath: "/x:table/@ref"),
            [
                new KeyValuePair<string, string>("table", table.Name),
                new KeyValuePair<string, string>("oldRange", oldText),
                new KeyValuePair<string, string>("newRange", newText),
            ],
            deduplicationKey: partName);
    }

    /// <summary>Writes a range as <c>A1:B2</c> without <c>$</c> markers and without the worksheet.</summary>
    /// <param name="range">The range.</param>
    /// <returns>The reference.</returns>
    internal static string Reference(CellRange range)
    {
        return WorksheetWriter.Address(range.Start.Row, range.Start.Column) + ":" + WorksheetWriter.Address(range.End.Row, range.End.Column);
    }

    // The header and data rows: the range without its totals row.
    private static string FilterReference(SpreadsheetTable table)
    {
        CellRange range = table.Range;
        return WorksheetWriter.Address(range.Start.Row, range.Start.Column) + ":" + WorksheetWriter.Address(range.End.Row - table.TotalsRowCount, range.End.Column);
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
