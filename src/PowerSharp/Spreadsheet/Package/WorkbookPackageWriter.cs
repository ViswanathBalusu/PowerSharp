// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Writes a new workbook as an OOXML package (spec 16 FR-CHM-279, FR-CHM-282, SR-CHM-121, SR-CHM-122, SR-CHM-126, section 5.13.11): the workbook part,
/// one part for each worksheet and each table, the styles and the shared strings, with the part names and relationship IDs of the team-authored
/// template (<see cref="NewWorkbookTemplate"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Source.</b> The writer writes the model of a workbook that was made in memory (<see cref="NewWorkbookTemplate.Create"/>, the data API, the
/// recovery of spec 16 section 6.9). A workbook that was read from a package keeps parts that the model does not hold (fonts, themes, preserved
/// extensions) and is written by the edit path of T16.19.08, so it is refused here.
/// </para>
/// <para>
/// <b>Order.</b> The package entries are <c>[Content_Types].xml</c>, <c>/_rels/.rels</c>, <c>/xl/workbook.xml</c> with its relationships, each
/// worksheet in workbook order with its relationships, the tables, <c>/xl/styles.xml</c> and <c>/xl/sharedStrings.xml</c> (SR-CHM-121). The workbook
/// part has the relationships <c>rId1</c> to <c>rIdN</c> for the worksheets in order, then the styles and the shared strings; a worksheet has
/// <c>rId1</c> and up for its tables. The workbook part is in schema order: <c>workbookPr</c> (with <c>date1904="1"</c> only for the 1904 system),
/// <c>bookViews</c>, <c>sheets</c> and <c>definedNames</c> when there are names; there is no <c>calcPr</c> (SR-CHM-122). The tables are numbered
/// over the workbook in worksheet order (<c>table1.xml</c> has <c>id="1"</c>).
/// </para>
/// <para>
/// <b>Cells.</b> Rows and cells come in ascending order with <c>r</c> always written and <c>s</c> only when it is not 0 (SR-CHM-123). A number is
/// written without <c>t</c> in the shortest form that round-trips in invariant text ("0" for negative zero); text constants are shared strings,
/// numbered in order of first use over worksheets, rows and columns (SR-CHM-125); a formula cell has <c>x:f</c> with the text as the model holds
/// it, followed by its cached value, if any, as <c>str</c>, <c>b</c>, <c>e</c> or a number; <c>t="inlineStr"</c> and <c>t="d"</c> are never written.
/// Hidden rows and columns, row heights and column widths are not in the model of a new workbook and are not written.
/// </para>
/// <para>
/// <b>Determinism.</b> The text is built without the culture of the host and the package is saved by the deterministic ZIP writer of chapter 06
/// (entry order, timestamp and compression of <see cref="PackageWriteOptions"/>), so identical models and options give identical bytes
/// (FR-CHM-282).
/// </para>
/// </remarks>
internal static class WorkbookPackageWriter
{
    private const string Main = SpreadsheetXml.Main;
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    /// <summary>Writes the package of a new workbook to a stream.</summary>
    /// <param name="workbook">The workbook, made in memory.</param>
    /// <param name="output">The writable stream that receives the archive from its current position; it is neither sought nor closed.</param>
    /// <param name="scope">The operation of the save: limits, diagnostics, cancellation and progress.</param>
    /// <param name="options">The options of the package, or <see langword="null"/> for the defaults (compression level 6, entry timestamp 1980-01-01).</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/>, <paramref name="output"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="workbook"/> was read from a package, <paramref name="output"/> is not writable, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The scope has ended.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void WriteNew(ChartWorkbook workbook, Stream output, OperationScope scope, PackageWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        if (workbook.Source is not null)
        {
            throw new ArgumentException("The workbook was read from a package; the writer of new workbooks does not write it.", nameof(workbook));
        }

        ObjectDisposedException.ThrowIf(scope.IsClosed, scope);
        using OpcPackage package = BuildPackage(workbook, scope);
        package.Save(output, options ?? new PackageWriteOptions(), null, scope);
    }

    /// <summary>Writes the package of a new workbook to memory.</summary>
    /// <param name="workbook">The workbook, made in memory.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="options">The options of the package, or <see langword="null"/> for the defaults.</param>
    /// <returns>The bytes of the package.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="workbook"/> was read from a package, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The scope has ended.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static byte[] WriteNew(ChartWorkbook workbook, OperationScope scope, PackageWriteOptions? options = null)
    {
        using var stream = new MemoryStream();
        WriteNew(workbook, stream, scope, options);
        return stream.ToArray();
    }

    /// <summary>Gets the written form of an error value: the literal that the value keeps, or the text of its <see cref="CellError"/>.</summary>
    /// <param name="value">An error value.</param>
    /// <returns>For example <c>#DIV/0!</c>.</returns>
    internal static string ErrorLiteral(CellValue value)
    {
        return value.Text ?? (value.Error switch
        {
            CellError.Null => "#NULL!",
            CellError.Div0 => "#DIV/0!",
            CellError.Value => "#VALUE!",
            CellError.Ref => "#REF!",
            CellError.Name => "#NAME?",
            CellError.Num => "#NUM!",
            CellError.NA => "#N/A",
            CellError.GettingData => "#GETTING_DATA",
            CellError.Spill => "#SPILL!",
            _ => "#CALC!",
        });
    }

    private static OpcPackage BuildPackage(ChartWorkbook workbook, OperationScope scope)
    {
        IReadOnlyList<Worksheet> sheets = workbook.Worksheets;
        var styles = new StylesWriter();
        var strings = new SharedStrings();

        // The parts are built first, because the worksheets decide the style indexes and the shared strings; they are added in the order of the
        // package afterwards.
        byte[][] sheetParts = new byte[sheets.Count][];
        int[] tableCounts = new int[sheets.Count];
        var tables = new List<(SpreadsheetTable Table, int Number)>();
        for (int i = 0; i < sheets.Count; i++)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            Worksheet sheet = sheets[i];
            tableCounts[i] = sheet.Tables.Count;
            sheetParts[i] = Build(writer => WriteWorksheet(writer, sheet, tableCounts[i], strings, styles, scope));
            foreach (SpreadsheetTable table in sheet.Tables)
            {
                tables.Add((table, tables.Count + 1));
            }
        }

        var package = OpcPackage.Create();
        try
        {
            _ = package.Relationships.AddInternal(NewWorkbookTemplate.OfficeDocumentType, PartName.Parse(NewWorkbookTemplate.WorkbookPartName), NewWorkbookTemplate.WorkbookRelationshipId);
            OpcPart workbookPart = package.AddPart(PartName.Parse(NewWorkbookTemplate.WorkbookPartName), NewWorkbookTemplate.WorkbookContentType);
            Store(workbookPart, Build(writer => WriteWorkbook(writer, workbook)));
            for (int i = 0; i < sheets.Count; i++)
            {
                _ = workbookPart.Relationships.AddInternal(NewWorkbookTemplate.WorksheetType, PartName.Parse(NewWorkbookTemplate.WorksheetPartName(i + 1)), RelationshipId(i + 1));
            }

            _ = workbookPart.Relationships.AddInternal(NewWorkbookTemplate.StylesType, PartName.Parse(NewWorkbookTemplate.StylesPartName), RelationshipId(sheets.Count + 1));
            _ = workbookPart.Relationships.AddInternal(NewWorkbookTemplate.SharedStringsType, PartName.Parse(NewWorkbookTemplate.SharedStringsPartName), RelationshipId(sheets.Count + 2));

            int tableNumber = 0;
            for (int i = 0; i < sheets.Count; i++)
            {
                OpcPart sheetPart = package.AddPart(PartName.Parse(NewWorkbookTemplate.WorksheetPartName(i + 1)), NewWorkbookTemplate.WorksheetContentType);
                Store(sheetPart, sheetParts[i]);
                for (int k = 0; k < tableCounts[i]; k++)
                {
                    tableNumber++;
                    _ = sheetPart.Relationships.AddInternal(NewWorkbookTemplate.TableType, PartName.Parse(NewWorkbookTemplate.TablePartName(tableNumber)), RelationshipId(k + 1));
                }
            }

            foreach ((SpreadsheetTable table, int number) in tables)
            {
                OpcPart tablePart = package.AddPart(PartName.Parse(NewWorkbookTemplate.TablePartName(number)), NewWorkbookTemplate.TableContentType);
                Store(tablePart, Build(writer => WriteTable(writer, table, number)));
            }

            OpcPart stylesPart = package.AddPart(PartName.Parse(NewWorkbookTemplate.StylesPartName), NewWorkbookTemplate.StylesContentType);
            using (Stream stream = stylesPart.OpenWrite())
            {
                styles.Write(stream);
            }

            OpcPart stringsPart = package.AddPart(PartName.Parse(NewWorkbookTemplate.SharedStringsPartName), NewWorkbookTemplate.SharedStringsContentType);
            Store(stringsPart, Build(writer => strings.Write(writer)));
            return package;
        }
        catch
        {
            package.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Starts the root element of a part in the SpreadsheetML namespace and writes its namespace declarations first, the default one before
    /// <c>xmlns:r</c>, because the framework writer would put a default declaration after the attributes (FR-CHM-282: one fixed text).
    /// </summary>
    /// <param name="writer">The writer, at the start of the document.</param>
    /// <param name="name">The local name of the root element.</param>
    /// <param name="withRelationships">Whether to declare the prefix <c>r</c> of the relationships namespace.</param>
    internal static void StartRoot(XmlWriter writer, string name, bool withRelationships)
    {
        writer.WriteStartElement(name, Main);
        writer.WriteAttributeString("xmlns", XmlnsNamespace, Main);
        if (withRelationships)
        {
            writer.WriteAttributeString("xmlns", "r", XmlnsNamespace, NewWorkbookTemplate.RelationshipsNamespace);
        }
    }

    private static string RelationshipId(int number)
    {
        return "rId" + number.ToString(CultureInfo.InvariantCulture);
    }

    private static byte[] Build(Action<XmlWriter> body)
    {
        using var stream = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(stream, SafeXmlWriterOptions.Default))
        {
            body(writer);
            writer.Flush();
        }

        return stream.ToArray();
    }

    private static void Store(OpcPart part, byte[] content)
    {
        using Stream stream = part.OpenWrite();
        stream.Write(content);
    }

    // The workbook part in schema order (SR-CHM-122): workbookPr, bookViews, sheets, definedNames. There is no calcPr.
    private static void WriteWorkbook(XmlWriter writer, ChartWorkbook workbook)
    {
        StartRoot(writer, "workbook", withRelationships: true);
        writer.WriteStartElement("workbookPr");
        if (workbook.DateSystem == DateSystem.Excel1904)
        {
            writer.WriteAttributeString("date1904", "1");
        }

        writer.WriteEndElement();
        writer.WriteStartElement("bookViews");
        writer.WriteStartElement("workbookView");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteStartElement("sheets");
        for (int i = 0; i < workbook.Worksheets.Count; i++)
        {
            writer.WriteStartElement("sheet");
            writer.WriteAttributeString("name", workbook.Worksheets[i].Name);
            writer.WriteAttributeString("sheetId", Text(i + 1));
            writer.WriteAttributeString("r", "id", NewWorkbookTemplate.RelationshipsNamespace, RelationshipId(i + 1));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();

        if (workbook.DefinedNames.Count > 0)
        {
            writer.WriteStartElement("definedNames");
            foreach (DefinedName name in workbook.DefinedNames)
            {
                writer.WriteStartElement("definedName");
                writer.WriteAttributeString("name", name.Name);
                if (name.LocalSheetIndex is { } sheetIndex)
                {
                    writer.WriteAttributeString("localSheetId", Text(sheetIndex));
                }

                if (name.Hidden)
                {
                    writer.WriteAttributeString("hidden", "1");
                }

                writer.WriteString(name.Formula);
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    // The worksheet part in schema order: dimension, sheetViews, sheetFormatPr, sheetData, tableParts (section 5.13.3).
    private static void WriteWorksheet(XmlWriter writer, Worksheet sheet, int tableCount, SharedStrings strings, StylesWriter styles, OperationScope scope)
    {
        StoredCell[] cells = sheet.Store.GetOrdered();
        StartRoot(writer, "worksheet", withRelationships: tableCount > 0);

        writer.WriteStartElement("dimension");
        writer.WriteAttributeString("ref", Dimension(cells));
        writer.WriteEndElement();

        writer.WriteStartElement("sheetViews");
        writer.WriteStartElement("sheetView");
        writer.WriteAttributeString("workbookViewId", "0");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteStartElement("sheetFormatPr");
        writer.WriteAttributeString("defaultRowHeight", "15");
        writer.WriteEndElement();

        writer.WriteStartElement("sheetData");
        int currentRow = -1;
        for (int i = 0; i < cells.Length; i++)
        {
            ref readonly StoredCell cell = ref cells[i];
            if (cell.Row != currentRow)
            {
                if (currentRow >= 0)
                {
                    writer.WriteEndElement();
                }

                scope.Cancellation.ThrowIfCancellationRequested();
                currentRow = cell.Row;
                writer.WriteStartElement("row");
                writer.WriteAttributeString("r", Text(currentRow + 1));
            }

            WriteCell(writer, in cell, strings, styles);
        }

        if (currentRow >= 0)
        {
            writer.WriteEndElement();
        }

        writer.WriteEndElement();

        if (tableCount > 0)
        {
            writer.WriteStartElement("tableParts");
            writer.WriteAttributeString("count", Text(tableCount));
            for (int k = 0; k < tableCount; k++)
            {
                writer.WriteStartElement("tablePart");
                writer.WriteAttributeString("r", "id", NewWorkbookTemplate.RelationshipsNamespace, RelationshipId(k + 1));
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    // The used range of the stored cells: A1 when there are none, a single address for one cell, else first:last (SR-CHM-123).
    private static string Dimension(StoredCell[] cells)
    {
        if (cells.Length == 0)
        {
            return "A1";
        }

        int firstRow = cells[0].Row;
        int lastRow = cells[^1].Row;
        int firstColumn = int.MaxValue;
        int lastColumn = -1;
        foreach (StoredCell cell in cells)
        {
            firstColumn = Math.Min(firstColumn, cell.Column);
            lastColumn = Math.Max(lastColumn, cell.Column);
        }

        string first = Address(firstRow, firstColumn);
        return firstRow == lastRow && firstColumn == lastColumn ? first : first + ":" + Address(lastRow, lastColumn);
    }

    private static string Address(int row, int column)
    {
        return CellReferenceFormatter.ColumnName(column) + Text(row + 1);
    }

    // x:c with r, s and t in that order, then x:f and x:v (section 5.13.4).
    private static void WriteCell(XmlWriter writer, in StoredCell cell, SharedStrings strings, StylesWriter styles)
    {
        CellRecord record = cell.Record;
        CellValue value = record.Value;
        if (value.Kind == CellValueKind.Number && !double.IsFinite(value.Number))
        {
            value = CellValue.FromError(CellError.Num);
        }

        writer.WriteStartElement("c");
        writer.WriteAttributeString("r", Address(cell.Row, cell.Column));
        int style = styles.GetStyleIndex(record.NumberFormat);
        if (style != 0)
        {
            writer.WriteAttributeString("s", Text(style));
        }

        bool isFormula = record.Formula is not null;
        string? sharedIndex = null;
        switch (value.Kind)
        {
            case CellValueKind.Text when !isFormula:
                sharedIndex = Text(strings.Add(value.Text!));
                writer.WriteAttributeString("t", "s");
                break;
            case CellValueKind.Text:
                writer.WriteAttributeString("t", "str");
                break;
            case CellValueKind.Boolean:
                writer.WriteAttributeString("t", "b");
                break;
            case CellValueKind.Error:
                writer.WriteAttributeString("t", "e");
                break;
        }

        if (isFormula)
        {
            writer.WriteStartElement("f");
            if (record.FormulaDetails is { CalculateAlways: true })
            {
                writer.WriteAttributeString("ca", "1");
            }

            writer.WriteString(record.Formula);
            writer.WriteEndElement();
        }

        if (value.Kind != CellValueKind.Empty)
        {
            writer.WriteStartElement("v");
            switch (value.Kind)
            {
                case CellValueKind.Number:
                    writer.WriteString(NumberText(value.Number));
                    break;
                case CellValueKind.Text when isFormula:
                    writer.WriteString(OoxmlValues.EncodeXstring(value.Text));
                    break;
                case CellValueKind.Text:
                    writer.WriteString(sharedIndex);
                    break;
                case CellValueKind.Boolean:
                    writer.WriteString(value.Boolean ? "1" : "0");
                    break;
                default:
                    writer.WriteString(ErrorLiteral(value));
                    break;
            }

            // An empty text result is written as <v></v>, not as <v/>.
            writer.WriteFullEndElement();
        }

        writer.WriteEndElement();
    }

    // The table part (section 5.13.8, SR-CHM-127): id, name, displayName, ref, headerRowCount and, when there is one, totalsRowCount; an
    // autoFilter over the header and data rows; the columns. There is no tableStyleInfo.
    private static void WriteTable(XmlWriter writer, SpreadsheetTable table, int id)
    {
        CellRange range = table.Range;
        string reference = Address(range.Start.Row, range.Start.Column) + ":" + Address(range.End.Row, range.End.Column);
        StartRoot(writer, "table", withRelationships: false);
        writer.WriteAttributeString("id", Text(id));
        writer.WriteAttributeString("name", table.Name);
        writer.WriteAttributeString("displayName", table.DisplayName);
        writer.WriteAttributeString("ref", reference);
        writer.WriteAttributeString("headerRowCount", Text(table.HeaderRowCount));
        if (table.TotalsRowCount != 0)
        {
            writer.WriteAttributeString("totalsRowCount", Text(table.TotalsRowCount));
        }

        if (table.HeaderRowCount > 0)
        {
            int lastFilterRow = range.End.Row - table.TotalsRowCount;
            writer.WriteStartElement("autoFilter");
            writer.WriteAttributeString("ref", Address(range.Start.Row, range.Start.Column) + ":" + Address(lastFilterRow, range.End.Column));
            writer.WriteEndElement();
        }

        writer.WriteStartElement("tableColumns");
        writer.WriteAttributeString("count", Text(table.Columns.Count));
        for (int i = 0; i < table.Columns.Count; i++)
        {
            writer.WriteStartElement("tableColumn");
            writer.WriteAttributeString("id", Text(i + 1));
            writer.WriteAttributeString("name", OoxmlValues.EncodeXstring(table.Columns[i]));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static string NumberText(double number)
    {
        Span<char> buffer = stackalloc char[32];
        return InvariantFormat.TryFormat(number, DoubleField.XsdDouble, buffer, out int written) ? new string(buffer[..written]) : "0";
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The shared strings of a new workbook (SR-CHM-125): the strings in order of first use, each once, and the number of cells that name one.
    /// </summary>
    private sealed class SharedStrings
    {
        private readonly Dictionary<string, int> _indexes = new(StringComparer.Ordinal);
        private readonly List<string> _strings = [];
        private int _references;

        /// <summary>Adds a reference to a string and returns its index, which is new for a string that has not been used.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The zero-based index of the entry.</returns>
        internal int Add(string text)
        {
            _references++;
            if (_indexes.TryGetValue(text, out int index))
            {
                return index;
            }

            index = _strings.Count;
            _strings.Add(text);
            _indexes.Add(text, index);
            return index;
        }

        /// <summary>Writes the part: <c>count</c> and <c>uniqueCount</c>, then one <c>x:si</c> with a <c>x:t</c> for each string.</summary>
        /// <param name="writer">The writer, at the start of the document.</param>
        internal void Write(XmlWriter writer)
        {
            StartRoot(writer, "sst", withRelationships: false);
            writer.WriteAttributeString("count", Text(_references));
            writer.WriteAttributeString("uniqueCount", Text(_strings.Count));
            foreach (string text in _strings)
            {
                writer.WriteStartElement("si");
                writer.WriteStartElement("t");
                if (NeedsPreserve(text))
                {
                    writer.WriteAttributeString("xml", "space", null, "preserve");
                }

                writer.WriteString(OoxmlValues.EncodeXstring(text));
                writer.WriteEndElement();
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        // Leading or trailing white space, or a line break, would be lost without xml:space="preserve".
        private static bool NeedsPreserve(string text)
        {
            return text.Length > 0
                && (IsXmlSpace(text[0]) || IsXmlSpace(text[^1]) || text.AsSpan().IndexOfAny('\n', '\r') >= 0);
        }

        private static bool IsXmlSpace(char c)
        {
            return c is ' ' or '\t' or '\n' or '\r';
        }
    }
}
