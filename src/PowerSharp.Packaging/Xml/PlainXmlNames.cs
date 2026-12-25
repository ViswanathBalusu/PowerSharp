// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Xml;

namespace PowerSharp.Packaging.Xml;

/// <summary>A name of a <see cref="PlainXmlDocument"/> with its namespace.</summary>
internal sealed class PlainXmlName
{
    /// <summary>Initializes a name.</summary>
    /// <param name="prefix">The prefix, empty for none.</param>
    /// <param name="prefixIndex">The number of the prefix.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="qualifiedName">The name as the text has it.</param>
    /// <param name="namespaceUri">The namespace, empty for none.</param>
    /// <param name="isAttribute">Whether the name is that of an attribute.</param>
    /// <param name="isDeclaration">Whether the name is that of a namespace declaration.</param>
    public PlainXmlName(string prefix, int prefixIndex, string localName, string qualifiedName, string namespaceUri, bool isAttribute, bool isDeclaration)
    {
        Prefix = prefix;
        PrefixIndex = prefixIndex;
        LocalName = localName;
        QualifiedName = qualifiedName;
        NamespaceUri = namespaceUri;
        IsAttribute = isAttribute;
        IsDeclaration = isDeclaration;
    }

    public string Prefix { get; }

    /// <summary>Gets the number of the prefix; for a declaration that of the prefix it declares.</summary>
    public int PrefixIndex { get; }

    public string LocalName { get; }

    public string QualifiedName { get; }

    public string NamespaceUri { get; }

    /// <summary>Gets whether the name is that of an attribute. An element with the same name has another one.</summary>
    public bool IsAttribute { get; }

    public bool IsDeclaration { get; }
}

/// <summary>
/// The names that the plain documents of one load have, so that a name that was seen once costs a comparison of its bytes. A scan resolves the prefixes here; a reader of a scanned document only
/// takes names by their numbers, which never change, so that a document can be scanned while others are read. It belongs to one thread, as <see cref="SafeXmlReaderResources"/> does.
/// </summary>
internal sealed class PlainXmlNames
{
    public const string XmlnsUri = "http://www.w3.org/2000/xmlns/";
    public const string XmlUri = "http://www.w3.org/XML/1998/namespace";
    public const string XmlnsPrefix = "xmlns";

    // Beyond these the framework reader does the work, whose table defends itself against names that are made to collide.
    private const int MaxQualified = 2048;
    private const int MaxNames = 8192;
    private const int MaxProbes = 24;
    private const int SlotBits = 12;
    private const int StringSlots = 256;
    private const int MaxSharedLength = 24;

    private const int MaxNamespaces = 64;

    private readonly XmlNameTable _table;
    private Namespace[] _namespaces = [];
    private int _namespaceCount;
    private readonly ushort[] _slots = new ushort[1 << SlotBits];
    private readonly string?[] _strings = new string?[StringSlots];
    private Qualified[] _qualified = new Qualified[64];
    private int _qualifiedCount;
    private Prefix[] _prefixes = new Prefix[8];
    private int _prefixCount;
    private PlainXmlName[] _names = new PlainXmlName[64];
    private int _nameCount;

    // The names for short pieces of XML that are read on their own; every load has the same ones.
    [ThreadStatic]
    private static PlainXmlNames? s_shared;

    public PlainXmlNames(XmlNameTable table)
    {
        _table = table;
        _ = PrefixOf(string.Empty);
    }

    /// <summary>Gets the names that the thread uses for pieces of XML.</summary>
    public static PlainXmlNames Shared => s_shared is { IsCrowded: false } shared ? shared : s_shared = new PlainXmlNames(new NameTable());

    public XmlNameTable Table => _table;

    /// <summary>Gets whether the names of another document may not find room any more, so that it should begin with a new set.</summary>
    public bool IsCrowded => _qualifiedCount > MaxQualified / 2 || _nameCount > MaxNames / 2;

    public int PrefixCount => _prefixCount;

    public int Count => _nameCount;

    public PlainXmlName this[int name] => _names[name];

    public string PrefixText(int prefix)
    {
        return _prefixes[prefix].Text;
    }

    /// <summary>Forgets the declarations of the document before.</summary>
    public void Begin()
    {
        for (int i = 0; i < _prefixCount; i++)
        {
            _prefixes[i].Uri = null;
        }

        _prefixes[0].Uri = string.Empty;
    }

    public string? UriOf(int prefix)
    {
        return _prefixes[prefix].Uri;
    }

    public void Declare(int prefix, string? uri)
    {
        _prefixes[prefix].Uri = uri;
    }

    public string Intern(string text)
    {
        return _table.Add(text);
    }

    /// <summary>Gets the string of a namespace, which is made once: a piece of XML repeats the declarations of its part.</summary>
    /// <param name="value">The value of the declaration.</param>
    /// <param name="uri">The namespace.</param>
    /// <param name="isStrict">Whether it is one of ISO/IEC 29500 Strict.</param>
    /// <returns><see langword="false"/> when the framework reader has to look at the value.</returns>
    public bool TryGetNamespace(ReadOnlySpan<byte> value, out string uri, out bool isStrict)
    {
        for (int i = 0; i < _namespaceCount; i++)
        {
            ref Namespace known = ref _namespaces[i];
            if (known.Bytes.Length == value.Length && value.SequenceEqual(known.Bytes))
            {
                (uri, isStrict) = (known.Uri, known.IsStrict);
                return true;
            }
        }

        (uri, isStrict) = (string.Empty, false);
        if (value.IndexOfAny("&>\"'"u8) >= 0 || !Ascii.IsValid(value))
        {
            return false;
        }

        uri = _table.Add(Encoding.ASCII.GetString(value));
        if (uri is XmlUri or XmlnsUri)
        {
            return false;
        }

        isStrict = !ReferenceEquals(Namespaces.OoxmlNamespaces.ToTransitional(uri), uri);
        if (_namespaceCount < MaxNamespaces)
        {
            if (_namespaceCount == _namespaces.Length)
            {
                Array.Resize(ref _namespaces, Math.Max(16, _namespaceCount * 2));
            }

            _namespaces[_namespaceCount++] = new Namespace(value.ToArray(), uri, isStrict);
        }

        return true;
    }

    /// <summary>Gets the number of a name as the text has it, which is checked to be made of ASCII name characters.</summary>
    /// <param name="text">The characters.</param>
    /// <param name="colon">The place of the colon, or a negative number.</param>
    /// <returns>The number, or a negative number when the framework reader has to do the work.</returns>
    public int Find(ReadOnlySpan<byte> text, int colon)
    {
        ulong key = KeyOf(text);
        uint slot = (uint)((key ^ ((ulong)text.Length << 56)) * 0x9E3779B97F4A7C15UL >> (64 - SlotBits));
        for (int probe = 0; probe < MaxProbes; probe++)
        {
            int index = _slots[slot] - 1;
            if (index < 0)
            {
                return Add(text, colon, key, slot);
            }

            ref Qualified known = ref _qualified[index];
            if (known.Key == key && (text.Length <= 8 ? known.Bytes.Length == text.Length : text.SequenceEqual(known.Bytes)))
            {
                return index;
            }

            slot = (slot + 1) & ((1u << SlotBits) - 1);
        }

        return -1;
    }

    /// <summary>Gets the name that stood behind a name the last time.</summary>
    /// <param name="qualified">The name, or a negative number.</param>
    /// <returns>The number, or a negative number.</returns>
    public int NextAfter(int qualified)
    {
        return qualified < 0 ? -1 : _qualified[qualified].Next - 1;
    }

    /// <summary>Notes which name stands behind a name.</summary>
    public void SetNext(int qualified, int next)
    {
        if (qualified >= 0)
        {
            _qualified[qualified].Next = next + 1;
        }
    }

    public ReadOnlySpan<byte> BytesOf(int qualified)
    {
        return _qualified[qualified].Bytes;
    }

    /// <summary>Tells whether a name declares a namespace, and which prefix.</summary>
    public bool IsDeclaration(int qualified, out int prefix)
    {
        prefix = _qualified[qualified].Declares;
        return prefix >= 0;
    }

    public bool HasPrefix(int qualified)
    {
        return _qualified[qualified].Prefix != 0;
    }

    /// <summary>Gives a name of an element the namespace that its prefix has now.</summary>
    /// <returns>The number of the name, or a negative number when the prefix is not declared or there are too many names.</returns>
    public int ResolveElement(int qualified)
    {
        ref Qualified entry = ref _qualified[qualified];
        string? uri = _prefixes[entry.Prefix].Uri;
        return entry.Element >= 0 && ReferenceEquals(_names[entry.Element].NamespaceUri, uri) ? entry.Element : entry.Element = Resolve(ref entry, uri, isAttribute: false);
    }

    /// <summary>Gives a name of an attribute its namespace: none without a prefix.</summary>
    /// <returns>The number of the name, or a negative number as for an element.</returns>
    public int ResolveAttribute(int qualified)
    {
        ref Qualified entry = ref _qualified[qualified];
        string? uri = entry.Declares >= 0 ? XmlnsUri : entry.Prefix == 0 ? string.Empty : _prefixes[entry.Prefix].Uri;
        return entry.Attribute >= 0 && ReferenceEquals(_names[entry.Attribute].NamespaceUri, uri) ? entry.Attribute : entry.Attribute = Resolve(ref entry, uri, isAttribute: true);
    }

    /// <summary>Makes the string of some ASCII characters; the same few short values stand in a part many times and become one string.</summary>
    public string StringOf(ReadOnlySpan<byte> ascii)
    {
        if (ascii.Length > MaxSharedLength)
        {
            return Encoding.ASCII.GetString(ascii);
        }

        ref string? slot = ref _strings[(int)((KeyOf(ascii) ^ ((ulong)ascii.Length << 56)) * 0x9E3779B97F4A7C15UL >> 56)];
        if (slot is null || !Ascii.Equals(ascii, slot))
        {
            slot = Encoding.ASCII.GetString(ascii);
        }

        return slot;
    }

    // The first eight bytes, or a mixture of all of them for a longer text.
    private static ulong KeyOf(ReadOnlySpan<byte> text)
    {
        if (text.Length < 8)
        {
            ulong value = 0;
            for (int i = text.Length - 1; i >= 0; i--)
            {
                value = (value << 8) | text[i];
            }

            return value;
        }

        ulong key = BinaryPrimitives.ReadUInt64LittleEndian(text);
        for (int at = 8; at + 8 <= text.Length; at += 8)
        {
            key = (BitOperations.RotateLeft(key, 23) ^ BinaryPrimitives.ReadUInt64LittleEndian(text[at..])) * 0xD6E8FEB86659FD93UL;
        }

        return text.Length == 8 ? key : (BitOperations.RotateLeft(key, 23) ^ BinaryPrimitives.ReadUInt64LittleEndian(text[^8..])) * 0xD6E8FEB86659FD93UL;
    }

    private int Resolve(ref Qualified entry, string? uri, bool isAttribute)
    {
        if (uri is null || _nameCount == MaxNames)
        {
            return -1;
        }

        if (_nameCount == _names.Length)
        {
            Array.Resize(ref _names, _nameCount * 2);
        }

        bool isDeclaration = entry.Declares >= 0;
        _names[_nameCount] = new PlainXmlName(isDeclaration && entry.Prefix != 0 ? XmlnsPrefix : _prefixes[entry.Prefix].Text, isDeclaration ? entry.Declares : entry.Prefix, entry.LocalName, entry.Text, uri, isAttribute, isDeclaration);
        return _nameCount++;
    }

    private int Add(ReadOnlySpan<byte> text, int colon, ulong key, uint slot)
    {
        if (_qualifiedCount == MaxQualified)
        {
            return -1;
        }

        string qualified = _table.Add(Encoding.ASCII.GetString(text));
        string prefix = colon < 0 ? string.Empty : _table.Add(qualified[..colon]);
        string local = colon < 0 ? qualified : _table.Add(qualified[(colon + 1)..]);
        if (prefix == "xml")
        {
            // The language and the treatment of white space hold for the content, which a plain document does not follow.
            return -1;
        }

        int declares = prefix == XmlnsPrefix ? PrefixOf(local) : colon < 0 && local == XmlnsPrefix ? 0 : -1;
        if (_qualifiedCount == _qualified.Length)
        {
            Array.Resize(ref _qualified, _qualifiedCount * 2);
        }

        _qualified[_qualifiedCount] = new Qualified
        {
            Key = key,
            Bytes = text.ToArray(),
            Text = qualified,
            LocalName = local,
            Prefix = PrefixOf(prefix),
            Declares = declares,
            Element = -1,
            Attribute = -1,
        };
        _slots[slot] = (ushort)++_qualifiedCount;
        return _qualifiedCount - 1;
    }

    private int PrefixOf(string text)
    {
        for (int i = 0; i < _prefixCount; i++)
        {
            if (_prefixes[i].Text == text)
            {
                return i;
            }
        }

        if (_prefixCount == _prefixes.Length)
        {
            Array.Resize(ref _prefixes, _prefixCount * 2);
        }

        _prefixes[_prefixCount].Text = text;
        return _prefixCount++;
    }

    private struct Qualified
    {
        public ulong Key;
        public byte[] Bytes;
        public string Text;
        public string LocalName;
        public int Prefix;
        public int Declares;
        public int Element;
        public int Attribute;

        // The number of the name that stood behind it the last time, plus one.
        public int Next;
    }

    private struct Prefix
    {
        public string Text;
        public string? Uri;
    }

    private readonly record struct Namespace(byte[] Bytes, string Uri, bool IsStrict);
}
