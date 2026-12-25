// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>The number format that a style index of <c>x:cellXfs</c> resolves to (spec 16 FR-CHM-274).</summary>
/// <param name="Code">The format code as the styles part wrote it, also when it does not parse; <see langword="null"/> for <c>General</c>, which is also what an unresolved ID gives.</param>
/// <param name="BuiltInId">The <c>numFmtId</c> when it is below 164 (a <c>x:numFmt</c> of the part overrides the built-in code of such an ID); <see langword="null"/> for a custom ID and for <c>General</c>.</param>
internal readonly record struct ResolvedNumberFormat(string? Code, int? BuiltInId);

/// <summary>
/// What a workbook keeps of its styles part (<c>x:styleSheet</c>, spec 16 section 5.13.7): the number-format ID of every cell format, the number
/// formats that the part defines, and the indexed colors. Fonts, fills, borders and the rest stay in the package for the writer to copy.
/// </summary>
/// <remarks>
/// <para>
/// A workbook without a styles part, and one whose part is damaged, has no cell formats: every cell is <c>General</c> and nothing is reported for
/// a cell whose style index names a format that is not there (the damaged part itself is reported once, PS1607). When the part is read, a style
/// index beyond <c>x:cellXfs</c> and a number-format ID that resolves to nothing are reported with PS1614 and format as <c>General</c>; so is a
/// code that does not parse, whose text is kept (FR-CHM-274). Each problem is reported once.
/// </para>
/// </remarks>
internal sealed class WorkbookStyles
{
    /// <summary>The ID from which the IDs of custom number formats are taken (ECMA-376-1:2016 section 18.8.30).</summary>
    private const int FirstCustomId = 164;

    private readonly int[] _cellFormatIds;
    private readonly Dictionary<int, string> _numberFormats;
    private readonly NumberFormatCulture _culture;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly string? _partName;
    private readonly Dictionary<int, ResolvedNumberFormat> _resolved = [];

    internal WorkbookStyles(
        int[] cellFormatIds,
        Dictionary<int, string> numberFormats,
        Rgb24[]? indexedColors,
        NumberFormatCulture culture,
        DiagnosticsReporter diagnostics,
        string? partName)
    {
        _cellFormatIds = cellFormatIds;
        _numberFormats = numberFormats;
        IndexedColors = indexedColors;
        _culture = culture;
        _diagnostics = diagnostics;
        _partName = partName;
    }

    /// <summary>
    /// Gets the <c>x:colors/x:indexedColors</c> of the workbook from index 0, which replace the default indexed-color table for number-format
    /// colors (<see cref="NumberFormatColor.GetRgb"/>), or <see langword="null"/> when the workbook has none.
    /// </summary>
    internal IReadOnlyList<Rgb24>? IndexedColors { get; }

    /// <summary>Gets the number of entries of <c>x:cellXfs</c>.</summary>
    internal int CellFormatCount => _cellFormatIds.Length;

    /// <summary>Gets a value that tells whether the workbook has a styles part that was read.</summary>
    internal bool IsPresent => _partName is not null;

    /// <summary>Gets the styles of a workbook that has no readable styles part.</summary>
    /// <param name="culture">The culture of the workbook.</param>
    /// <param name="diagnostics">The reporter.</param>
    /// <returns>The styles.</returns>
    internal static WorkbookStyles None(NumberFormatCulture culture, DiagnosticsReporter diagnostics)
    {
        return new WorkbookStyles([], [], null, culture, diagnostics, null);
    }

    /// <summary>
    /// Resolves a style index to its number format: <c>x:cellXfs/x:xf@numFmtId</c>, whatever <c>applyNumberFormat</c> says, to the
    /// <c>x:numFmt</c> of the part or else to the built-in table for the culture of the workbook (FR-CHM-274).
    /// </summary>
    /// <param name="styleIndex">The style index, an index into <c>x:cellXfs</c>.</param>
    /// <returns>The format; <c>General</c> (no code) when nothing resolves, with PS1614 reported once per problem.</returns>
    internal ResolvedNumberFormat Resolve(int styleIndex)
    {
        if (!IsPresent)
        {
            return default;
        }

        if (styleIndex < 0 || styleIndex >= _cellFormatIds.Length)
        {
            Report("/x:styleSheet/x:cellXfs", "xf-index");
            return default;
        }

        if (_resolved.TryGetValue(styleIndex, out ResolvedNumberFormat known))
        {
            return known;
        }

        ResolvedNumberFormat result = ResolveId(_cellFormatIds[styleIndex]);
        _resolved.Add(styleIndex, result);
        return result;
    }

    private ResolvedNumberFormat ResolveId(int id)
    {
        int? builtIn = id < FirstCustomId ? id : null;
        if (!_numberFormats.TryGetValue(id, out string? code))
        {
            code = id < FirstCustomId ? BuiltInNumberFormats.GetCode(id, _culture) : null;
            if (code is null)
            {
                Report("/x:styleSheet/x:cellXfs/x:xf/@numFmtId", "id-" + id.ToString(CultureInfo.InvariantCulture));
                return default;
            }
        }

        var parsed = NumberFormatCode.Parse(code);
        if (parsed.Errors.Count > 0)
        {
            Report("/x:styleSheet/x:numFmts/x:numFmt/@formatCode", "code-" + id.ToString(CultureInfo.InvariantCulture));
            return new ResolvedNumberFormat(code, builtIn);
        }

        // General, spelled in any case or empty, is the format of a cell that has none.
        return parsed.IsGeneral ? default : new ResolvedNumberFormat(code, builtIn);
    }

    private void Report(string path, string key)
    {
        _diagnostics.Report(
            DiagnosticDescriptors.InvalidNumberFormat,
            new DiagnosticLocation(PartName: _partName, XmlPath: path),
            deduplicationKey: _partName + "#" + key);
    }
}

/// <summary>
/// Reads the styles part of a workbook (<c>x:styleSheet</c>, ECMA-376-1:2016 section 18.8) with a forward-only reader for what the model uses
/// (spec 16 FR-CHM-274, section 5.13.7): <c>x:numFmts</c>, the <c>numFmtId</c> of each <c>x:cellXfs/x:xf</c> and <c>x:colors/x:indexedColors</c>.
/// Everything else is preserved by the writer from the original part. The part is read when a cell with a style is first loaded.
/// </summary>
/// <remarks>
/// <para>
/// <c>x:xf@applyNumberFormat</c> is ignored: Excel applies <c>numFmtId</c> whether the flag is 0 or 1. A <c>numFmtId</c> or <c>formatCode</c>
/// that cannot be read is reported with PS1602 and the entry is left out (an <c>xf</c> without a readable <c>numFmtId</c> has ID 0); a
/// <c>x:rgbColor</c> that cannot be read keeps the entry of the default table at its index. A part that is not well-formed or has the wrong
/// root is reported with PS1607 and the workbook has no styles. The number of entries is bounded by the XML limits of the operation.
/// </para>
/// </remarks>
internal static class StylesReader
{
    private const string RootPath = "/x:styleSheet";
    private const string NumFmtPath = "/x:styleSheet/x:numFmts/x:numFmt";
    private const string XfPath = "/x:styleSheet/x:cellXfs/x:xf";
    private const string RgbPath = "/x:styleSheet/x:colors/x:indexedColors/x:rgbColor";

    /// <summary>Finds and reads the styles part of a workbook.</summary>
    /// <param name="source">The package of the workbook.</param>
    /// <returns>The styles; the styles of a workbook without cell formats when there is no part or it is damaged (PS1607).</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The part is longer than the XML limit.</exception>
    internal static WorkbookStyles Load(WorkbookPackageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        OpcPart? part = source.FindWorkbookRelatedPart(OoxmlNamespaces.TransitionalRelationshipTypePrefix + "styles");
        if (part is null)
        {
            return WorkbookStyles.None(source.FormatCulture, source.Scope.Diagnostics);
        }

        string partName = part.Name.Value;
        try
        {
            using Stream stream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, partName));
            WorkbookStyles? styles = Read(reader, source.Scope.Diagnostics, partName, source.FormatCulture, source.StyleLimit);
            if (styles is not null)
            {
                return styles;
            }
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            // Reported below.
        }

        SpreadsheetXml.Corrupt(source.Scope.Diagnostics, partName, null, RootPath, "styles");
        return WorkbookStyles.None(source.FormatCulture, source.Scope.Diagnostics);
    }

    /// <summary>Reads the styles part.</summary>
    /// <param name="reader">The reader, positioned before the first node and presenting Transitional namespaces.</param>
    /// <param name="diagnostics">The reporter.</param>
    /// <param name="partName">The part name, for the location of reports.</param>
    /// <param name="culture">The culture whose built-in number formats the styles resolve to.</param>
    /// <param name="limit">The most cell formats, or <see langword="null"/> for no limit.</param>
    /// <returns>The styles, or <see langword="null"/> when the root element is not <c>x:styleSheet</c>.</returns>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    internal static WorkbookStyles? Read(XmlReader reader, DiagnosticsReporter diagnostics, string partName, NumberFormatCulture culture, ImportLimit? limit = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentNullException.ThrowIfNull(culture);
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "styleSheet" || reader.NamespaceURI != SpreadsheetXml.Main)
        {
            return null;
        }

        var numberFormats = new Dictionary<int, string>();
        var cellFormatIds = new List<int>();
        Rgb24[]? indexedColors = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            reader.Read();
            while (!SpreadsheetXml.AtEnd(reader, depth))
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                    continue;
                }

                if (reader.NamespaceURI != SpreadsheetXml.Main)
                {
                    reader.Skip();
                    continue;
                }

                switch (reader.LocalName)
                {
                    case "numFmts":
                        ForEachChild(reader, "numFmt", () => ReadNumberFormat(reader, numberFormats, diagnostics, partName));
                        break;
                    case "cellXfs":
                        ForEachChild(reader, "xf", () =>
                        {
                            cellFormatIds.Add(ReadCellFormatId(reader, diagnostics, partName));
                            if (limit is { } most && cellFormatIds.Count > most.Value)
                            {
                                diagnostics.ThrowLimitExceeded(most.Id, most.Value, cellFormatIds.Count, new DiagnosticLocation(PartName: partName));
                            }
                        });
                        break;
                    case "colors":
                        indexedColors = ReadColors(reader, diagnostics, partName) ?? indexedColors;
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }
        }

        return new WorkbookStyles([.. cellFormatIds], numberFormats, indexedColors, culture, diagnostics, partName);
    }

    private static void ReadNumberFormat(XmlReader reader, Dictionary<int, string> numberFormats, DiagnosticsReporter diagnostics, string partName)
    {
        string? idText = reader.GetAttribute("numFmtId");
        string? code = reader.GetAttribute("formatCode");
        if (idText is null || !int.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
        {
            SpreadsheetXml.Invalid(diagnostics, partName, reader, NumFmtPath, "numFmtId");
            return;
        }

        if (code is null)
        {
            SpreadsheetXml.Invalid(diagnostics, partName, reader, NumFmtPath, "formatCode");
            return;
        }

        // A second definition of an ID replaces the first.
        numberFormats[id] = code;
    }

    private static int ReadCellFormatId(XmlReader reader, DiagnosticsReporter diagnostics, string partName)
    {
        string? text = reader.GetAttribute("numFmtId");
        if (text is null)
        {
            return 0;
        }

        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
        {
            return id;
        }

        SpreadsheetXml.Invalid(diagnostics, partName, reader, XfPath, "numFmtId");
        return 0;
    }

    // The x:indexedColors of x:colors; null when the element has none.
    private static Rgb24[]? ReadColors(XmlReader reader, DiagnosticsReporter diagnostics, string partName)
    {
        Rgb24[]? colors = null;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return null;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "indexedColors")
            {
                var list = new List<Rgb24>();
                ForEachChild(reader, "rgbColor", () => list.Add(ReadRgbColor(reader, list.Count, diagnostics, partName)));
                colors = list.Count > 0 ? [.. list] : colors;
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
        return colors;
    }

    // ARGB as eight hexadecimal digits (ST_UnsignedIntHex); the alpha is dropped. Six digits are read as RGB.
    private static Rgb24 ReadRgbColor(XmlReader reader, int index, DiagnosticsReporter diagnostics, string partName)
    {
        if (TryParseRgb(reader.GetAttribute("rgb"), out Rgb24 color))
        {
            return color;
        }

        SpreadsheetXml.Invalid(diagnostics, partName, reader, RgbPath, "rgb");

        // The index keeps the color that the default table has there; an entry beyond the table is black.
        return index < 64 ? NumberFormatColor.DefaultIndexedColor(index) : default;
    }

    private static bool TryParseRgb(string? text, out Rgb24 color)
    {
        color = default;
        if (text is null || (text.Length != 6 && text.Length != 8))
        {
            return false;
        }

        // The two digits of the alpha channel must be hexadecimal too.
        for (int i = 0; i < text.Length - 6; i++)
        {
            if (!char.IsAsciiHexDigit(text[i]))
            {
                return false;
            }
        }

        return Rgb24.TryParseHex(text.AsSpan(text.Length - 6), out color);
    }

    // Calls the action on every child with the given name in the main namespace, which consumes the child itself or is skipped after the
    // action, and skips the other children. The end tag of the parent is consumed.
    private static void ForEachChild(XmlReader reader, string localName, Action action)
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
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == localName)
            {
                action();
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
