// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Reads a table part (<c>x:table</c>, ECMA-376-1:2016 section 18.5) into a <see cref="SpreadsheetTable"/> with a forward-only reader (spec 16
/// FR-CHM-274, section 5.13.8). The worksheet reader calls it for each <c>x:tablePart</c> of the worksheet it loads.
/// </summary>
/// <remarks>
/// <para>
/// Read are <c>name</c>, <c>displayName</c>, <c>ref</c>, <c>headerRowCount</c> (default 1), <c>totalsRowCount</c> (default 0) and the
/// <c>name</c> of each <c>x:tableColumn</c> with its <c>_xHHHH_</c> escapes decoded; the range is qualified with the name of the worksheet, as
/// <see cref="Worksheet.UsedRange"/> is. Everything else is preserved by the writer from the original part. A table without a readable
/// <c>ref</c> or without any name is left out with PS1602. When only one of <c>name</c> and <c>displayName</c> is there, the table uses it for
/// both. A <c>headerRowCount</c> or <c>totalsRowCount</c> other than 0 or 1 is reported with PS1602 and has its default. A column without a
/// name is reported with PS1602 and named <c>Column</c> and its position (<c>Column1</c> for the first), as Excel names a new column. A part
/// that is missing, not well-formed or not a table is reported with PS1607 and the table is left out.
/// </para>
/// </remarks>
internal static class TableReader
{
    private const string RootPath = "/x:table";
    private const string ColumnPath = "/x:table/x:tableColumns/x:tableColumn";

    /// <summary>Reads a table part.</summary>
    /// <param name="source">The package of the workbook.</param>
    /// <param name="part">The table part.</param>
    /// <param name="sheetName">The name of the worksheet that the table belongs to.</param>
    /// <returns>The table, or <see langword="null"/> when the part is damaged or has no usable <c>ref</c> or name (reported).</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The part is longer than the XML limit.</exception>
    internal static SpreadsheetTable? Load(WorkbookPackageSource source, OpcPart part, string sheetName)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(sheetName);
        string partName = part.Name.Value;
        try
        {
            using Stream stream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, partName));
            return Read(reader, source.Scope.Diagnostics, partName, sheetName);
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            SpreadsheetXml.Corrupt(source.Scope.Diagnostics, partName, null, RootPath, "table");
            return null;
        }
    }

    /// <summary>Reads a table part.</summary>
    /// <param name="reader">The reader, positioned before the first node and presenting Transitional namespaces.</param>
    /// <param name="diagnostics">The reporter.</param>
    /// <param name="partName">The part name, for the location of reports.</param>
    /// <param name="sheetName">The name of the worksheet that the table belongs to, which qualifies its range.</param>
    /// <returns>The table, or <see langword="null"/> when the root is not <c>x:table</c> (PS1607) or the table has no usable <c>ref</c> or name (PS1602).</returns>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    internal static SpreadsheetTable? Read(XmlReader reader, DiagnosticsReporter diagnostics, string partName, string sheetName)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "table" || reader.NamespaceURI != SpreadsheetXml.Main)
        {
            SpreadsheetXml.Corrupt(diagnostics, partName, null, RootPath, "table-root");
            return null;
        }

        string? name = reader.GetAttribute("name");
        string? displayName = reader.GetAttribute("displayName");
        int headerRows = ReadCount(reader, "headerRowCount", 1, diagnostics, partName);
        int totalsRows = ReadCount(reader, "totalsRowCount", 0, diagnostics, partName);
        GridRange range = default;
        string? refText = reader.GetAttribute("ref");
        bool usable = refText is not null && WorksheetReader.TryParseRange(refText, out range);
        if (!usable)
        {
            SpreadsheetXml.Invalid(diagnostics, partName, reader, RootPath, "ref");
        }

        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(displayName))
        {
            SpreadsheetXml.Invalid(diagnostics, partName, reader, RootPath, "name");
            usable = false;
        }

        var columns = new List<string>();
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            reader.Read();
            while (!SpreadsheetXml.AtEnd(reader, depth))
            {
                if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "tableColumns")
                {
                    ReadColumns(reader, columns, diagnostics, partName);
                }
                else if (reader.NodeType == XmlNodeType.Element)
                {
                    reader.Skip();
                }
                else
                {
                    reader.Read();
                }
            }
        }

        if (!usable)
        {
            return null;
        }

        var start = new CellReference(range.FirstRow, range.FirstColumn, RowAbsolute: false, ColumnAbsolute: false, sheetName);
        var end = new CellReference(range.LastRow, range.LastColumn, RowAbsolute: false, ColumnAbsolute: false, sheetName);
        string tableName = string.IsNullOrEmpty(name) ? displayName! : name;
        return new SpreadsheetTable(tableName, string.IsNullOrEmpty(displayName) ? tableName : displayName, new CellRange(start, end), headerRows, totalsRows, columns);
    }

    // headerRowCount and totalsRowCount: an unsigned integer in the schema, of which Excel has 0 and 1.
    private static int ReadCount(XmlReader reader, string attribute, int defaultValue, DiagnosticsReporter diagnostics, string partName)
    {
        string? text = reader.GetAttribute(attribute);
        if (text is null)
        {
            return defaultValue;
        }

        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value <= 1)
        {
            return value;
        }

        SpreadsheetXml.Invalid(diagnostics, partName, reader, RootPath, attribute);
        return defaultValue;
    }

    private static void ReadColumns(XmlReader reader, List<string> columns, DiagnosticsReporter diagnostics, string partName)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "tableColumn")
            {
                string? name = reader.GetAttribute("name");
                if (string.IsNullOrEmpty(name))
                {
                    SpreadsheetXml.Invalid(diagnostics, partName, reader, ColumnPath, "name");
                    name = "Column" + (columns.Count + 1).ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    name = SpreadsheetXml.DecodeEscapes(name);
                }

                columns.Add(name);
                reader.Skip();
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }

        reader.Read();
    }
}
