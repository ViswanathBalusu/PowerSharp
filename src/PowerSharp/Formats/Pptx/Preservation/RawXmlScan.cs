// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// Answers from the text itself what a reader over a small fragment would, for the usual fragments: opening an XML reader costs many times what the few
/// characters of a fragment do. The text must come from <see cref="Packaging.Mce.MceXmlReader.ReadRawElement(out PowerSharp.Packaging.Mce.MceScope)"/>, which writes well-formed XML with one space
/// before an attribute, double quotes around values and escaped markup in them. A method that cannot answer says so, and the caller opens a reader.
/// </summary>
internal static class RawXmlScan
{
    private const string Declaration = "xmlns";

    /// <summary>Gets the name of the root element.</summary>
    /// <param name="xml">The raw XML of an element.</param>
    /// <param name="namespaceUri">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="prefix">The prefix, empty for none.</param>
    /// <returns><see langword="false"/> when a reader has to tell.</returns>
    internal static bool TryGetRootName(string xml, [NotNullWhen(true)] out string? namespaceUri, [NotNullWhen(true)] out string? localName, [NotNullWhen(true)] out string? prefix)
    {
        (namespaceUri, localName, prefix) = (null, null, null);
        ReadOnlySpan<char> rest = xml;
        if (!TryReadTag(ref rest, out ReadOnlySpan<char> name, out ReadOnlySpan<char> attributes))
        {
            return false;
        }

        int colon = name.IndexOf(':');
        ReadOnlySpan<char> before = colon < 0 ? default : name[..colon];
        while (TryReadAttribute(ref attributes, out ReadOnlySpan<char> attribute, out ReadOnlySpan<char> value))
        {
            if (Declares(attribute, before))
            {
                if (value.IsEmpty || value.Contains('&'))
                {
                    return false;
                }

                (namespaceUri, localName, prefix) = (value.ToString(), name[(colon + 1)..].ToString(), before.ToString());
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns whether every namespace that the text declares passes a test, which every name in it then does too.</summary>
    /// <param name="xml">The raw XML of an element.</param>
    /// <param name="test">The test.</param>
    /// <returns><see langword="false"/> when one does not pass or a reader has to tell.</returns>
    internal static bool DeclaresOnly(string xml, Func<string, bool> test)
    {
        ReadOnlySpan<char> rest = xml;
        string? last = null;
        for (int at = rest.IndexOf(Declaration, StringComparison.Ordinal); at >= 0; at = rest.IndexOf(Declaration, StringComparison.Ordinal))
        {
            // The same letters in text or in a value only make the answer more careful.
            rest = rest[(at + Declaration.Length)..];
            int open = rest.IndexOf('"');
            int length = open < 0 ? -1 : rest[(open + 1)..].IndexOf('"');
            if (length < 0)
            {
                return false;
            }

            ReadOnlySpan<char> value = rest.Slice(open + 1, length);
            if (last is null || !value.SequenceEqual(last))
            {
                last = value.ToString();
                if (value.Contains('&') || !test(last))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets an attribute without a namespace of the first child of the root, when that child has the given name.</summary>
    /// <param name="xml">The raw XML of an element.</param>
    /// <param name="namespaceUri">The namespace of the child.</param>
    /// <param name="childName">The local name of the child.</param>
    /// <param name="attributeName">The name of the attribute.</param>
    /// <param name="number">The value, a number of digits only.</param>
    /// <returns><see langword="false"/> when a reader has to tell.</returns>
    internal static bool TryGetFirstChildNumber(string xml, string namespaceUri, string childName, string attributeName, out uint number)
    {
        number = 0;
        ReadOnlySpan<char> rest = xml;
        if (!TryReadTag(ref rest, out _, out ReadOnlySpan<char> rootAttributes)
            || !TryReadTag(ref rest, out ReadOnlySpan<char> name, out ReadOnlySpan<char> attributes))
        {
            return false;
        }

        int colon = name.IndexOf(':');
        ReadOnlySpan<char> prefix = colon < 0 ? default : name[..colon];
        if (!name[(colon + 1)..].SequenceEqual(childName))
        {
            return false;
        }

        bool inNamespace = IsDeclaredAs(rootAttributes, prefix, namespaceUri) ?? false;
        inNamespace = IsDeclaredAs(attributes, prefix, namespaceUri) ?? inNamespace;
        while (inNamespace && TryReadAttribute(ref attributes, out ReadOnlySpan<char> attribute, out ReadOnlySpan<char> value))
        {
            if (attribute.SequenceEqual(attributeName))
            {
                return uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number);
            }
        }

        return false;
    }

    /// <summary>Tells whether XML in UTF-8 is plain: ASCII, with namespace declarations on its root element only.</summary>
    /// <param name="xml">The element as the raw reader wrote it.</param>
    /// <param name="startTag">The start tag of the root, which says everything about the names in the XML.</param>
    /// <returns><see langword="true"/> when it is. The bytes and the characters of the XML have the same places then.</returns>
    internal static bool TryGetPlainStartTag(ReadOnlySpan<byte> xml, [NotNullWhen(true)] out string? startTag)
    {
        startTag = null;
        int close = xml.IndexOf((byte)'>');
        if (close < 0 || !Ascii.IsValid(xml) || xml[close..].IndexOf("xmlns"u8) >= 0)
        {
            return false;
        }

        startTag = Encoding.ASCII.GetString(xml[..(close + 1)]);
        return true;
    }

    private static bool? IsDeclaredAs(ReadOnlySpan<char> attributes, ReadOnlySpan<char> prefix, string namespaceUri)
    {
        while (TryReadAttribute(ref attributes, out ReadOnlySpan<char> attribute, out ReadOnlySpan<char> value))
        {
            if (Declares(attribute, prefix))
            {
                return value.SequenceEqual(namespaceUri);
            }
        }

        return null;
    }

    private static bool Declares(ReadOnlySpan<char> attribute, ReadOnlySpan<char> prefix)
    {
        return attribute.StartsWith(Declaration, StringComparison.Ordinal)
            && (prefix.IsEmpty
                ? attribute.Length == Declaration.Length
                : attribute.Length == Declaration.Length + 1 + prefix.Length && attribute[Declaration.Length] == ':' && attribute.EndsWith(prefix, StringComparison.Ordinal));
    }

    // Reads a start tag that the text begins with, and leaves the text after it.
    private static bool TryReadTag(ref ReadOnlySpan<char> rest, out ReadOnlySpan<char> name, out ReadOnlySpan<char> attributes)
    {
        name = default;
        attributes = default;
        int close = rest.IndexOf('>');
        if (close < 2 || rest[0] != '<' || rest[1] is '!' or '?' or '/')
        {
            return false;
        }

        ReadOnlySpan<char> tag = rest[1..close];
        int end = tag.IndexOfAny(' ', '/');
        name = end < 0 ? tag : tag[..end];
        attributes = end < 0 ? default : tag[end..];
        rest = rest[(close + 1)..];
        return !name.IsEmpty;
    }

    // Reads the next attribute of a start tag; false at the end and at anything unusual.
    private static bool TryReadAttribute(ref ReadOnlySpan<char> attributes, out ReadOnlySpan<char> name, out ReadOnlySpan<char> value)
    {
        name = default;
        value = default;
        int equals = attributes.IndexOf('=');
        if (equals < 2 || attributes[0] != ' ' || equals + 1 >= attributes.Length || attributes[equals + 1] != '"')
        {
            return false;
        }

        ReadOnlySpan<char> after = attributes[(equals + 2)..];
        int length = after.IndexOf('"');
        if (length < 0)
        {
            return false;
        }

        name = attributes[1..equals];
        value = after[..length];
        attributes = after[(length + 1)..];
        return true;
    }
}
