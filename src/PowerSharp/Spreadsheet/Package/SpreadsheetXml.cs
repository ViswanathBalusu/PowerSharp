// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// The small pieces that the readers of SpreadsheetML parts share (spec 16 section 5.13): forward-only element handling, the character content
/// of an element with <c>xml:space</c> honoured, the <c>_xHHHH_</c> escapes of <c>ST_Xstring</c>, and the report of an attribute value that cannot be read.
/// </summary>
internal static class SpreadsheetXml
{
    /// <summary>The Transitional namespace of SpreadsheetML main (<c>x:</c>).</summary>
    internal const string Main = WorkbookPartReader.MainNamespace;

    /// <summary>Opens the reader of a part of a workbook: safe, with the Strict namespaces as Transitional ones, and scanned at once when the part is small enough.</summary>
    /// <param name="stream">The content of the part, which the caller disposes.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="part">The part.</param>
    /// <returns>The reader.</returns>
    internal static XmlReader Open(Stream stream, OperationScope scope, OpcPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, part.Name.Value, new SafeXmlReaderResources(), part.Length));
    }

    /// <summary>True at the end tag of the element that was entered at this depth, or at the end of the input.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="depth">The depth of the element that was entered.</param>
    /// <returns><see langword="true"/> at its end tag or at the end of the input.</returns>
    internal static bool AtEnd(XmlReader reader, int depth)
    {
        return reader.EOF || (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth);
    }

    /// <summary>
    /// Reads the character content of the current element, skipping child elements, and consumes the end tag. White space counts only where
    /// <c>xml:space="preserve"</c> says so (SR-CHM-125); the <c>_xHHHH_</c> escapes are not decoded.
    /// </summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <returns>The text.</returns>
    internal static string ReadText(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return string.Empty;
        }

        int depth = reader.Depth;
        StringBuilder? text = null;
        string? single = null;
        reader.Read();
        while (!AtEnd(reader, depth))
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.SignificantWhitespace:
                    if (single is null && text is null)
                    {
                        single = reader.Value;
                    }
                    else
                    {
                        text ??= new StringBuilder(single);
                        text.Append(reader.Value);
                    }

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
        return text?.ToString() ?? single ?? string.Empty;
    }

    /// <summary>Decodes the <c>_xHHHH_</c> escapes of <c>ST_Xstring</c>: four hexadecimal digits between <c>_x</c> and <c>_</c> stand for one UTF-16 code unit. Other text is left as it is.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The decoded text; <paramref name="text"/> itself when it holds no escape.</returns>
    internal static string DecodeEscapes(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.Contains("_x", StringComparison.Ordinal))
        {
            return text;
        }

        StringBuilder? builder = null;
        int start = 0;
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] == '_' && IsEscape(text, i))
            {
                builder ??= new StringBuilder(text.Length);
                builder.Append(text, start, i - start);
                builder.Append((char)int.Parse(text.AsSpan(i + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                i += 7;
                start = i;
                continue;
            }

            i++;
        }

        if (builder is null)
        {
            return text;
        }

        builder.Append(text, start, text.Length - start);
        return builder.ToString();
    }

    /// <summary>Reads a Boolean attribute (<c>xsd:boolean</c>: <c>true</c>, <c>false</c>, <c>1</c> and <c>0</c>); anything else is reported with PS1602 and gives the default.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="defaultValue">The value when the attribute is missing or invalid.</param>
    /// <param name="diagnostics">The reporter.</param>
    /// <param name="partName">The part name, for the location.</param>
    /// <param name="path">The XML path of the element, for the location.</param>
    /// <returns>The value.</returns>
    internal static bool ReadBoolean(XmlReader reader, string attribute, bool defaultValue, DiagnosticsReporter diagnostics, string partName, string path)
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

    /// <summary>Reports an attribute value that cannot be read with PS1602, once per path and attribute.</summary>
    /// <param name="diagnostics">The reporter.</param>
    /// <param name="partName">The part name, for the location.</param>
    /// <param name="reader">The reader, on the element, for the line and column.</param>
    /// <param name="path">The XML path of the element.</param>
    /// <param name="attribute">The attribute name.</param>
    internal static void Invalid(DiagnosticsReporter diagnostics, string partName, XmlReader reader, string path, string attribute)
    {
        diagnostics.Report(
            DiagnosticDescriptors.InvalidChartValue,
            LocationOf(partName, reader, path + "/@" + attribute),
            deduplicationKey: partName + path + "/@" + attribute);
    }

    /// <summary>Reports damage or a value that contradicts its type with PS1607, once per worksheet part and <paramref name="kind"/>.</summary>
    /// <param name="diagnostics">The reporter.</param>
    /// <param name="partName">The part name, for the location.</param>
    /// <param name="reader">The reader, for the line and column, or <see langword="null"/>.</param>
    /// <param name="path">The XML path of the offending element.</param>
    /// <param name="kind">Tells the reports of one part apart for de-duplication.</param>
    internal static void Corrupt(DiagnosticsReporter diagnostics, string partName, XmlReader? reader, string path, string kind)
    {
        diagnostics.Report(
            DiagnosticDescriptors.WorkbookMissingOrCorrupt,
            reader is null ? new DiagnosticLocation(PartName: partName, XmlPath: path) : LocationOf(partName, reader, path),
            deduplicationKey: partName + "#" + kind);
    }

    private static DiagnosticLocation LocationOf(string partName, XmlReader reader, string path)
    {
        var info = reader as IXmlLineInfo;
        bool hasLine = info is not null && info.HasLineInfo();
        return new DiagnosticLocation(
            PartName: partName,
            Line: hasLine ? info!.LineNumber : null,
            Column: hasLine ? info!.LinePosition : null,
            XmlPath: path);
    }

    private static bool IsEscape(string text, int i)
    {
        // The escape is _xHHHH_: seven characters, so index i + 6 is the last and must exist.
        if (i + 7 > text.Length || text[i + 1] != 'x' || text[i + 6] != '_')
        {
            return false;
        }

        for (int k = i + 2; k < i + 6; k++)
        {
            if (!char.IsAsciiHexDigit(text[k]))
            {
                return false;
            }
        }

        return true;
    }
}
