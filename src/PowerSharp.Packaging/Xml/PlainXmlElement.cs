// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Xml;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// An element of a part that is in memory, as a list of the places of its nodes: for the reader of an element with thousands of small ones, for which a tree or a second parse takes longer than the read itself. A node is known by
/// its number in the order of the element, which is 0; start tags, end tags and texts count.
/// </summary>
/// <remarks>
/// Only plain XML has such a list: UTF-8 without comments, processing instructions, CDATA, references to characters and the like. Everything else is read with a reader. The element of a reader
/// (<see cref="Mce.MceXmlReader.TryGetPlainElement"/>) is valid until that reader is disposed; one that was read from bytes until it is disposed itself.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class PlainXmlElement : IDisposable
{
    private readonly PlainXmlDocument _document;
    private readonly PlainXmlNames _names;
    private readonly int _first;
    private readonly bool _ownsDocument;

    internal PlainXmlElement(PlainXmlDocument document, int node, bool ownsDocument)
    {
        _document = document;
        _names = document.Names;
        _first = node;
        _ownsDocument = ownsDocument;
        NodeCount = document.Nodes[node].Partner - node + 1;
        Inspect();
    }

    /// <summary>Gets the text that the places are in. It may have more than the element.</summary>
    public ReadOnlySpan<byte> Bytes => _document.Bytes;

    /// <summary>Gets the number of nodes.</summary>
    public int NodeCount { get; }

    /// <summary>Gets a number that is greater than those of all names.</summary>
    public int NameLimit => _names.Count;

    /// <summary>Gets whether there are no references, and every text is the only content of its element, on lines without carriage returns, and more than white space, apart from the white space between elements.</summary>
    public bool IsSimple { get; private set; } = true;

    /// <summary>Gets whether there is no white space between elements and no pair of tags without content.</summary>
    public bool IsCompact { get; private set; } = true;

    /// <summary>Gets whether everything in the element, apart from its own tags, is as an XML writer writes it.</summary>
    public bool IsAsWritten { get; private set; } = true;

    /// <summary>Reads an element from its text.</summary>
    /// <param name="xml">The text in UTF-8, which declares the prefixes that it uses and is not changed while the element is used.</param>
    /// <returns>The element, or <see langword="null"/> when the text is not plain or not well-formed.</returns>
    public static PlainXmlElement? TryRead(ReadOnlyMemory<byte> xml)
    {
        if (!MemoryMarshal.TryGetArray(xml, out ArraySegment<byte> segment) || segment.Offset != 0)
        {
            return null;
        }

        var document = PlainXmlDocument.TryScan(segment.Array!, segment.Count, isPooled: false, new PlainXmlNames(new NameTable()), ResourceLimits.TrustedDesktop);
        if (document is null)
        {
            return null;
        }

        if (document.Nodes[0].Kind == PlainXmlKind.Element)
        {
            return new PlainXmlElement(document, 0, ownsDocument: true);
        }

        document.Dispose();
        return null;
    }

    /// <summary>Gets the first child element of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The number of its node, or -1.</returns>
    public int FirstChildOf(int element)
    {
        return (Node(element).Flags & PlainXmlFlags.Empty) != 0 ? -1 : ElementFrom(element + 1);
    }

    /// <summary>Gets the next element with the same parent.</summary>
    /// <param name="element">The element; not the outermost one.</param>
    /// <returns>The number of its node, or -1.</returns>
    public int NextOf(int element)
    {
        return element == 0 ? -1 : ElementFrom(Node(element).Partner - _first + 1);
    }

    /// <summary>Gets the element behind another one in the order of the text.</summary>
    /// <param name="node">The number of a node, or -1 for the first element.</param>
    /// <returns>The number of the node, or -1.</returns>
    public int NextInOrder(int node)
    {
        ReadOnlySpan<PlainXmlNode> nodes = _document.Nodes;
        for (int i = node + 1; i < NodeCount; i++)
        {
            if (nodes[_first + i].Kind == PlainXmlKind.Element)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Gets the number of the name of an element. Equal names have one number.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The number.</returns>
    public int NameOf(int element)
    {
        return Node(element).Name;
    }

    /// <summary>Gets a name.</summary>
    /// <param name="name">The number of the name.</param>
    /// <param name="prefix">The prefix, empty for none.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="namespaceUri">The namespace, empty for none.</param>
    /// <param name="isAttribute">Whether it is the name of an attribute.</param>
    /// <returns><see langword="false"/> for the name of a namespace declaration.</returns>
    public bool GetName(int name, out string prefix, out string localName, out string namespaceUri, out bool isAttribute)
    {
        PlainXmlName found = _names[name];
        (prefix, localName, namespaceUri, isAttribute) = (found.Prefix, found.LocalName, found.NamespaceUri, found.IsAttribute);
        return !found.IsDeclaration;
    }

    /// <summary>Gets where the text of an element begins and ends.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The places in <see cref="Bytes"/>.</returns>
    public (int Start, int End) RangeOf(int element)
    {
        ref readonly PlainXmlNode node = ref Node(element);
        return (node.Start - 1, _document.Nodes[node.Partner].End);
    }

    /// <summary>Gets the text in an element without child elements.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The place and the length in <see cref="Bytes"/>; the length is 0 without a text.</returns>
    public (int Start, int Length) TextOf(int element)
    {
        ref readonly PlainXmlNode node = ref Node(element);
        ref readonly PlainXmlNode next = ref _document.Nodes[Math.Min(_first + element + 1, node.Partner)];
        return next.Kind is PlainXmlKind.Text or PlainXmlKind.WhiteSpace ? (next.Start, next.End - next.Start) : (node.End, 0);
    }

    /// <summary>Gets the number of attributes of an element, namespace declarations included.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The number.</returns>
    public int AttributeCountOf(int element)
    {
        return Node(element).AttributeCount;
    }

    /// <summary>Gets an attribute.</summary>
    /// <param name="element">The element.</param>
    /// <param name="index">The place among the attributes.</param>
    /// <returns>The number of the name, and the place and the length of the value in <see cref="Bytes"/>.</returns>
    public (int Name, int Start, int Length) AttributeOf(int element, int index)
    {
        ref readonly PlainXmlAttribute attribute = ref _document.AttributesOf(Node(element))[index];
        return (attribute.Name, attribute.Start, attribute.Length);
    }

    /// <summary>Looks for an attribute by what the caller has for its name.</summary>
    /// <typeparam name="T">The type of what the caller has for a name.</typeparam>
    /// <param name="element">The element.</param>
    /// <param name="names">What the caller has for each name, by the numbers of the names.</param>
    /// <param name="name">The one to look for, which is compared by reference.</param>
    /// <param name="start">The place of the value in <see cref="Bytes"/>.</param>
    /// <param name="length">The length of the value.</param>
    /// <returns><see langword="false"/> when the element does not have the attribute.</returns>
    public bool TryFindAttribute<T>(int element, ReadOnlySpan<T?> names, T name, out int start, out int length)
        where T : class
    {
        foreach (ref readonly PlainXmlAttribute attribute in _document.AttributesOf(Node(element)))
        {
            if (ReferenceEquals(names[attribute.Name], name))
            {
                (start, length) = (attribute.Start, attribute.Length);
                return true;
            }
        }

        (start, length) = (0, 0);
        return false;
    }

    /// <summary>Gives the lists of an element back that was read from bytes.</summary>
    public void Dispose()
    {
        if (_ownsDocument)
        {
            _document.Dispose();
        }
    }

    private ref readonly PlainXmlNode Node(int node)
    {
        return ref _document.Nodes[_first + node];
    }

    // The element among some children, which end with the end tag of their parent.
    private int ElementFrom(int node)
    {
        ReadOnlySpan<PlainXmlNode> nodes = _document.Nodes;
        while (true)
        {
            switch (nodes[_first + node].Kind)
            {
                case PlainXmlKind.Element:
                    return node;
                case PlainXmlKind.EndElement:
                    return -1;
                default:
                    node++;
                    break;
            }
        }
    }

    private void Inspect()
    {
        ReadOnlySpan<PlainXmlNode> nodes = _document.Nodes.Slice(_first, NodeCount);
        ReadOnlySpan<byte> bytes = _document.Bytes;
        PlainXmlFlags flags = PlainXmlFlags.None;
        bool isAfterStart = false;
        for (int i = 0; i < nodes.Length; i++)
        {
            ref readonly PlainXmlNode node = ref nodes[i];
            flags |= i == 0 || i == nodes.Length - 1 ? 0 : node.Flags;
            switch (node.Kind)
            {
                case PlainXmlKind.Element:
                    isAfterStart = (node.Flags & PlainXmlFlags.Empty) == 0;
                    IsAsWritten &= isAfterStart || i == 0 || bytes[node.End - 3] == (byte)' ';
                    break;
                case PlainXmlKind.EndElement:
                    IsCompact &= !isAfterStart;
                    isAfterStart = false;
                    break;
                default:
                    bool isAlone = isAfterStart && nodes[i + 1].Kind == PlainXmlKind.EndElement;
                    IsSimple &= isAlone == (node.Kind == PlainXmlKind.Text) && (!isAlone || (node.Flags & PlainXmlFlags.Returns) == 0);
                    IsCompact &= isAlone;
                    isAfterStart = false;
                    break;
            }
        }

        IsAsWritten &= (flags & PlainXmlFlags.Unusual) == 0;
        IsSimple &= !bytes[(nodes[0].Start - 1)..nodes[^1].End].Contains((byte)'&');
    }
}
