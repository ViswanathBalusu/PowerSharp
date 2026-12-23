// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>
/// Reads the properties of an XMP packet that an import uses (ISO 32000-2 section 14.3.2, ISO 16684-1, spec 31 FR-IMP-107) with the safe XML reader
/// (FR-IMP-502): no document type declaration, no entity, nothing fetched.
/// </summary>
internal static class XmpReader
{
    private const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private const string Dc = "http://purl.org/dc/elements/1.1/";
    private const string Pdf = "http://ns.adobe.com/pdf/1.3/";
    private const string Xmp = "http://ns.adobe.com/xap/1.0/";
    private const string Separator = "; ";

    private static readonly string[] s_dates =
    [
        "yyyy", "yyyy-MM", "yyyy-MM-dd", "yyyy-MM-ddTHH:mmK", "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mm:ss.FFFFFFFK",
    ];

    /// <summary>Reads a packet.</summary>
    /// <param name="packet">The bytes of the metadata stream.</param>
    /// <param name="cancellationToken">The token of the import.</param>
    /// <param name="result">The properties that the packet has; the others are <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when the packet is not well-formed, declares a document type or exceeds a limit of the XML reader.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static bool TryRead(ReadOnlyMemory<byte> packet, CancellationToken cancellationToken, out PdfDocumentInfo result)
    {
        // Metadata never fails an import, so its problems do not go to the diagnostics of the operation; the caller reports one.
        using var scope = new OperationScope(ResourceLimits.Server with { MaxDuration = null }, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: cancellationToken);
        var values = new Dictionary<(string Space, string Name), string>();
        try
        {
            using var input = new MemoryStream(Trim(packet).ToArray(), writable: false);
            using XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope);
            Read(reader, values);
        }
        catch (Exception exception) when (exception is XmlException or ResourceLimitExceededException or CorruptDocumentException)
        {
            result = PdfDocumentInfo.Empty;
            return false;
        }

        result = new PdfDocumentInfo(
            Value(values, Dc, "title"),
            Value(values, Dc, "creator"),
            Value(values, Dc, "description"),
            Value(values, Pdf, "Keywords"),
            Value(values, Xmp, "CreatorTool"),
            Value(values, Pdf, "Producer"),
            Date(values, "CreateDate"),
            Date(values, "ModifyDate"));
        return true;
    }

    /// <summary>Reads a date of XMP, which is a profile of ISO 8601. Missing parts are the first of their range, and a missing offset is universal time.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The date, or <see langword="null"/> when the text is not one.</returns>
    public static DateTimeOffset? ParseDate(string? text)
    {
        return text is not null && DateTimeOffset.TryParseExact(text.Trim(), s_dates, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset date)
            ? date
            : null;
    }

    // Some writers pad the packet with NUL, or put white space before the XML declaration, which no XML reader accepts.
    private static ReadOnlyMemory<byte> Trim(ReadOnlyMemory<byte> packet)
    {
        ReadOnlySpan<byte> bytes = packet.Span;
        bool wide = bytes.Length >= 2 && (bytes[0] is 0 or 0xFE or 0xFF || bytes[1] == 0);
        return wide ? packet : packet.Trim(" \t\r\n\0"u8);
    }

    private static string? Value(Dictionary<(string Space, string Name), string> values, string space, string name)
    {
        return values.GetValueOrDefault((space, name));
    }

    private static DateTimeOffset? Date(Dictionary<(string Space, string Name), string> values, string name)
    {
        return ParseDate(Value(values, Xmp, name));
    }

    private static bool IsWanted(string space, string name)
    {
        return (space, name) is (Dc, "title" or "creator" or "description") or (Pdf, "Keywords" or "Producer") or (Xmp, "CreatorTool" or "CreateDate" or "ModifyDate");
    }

    private static void Read(XmlReader reader, Dictionary<(string Space, string Name), string> values)
    {
        // The properties are attributes or children of the descriptions, which are the children of rdf:RDF.
        int description = -1;
        bool more = reader.Read();
        while (more)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                more = reader.Read();
                continue;
            }

            if (reader.NamespaceURI == Rdf && reader.LocalName == "RDF")
            {
                description = reader.Depth + 1;
            }
            else if (reader.Depth == description)
            {
                ReadAttributes(reader, values);
            }
            else if (description >= 0 && reader.Depth == description + 1 && IsWanted(reader.NamespaceURI, reader.LocalName))
            {
                (string, string) key = (reader.NamespaceURI, reader.LocalName);
                Keep(values, key, ReadProperty(reader));
            }

            more = reader.Read();
        }
    }

    private static void ReadAttributes(XmlReader reader, Dictionary<(string Space, string Name), string> values)
    {
        while (reader.MoveToNextAttribute())
        {
            if (IsWanted(reader.NamespaceURI, reader.LocalName))
            {
                Keep(values, (reader.NamespaceURI, reader.LocalName), reader.Value);
            }
        }

        _ = reader.MoveToElement();
    }

    private static void Keep(Dictionary<(string Space, string Name), string> values, (string Space, string Name) key, string value)
    {
        value = value.Trim();
        if (value.Length > 0)
        {
            _ = values.TryAdd(key, value);
        }
    }

    // The text of a property: its own, the default of an alternative (or its first item), or the items of a list. The reader ends at the end of the element.
    private static string ReadProperty(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        int depth = reader.Depth;
        bool alternative = false;
        bool isDefault = false;
        int itemDepth = -1;
        var own = new StringBuilder();
        var item = new StringBuilder();
        var items = new StringBuilder();
        string? chosen = null;
        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when reader.NamespaceURI == Rdf && reader.LocalName == "Alt":
                    alternative = true;
                    break;

                case XmlNodeType.Element when reader.NamespaceURI == Rdf && reader.LocalName == "li" && itemDepth < 0 && !reader.IsEmptyElement:
                    itemDepth = reader.Depth;
                    isDefault = reader.GetAttribute("xml:lang") == "x-default";
                    _ = item.Clear();
                    break;

                case XmlNodeType.EndElement when reader.Depth == itemDepth:
                    itemDepth = -1;
                    string text = item.ToString().Trim();
                    if (alternative)
                    {
                        chosen = isDefault ? text : chosen ?? text;
                    }
                    else if (text.Length > 0)
                    {
                        _ = items.Append(items.Length > 0 ? Separator : string.Empty).Append(text);
                    }

                    break;

                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace:
                    _ = (itemDepth < 0 ? own : item).Append(reader.Value);
                    break;

                default:
                    break;
            }
        }

        return chosen ?? (items.Length > 0 ? items : own).ToString();
    }
}
