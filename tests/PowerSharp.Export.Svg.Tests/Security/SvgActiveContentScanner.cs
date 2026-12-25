// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace PowerSharp.Export.Svg.Tests.Security;

/// <summary>
/// Reads a finished SVG document the way a browser would and reports what must never be in an exported document (spec 29 section 8, TR-SVG-005): script, foreign content, entities,
/// <c>javascript:</c> and other script URLs, event attributes, and anything that makes the text not well-formed XML. It parses with the DTD prohibited, so a document type declaration is a
/// finding in itself. It shares no code with the exporter and can be pointed at the output of any export.
/// </summary>
/// <remarks>
/// Free text (the values of <c>aria-label</c> and <c>data-*</c> attributes, and the text of <c>title</c> and <c>desc</c>) may hold anything, because it is inert once it is escaped; what
/// stays checked there is that it is escaped, which the parse proves: markup in it would have become an element or an attribute, which the other checks find.
/// </remarks>
internal static partial class SvgActiveContentScanner
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    // The 19 event attributes of FR-SVG-088: the only on* names that an opted-in export may hold.
    private static readonly HashSet<string> s_events = new(StringComparer.Ordinal)
    {
        "onfocusin", "onfocusout", "onactivate", "onclick", "onmousedown", "onmouseup", "onmouseover", "onmousemove", "onmouseout", "onload",
        "onunload", "onabort", "onerror", "onresize", "onscroll", "onzoom", "onbegin", "onend", "onrepeat",
    };

    private static readonly HashSet<string> s_forbiddenElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "foreignObject", "iframe", "embed", "object", "handler", "listener",
    };

    private static readonly string[] s_rawMarkers = ["<script", "<foreignobject", "<!doctype", "<!entity", "<!element", "<!attlist"];

    // The references that XML defines without a declaration: anything else is a use of an entity.
    [GeneratedRegex(@"&(?!(?:amp|lt|gt|quot|apos);|#[0-9]+;|#x[0-9A-Fa-f]+;)")]
    private static partial Regex EntityReference();

    [GeneratedRegex(@"&#(?:x([0-9A-Fa-f]+)|([0-9]+));?")]
    private static partial Regex NumericReference();

    /// <summary>Scans a document.</summary>
    /// <param name="svg">The text of the document.</param>
    /// <param name="allowEvents"><see langword="true"/> for an opt-in fixture, which may hold the 19 event attributes.</param>
    /// <returns>One line per finding; empty for a document without active content.</returns>
    public static IReadOnlyList<string> Scan(string svg, bool allowEvents)
    {
        var findings = new List<string>();
        foreach (string marker in s_rawMarkers)
        {
            if (svg.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add("raw markup " + marker);
            }
        }

        if (EntityReference().IsMatch(svg))
        {
            findings.Add("a reference to an entity that XML does not predefine");
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = false };
        try
        {
            using var reader = XmlReader.Create(new StringReader(svg), settings);
            // FR-SVG-064: the style sheet of embedded fonts is a CDATA section; no other element may hold one.
            string element = string.Empty;
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        element = reader.LocalName;
                        CheckElement(reader, allowEvents, findings);
                        break;
                    case XmlNodeType.ProcessingInstruction:
                        findings.Add("processing instruction " + reader.Name);
                        break;
                    case XmlNodeType.CDATA:
                        CheckStyleSheet(element, reader.Value, findings);
                        break;
                    case XmlNodeType.EntityReference:
                        findings.Add("entity reference " + reader.Name);
                        break;
                    default:
                        break;
                }
            }
        }
        catch (XmlException exception)
        {
            findings.Add("not well-formed or not allowed: " + exception.Message);
        }

        return findings;
    }

    private static void CheckStyleSheet(string element, string value, List<string> findings)
    {
        string css = Normalize(value);
        if (element != "style" || css.Contains("javascript:", StringComparison.Ordinal) || css.Contains("vbscript:", StringComparison.Ordinal) || css.Contains("expression(", StringComparison.Ordinal)
            || css.Contains("@import", StringComparison.Ordinal))
        {
            findings.Add("CDATA section in " + element);
        }
    }

    private static void CheckElement(XmlReader reader, bool allowEvents, List<string> findings)
    {
        string name = reader.LocalName;
        if (reader.NamespaceURI != SvgNamespace)
        {
            findings.Add("element " + name + " outside the SVG namespace (" + reader.NamespaceURI + ")");
        }

        if (s_forbiddenElements.Contains(name))
        {
            findings.Add("element " + name);
        }

        bool link = name == "a";
        while (reader.MoveToNextAttribute())
        {
            string local = reader.LocalName;
            string value = reader.Value;
            if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/")
            {
                continue;
            }

            if (reader.NamespaceURI is not ("" or XlinkNamespace or XmlNamespace))
            {
                findings.Add("attribute " + reader.Name + " of a foreign namespace");
            }

            if (local.StartsWith("on", StringComparison.OrdinalIgnoreCase) && !(allowEvents && s_events.Contains(local)))
            {
                findings.Add("event attribute " + reader.Name + " on " + name);
            }

            // Free text and the code of an opt-in handler are inert or the author's own; every other value is read as a browser reads it.
            if (local is "aria-label" or "lang" || local.StartsWith("data-", StringComparison.Ordinal) || local.StartsWith("on", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string plain = Normalize(value);
            string decoded = Normalize(DecodeNumericReferences(value));
            bool isUrl = local is "href" or "src" or "action" or "formaction" or "to" or "from" or "by" or "values";
            foreach (string candidate in new[] { plain, decoded })
            {
                // A URL has a scheme; any other value must not hold a script URL at all (url(javascript:...) in a style or a presentation attribute).
                bool script = isUrl
                    ? candidate.StartsWith("javascript:", StringComparison.Ordinal) || candidate.StartsWith("vbscript:", StringComparison.Ordinal)
                    : candidate.Contains("javascript:", StringComparison.Ordinal) || candidate.Contains("vbscript:", StringComparison.Ordinal) || candidate.Contains("expression(", StringComparison.Ordinal);
                if (script)
                {
                    findings.Add("script URL in " + reader.Name + " of " + name);
                    break;
                }

                if (isUrl && candidate.StartsWith("data:", StringComparison.Ordinal) && (link || !IsRasterDataUri(candidate)))
                {
                    findings.Add("data URL in " + reader.Name + " of " + name);
                    break;
                }
            }
        }

        _ = reader.MoveToElement();
    }

    // The URL as a browser reads it before it looks for the scheme: ignorable characters out, letters lower case.
    private static string Normalize(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            if (c <= ' ' || (c >= '\u007F' && c <= '\u009F') || char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
            {
                continue;
            }

            _ = text.Append(char.ToLowerInvariant(c));
        }

        return text.ToString();
    }

    // A second level of decoding, for a consumer that decodes an attribute value once more.
    private static string DecodeNumericReferences(string value)
    {
        return NumericReference().Replace(value, static match =>
        {
            int number = match.Groups[1].Success
                ? int.Parse(match.Groups[1].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
                : int.Parse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture);
            return number is > 0 and <= 0x10FFFF && number is not (>= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32(number) : string.Empty;
        });
    }

    // An image that cannot hold script: the raster types, which SVG pictures are rendered to; svg+xml is a document and html is a page.
    private static bool IsRasterDataUri(string normalized)
    {
        return normalized.StartsWith("data:image/png", StringComparison.Ordinal)
            || normalized.StartsWith("data:image/jpeg", StringComparison.Ordinal)
            || normalized.StartsWith("data:image/gif", StringComparison.Ordinal)
            || normalized.StartsWith("data:image/webp", StringComparison.Ordinal)
            || normalized.StartsWith("data:image/avif", StringComparison.Ordinal);
    }
}
