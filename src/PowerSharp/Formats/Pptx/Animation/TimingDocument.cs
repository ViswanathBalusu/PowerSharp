// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// The <c>p:timing</c> of a payload that keeps its XML as bytes (<see cref="PreservedPayload.AsciiText"/>), as a list of the places of its elements. A timing has thousands of small elements, for which a tree of XML nodes takes ten times
/// the memory of the XML (NFR-ANI-001). A load reads them from the part itself, whose nodes are the same, so that nothing is parsed twice. The list goes back after the read; what stays is which elements the model has an item
/// for. When the writer asks for an element, the tree is made after all.
/// </summary>
/// <remarks>The place of an element is its number among all nodes of the timing (<see cref="PlainXmlElement"/>), so that places grow in the order of the document but not one by one.</remarks>
internal sealed class TimingDocument
{
    private const int StringSlots = 512;

    private readonly PreservedPayload _payload;
    private readonly string?[] _strings = new string?[StringSlots];
    private readonly uint[] _marks;
    private bool _isKept;

    // Which nodes are elements, which a document needs that the model refers to: it is noted at the release.
    private uint[]? _isElement;

    // The nodes, until the release.
    private PlainXmlElement? _xml;

    // The nodes of the payload that the last save of the changed timing found, for the next one (NFR-ANI-002). Saves on two threads do not share them.
    private PlainXmlElement? _forNextSave;

    // The names by their numbers.
    private XName?[] _names;
    private char[] _chars = new char[256];
    private uint[]? _changed;
    private Dictionary<int, object>? _notes;
    private XElement[]? _elements;

    private TimingDocument(PreservedPayload payload, PlainXmlElement xml)
    {
        _payload = payload;
        _xml = xml;
        Count = xml.NodeCount;
        IsCompact = xml.IsCompact;
        _names = ArrayPool<XName?>.Shared.Rent(xml.NameLimit);
        Array.Clear(_names);
        for (int i = 0; i < xml.NameLimit; i++)
        {
            // The name of a declaration stays null.
            _names[i] = TryGetName(i, out _, out string localName, out string uri, out _) ? XName.Get(localName, uri) : null;
        }

        _marks = new uint[(Count + 31) / 32];
    }

    /// <summary>Gets the immutable values that nodes of the timing share during the read.</summary>
    public TimingValueCache Values { get; } = new();

    /// <summary>Gets the element of the timing.</summary>
    public TimingElement Root => new(this, 0);

    /// <summary>Gets whether the XML is as a writer makes it from the elements: without white space between them, and with an empty tag for each element without content.</summary>
    public bool IsCompact { get; }

    /// <summary>Gets whether all elements are those of the timing or of DrawingML and all attributes are in no namespace, for a document that was read from its payload.</summary>
    public bool HasOnlyKnownNamespaces
    {
        get
        {
            for (int i = 0; i < Xml.NameLimit; i++)
            {
                if (TryGetName(i, out _, out _, out string uri, out bool isAttribute) && (isAttribute ? uri.Length > 0 : uri != TimingXml.P.NamespaceName && uri != TimingXml.A.NamespaceName))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Gets whether the reader noted a color or a sound.</summary>
    public bool HasNotes => _notes is not null;

    /// <summary>Gets a number that is greater than all places.</summary>
    public int Count { get; }

    private PlainXmlElement Xml => _xml ?? throw new InvalidOperationException("The timing was released.");

    /// <summary>Reads a payload.</summary>
    /// <param name="payload">The payload of a <c>p:timing</c>.</param>
    /// <param name="source">The element of the part that the payload was copied from, or <see langword="null"/> to read the payload.</param>
    /// <returns>The document, or <see langword="null"/> when the XML is kept as text or has something unusual, for which the tree is there.</returns>
    public static TimingDocument? TryRead(PreservedPayload payload, PlainXmlElement? source = null)
    {
        if (payload.AsciiText.IsEmpty || (source ?? PlainXmlElement.TryRead(payload.AsciiText)) is not { } xml)
        {
            return null;
        }

        if (xml.IsSimple)
        {
            return new TimingDocument(payload, xml);
        }

        xml.Dispose();
        return null;
    }

    /// <summary>Takes the nodes that a save of the changed timing left behind.</summary>
    /// <param name="payload">The payload that is written now.</param>
    /// <returns>The nodes, which belong to the caller, or <see langword="null"/> when there are none of this payload.</returns>
    public PlainXmlElement? TakeSaved(PreservedPayload payload)
    {
        PlainXmlElement? saved = Interlocked.Exchange(ref _forNextSave, null);
        if (saved is null || saved.Bytes == payload.AsciiText.Span)
        {
            return saved;
        }

        saved.Dispose();
        return null;
    }

    /// <summary>Releases this document after a save and leaves its nodes to the next save of the timing, so that the timing is scanned once however often it is saved.</summary>
    /// <param name="loaded">The document of the load, which keeps them.</param>
    public void ReleaseTo(TimingDocument loaded)
    {
        if (_xml is { } xml && Interlocked.CompareExchange(ref loaded._forNextSave, xml, null) is null)
        {
            _isKept = true;
        }

        Release(isReferredTo: false);
    }

    /// <summary>Gives the lists back. After that the elements only lead to those of the tree (<see cref="ElementAt"/>).</summary>
    /// <param name="isReferredTo">Whether the model refers to the elements, which can be asked for later.</param>
    public void Release(bool isReferredTo)
    {
        if (_xml is null)
        {
            return;
        }

        if (isReferredTo)
        {
            _isElement ??= FindElements();
        }

        if (!_isKept)
        {
            _xml.Dispose();
        }

        _xml = null;
        ArrayPool<XName?>.Shared.Return(_names);
        _names = [];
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
            uint[] isElement = _isElement ??= FindElements();
            XElement root = GraphicDataXml.Load(_payload, null);
            elements = [.. root.DescendantsAndSelf()];
            int number = 0;
            for (int i = 0; i < Count; i++)
            {
                if (!Has(isElement, i))
                {
                    continue;
                }

                if (Has(_marks, i))
                {
                    TimingXml.MarkItem(elements[number]);
                }

                if (GetNote(i) is { } value)
                {
                    elements[number].AddAnnotation(new TimingValue(value));
                }

                number++;
            }

            elements = Interlocked.CompareExchange(ref _elements, elements, null) ?? elements;
        }

        return elements[NumberOf(index)];
    }

    /// <summary>Gets the name of an element.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The name.</returns>
    public XName NameOf(int index)
    {
        return _names[Xml.NameOf(index)]!;
    }

    /// <summary>Gets the next element with the same parent.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The place, or a negative number.</returns>
    public int NextOf(int index)
    {
        return Xml.NextOf(index);
    }

    /// <summary>Gets the first child element.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The place, or a negative number.</returns>
    public int FirstChildOf(int index)
    {
        return Xml.FirstChildOf(index);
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

        (int start, int length) = Xml.TextOf(index);
        return StringOf(start, length);
    }

    /// <summary>Gets the text of an attribute.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="name">The name.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public string? AttributeText(int index, XName name)
    {
        return TryFind(index, name, out int start, out int length) ? StringOf(start, length) : null;
    }

    /// <summary>Gets the characters of an attribute, which are valid until the next call.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="name">The name.</param>
    /// <param name="value">The characters.</param>
    /// <returns><see langword="false"/> when the element does not declare it.</returns>
    public bool TryGetAttribute(int index, XName name, out ReadOnlySpan<char> value)
    {
        if (!TryFind(index, name, out int start, out int length))
        {
            value = default;
            return false;
        }

        if (length > _chars.Length)
        {
            _chars = new char[length];
        }

        _ = Ascii.ToUtf16(Xml.Bytes.Slice(start, length), _chars, out int count);
        value = _chars.AsSpan(0, count);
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
        return Has(_marks, index);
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
        return _changed is { } changed && Has(changed, index);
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
        for (int i = 0; i < Xml.AttributeCountOf(index); i++)
        {
            (int number, int start, int length) = Xml.AttributeOf(index, i);
            if (_names[number] is { } name)
            {
                element.Add(new XAttribute(name, StringOf(start, length)));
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
        for (int i = 0; i < Xml.AttributeCountOf(index); i++)
        {
            (int number, int start, int length) = Xml.AttributeOf(index, i);
            if (_names[number] is not { } attributeName)
            {
                continue;
            }

            writer.WriteStartAttribute(null, attributeName.LocalName, null);
            WriteChars(start, length, writer);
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
        if (!IsCompact || !Xml.IsAsWritten || !HasOnlyKnownNamespaces || Xml.Bytes.IndexOfAnyInRange((byte)0, (byte)31) >= 0)
        {
            return false;
        }

        for (int i = 0; i < Xml.NameLimit; i++)
        {
            if (TryGetName(i, out string prefix, out _, out string uri, out bool isAttribute) && !isAttribute && writer.LookupPrefix(uri) != prefix)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets where the XML of an element begins and ends.</summary>
    /// <param name="index">The place of the element.</param>
    /// <returns>The characters.</returns>
    public (int Start, int End) RangeOf(int index)
    {
        return Xml.RangeOf(index);
    }

    /// <summary>Writes a part of the XML as it is (<see cref="CanCopy"/>).</summary>
    /// <param name="start">Where it begins.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="writer">The writer.</param>
    public void Copy(int start, int end, BranchTrackingXmlWriter writer)
    {
        writer.WriteRawAscii(Xml.Bytes[start..end]);
    }

    /// <summary>Writes the text of an element without child elements.</summary>
    /// <param name="index">The place of the element.</param>
    /// <param name="writer">The writer.</param>
    public void WriteText(int index, XmlWriter writer)
    {
        (int start, int length) = Xml.TextOf(index);
        WriteChars(start, length, writer);
    }

    private static bool Has(uint[] bits, int index)
    {
        return (bits[index / 32] & (1u << (index % 32))) != 0;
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

    private uint[] FindElements()
    {
        uint[] result = new uint[_marks.Length];
        PlainXmlElement xml = Xml;
        for (int i = xml.NextInOrder(-1); i >= 0; i = xml.NextInOrder(i))
        {
            result[i / 32] |= 1u << (i % 32);
        }

        return result;
    }

    // How many elements are in front of one.
    private int NumberOf(int index)
    {
        uint[] isElement = _isElement!;
        int number = BitOperations.PopCount(isElement[index / 32] & ((1u << (index % 32)) - 1));
        for (int i = (index / 32) - 1; i >= 0; i--)
        {
            number += BitOperations.PopCount(isElement[i]);
        }

        return number;
    }

    private void WriteChars(int start, int length, XmlWriter writer)
    {
        ReadOnlySpan<byte> bytes = Xml.Bytes.Slice(start, length);
        while (bytes.Length > 0)
        {
            int count = Math.Min(bytes.Length, _chars.Length);
            _ = Ascii.ToUtf16(bytes[..count], _chars, out _);
            writer.WriteChars(_chars, 0, count);
            bytes = bytes[count..];
        }
    }

    private bool TryFind(int index, XName name, out int start, out int length)
    {
        return Xml.TryFindAttribute(index, _names, name, out start, out length);
    }

    // The namespaces of ISO/IEC 29500 Strict are read as those of Transitional.
    private bool TryGetName(int number, out string prefix, out string localName, out string uri, out bool isAttribute)
    {
        bool isName = Xml.GetName(number, out prefix, out localName, out uri, out isAttribute);
        uri = OoxmlNamespaces.ToTransitional(uri);
        return isName;
    }

    // The same few values stand in a timing hundreds of times, so equal ones become one string.
    private string StringOf(int start, int length)
    {
        if (length == 0)
        {
            return string.Empty;
        }

        ReadOnlySpan<byte> bytes = Xml.Bytes.Slice(start, length);
        ref string? slot = ref _strings[HashOf(bytes) % StringSlots];
        if (slot is null || !Ascii.Equals(bytes, slot))
        {
            slot = Encoding.ASCII.GetString(bytes);
        }

        return slot;
    }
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
