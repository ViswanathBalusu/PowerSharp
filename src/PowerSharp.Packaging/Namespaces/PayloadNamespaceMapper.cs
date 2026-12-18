// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Packaging.Namespaces;

/// <summary>
/// Maps the namespaces of content that was preserved as XML text to the conformance class that is written (spec 06 section 6.9, FR-PKG-307): the
/// declarations in the text, and a namespace name that a payload records next to its text, are rewritten between the Strict and the Transitional
/// spelling, and nothing else is touched. It is the counterpart of <see cref="NamespaceMappingWriter"/> for content that is not written through
/// an <see cref="System.Xml.XmlWriter"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Declarations only.</b> A namespace is named once, in an <c>xmlns</c> or <c>xmlns:prefix</c> attribute, and every element and attribute name
/// of the text follows its declaration, so rewriting the declarations rewrites the names. Everything else is copied character for character:
/// prefixes, element and attribute names, attribute values (an <c>a:graphicData@uri</c> or a relationship type that merely contains a URI stays
/// as it is), text, CDATA sections, comments and processing instructions, and the white space inside tags. A value that is rewritten is
/// compared after its character and entity references are resolved and replaced by the plain URI. A text with no declaration to rewrite comes back
/// as the same string instance.
/// </para>
/// <para>
/// <b>Both directions.</b> With <see cref="ConformanceClass.Strict"/> the Transitional URIs of the table of spec 06 section 6.9 become their Strict
/// counterparts, with <see cref="ConformanceClass.Transitional"/> the Strict URIs become Transitional ones. A payload keeps the namespace URIs that
/// it was read with (<see cref="OoxmlNamespaces"/> maps by exact match, so a URI that is not in the table is never changed, which holds for the
/// Office extension namespaces and the OPC and markup-compatibility namespaces): written in the class of the package it came from, the text goes out as
/// it was read, because that class's URIs map to themselves; written in the other class, it is mapped.
/// </para>
/// <para>
/// <b>Damaged text.</b> The text of a payload comes from an XML reader and is well-formed. When it is not, for example when it is cut off in the
/// middle of a tag, the scan stops there and the rest of the text is copied unchanged; the method never reads past the end of the text and never throws
/// for its content.
/// </para>
/// </remarks>
public static class PayloadNamespaceMapper
{
    private const string TransitionalNamespaceStart = "http://schemas.openxmlformats.org/";
    private const string XmlnsName = "xmlns";
    private const string XmlnsPrefixedStart = "xmlns:";
    private const int MaxScalarValue = 0x10FFFF;

    /// <summary>Maps a namespace name that a payload records, such as the namespace of its root element or of a declaration it needs.</summary>
    /// <param name="namespaceUri">The namespace name.</param>
    /// <param name="target">The conformance class that is written.</param>
    /// <returns>The name in the spelling of <paramref name="target"/>, or <paramref name="namespaceUri"/> itself (the same instance) when it is not in the table of spec 06 section 6.9.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    public static string MapNamespaceUri(string namespaceUri, ConformanceClass target)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        RequireDefined(target);
        return target == ConformanceClass.Strict ? OoxmlNamespaces.ToStrict(namespaceUri) : OoxmlNamespaces.ToTransitional(namespaceUri);
    }

    /// <summary>Rewrites the namespace declarations of the XML text of a preserved element, wrapper start tag or <c>mc:AlternateContent</c> block.</summary>
    /// <param name="xml">The text of the payload, as the reader delivered it; an attribute payload holds a value, not XML, and is not given to this method.</param>
    /// <param name="target">The conformance class that is written.</param>
    /// <returns>The text with the declarations in the spelling of <paramref name="target"/>, or <paramref name="xml"/> itself (the same instance) when none changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    public static string MapXml(string xml, ConformanceClass target)
    {
        ArgumentNullException.ThrowIfNull(xml);
        RequireDefined(target);
        var state = new Scan(xml, target);
        int position = 0;
        while (position < xml.Length)
        {
            int open = xml.IndexOf('<', position);
            if (open < 0)
            {
                break;
            }

            position = SkipMarkup(xml, open, ref state);
        }

        return state.Finish();
    }

    private static void RequireDefined(ConformanceClass target)
    {
        if (!Enum.IsDefined(target))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "The value is not a member of ConformanceClass.");
        }
    }

    // From the '<' at the start index: skips a comment, CDATA section, processing instruction, declaration or end tag, or scans a start tag
    // for declarations. Returns the index where the search for the next '<' goes on, which is always after the start index.
    private static int SkipMarkup(string xml, int start, ref Scan state)
    {
        if (StartsWith(xml, start, "<!--"))
        {
            return SkipPast(xml, start + 4, "-->");
        }

        if (StartsWith(xml, start, "<![CDATA["))
        {
            return SkipPast(xml, start + 9, "]]>");
        }

        if (StartsWith(xml, start, "<?"))
        {
            return SkipPast(xml, start + 2, "?>");
        }

        if (StartsWith(xml, start, "<!") || StartsWith(xml, start, "</"))
        {
            int close = xml.IndexOf('>', start + 2);
            return close < 0 ? xml.Length : close + 1;
        }

        return ScanStartTag(xml, start + 1, ref state);
    }

    // Reads the attributes of a start tag from just after the '<'. Returns the index after the tag, or where a malformed tag stopped.
    private static int ScanStartTag(string xml, int position, ref Scan state)
    {
        while (position < xml.Length && !IsSpace(xml[position]) && xml[position] is not ('/' or '>'))
        {
            position++;
        }

        while (true)
        {
            position = SkipSpace(xml, position);
            if (position >= xml.Length)
            {
                return xml.Length;
            }

            char c = xml[position];
            if (c == '>')
            {
                return position + 1;
            }

            if (c == '/')
            {
                position++;
                continue;
            }

            int nameStart = position;
            while (position < xml.Length && !IsSpace(xml[position]) && xml[position] is not ('=' or '>' or '/'))
            {
                position++;
            }

            int nameEnd = position;
            position = SkipSpace(xml, position);
            if (nameEnd == nameStart || position >= xml.Length || xml[position] != '=')
            {
                // Not an attribute: the tag is damaged, so the scan goes on at the next markup.
                return Math.Max(position, nameStart + 1);
            }

            position = SkipSpace(xml, position + 1);
            if (position >= xml.Length || xml[position] is not ('"' or '\''))
            {
                return Math.Max(position, nameStart + 1);
            }

            int valueStart = position + 1;
            int valueEnd = xml.IndexOf(xml[position], valueStart);
            if (valueEnd < 0)
            {
                return xml.Length;
            }

            if (IsDeclaration(xml.AsSpan(nameStart, nameEnd - nameStart)))
            {
                state.Map(valueStart, valueEnd);
            }

            position = valueEnd + 1;
        }
    }

    private static bool IsDeclaration(ReadOnlySpan<char> name)
    {
        return name.SequenceEqual(XmlnsName) || name.StartsWith(XmlnsPrefixedStart, StringComparison.Ordinal);
    }

    private static bool StartsWith(string text, int index, string value)
    {
        return text.AsSpan(index).StartsWith(value, StringComparison.Ordinal);
    }

    private static int SkipPast(string text, int from, string terminator)
    {
        int end = text.IndexOf(terminator, from, StringComparison.Ordinal);
        return end < 0 ? text.Length : end + terminator.Length;
    }

    private static int SkipSpace(string text, int position)
    {
        while (position < text.Length && IsSpace(text[position]))
        {
            position++;
        }

        return position;
    }

    private static bool IsSpace(char c)
    {
        return c is ' ' or '\t' or '\r' or '\n';
    }

    // The value of a declaration with its character and entity references resolved; false when a reference is not one XML defines or does not
    // name a character, in which case the value is not a URI of the table.
    private static bool TryResolveReferences(ReadOnlySpan<char> raw, out string value)
    {
        var builder = new StringBuilder(raw.Length);
        int i = 0;
        while (i < raw.Length)
        {
            char c = raw[i];
            if (c != '&')
            {
                _ = builder.Append(c);
                i++;
                continue;
            }

            int semicolon = raw[i..].IndexOf(';');
            if (semicolon < 2 || !TryResolveReference(raw.Slice(i + 1, semicolon - 1), builder))
            {
                value = string.Empty;
                return false;
            }

            i += semicolon + 1;
        }

        value = builder.ToString();
        return true;
    }

    private static bool TryResolveReference(ReadOnlySpan<char> reference, StringBuilder builder)
    {
        if (reference[0] != '#')
        {
            char? predefined = reference switch
            {
                "amp" => '&',
                "lt" => '<',
                "gt" => '>',
                "quot" => '"',
                "apos" => '\'',
                _ => null,
            };
            if (predefined is null)
            {
                return false;
            }

            _ = builder.Append(predefined.Value);
            return true;
        }

        bool hex = reference.Length > 1 && reference[1] == 'x';
        ReadOnlySpan<char> digits = reference[(hex ? 2 : 1)..];
        if (digits.IsEmpty || digits.Length > 8
            || !int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int scalar)
            || scalar is < 0 or > MaxScalarValue || (scalar is >= 0xD800 and <= 0xDFFF))
        {
            return false;
        }

        _ = builder.Append(char.ConvertFromUtf32(scalar));
        return true;
    }

    // The text being mapped, and the copy of it that is built from the first declaration that changes.
    private struct Scan
    {
        private readonly string _xml;
        private readonly ConformanceClass _target;
        private StringBuilder? _output;
        private int _copied;

        public Scan(string xml, ConformanceClass target)
        {
            _xml = xml;
            _target = target;
        }

        // The value between the quotes of a declaration, at [start, end).
        public void Map(int start, int end)
        {
            ReadOnlySpan<char> raw = _xml.AsSpan(start, end - start);
            if (raw.IsEmpty)
            {
                return;
            }

            // Only a URI that starts like the other class's namespaces can be mapped, so the others are not resolved or copied.
            string resolved;
            if (raw.Contains('&'))
            {
                if (!TryResolveReferences(raw, out resolved))
                {
                    return;
                }
            }
            else
            {
                string startOfOtherClass = _target == ConformanceClass.Strict ? TransitionalNamespaceStart : OoxmlNamespaces.StrictNamespacePrefix;
                if (!raw.StartsWith(startOfOtherClass, StringComparison.Ordinal))
                {
                    return;
                }

                resolved = raw.ToString();
            }

            string mapped = _target == ConformanceClass.Strict ? OoxmlNamespaces.ToStrict(resolved) : OoxmlNamespaces.ToTransitional(resolved);
            if (string.Equals(mapped, resolved, StringComparison.Ordinal))
            {
                return;
            }

            _output ??= new StringBuilder(_xml.Length + 16);
            _ = _output.Append(_xml, _copied, start - _copied).Append(mapped);
            _copied = end;
        }

        public string Finish()
        {
            if (_output is null)
            {
                return _xml;
            }

            return _output.Append(_xml, _copied, _xml.Length - _copied).ToString();
        }
    }
}
