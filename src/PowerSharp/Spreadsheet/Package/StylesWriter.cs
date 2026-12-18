// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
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
