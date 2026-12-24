// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// The <c>p:timing</c> of a payload that keeps its XML as bytes (<see cref="PreservedPayload.AsciiText"/>), as a list of the places of its elements. A timing has thousands of small elements, for which a tree of XML nodes takes ten times
/// the memory of the XML (NFR-ANI-001). The list comes from the shared pool and goes back after the read; what stays is which elements the model has an item for. When the writer asks for an element, the tree is made after all.
/// </summary>
internal sealed class TimingDocument
{
    private const int NameSlots = 512;
    private const int StringSlots = 512;
    private const int CopySize = 4096;

    // An item has the place of the name in the XML, whether the element has child elements, and the number of its name.
    private const int MaxLength = 1 << 23;
    private const uint HasChildren = 1 << 8;
    private const int PlaceShift = 9;

    private readonly PreservedPayload _payload;
    private readonly byte[] _names = new byte[NameSlots];
    private readonly List<Name> _nameList = [];
    private readonly string?[] _strings = new string?[StringSlots];
    private uint[] _items = [];
    private int[] _next = [];

    // The attributes of all elements in the order of the document, and where those of each element begin. The readers ask for them many times, so that the start tags are read only once.
    private Attribute[] _attributes = [];
    private int[] _firstAttribute = [];
    private int _attributeCount;

    // The place behind the end tag of each element, and whether the XML has nothing that a writer writes in another way.
    private int[] _ends = [];
    private bool _isAsWritten = true;
    private char[] _chars = new char[256];
    private int _count;
    private uint[] _marks = [];
    private uint[]? _changed;
    private Dictionary<int, object>? _notes;
    private XElement[]? _elements;

    private TimingDocument(PreservedPayload payload)
    {
        _payload = payload;
    }

    /// <summary>Gets the immutable values that nodes of the timing share during the read.</summary>
    public TimingValueCache Values { get; } = new();

    /// <summary>Gets the element of the timing.</summary>
    public TimingElement Root => new(this, 0);

    /// <summary>Gets whether the XML is as a writer makes it from the elements: without white space between them, and with an empty tag for each element without content.</summary>
    public bool IsCompact { get; private set; } = true;

    /// <summary>Gets whether all elements are those of the timing or of DrawingML and all attributes are in no namespace.</summary>
    public bool HasOnlyKnownNamespaces => _nameList.TrueForAll(static name => name.Value is null || (name.IsAttribute ? name.Value.Namespace == XNamespace.None : name.Value.Namespace == TimingXml.P || name.Value.Namespace == TimingXml.A));

    /// <summary>Gets whether the reader noted a color or a sound.</summary>
    public bool HasNotes => _notes is not null;

    /// <summary>Gets the number of elements.</summary>
    public int Count => _count;

    /// <summary>Reads a payload.</summary>
    /// <param name="payload">The payload of a <c>p:timing</c>.</param>
    /// <returns>The document, or <see langword="null"/> when the XML is kept as text or has something unusual, for which the tree is there.</returns>
    public static TimingDocument? TryRead(PreservedPayload payload)
    {
        if (payload.AsciiText.IsEmpty || payload.AsciiText.Length > MaxLength)
        {
            return null;
        }

        var document = new TimingDocument(payload);
        if (document.TryRead())
        {
            document._marks = new uint[(document._count + 31) / 32];
            return document;
        }

        document.Release();
        return null;
    }

    /// <summary>Gives the lists back. After that the elements only lead to those of the tree (<see cref="ElementAt"/>).</summary>
    public void Release()
    {
        Return(ref _items);
        Return(ref _next);
        Return(ref _attributes);
        Return(ref _firstAttribute);
        Return(ref _ends);
        _nameList.Clear();
        _nameList.Capacity = 0;
        Array.Clear(_names);
        Array.Clear(_strings);
        _chars = [];
        Values.Clear();
    }

    /// <summary>Gets an element of the tree of the timing, which is made once.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The element with the notes of the read.</returns>
    public XElement ElementAt(int index)
    {
        if (Volatile.Read(ref _elements) is not { } elements)
        {
            XElement root = GraphicDataXml.Load(_payload, null);
            elements = [.. root.DescendantsAndSelf()];
            for (int i = 0; i < elements.Length; i++)
            {
                if ((_marks[i / 32] & (1u << (i % 32))) != 0)
                {
                    TimingXml.MarkItem(elements[i]);
                }

                if (GetNote(i) is { } value)
                {
                    elements[i].AddAnnotation(new TimingValue(value));
                }
            }

            elements = Interlocked.CompareExchange(ref _elements, elements, null) ?? elements;
        }

        return elements[index];
    }

    /// <summary>Gets the name of an element.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The name.</returns>
    public XName NameOf(int index)
    {
        return _nameList[(int)(_items[index] & 0xFF)].Value!;
    }

    /// <summary>Gets the next element with the same parent.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The place, or a negative number.</returns>
    public int NextOf(int index)
    {
        return _next[index];
    }

    /// <summary>Gets the first child element.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The place, or a negative number.</returns>
    public int FirstChildOf(int index)
    {
        return (_items[index] & HasChildren) != 0 ? index + 1 : -1;
    }

    /// <summary>Gets the text of an element.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The text; empty when it has child elements, because the document has no element with both.</returns>
    public string TextOf(int index)
    {
        if (FirstChildOf(index) >= 0)
        {
            return ToTree(index).Value;
        }

        return TryFindText(index, out int start, out int length) ? StringOf(start, length) : string.Empty;
    }

    /// <summary>Gets the text of an attribute.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="name">The name.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public string? AttributeText(int index, XName name)
    {
        return TryFind(index, name, out Attribute attribute) ? StringOf(attribute.Start, attribute.Length) : null;
    }

    /// <summary>Gets the characters of an attribute, which are valid until the next call.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="name">The name.</param>
    /// <param name="value">The characters.</param>
    /// <returns><see langword="false"/> when the element does not declare it.</returns>
    public bool TryGetAttribute(int index, XName name, out ReadOnlySpan<char> value)
    {
        if (!TryFind(index, name, out Attribute attribute))
        {
            value = default;
            return false;
        }

        if (attribute.Length > _chars.Length)
        {
            _chars = new char[attribute.Length];
        }

        _ = Ascii.ToUtf16(_payload.AsciiText.Span.Slice(attribute.Start, attribute.Length), _chars, out int length);
        value = _chars.AsSpan(0, length);
        return true;
    }

    /// <summary>Notes that the model has an item for an element.</summary>
    /// <param name="index">The place of the element.</param>
    public void MarkItem(int index)
    {
        _marks[index / 32] |= 1u << (index % 32);
    }

    /// <summary>Tells whether the model has an item for an element. A document keeps this after its release.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public bool IsItem(int index)
    {
        return (_marks[index / 32] & (1u << (index % 32))) != 0;
    }

    /// <summary>Notes that a value of the item of an element was set.</summary>
    /// <param name="index">The place of the element.</param>
    public void MarkChanged(int index)
    {
        _changed ??= new uint[_marks.Length];
        _changed[index / 32] |= 1u << (index % 32);
    }

    /// <summary>
    /// Tells whether a value of the item of an element was set since the read, even when it is the same again or the change was undone. The ID and the child nodes do not count. The writer takes an
    /// item without a change from the file as it is. A document keeps this after its release.
    /// </summary>
    /// <param name="index">The place of the element.</param>
    /// <returns><see langword="true"/> when one was.</returns>
    public bool IsChanged(int index)
    {
        return _changed is { } changed && (changed[index / 32] & (1u << (index % 32))) != 0;
    }

    /// <summary>Gets what the reader noted on an element.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public object? GetNote(int index)
    {
        return _notes?.GetValueOrDefault(index);
    }

    /// <summary>Notes a value on an element, which has none.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="value">The value.</param>
    public void SetNote(int index, object value)
    {
        (_notes ??= []).Add(index, value);
    }

    /// <summary>Makes a tree of an element on its own.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="withChildren">Whether its child elements are made too.</param>
    /// <returns>The element.</returns>
    public XElement ToTree(int index, bool withChildren = true)
    {
        var element = new XElement(NameOf(index));
        foreach (Attribute attribute in AttributesOf(index))
        {
            if (_nameList[attribute.Name].Value is { } name)
            {
                element.Add(new XAttribute(name, StringOf(attribute.Start, attribute.Length)));
            }
        }

        int child = FirstChildOf(index);
        if (child < 0 && TextOf(index) is { Length: > 0 } text)
        {
            element.Add(new XText(text));
        }

        for (; withChildren && child >= 0; child = NextOf(child))
        {
            element.Add(ToTree(child));
        }

        return element;
    }

    /// <summary>Writes the start tag of an element without closing it.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="writer">The writer, which gives the names the prefixes that it has for their namespaces.</param>
    public void WriteStart(int index, XmlWriter writer)
    {
        XName name = NameOf(index);
        writer.WriteStartElement(null, name.LocalName, name.NamespaceName);
        foreach (Attribute attribute in AttributesOf(index))
        {
            if (_nameList[attribute.Name].Value is not { } attributeName)
            {
                continue;
            }

            writer.WriteStartAttribute(null, attributeName.LocalName, null);
            WriteChars(attribute.Start, attribute.Length, writer);
            writer.WriteEndAttribute();
        }
    }

    /// <summary>
    /// Tells whether <see cref="Copy"/> writes what writing the elements one by one gives: the XML is as a writer makes it, and the writer has the same prefixes for the namespaces.
    /// </summary>
    /// <param name="writer">The writer, in whose open element the timing is written.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool CanCopy(XmlWriter writer)
    {
        if (!IsCompact || !_isAsWritten || !HasOnlyKnownNamespaces || _payload.AsciiText.Span.IndexOfAnyInRange((byte)0, (byte)31) >= 0)
        {
            return false;
        }

        foreach (Name name in _nameList)
        {
            if (!name.IsAttribute && name.Value is { } value)
            {
                int colon = Math.Max(name.Text.IndexOf(':', StringComparison.Ordinal), 0);
                if (writer.LookupPrefix(value.NamespaceName) is not { } prefix || !name.Text.AsSpan(0, colon).SequenceEqual(prefix))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets where the XML of an element begins and ends.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The characters.</returns>
    public (int Start, int End) RangeOf(int index)
    {
        return (PlaceOf(index) - 1, _ends[index]);
    }

    /// <summary>Writes a part of the XML as it is (<see cref="CanCopy"/>).</summary>
    /// <param name="start">Where it begins.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="writer">The writer.</param>
    public void Copy(int start, int end, XmlWriter writer)
    {
        ReadOnlySpan<byte> bytes = _payload.AsciiText.Span[start..end];
        char[] chars = ArrayPool<char>.Shared.Rent(CopySize);
        while (bytes.Length > 0)
        {
            int count = Math.Min(bytes.Length, CopySize);
            _ = Ascii.ToUtf16(bytes[..count], chars, out _);
            writer.WriteRaw(chars, 0, count);
            bytes = bytes[count..];
        }

        ArrayPool<char>.Shared.Return(chars);
    }

    /// <summary>Writes the text of an element without child elements.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="writer">The writer.</param>
    public void WriteText(int index, XmlWriter writer)
    {
        if (TryFindText(index, out int start, out int length))
        {
            WriteChars(start, length, writer);
        }
    }

    private static void Return<T>(ref T[] array)
    {
        if (array.Length > 0)
        {
            ArrayPool<T>.Shared.Return(array);
            array = [];
        }
    }

    private static uint HashOf(ReadOnlySpan<byte> bytes)
    {
        uint hash = 2166136261;
        foreach (byte value in bytes)
        {
            hash = (hash ^ value) * 16777619;
        }

        return hash ^ (hash >> 15);
    }

    private bool TryFindText(int index, out int start, out int length)
    {
        ReadOnlySpan<byte> xml = _payload.AsciiText.Span;
        ReadOnlySpan<Attribute> attributes = AttributesOf(index);
        int end = attributes.IsEmpty ? PlaceOf(index) : attributes[^1].Start + attributes[^1].Length + 1;
        end += xml[end..].IndexOf((byte)'>');
        start = end + 1;
        length = xml[end - 1] == (byte)'/' ? 0 : xml[start..].IndexOf((byte)'<');
        return length > 0;
    }

    private void WriteChars(int start, int length, XmlWriter writer)
    {
        ReadOnlySpan<byte> bytes = _payload.AsciiText.Span.Slice(start, length);
        while (bytes.Length > 0)
        {
            int count = Math.Min(bytes.Length, _chars.Length);
            _ = Ascii.ToUtf16(bytes[..count], _chars, out _);
            writer.WriteChars(_chars, 0, count);
            bytes = bytes[count..];
        }
    }

    private int PlaceOf(int index)
    {
        return (int)(_items[index] >> PlaceShift);
    }

    private bool TryFind(int index, XName name, out Attribute attribute)
    {
        ReadOnlySpan<Name> names = CollectionsMarshal.AsSpan(_nameList);
        foreach (Attribute candidate in AttributesOf(index))
        {
            if (ReferenceEquals(names[candidate.Name].Value, name))
            {
                attribute = candidate;
                return true;
            }
        }

        attribute = default;
        return false;
    }

    // The attributes of an element with its namespace declarations, whose names have no value.
    private ReadOnlySpan<Attribute> AttributesOf(int index)
    {
        int first = _firstAttribute[index];
        int end = index + 1 < _count ? _firstAttribute[index + 1] : _attributeCount;
        return _attributes.AsSpan(first, end - first);
    }

    // The same few values stand in a timing hundreds of times, so equal ones become one string.
    private string StringOf(int start, int length)
    {
        if (length == 0)
        {
            return string.Empty;
        }

        ReadOnlySpan<byte> bytes = _payload.AsciiText.Span.Slice(start, length);
        ref string? slot = ref _strings[HashOf(bytes) % StringSlots];
        if (slot is null || !Ascii.Equals(bytes, slot))
        {
            slot = Encoding.ASCII.GetString(bytes);
        }

        return slot;
    }

    // Reads what the raw reader writes: start tags with quoted attributes, end tags and text. Comments, references to characters and the like are left to the tree.
    private bool TryRead()
    {
        ReadOnlySpan<byte> xml = _payload.AsciiText.Span;
        if (!TryReadDeclarations(xml, out List<(string Prefix, string Uri)> declarations))
        {
            return false;
        }

        var open = new Stack<int>();
        int previous = -1;
        int at = 0;
        bool isAfterStartTag = false;
        while (at < xml.Length)
        {
            if (xml[at] != (byte)'<')
            {
                int length = xml[at..].IndexOf((byte)'<');
                if (length < 0 || open.Count == 0 || xml.Slice(at, length).Contains((byte)'&'))
                {
                    return false;
                }

                // White space between elements says nothing; other text stands alone in its element.
                bool isLeaf = isAfterStartTag && at + length + 1 < xml.Length && xml[at + length + 1] == (byte)'/';
                if (isLeaf == !xml.Slice(at, length).ContainsAnyExcept(" \t\r\n"u8))
                {
                    return false;
                }

                IsCompact &= isLeaf;
                _isAsWritten &= !xml.Slice(at, length).Contains((byte)'>');
                at += length;
                isAfterStartTag = false;
                continue;
            }

            if (++at == xml.Length || xml[at] is (byte)'!' or (byte)'?')
            {
                return false;
            }

            if (xml[at] == (byte)'/')
            {
                IsCompact &= !isAfterStartTag;
                isAfterStartTag = false;
                int close = xml[at..].IndexOf((byte)'>');
                if (close < 0 || !open.TryPop(out previous))
                {
                    return false;
                }

                at += close + 1;
                _ends[previous] = at;
                continue;
            }

            isAfterStartTag = false;
            if ((open.Count == 0 && _count > 0) || !TryReadStartTag(xml, ref at, declarations, out bool isEmpty))
            {
                return false;
            }

            int index = _count - 1;
            if (previous >= 0)
            {
                _next[previous] = index;
            }
            else if (open.TryPeek(out int parent))
            {
                _items[parent] |= HasChildren;
            }

            previous = index;
            _ends[index] = at;
            if (!isEmpty)
            {
                open.Push(index);
                previous = -1;
                isAfterStartTag = true;
            }
        }

        return open.Count == 0 && _count > 0;
    }

    private bool TryReadStartTag(ReadOnlySpan<byte> xml, ref int at, List<(string Prefix, string Uri)> declarations, out bool isEmpty)
    {
        isEmpty = false;
        int start = at;
        int length = xml[at..].IndexOfAny((byte)' ', (byte)'/', (byte)'>');
        if (length <= 0 || !TryGetName(xml.Slice(at, length), isAttribute: false, declarations, out byte name) || _nameList[name].Value is null)
        {
            return false;
        }

        at += length;
        int firstAttribute = _attributeCount;
        while (TryReadAttribute(xml, ref at, declarations, out Attribute attribute))
        {
            if (_attributeCount == _attributes.Length)
            {
                GrowAttributes();
            }

            _attributes[_attributeCount++] = attribute;
            if (_nameList[attribute.Name].Value is null)
            {
                // Only the outermost element, which is never copied, may declare something.
                _isAsWritten &= _count == 0;
                continue;
            }

            int special = xml.Slice(attribute.Start, attribute.Length).IndexOfAny((byte)'&', (byte)'>');
            if (special >= 0)
            {
                if (xml.Slice(attribute.Start, attribute.Length).Contains((byte)'&'))
                {
                    return false;
                }

                _isAsWritten = false;
            }
        }

        // The loop ends at the end of the tag or at something that is no attribute.
        isEmpty = at < xml.Length && xml[at] == (byte)'/';
        at += isEmpty ? 1 : 0;
        if (at >= xml.Length || xml[at] != (byte)'>')
        {
            return false;
        }

        at++;
        if (_count == _items.Length)
        {
            Grow();
        }

        _items[_count] = ((uint)start << PlaceShift) | name;
        _firstAttribute[_count] = firstAttribute;
        _next[_count++] = -1;
        return true;
    }

    private bool TryReadAttribute(ReadOnlySpan<byte> xml, ref int at, List<(string Prefix, string Uri)> declarations, out Attribute attribute)
    {
        attribute = default;
        while (at < xml.Length && xml[at] == (byte)' ')
        {
            at++;
        }

        if (at >= xml.Length || xml[at] is (byte)'/' or (byte)'>')
        {
            return false;
        }

        int length = xml[at..].IndexOf((byte)'=');
        if (length <= 0 || at + length + 1 >= xml.Length || xml[at + length + 1] != (byte)'"' || !TryGetName(xml.Slice(at, length), isAttribute: true, declarations, out byte name))
        {
            return false;
        }

        int start = at + length + 2;
        length = xml[start..].IndexOf((byte)'"');
        if (length < 0)
        {
            return false;
        }

        attribute = new Attribute(name, start, length);
        at = start + length + 1;
        return true;
    }

    private void Grow()
    {
        // An element of a timing takes about 30 characters, so that the lists seldom grow.
        int size = _count == 0 ? Math.Max(64, _payload.AsciiText.Length / 24) : _count * 2;
        uint[] items = ArrayPool<uint>.Shared.Rent(size);
        int[] next = ArrayPool<int>.Shared.Rent(items.Length);
        int[] firstAttribute = ArrayPool<int>.Shared.Rent(items.Length);
        int[] ends = ArrayPool<int>.Shared.Rent(items.Length);
        _items.AsSpan(0, _count).CopyTo(items);
        _next.AsSpan(0, _count).CopyTo(next);
        _firstAttribute.AsSpan(0, _count).CopyTo(firstAttribute);
        _ends.AsSpan(0, _count).CopyTo(ends);
        Return(ref _items);
        Return(ref _next);
        Return(ref _firstAttribute);
        Return(ref _ends);
        (_items, _next, _firstAttribute, _ends) = (items, next, firstAttribute, ends);
    }

    private void GrowAttributes()
    {
        Attribute[] attributes = ArrayPool<Attribute>.Shared.Rent(_attributeCount == 0 ? Math.Max(64, _payload.AsciiText.Length / 24) : _attributeCount * 2);
        _attributes.AsSpan(0, _attributeCount).CopyTo(attributes);
        Return(ref _attributes);
        _attributes = attributes;
    }

    private bool TryGetName(ReadOnlySpan<byte> text, bool isAttribute, List<(string Prefix, string Uri)> declarations, out byte index)
    {
        uint slot = (HashOf(text) + (isAttribute ? 1u : 0u)) % NameSlots;
        while (_names[slot] != 0)
        {
            index = (byte)(_names[slot] - 1);
            Name known = _nameList[index];
            if (known.IsAttribute == isAttribute && Ascii.Equals(text, known.Text))
            {
                return true;
            }

            slot = (slot + 1) % NameSlots;
        }

        index = (byte)_nameList.Count;
        if (_nameList.Count == byte.MaxValue - 1 || !TryMakeName(Encoding.ASCII.GetString(text), isAttribute, declarations, out Name name))
        {
            return false;
        }

        _nameList.Add(name);
        _names[slot] = (byte)_nameList.Count;
        return true;
    }

    // The name has no value when it is a namespace declaration, or an element that is called like one.
    private static bool TryMakeName(string qualified, bool isAttribute, List<(string Prefix, string Uri)> declarations, out Name name)
    {
        int colon = qualified.IndexOf(':', StringComparison.Ordinal);
        string prefix = colon < 0 ? string.Empty : qualified[..colon];
        string local = qualified[(colon + 1)..];
        XName? value = null;
        name = default;
        if (isAttribute && colon < 0 && local != "xmlns")
        {
            value = local;
        }
        else if (prefix == "xml")
        {
            value = XNamespace.Xml + local;
        }
        else if (prefix != "xmlns" && local != "xmlns")
        {
            int declaration = declarations.FindIndex(item => item.Prefix == prefix);
            if (declaration < 0 && prefix.Length > 0)
            {
                return false;
            }

            value = XName.Get(local, declaration < 0 ? string.Empty : declarations[declaration].Uri);
        }

        name = new Name(qualified, isAttribute, value);
        return true;
    }

    private bool TryReadDeclarations(ReadOnlySpan<byte> xml, out List<(string Prefix, string Uri)> declarations)
    {
        declarations = [];
        ReadOnlySpan<byte> rest = xml[..(xml.IndexOf((byte)'>') + 1)];
        for (int at = rest.IndexOf(" xmlns"u8); at >= 0; at = rest.IndexOf(" xmlns"u8))
        {
            rest = rest[(at + 6)..];
            int equals = rest.IndexOf((byte)'=');
            int length = equals < 0 || equals + 2 > rest.Length || rest[equals + 1] != (byte)'"' ? -1 : rest[(equals + 2)..].IndexOf((byte)'"');
            if (length < 0 || rest.Slice(equals + 2, length).Contains((byte)'&'))
            {
                return false;
            }

            string prefix = equals == 0 ? string.Empty : Encoding.ASCII.GetString(rest[1..equals]);
            declarations.Add((prefix, OoxmlNamespaces.ToTransitional(Encoding.ASCII.GetString(rest.Slice(equals + 2, length)))));
            rest = rest[(equals + 2 + length)..];
        }

        foreach (PreservedNamespace declaration in _payload.Namespaces)
        {
            if (!declarations.Exists(item => item.Prefix == declaration.Prefix))
            {
                declarations.Add((declaration.Prefix, OoxmlNamespaces.ToTransitional(declaration.NamespaceUri)));
            }
        }

        return true;
    }

    private readonly record struct Attribute(byte Name, int Start, int Length);

    private readonly record struct Name(string Text, bool IsAttribute, XName? Value);
}

/// <summary>Immutable values that are equal on many nodes of a timing. They are records, so that sharing one is not seen.</summary>
internal sealed class TimingValueCache
{
    private readonly Dictionary<(string? Event, TimeValue? Delay), TimeCondition> _conditions = [];
    private readonly Dictionary<uint, ShapeTarget> _shapes = [];
    private readonly Dictionary<(XName Kind, string Text), AnimVariant> _variants = [];
    private readonly Dictionary<AnimationKeyframe, AnimationKeyframe> _keyframes = [];
    private readonly Dictionary<string, FilterSpec> _filters = new(StringComparer.Ordinal);

    /// <summary>Gets a list for the keyframes of the behavior that is being read.</summary>
    public List<AnimationKeyframe> Keyframes { get; } = [];

    public TimeCondition Condition(string? eventToken, TimeValue? delay)
    {
        if (!_conditions.TryGetValue((eventToken, delay), out TimeCondition? condition))
        {
            condition = TimeCondition.FromFile(eventToken, delay, null);
            _conditions.Add((eventToken, delay), condition);
        }

        return condition;
    }

    public ShapeTarget Shape(uint id)
    {
        if (!_shapes.TryGetValue(id, out ShapeTarget? target))
        {
            target = new ShapeTarget(id);
            _shapes.Add(id, target);
        }

        return target;
    }

    public AnimVariant? FindVariant(XName kind, string text)
    {
        return _variants.GetValueOrDefault((kind, text));
    }

    public void AddVariant(XName kind, string text, AnimVariant variant)
    {
        _variants[(kind, text)] = variant;
    }

    public AnimationKeyframe Share(AnimationKeyframe keyframe)
    {
        if (_keyframes.TryGetValue(keyframe, out AnimationKeyframe? known))
        {
            // Zero and minus zero are equal, but have different texts.
            return ReferenceEquals(known.Value, keyframe.Value) ? known : keyframe;
        }

        _keyframes.Add(keyframe, keyframe);
        return keyframe;
    }

    public FilterSpec? FindFilter(string text)
    {
        return _filters.GetValueOrDefault(text);
    }

    public void AddFilter(string text, FilterSpec filter)
    {
        _filters[text] = filter;
    }

    public void Clear()
    {
        _conditions.Clear();
        _shapes.Clear();
        _variants.Clear();
        _keyframes.Clear();
        _filters.Clear();
    }
}
