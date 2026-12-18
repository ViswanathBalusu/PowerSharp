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
internal static partial class WorkbookPackageWriter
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
        var strings = new SharedStringsWriter();
        var cells = new CellWriter(strings, (in CellRecord record, int baseStyle) => styles.GetStyleIndex(record.NumberFormat), dynamicArrayBlock: null);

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
            int tableCount = tableCounts[i];
            sheetParts[i] = Build(writer => WorksheetWriter.WriteNew(writer, sheet, tableCount, cells, scope));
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
                Store(tablePart, Build(writer => TableWriter.WriteNew(writer, table, number)));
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

    private static byte[] Build(Action<XmlWriter> body, bool strict = false)
    {
        using var stream = new MemoryStream();
        using (XmlWriter writer = StrictNamespaceWriter.Wrap(SafeXml.CreateWriter(stream, SafeXmlWriterOptions.Default), strict))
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

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
