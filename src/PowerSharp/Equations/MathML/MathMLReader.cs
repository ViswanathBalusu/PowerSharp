// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Equations;

/// <summary>The named characters of the W3C entity set, the only names besides those of XML that MathML input may use (FR-MTH-232).</summary>
internal static partial class MathMLEntities
{
    public static bool TryGet(string name, out string value)
    {
        int index = Array.BinarySearch(s_names, name, StringComparer.Ordinal);
        value = index >= 0 ? s_values[index] : string.Empty;
        return index >= 0;
    }
}

/// <summary>One element of MathML input.</summary>
internal sealed class MathMLElement(string name)
{
    public string Name { get; } = name;

    public Dictionary<string, string> Attributes { get; } = new(StringComparer.Ordinal);

    public List<MathMLElement> Children { get; } = [];

    /// <summary>Gets the character data of the element, of all its parts.</summary>
    public StringBuilder Text { get; } = new();

    public string? Attribute(string name)
    {
        return Attributes.GetValueOrDefault(name);
    }
}

/// <summary>
/// Reads MathML from untrusted text into a tree (T19.10.01, FR-MTH-144, FR-MTH-232): no DTD, no external entity, no resolver; named
/// characters only from the built-in W3C table; length, depth, attribute and element counts limited; linear in the input.
/// </summary>
internal static class MathMLReader
{
    internal const string Namespace = "http://www.w3.org/1998/Math/MathML";

    private const int MaxEntityNameLength = 64;
    private const int MaxAttributes = 256;
    private static readonly SearchValues<char> s_lineEnds = SearchValues.Create("\t\n\r\u000B\u0085\u2028\u2029");

    public static MathMLElement Read(string mathml, int maxLength, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(mathml);
        if (mathml.Length > maxLength)
        {
            MathParseException.Throw(
                reporter,
                LatexErrorCodes.Limit,
                mathml,
                maxLength,
                0,
                "more than " + maxLength.ToString(CultureInfo.InvariantCulture) + " characters",
                null,
                "the MathML is longer than the limit (Math.MaxMathMLLength)",
                format: "MathML");
        }

        string expanded = ExpandEntities(mathml);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            ConformanceLevel = ConformanceLevel.Document,
            MaxCharactersFromEntities = 0,
        };
        try
        {
            using var text = new StringReader(expanded);
            using var xml = XmlReader.Create(text, settings);
            return ReadTree(xml, mathml, reporter);
        }
        catch (XmlException error)
        {
            MathParseException.Throw(
                reporter,
                MathMLErrorCodes.Invalid,
                expanded,
                OffsetOf(expanded, error.LineNumber, error.LinePosition),
                0,
                "input that is not well-formed XML",
                null,
                error.Message,
                format: "MathML");
            return null!;
        }
    }

    private static MathMLElement ReadTree(XmlReader xml, string input, DiagnosticsReporter? reporter)
    {
        var open = new Stack<MathMLElement>();
        MathMLElement? root = null;
        int elements = 0;
        int skipDepth = -1;
        while (xml.Read())
        {
            if (skipDepth >= 0)
            {
                // Inside an element of another vocabulary.
                if (xml.NodeType == XmlNodeType.EndElement && xml.Depth == skipDepth)
                {
                    skipDepth = -1;
                }

                continue;
            }

            switch (xml.NodeType)
            {
                case XmlNodeType.Element:
                    if (xml.Depth >= ResourceLimits.Server.MaxXmlDepth || ++elements > MathLimits.MaxNodesPerItem || xml.AttributeCount > MaxAttributes)
                    {
                        MathParseException.Throw(
                            reporter,
                            LatexErrorCodes.Limit,
                            input,
                            0,
                            0,
                            "an element over a limit",
                            null,
                            "the MathML is nested too deeply or has too many elements or attributes (Math.MaxNodesPerItem)",
                            format: "MathML");
                    }

                    if (xml.NamespaceURI.Length > 0 && !string.Equals(xml.NamespaceURI, Namespace, StringComparison.Ordinal) && open.Count > 0)
                    {
                        if (!xml.IsEmptyElement)
                        {
                            skipDepth = xml.Depth;
                        }

                        continue;
                    }

                    var element = new MathMLElement(xml.LocalName);
                    bool empty = xml.IsEmptyElement;
                    while (xml.MoveToNextAttribute())
                    {
                        if (xml.NamespaceURI.Length == 0)
                        {
                            element.Attributes[xml.LocalName] = Spaced(xml.Value);
                        }
                    }

                    if (open.Count > 0)
                    {
                        open.Peek().Children.Add(element);
                    }
                    else
                    {
                        root = element;
                    }

                    if (!empty)
                    {
                        open.Push(element);
                    }

                    break;
                case XmlNodeType.EndElement:
                    open.Pop();
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                    if (open.Count > 0)
                    {
                        open.Peek().Text.Append(Spaced(xml.Value));
                    }

                    break;
                default:
                    break;
            }
        }

        if (root is null || root.Name != "math")
        {
            MathParseException.Throw(reporter, MathMLErrorCodes.Invalid, input, 0, 0, "a root that is not math", "a math element", format: "MathML");
        }

        return root!;
    }

    // Line ends, also those given by reference, are white space: a run holds none.
    private static string Spaced(string value)
    {
        if (value.AsSpan().IndexOfAny(s_lineEnds) < 0)
        {
            return value;
        }

        foreach (char c in "\t\n\r\u000B\u0085\u2028\u2029")
        {
            value = value.Replace(c, ' ');
        }

        return value;
    }

    // Replaces named references of the W3C table by numeric ones, outside comments, CDATA sections and processing instructions. A
    // document type declaration is left for the XML reader to refuse.
    internal static string ExpandEntities(string input)
    {
        if (!input.Contains('&', StringComparison.Ordinal))
        {
            return input;
        }

        var output = new StringBuilder(input.Length);
        int copied = 0;
        int i = 0;
        while (i < input.Length)
        {
            char c = input[i];
            if (c == '<')
            {
                string? close = input.AsSpan(i).StartsWith("<!--", StringComparison.Ordinal) ? "-->"
                    : input.AsSpan(i).StartsWith("<![CDATA[", StringComparison.Ordinal) ? "]]>"
                    : input.AsSpan(i).StartsWith("<?", StringComparison.Ordinal) ? "?>"
                    : null;
                if (close is null)
                {
                    i++;
                }
                else
                {
                    int end = input.IndexOf(close, i + 2, StringComparison.Ordinal);
                    i = end < 0 ? input.Length : end + close.Length;
                }

                continue;
            }

            if (c != '&')
            {
                i++;
                continue;
            }

            int stop = i + 1;
            while (stop < input.Length && stop - i <= MaxEntityNameLength && char.IsAsciiLetterOrDigit(input[stop]))
            {
                stop++;
            }

            if (stop < input.Length && input[stop] == ';' && stop > i + 1)
            {
                string name = input[(i + 1)..stop];
                if (name is not ("amp" or "lt" or "gt" or "quot" or "apos") && MathMLEntities.TryGet(name, out string value))
                {
                    output.Append(input, copied, i - copied);
                    foreach (Rune rune in value.EnumerateRunes())
                    {
                        output.Append("&#x").Append(rune.Value.ToString("X", CultureInfo.InvariantCulture)).Append(';');
                    }

                    copied = stop + 1;
                }
            }

            i = stop;
        }

        output.Append(input, copied, input.Length - copied);
        return output.ToString();
    }

    private static int OffsetOf(string text, int line, int column)
    {
        int start = 0;
        for (int i = 1; i < line; i++)
        {
            int next = text.IndexOf('\n', start);
            if (next < 0)
            {
                break;
            }

            start = next + 1;
        }

        return Math.Clamp(start + column - 1, 0, text.Length);
    }
}

internal static class MathMLErrorCodes
{
    internal static readonly DiagnosticCode Invalid = DiagnosticCode.Parse("PSA1903", CultureInfo.InvariantCulture);
}
