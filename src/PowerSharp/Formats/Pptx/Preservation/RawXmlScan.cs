// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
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
    private const string XmlPrefix = "xml";
    private const string MceNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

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

    /// <summary>Gets the number in the attribute <c>id</c> of every element with a local name.</summary>
    /// <param name="xml">The raw XML of an element.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="ids">Receives the numbers, in the order of the text; an element without one is passed over.</param>
    /// <returns><see langword="false"/> when a reader has to tell; nothing was added then.</returns>
    internal static bool TryGetIds(string xml, string localName, List<uint> ids)
    {
        // Characters that look like a tag and are none stand only in comments, CDATA sections and processing instructions.
        ReadOnlySpan<char> text = xml;
        if (text.IndexOf("<!", StringComparison.Ordinal) >= 0 || text.IndexOf("<?", StringComparison.Ordinal) >= 0)
        {
            return false;
        }

        int before = ids.Count;
        for (int at = text.IndexOf(localName, StringComparison.Ordinal); at >= 0; at = text.IndexOf(localName, StringComparison.Ordinal))
        {
            int open = text[..at].LastIndexOf('<');
            ReadOnlySpan<char> tag = open < 0 ? default : text[open..];
            text = text[(at + localName.Length)..];
            if (!TryReadTag(ref tag, out ReadOnlySpan<char> name, out ReadOnlySpan<char> attributes) || !name[(name.IndexOf(':') + 1)..].SequenceEqual(localName))
            {
                continue;
            }

            while (TryReadAttribute(ref attributes, out ReadOnlySpan<char> attribute, out ReadOnlySpan<char> value))
            {
                if (attribute is not "id")
                {
                    continue;
                }

                if (value.Contains('&'))
                {
                    ids.RemoveRange(before, ids.Count - before);
                    return false;
                }

                if (uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint id))
                {
                    ids.Add(id);
                }
            }

            if (attributes.Trim() is not ("" or "/"))
            {
                ids.RemoveRange(before, ids.Count - before);
                return false;
            }
        }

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

    /// <summary>
    /// Finds the names that the text of an element uses, without a reader: the bindings of the prefixes of its elements and attributes in the order of their first use, and the
    /// prefixes that its first start tag declares. A save and the hash of a page ask this for each payload, and an equation is a long one.
    /// </summary>
    /// <param name="xml">The text.</param>
    /// <param name="outer">The declarations that are in scope around the text.</param>
    /// <param name="names">Receives the bindings; the prefix is empty for the default namespace, and the namespace is empty for a name in none.</param>
    /// <param name="declared">Receives the declared prefixes.</param>
    /// <param name="required">Receives the prefixes that the choices of markup compatibility require.</param>
    /// <returns><see langword="false"/> when the text is anything but elements, plain attributes and characters, or is not well-formed; a reader has to be asked then.</returns>
    internal static bool TryGetNames(string xml, IReadOnlyList<PreservedNamespace> outer, List<PreservedNamespace> names, List<string> declared, List<string> required)
    {
        var scopes = new NameScopes(outer, names, declared, required);
        int at = 0;
        bool found = false;
        while (true)
        {
            int open = xml.AsSpan(at).IndexOf('<');
            ReadOnlySpan<char> text = open < 0 ? xml.AsSpan(at) : xml.AsSpan(at, open);
            if (!IsPlainText(text) || (scopes.Depth == 0 && !text.Trim(" \t\r\n").IsEmpty))
            {
                return false;
            }

            if (open < 0)
            {
                return found && scopes.Depth == 0;
            }

            at += open + 1;
            found = true;
            if (at < xml.Length && xml[at] == '/')
            {
                int close = xml.AsSpan(at).IndexOf('>');
                if (close < 0 || !scopes.TryClose(xml.AsSpan(at + 1, close - 1).TrimEnd(" \t\r\n")))
                {
                    return false;
                }

                at += close + 1;
            }
            else if (!scopes.TryOpen(xml, ref at))
            {
                return false;
            }
        }
    }

    private static bool IsPlainText(ReadOnlySpan<char> text)
    {
        return text.IndexOf("]]>", StringComparison.Ordinal) < 0 && HasKnownReferences(text);
    }

    private static bool HasKnownReferences(ReadOnlySpan<char> text)
    {
        for (int at = text.IndexOf('&'); at >= 0; at = text.IndexOf('&'))
        {
            text = text[(at + 1)..];
            if (!text.StartsWith("amp;", StringComparison.Ordinal)
                && !text.StartsWith("lt;", StringComparison.Ordinal)
                && !text.StartsWith("gt;", StringComparison.Ordinal)
                && !text.StartsWith("quot;", StringComparison.Ordinal)
                && !text.StartsWith("apos;", StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // The open elements of a text and the declarations in scope.
    private sealed class NameScopes(IReadOnlyList<PreservedNamespace> outer, List<PreservedNamespace> names, List<string> declared, List<string> required)
    {
        private static readonly SearchValues<char> s_nameCharacters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-.");

        private readonly List<Binding> _bindings = CreateBindings(outer);
        private readonly List<(int Start, int Length, int Bindings)> _open = [];
        private readonly List<(int Start, int Length, int Value, int ValueLength)> _attributes = [];
        private string _xml = string.Empty;
        private bool _isFirstRead;

        public int Depth => _open.Count;

        public bool TryClose(ReadOnlySpan<char> name)
        {
            if (_open.Count == 0)
            {
                return false;
            }

            (int start, int length, int bindings) = _open[^1];
            _open.RemoveAt(_open.Count - 1);
            _bindings.RemoveRange(bindings, _bindings.Count - bindings);
            return name.SequenceEqual(_xml.AsSpan(start, length));
        }

        // Reads a start tag from the character after its bracket.
        public bool TryOpen(string xml, ref int at)
        {
            _xml = xml;
            int start = at;
            if (!TryReadName(ref at))
            {
                return false;
            }

            int length = at - start;
            int before = _bindings.Count;
            _attributes.Clear();
            bool isEmpty;
            while (true)
            {
                int space = at;
                while (at < xml.Length && xml[at] is ' ' or '\t' or '\r' or '\n')
                {
                    at++;
                }

                if (at >= xml.Length)
                {
                    return false;
                }

                if (xml[at] is '>' or '/')
                {
                    isEmpty = xml[at] == '/';
                    at += isEmpty ? 2 : 1;
                    if (at > xml.Length || xml[at - 1] != '>')
                    {
                        return false;
                    }

                    break;
                }

                if (space == at || !TryReadAttribute(ref at))
                {
                    return false;
                }
            }

            if (!TryUse(xml.AsSpan(start, length), isAttribute: false, out bool isCompatibility))
            {
                return false;
            }

            bool isChoice = isCompatibility && LocalName(xml.AsSpan(start, length)) is "Choice";
            foreach ((int attribute, int size, int value, int valueLength) in _attributes)
            {
                // The values of the attributes of markup compatibility name prefixes by rules of their own.
                ReadOnlySpan<char> name = xml.AsSpan(attribute, size);
                if (!TryUse(name, isAttribute: true, out isCompatibility) || isCompatibility)
                {
                    return false;
                }

                if (isChoice && name is "Requires")
                {
                    required.AddRange(xml.Substring(value, valueLength).Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
                }
            }

            _isFirstRead = true;
            if (isEmpty)
            {
                _bindings.RemoveRange(before, _bindings.Count - before);
            }
            else
            {
                _open.Add((start, length, before));
            }

            return true;
        }

        private static List<Binding> CreateBindings(IReadOnlyList<PreservedNamespace> outer)
        {
            var bindings = new List<Binding>(outer.Count + 1) { new(string.Empty, string.Empty) };
            for (int i = 0; i < outer.Count; i++)
            {
                if (outer[i].Prefix is not (XmlPrefix or Declaration) && outer[i].NamespaceUri.Length != 0)
                {
                    bindings.Add(new Binding(outer[i].Prefix, outer[i].NamespaceUri));
                }
            }

            return bindings;
        }

        // A name with at most one colon, of ASCII letters, digits and the marks that a name may have.
        private bool TryReadName(ref int at)
        {
            return TryReadPart(ref at) && (at >= _xml.Length || _xml[at] != ':' || (++at > 0 && TryReadPart(ref at)));
        }

        private bool TryReadPart(ref int at)
        {
            int length = _xml.AsSpan(at).IndexOfAnyExcept(s_nameCharacters);
            if (length <= 0 || !(char.IsAsciiLetter(_xml[at]) || _xml[at] == '_'))
            {
                return false;
            }

            at += length;
            return true;
        }

        private bool TryReadAttribute(ref int at)
        {
            int start = at;
            if (!TryReadName(ref at) || at + 1 >= _xml.Length || _xml[at] != '=' || _xml[at + 1] is not ('"' or '\''))
            {
                return false;
            }

            ReadOnlySpan<char> name = _xml.AsSpan(start, at - start);
            char quote = _xml[at + 1];
            int length = _xml.AsSpan(at + 2).IndexOf(quote);
            if (length < 0)
            {
                return false;
            }

            ReadOnlySpan<char> value = _xml.AsSpan(at + 2, length);
            if (value.Contains('<') || !HasKnownReferences(value) || IsRepeated(name))
            {
                return false;
            }

            at += length + 3;
            _attributes.Add((start, name.Length, at - length - 1, length));
            if (!name.StartsWith(Declaration, StringComparison.Ordinal))
            {
                return true;
            }

            if (name.Length > Declaration.Length && name[Declaration.Length] != ':')
            {
                return true;
            }

            _attributes.RemoveAt(_attributes.Count - 1);
            ReadOnlySpan<char> prefix = name.Length == Declaration.Length ? default : name[(Declaration.Length + 1)..];
            if (value.IndexOfAny("&\t\r\n") >= 0 || (value.IsEmpty && !prefix.IsEmpty) || prefix is XmlPrefix or Declaration || value.StartsWith("http://www.w3.org/", StringComparison.Ordinal))
            {
                return false;
            }

            // Two declarations of a prefix in a tag are an error that a reader names.
            Binding? known = Find(prefix);
            var binding = new Binding(known?.Prefix ?? prefix.ToString(), known is not null && value.SequenceEqual(known.NamespaceUri) ? known.NamespaceUri : value.ToString());
            _bindings.Add(binding);
            if (!_isFirstRead)
            {
                if (declared.Contains(binding.Prefix))
                {
                    return false;
                }

                declared.Add(binding.Prefix);
            }

            return true;
        }

        // The same name twice, or the same local name behind two prefixes, which may be one namespace.
        private bool IsRepeated(ReadOnlySpan<char> name)
        {
            foreach ((int start, int length, _, _) in _attributes)
            {
                if (LocalName(_xml.AsSpan(start, length)).SequenceEqual(LocalName(name)))
                {
                    return true;
                }
            }

            return false;
        }

        private static ReadOnlySpan<char> LocalName(ReadOnlySpan<char> name)
        {
            return name[(name.IndexOf(':') + 1)..];
        }

        private bool TryUse(ReadOnlySpan<char> name, bool isAttribute, out bool isCompatibility)
        {
            isCompatibility = false;
            int colon = name.IndexOf(':');
            if (colon < 0 && isAttribute)
            {
                return true;
            }

            if (Find(colon < 0 ? default : name[..colon]) is not { } binding)
            {
                return false;
            }

            isCompatibility = string.Equals(binding.NamespaceUri, MceNamespace, StringComparison.Ordinal);
            if (!binding.IsUsed)
            {
                binding.IsUsed = true;
                names.Add(new PreservedNamespace(binding.Prefix, binding.NamespaceUri));
            }

            return true;
        }

        private Binding? Find(ReadOnlySpan<char> prefix)
        {
            for (int i = _bindings.Count - 1; i >= 0; i--)
            {
                if (prefix.SequenceEqual(_bindings[i].Prefix))
                {
                    return _bindings[i];
                }
            }

            return null;
        }
    }

    private sealed class Binding(string prefix, string namespaceUri)
    {
        public string Prefix { get; } = prefix;

        public string NamespaceUri { get; } = namespaceUri;

        public bool IsUsed { get; set; }
    }
}
