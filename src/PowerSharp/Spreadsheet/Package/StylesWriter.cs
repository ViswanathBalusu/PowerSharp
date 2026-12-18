// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Writes the styles part of a new workbook (<c>x:styleSheet</c>, spec 16 section 5.13.7, SR-CHM-126): the minimal style sheet of the template of
/// section 5.13.11 plus one <c>x:xf</c> for each number format that the cells use.
/// </summary>
/// <remarks>
/// <para>
/// <b>Style indexes.</b> <c>x:cellXfs</c> holds <c>xf</c> 0 (<c>General</c>) and then one entry per number format in the order in which
/// <see cref="GetStyleIndex"/> met it, so the indexes depend only on the order of the calls: the package writer walks the worksheets in workbook
/// order, then rows, then columns (FR-CHM-282). A format that was met before keeps its index.
/// </para>
/// <para>
/// <b>Number-format IDs.</b> A code that equals one of the culture-independent built-in codes (IDs 1 to 4, 9 to 13, 45, 46, 48 and 49, whose codes
/// are the same in every culture; <c>General</c> is ID 0 and is <c>xf</c> 0) is written with that ID and no <c>x:numFmt</c>. Every other code is a
/// custom format: it gets the ID 164 for the first one, 165 for the next, and so on, and an <c>x:numFmt</c> with the code verbatim. The culture
/// codes of IDs 5 to 8, 14, 22 and 41 to 44 and the fixed codes of the other built-in IDs are custom here, because the code that the model holds
/// for them depends on <see cref="ChartWorkbookOptions.FormatCulture"/> and the file must not (SR-CHM-126, FR-CHM-282).
/// </para>
/// <para>
/// The writer is not safe for concurrent use. The text is UTF-8 with the declaration of every OOXML part and nothing that depends on the culture.
/// </para>
/// </remarks>
internal sealed class StylesWriter
{
    /// <summary>The ID of the first custom number format (ECMA-376-1:2016 section 18.8.30).</summary>
    internal const int FirstCustomId = 164;

    /// <summary>The IDs of the built-in formats whose code is the same in every culture and that a new workbook writes by ID (SR-CHM-126).</summary>
    private static readonly int[] s_cultureIndependentIds = [1, 2, 3, 4, 9, 10, 11, 12, 13, 45, 46, 48, 49];

    private static readonly Dictionary<string, int> s_builtInIds = BuildBuiltInIds();

    private readonly Dictionary<string, int> _styleIndexes = new(StringComparer.Ordinal);
    private readonly List<int> _formatIds = [];
    private readonly List<string> _customCodes = [];

    /// <summary>Gets the number of entries of <c>x:cellXfs</c>, <c>xf</c> 0 included.</summary>
    internal int CellFormatCount => _formatIds.Count + 1;

    /// <summary>Gets the custom number-format codes in the order of their IDs: the first has ID 164.</summary>
    internal IReadOnlyList<string> CustomCodes => _customCodes;

    /// <summary>
    /// Gets the <c>x:cellXfs</c> index of a cell with a number format, adding an entry when the format is new (SR-CHM-126).
    /// </summary>
    /// <param name="numberFormatCode">The code of the cell, or <see langword="null"/> for <c>General</c>.</param>
    /// <returns>0 for <c>General</c>; otherwise the index of the entry of the code, 1 for the first code that was asked for.</returns>
    internal int GetStyleIndex(string? numberFormatCode)
    {
        if (numberFormatCode is null || string.Equals(numberFormatCode, "General", StringComparison.Ordinal))
        {
            return 0;
        }

        if (_styleIndexes.TryGetValue(numberFormatCode, out int known))
        {
            return known;
        }

        int id;
        if (s_builtInIds.TryGetValue(numberFormatCode, out int builtIn))
        {
            id = builtIn;
        }
        else
        {
            id = FirstCustomId + _customCodes.Count;
            _customCodes.Add(numberFormatCode);
        }

        _formatIds.Add(id);
        int index = _formatIds.Count;
        _styleIndexes.Add(numberFormatCode, index);
        return index;
    }

    /// <summary>Finds the built-in ID of a code that is the same in every culture (IDs 1 to 4, 9 to 13, 45, 46, 48 and 49, SR-CHM-126).</summary>
    /// <param name="code">The format code.</param>
    /// <param name="id">The built-in ID.</param>
    /// <returns><see langword="true"/> when the code is one of them.</returns>
    internal static bool TryGetCultureIndependentId(string code, out int id)
    {
        return s_builtInIds.TryGetValue(code, out id);
    }

    /// <summary>Writes the styles part.</summary>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    internal void Write(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        WorkbookPackageWriter.StartRoot(writer, "styleSheet", withRelationships: false);
        if (_customCodes.Count > 0)
        {
            writer.WriteStartElement("numFmts");
            WriteCount(writer, _customCodes.Count);
            for (int i = 0; i < _customCodes.Count; i++)
            {
                writer.WriteStartElement("numFmt");
                writer.WriteAttributeString("numFmtId", Text(FirstCustomId + i));
                writer.WriteAttributeString("formatCode", _customCodes[i]);
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        // One font, Calibri 11 pt family 2 (swiss), which the cells and the Normal style use.
        writer.WriteStartElement("fonts");
        WriteCount(writer, 1);
        writer.WriteStartElement("font");
        WriteValue(writer, "sz", "11");
        WriteValue(writer, "name", "Calibri");
        WriteValue(writer, "family", "2");
        writer.WriteEndElement();
        writer.WriteEndElement();

        // The two fills that Excel reserves: none and gray125.
        writer.WriteStartElement("fills");
        WriteCount(writer, 2);
        WritePatternFill(writer, "none");
        WritePatternFill(writer, "gray125");
        writer.WriteEndElement();

        writer.WriteStartElement("borders");
        WriteCount(writer, 1);
        writer.WriteStartElement("border");
        writer.WriteStartElement("left");
        writer.WriteEndElement();
        writer.WriteStartElement("right");
        writer.WriteEndElement();
        writer.WriteStartElement("top");
        writer.WriteEndElement();
        writer.WriteStartElement("bottom");
        writer.WriteEndElement();
        writer.WriteStartElement("diagonal");
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteStartElement("cellStyleXfs");
        WriteCount(writer, 1);
        writer.WriteStartElement("xf");
        WriteBaseFormat(writer, 0);
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteStartElement("cellXfs");
        WriteCount(writer, CellFormatCount);
        writer.WriteStartElement("xf");
        WriteBaseFormat(writer, 0);
        writer.WriteAttributeString("xfId", "0");
        writer.WriteEndElement();
        foreach (int id in _formatIds)
        {
            writer.WriteStartElement("xf");
            WriteBaseFormat(writer, id);
            writer.WriteAttributeString("xfId", "0");
            writer.WriteAttributeString("applyNumberFormat", "1");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();

        writer.WriteStartElement("cellStyles");
        WriteCount(writer, 1);
        writer.WriteStartElement("cellStyle");
        writer.WriteAttributeString("name", "Normal");
        writer.WriteAttributeString("xfId", "0");
        writer.WriteAttributeString("builtinId", "0");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteEndElement();
        writer.Flush();
    }

    private static void WriteBaseFormat(XmlWriter writer, int numberFormatId)
    {
        writer.WriteAttributeString("numFmtId", Text(numberFormatId));
        writer.WriteAttributeString("fontId", "0");
        writer.WriteAttributeString("fillId", "0");
        writer.WriteAttributeString("borderId", "0");
    }

    private static void WritePatternFill(XmlWriter writer, string pattern)
    {
        writer.WriteStartElement("fill");
        writer.WriteStartElement("patternFill");
        writer.WriteAttributeString("patternType", pattern);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteValue(XmlWriter writer, string element, string value)
    {
        writer.WriteStartElement(element);
        writer.WriteAttributeString("val", value);
        writer.WriteEndElement();
    }

    private static void WriteCount(XmlWriter writer, int count)
    {
        writer.WriteAttributeString("count", Text(count));
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    // The codes of the culture-independent IDs come from the built-in table of the model, whose invariant culture is en-US; they do not change
    // with the culture.
    private static Dictionary<string, int> BuildBuiltInIds()
    {
        var ids = new Dictionary<string, int>(s_cultureIndependentIds.Length, StringComparer.Ordinal);
        foreach (int id in s_cultureIndependentIds)
        {
            ids.Add(BuiltInNumberFormats.GetCode(id, NumberFormatCulture.Invariant)!, id);
        }

        return ids;
    }
}

/// <summary>
/// Edits the styles part of a loaded workbook for the cells whose number format changed (spec 16 SR-CHM-126, section 5.13.7): every existing
/// <c>x:numFmt</c> and <c>x:xf</c> keeps its index, and the new ones are appended in order of first use.
/// </summary>
/// <remarks>
/// <para>
/// <b>Number-format IDs.</b> A code that an <c>x:numFmt</c> of the part has keeps that ID. A new code gets its built-in ID when it is one of the
/// culture-independent codes (<see cref="StylesWriter.TryGetCultureIndependentId"/>); any other gets a custom ID one greater than the largest in use
/// and at least 164, with a new <c>x:numFmt</c>.
/// </para>
/// <para>
/// <b>Cell formats.</b> A cell whose format changes gets an <c>x:cellXfs/x:xf</c> that differs from its previous entry only in <c>numFmtId</c>
/// (and the <c>applyNumberFormat</c> that goes with it): an existing one when there is one, otherwise a copy of the previous entry, with its fonts,
/// fill, border, parent style, alignment, protection and everything else, with the new <c>numFmtId</c> and <c>applyNumberFormat="1"</c>. The editor
/// works on the part as a tree in Transitional namespaces; the caller writes the tree, in Strict form for a Strict workbook.
/// </para>
/// </remarks>
internal sealed class StylesEditor
{
    private readonly XElement _root;
    private readonly WorkbookStyles _styles;
    private readonly Dictionary<(int Base, string? Code), int> _cache = [];
    private readonly Dictionary<int, string?> _addedCodes = [];
    private readonly Dictionary<string, int> _numberFormatIds = new(StringComparer.Ordinal);
    private int _largestCustomId = StylesWriter.FirstCustomId - 1;

    /// <summary>Initializes an editor over a styles part.</summary>
    /// <param name="root">The <c>x:styleSheet</c> element, in Transitional namespaces.</param>
    /// <param name="styles">The number formats that the reader resolved from the same part.</param>
    internal StylesEditor(XElement root, WorkbookStyles styles)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(styles);
        _root = root;
        _styles = styles;
        if (root.Element(Name("numFmts")) is { } formats)
        {
            foreach (XElement format in formats.Elements(Name("numFmt")))
            {
                if (int.TryParse((string?)format.Attribute("numFmtId"), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                {
                    _largestCustomId = Math.Max(_largestCustomId, id);
                    if ((string?)format.Attribute("formatCode") is { } code)
                    {
                        _ = _numberFormatIds.TryAdd(code, id);
                    }
                }
            }
        }
    }

    /// <summary>Gets a value indicating whether the part changed and must be written.</summary>
    internal bool IsChanged { get; private set; }

    /// <summary>Gets the <c>x:styleSheet</c> element.</summary>
    internal XElement Root => _root;

    /// <summary>
    /// Gets the <c>x:cellXfs</c> index for a cell whose previous entry is <paramref name="baseStyle"/> and whose number format is now
    /// <paramref name="code"/>: <paramref name="baseStyle"/> itself when the format did not change.
    /// </summary>
    /// <param name="baseStyle">The index of the previous entry: the cell's <c>s</c>, or the style of its row or column, or 0.</param>
    /// <param name="code">The code of the cell, or <see langword="null"/> for <c>General</c>.</param>
    /// <param name="builtInId">The built-in ID that the model holds for the code, or <see langword="null"/>.</param>
    /// <returns>The index.</returns>
    internal int StyleFor(int baseStyle, string? code, int? builtInId)
    {
        if (string.Equals(code, "General", StringComparison.OrdinalIgnoreCase))
        {
            code = null;
        }

        (string? baseCode, int? baseId) = CodeOf(baseStyle);
        if (string.Equals(baseCode, code, StringComparison.Ordinal) || (code is not null && builtInId is not null && builtInId == baseId))
        {
            return baseStyle;
        }

        if (_cache.TryGetValue((baseStyle, code), out int known))
        {
            return known;
        }

        int numberFormatId = IdFor(code);
        XElement cellFormats = CellFormats();
        List<XElement> entries = [.. cellFormats.Elements(Name("xf"))];
        XElement previous = baseStyle >= 0 && baseStyle < entries.Count ? entries[baseStyle] : new XElement(Name("xf"));
        XElement candidate = new(previous);
        candidate.SetAttributeValue("numFmtId", numberFormatId.ToString(CultureInfo.InvariantCulture));
        candidate.SetAttributeValue("applyNumberFormat", numberFormatId == 0 ? null : "1");

        int index = -1;
        for (int i = 0; i < entries.Count; i++)
        {
            if (SameExceptFormat(entries[i], candidate))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            if (entries.Count > 0)
            {
                entries[^1].AddAfterSelf(candidate);
            }
            else
            {
                cellFormats.AddFirst(candidate);
            }

            index = entries.Count;
            cellFormats.SetAttributeValue("count", (entries.Count + 1).ToString(CultureInfo.InvariantCulture));
            _addedCodes[index] = code;
            IsChanged = true;
        }

        _cache.Add((baseStyle, code), index);
        return index;
    }

    private static XName Name(string localName)
    {
        return XName.Get(localName, SpreadsheetXml.Main);
    }

    // Two entries that are the same once numFmtId and applyNumberFormat are set aside.
    private static bool SameExceptFormat(XElement entry, XElement candidate)
    {
        if ((string?)entry.Attribute("numFmtId") != (string?)candidate.Attribute("numFmtId"))
        {
            return false;
        }

        XElement left = new(entry);
        XElement right = new(candidate);
        foreach (XElement element in new[] { left, right })
        {
            element.SetAttributeValue("applyNumberFormat", null);
        }

        return XNode.DeepEquals(left, right);
    }

    private (string? Code, int? BuiltInId) CodeOf(int styleIndex)
    {
        if (_addedCodes.TryGetValue(styleIndex, out string? added))
        {
            return (added, null);
        }

        if (styleIndex == 0 && !_styles.IsPresent)
        {
            return (null, null);
        }

        ResolvedNumberFormat resolved = _styles.Resolve(styleIndex);
        return (resolved.Code, resolved.BuiltInId);
    }

    private int IdFor(string? code)
    {
        if (code is null)
        {
            return 0;
        }

        if (_numberFormatIds.TryGetValue(code, out int id))
        {
            return id;
        }

        if (StylesWriter.TryGetCultureIndependentId(code, out id))
        {
            return id;
        }

        id = ++_largestCustomId;
        XElement formats = _root.Element(Name("numFmts")) ?? AddFirstChild(new XElement(Name("numFmts"), new XAttribute("count", "0")));
        formats.Add(new XElement(Name("numFmt"), new XAttribute("numFmtId", id.ToString(CultureInfo.InvariantCulture)), new XAttribute("formatCode", code)));
        formats.SetAttributeValue("count", formats.Elements(Name("numFmt")).Count().ToString(CultureInfo.InvariantCulture));
        _numberFormatIds.Add(code, id);
        IsChanged = true;
        return id;
    }

    private XElement CellFormats()
    {
        if (_root.Element(Name("cellXfs")) is { } existing)
        {
            return existing;
        }

        // A style sheet without cell formats gets the list in schema order, after the cell style formats.
        var cellFormats = new XElement(Name("cellXfs"), new XAttribute("count", "0"));
        string[] before = ["numFmts", "fonts", "fills", "borders", "cellStyleXfs"];
        XElement? anchor = _root.Elements().LastOrDefault(element => element.Name.Namespace == SpreadsheetXml.Main && Array.IndexOf(before, element.Name.LocalName) >= 0);
        if (anchor is null)
        {
            _root.AddFirst(cellFormats);
        }
        else
        {
            anchor.AddAfterSelf(cellFormats);
        }

        IsChanged = true;
        return cellFormats;
    }

    private XElement AddFirstChild(XElement child)
    {
        _root.AddFirst(child);
        return child;
    }
}
