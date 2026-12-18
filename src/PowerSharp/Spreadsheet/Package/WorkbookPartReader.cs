// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>One <c>x:sheet</c> as the workbook part wrote it, before its relationship is looked up.</summary>
/// <param name="Name">The <c>name</c>; empty when it is missing.</param>
/// <param name="SheetId">The <c>sheetId</c> as written, or <see langword="null"/>.</param>
/// <param name="State">The <c>state</c>; <see cref="WorkbookSheetState.Visible"/> when it is missing or unknown.</param>
/// <param name="RelationshipId">The <c>r:id</c>, or <see langword="null"/>.</param>
internal readonly record struct RawWorkbookSheet(string Name, string? SheetId, WorkbookSheetState State, string? RelationshipId);

/// <summary>One <c>x:definedName</c> as the workbook part wrote it, before <c>localSheetId</c> is translated.</summary>
/// <param name="Name">The <c>name</c>, with a <c>_xlnm.</c> prefix kept.</param>
/// <param name="Formula">The text of the element, without a leading <c>=</c> as Excel writes it.</param>
/// <param name="LocalSheetId">The <c>localSheetId</c>, which indexes all of <c>x:sheets</c>, or <see langword="null"/> for a workbook-scoped name.</param>
/// <param name="Hidden">The <c>hidden</c> flag.</param>
/// <param name="Macro">Whether <c>function</c> or <c>xlm</c> is set, which makes the name a macro name that is never evaluated.</param>
internal readonly record struct RawDefinedName(string Name, string Formula, int? LocalSheetId, bool Hidden, bool Macro = false);

/// <summary>What the workbook part says about the sheets, the names, the date system and the calculation settings (spec 16 section 5.13.2).</summary>
internal sealed class WorkbookPartData
{
    /// <summary>Gets the sheets in document order.</summary>
    internal List<RawWorkbookSheet> Sheets { get; } = [];

    /// <summary>Gets the defined names in document order.</summary>
    internal List<RawDefinedName> DefinedNames { get; } = [];

    /// <summary>Gets or sets <c>x:workbookPr@date1904</c>.</summary>
    internal bool Date1904 { get; set; }

    /// <summary>Gets or sets <c>x:calcPr@iterate</c>.</summary>
    internal bool Iterate { get; set; }
}

/// <summary>
/// Reads the workbook part (<c>x:workbook</c>, ECMA-376-1:2016 section 18.2) with a forward-only reader (spec 16 FR-CHM-271, section 5.13.2). It
/// interprets <c>workbookPr@date1904</c>, <c>sheets</c>, <c>definedNames</c> and <c>calcPr@iterate</c> and skips everything else, which the writer
/// preserves from the original part.
/// </summary>
/// <remarks>
/// The reader that is passed in must present Strict namespaces as their Transitional counterparts (<see cref="NamespaceNormalizingReader"/>), so
/// that one reader serves both conformance classes. A value that cannot be read is reported with PS1602 and replaced by its default. Malformed XML
/// is the <see cref="XmlException"/> of the reader; the package reader turns it into PS1607.
/// </remarks>
internal static class WorkbookPartReader
{
    /// <summary>The Transitional namespace of SpreadsheetML main (<c>x:</c>).</summary>
    internal const string MainNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>The Transitional namespace of the relationship attributes in markup (<c>r:</c>).</summary>
    internal const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string SheetPath = "/x:workbook/x:sheets/x:sheet";
    private const string DefinedNamePath = "/x:workbook/x:definedNames/x:definedName";
    private const string WorkbookPrPath = "/x:workbook/x:workbookPr";
    private const string CalcPrPath = "/x:workbook/x:calcPr";

    /// <summary>Reads the workbook part.</summary>
    /// <param name="reader">The reader of the part, positioned before the first node and presenting Transitional namespaces.</param>
    /// <param name="diagnostics">The reporter that receives PS1602.</param>
    /// <param name="partName">The name of the part, for the location of a diagnostic.</param>
    /// <returns>What the part says, or <see langword="null"/> when the root element is not <c>x:workbook</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    internal static WorkbookPartData? Read(XmlReader reader, DiagnosticsReporter diagnostics, string partName)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(partName);
        if (reader.MoveToContent() != XmlNodeType.Element
            || reader.LocalName != "workbook"
            || reader.NamespaceURI != MainNamespace)
        {
            return null;
        }

        var data = new WorkbookPartData();
        if (reader.IsEmptyElement)
        {
            return data;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!AtEnd(reader, depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.NamespaceURI != MainNamespace)
            {
                reader.Skip();
                continue;
            }

            switch (reader.LocalName)
            {
                case "workbookPr":
                    data.Date1904 = ReadBoolean(reader, "date1904", false, diagnostics, partName, WorkbookPrPath);
                    reader.Skip();
                    break;
                case "calcPr":
                    data.Iterate = ReadBoolean(reader, "iterate", false, diagnostics, partName, CalcPrPath);
                    reader.Skip();
                    break;
                case "sheets":
                    ReadSheets(reader, data, diagnostics, partName);
                    break;
                case "definedNames":
                    ReadDefinedNames(reader, data, diagnostics, partName);
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        return data;
    }

    private static void ReadSheets(XmlReader reader, WorkbookPartData data, DiagnosticsReporter diagnostics, string partName)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!AtEnd(reader, depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.NamespaceURI != MainNamespace || reader.LocalName != "sheet")
            {
                reader.Skip();
                continue;
            }

            string? name = reader.GetAttribute("name");
            if (name is null)
            {
                Invalid(diagnostics, partName, reader, SheetPath, "name");
            }

            WorkbookSheetState state = ReadState(reader, diagnostics, partName);
            data.Sheets.Add(new RawWorkbookSheet(
                name ?? string.Empty,
                reader.GetAttribute("sheetId"),
                state,
                reader.GetAttribute("id", RelationshipsNamespace)));
            reader.Skip();
        }

        reader.Read();
    }

    private static WorkbookSheetState ReadState(XmlReader reader, DiagnosticsReporter diagnostics, string partName)
    {
        string? text = reader.GetAttribute("state");
        switch (text)
        {
            case null:
            case "visible":
                return WorkbookSheetState.Visible;
            case "hidden":
                return WorkbookSheetState.Hidden;
            case "veryHidden":
                return WorkbookSheetState.VeryHidden;
            default:
                Invalid(diagnostics, partName, reader, SheetPath, "state");
                return WorkbookSheetState.Visible;
        }
    }

    private static void ReadDefinedNames(XmlReader reader, WorkbookPartData data, DiagnosticsReporter diagnostics, string partName)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!AtEnd(reader, depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.NamespaceURI != MainNamespace || reader.LocalName != "definedName")
            {
                reader.Skip();
                continue;
            }

            string? name = reader.GetAttribute("name");
            string? localText = reader.GetAttribute("localSheetId");
            bool hidden = ReadBoolean(reader, "hidden", false, diagnostics, partName, DefinedNamePath);
            bool macro = ReadBoolean(reader, "function", false, diagnostics, partName, DefinedNamePath)
                | ReadBoolean(reader, "xlm", false, diagnostics, partName, DefinedNamePath);
            bool valid = true;
            int? local = null;
            if (string.IsNullOrEmpty(name))
            {
                Invalid(diagnostics, partName, reader, DefinedNamePath, "name");
                valid = false;
            }

            if (localText is not null)
            {
                if (int.TryParse(localText, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
                {
                    local = parsed;
                }
                else
                {
                    Invalid(diagnostics, partName, reader, DefinedNamePath, "localSheetId");
                    valid = false;
                }
            }

            string formula = ReadText(reader);
            if (valid)
            {
                data.DefinedNames.Add(new RawDefinedName(name!, formula, local, hidden, macro));
            }
        }

        reader.Read();
    }

    // Reads the character content of the current element, skips child elements and consumes the end tag.
    private static string ReadText(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return string.Empty;
        }

        int depth = reader.Depth;
        var text = new StringBuilder();
        reader.Read();
        while (!AtEnd(reader, depth))
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    text.Append(reader.Value);
                    reader.Read();
                    break;
                case XmlNodeType.Element:
                    reader.Skip();
                    break;
                default:
                    reader.Read();
                    break;
            }
        }

        reader.Read();
        return text.ToString();
    }

    // True at the end tag of the element that was entered at this depth, or at the end of the input.
    private static bool AtEnd(XmlReader reader, int depth)
    {
        return reader.EOF || (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth);
    }

    // xsd:boolean: true, false, 1 and 0.
    private static bool ReadBoolean(XmlReader reader, string attribute, bool defaultValue, DiagnosticsReporter diagnostics, string partName, string path)
    {
        string? text = reader.GetAttribute(attribute);
        switch (text)
        {
            case null:
                return defaultValue;
            case "1":
            case "true":
                return true;
            case "0":
            case "false":
                return false;
            default:
                Invalid(diagnostics, partName, reader, path, attribute);
                return defaultValue;
        }
    }

    private static void Invalid(DiagnosticsReporter diagnostics, string partName, XmlReader reader, string path, string attribute)
    {
        var info = reader as IXmlLineInfo;
        bool hasLine = info is not null && info.HasLineInfo();
        var location = new DiagnosticLocation(
            PartName: partName,
            Line: hasLine ? info!.LineNumber : null,
            Column: hasLine ? info!.LinePosition : null,
            XmlPath: path + "/@" + attribute);
        diagnostics.Report(DiagnosticDescriptors.InvalidChartValue, location, deduplicationKey: path + "/@" + attribute);
    }
}
