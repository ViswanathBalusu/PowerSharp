// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>An attribute of an element that the style index holds, with the namespace it was written in (FR-ODP-050).</summary>
/// <param name="Namespace">The namespace of the table that <paramref name="NamespaceUri"/> is, or <see cref="OdfNamespace.Unknown"/> for a foreign one and for no namespace.</param>
/// <param name="NamespaceUri">The namespace name as written; empty for an attribute without a namespace.</param>
/// <param name="LocalName">The local name, without a prefix.</param>
/// <param name="Prefix">The prefix the document used; empty for none. It plays no part in matching.</param>
/// <param name="Value">The attribute value, as the XML reader delivered it (line breaks and entities already normalized).</param>
internal readonly record struct OdfStyleAttribute(OdfNamespace Namespace, string NamespaceUri, string LocalName, string Prefix, string Value);

/// <summary>
/// One element of a style part with its attributes, children and text, held after the reader has moved on (FR-ODP-050). The style index keeps the
/// elements that style resolution looks at (property elements, <c>style:map</c>, named drawing resources, list styles, data styles) this way, because
/// the part is read once, forward only, and never as a DOM (FR-ODP-030): the trees are small and bounded by the size of the part, which the XML limits
/// bound.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is dropped: the attributes of every namespace, in document order, the children of every namespace, and the text. A namespace is matched by
/// URI (<see cref="Namespace"/>), never by prefix. Comments and processing instructions are not kept. The text is the character data directly inside
/// the element (<c>number:text</c> holds its separators this way); white space between child elements is not text, so an element that has
/// children and only white space around them has an empty <see cref="Text"/>, while an element without children keeps its text as written,
/// including a text of spaces only.
/// </para>
/// </remarks>
internal sealed class OdfStyleElement
{
    private static readonly OdfStyleAttribute[] s_noAttributes = [];
    private static readonly OdfStyleElement[] s_noChildren = [];

    private readonly OdfStyleAttribute[] _attributes;
    private readonly OdfStyleElement[] _children;

    /// <summary>Initializes an element.</summary>
    /// <param name="namespaceUri">The namespace name of the element; empty for none.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="prefix">The prefix the document used; empty for none.</param>
    /// <param name="attributes">The attributes, in document order.</param>
    /// <param name="children">The child elements, in document order.</param>
    /// <param name="text">The character data directly inside the element.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfStyleElement(
        string namespaceUri,
        string localName,
        string prefix,
        IReadOnlyList<OdfStyleAttribute> attributes,
        IReadOnlyList<OdfStyleElement> children,
        string text)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(text);
        NamespaceUri = namespaceUri;
        Namespace = OdfNamespaces.Identify(namespaceUri);
        LocalName = localName;
        Prefix = prefix;
        _attributes = attributes.Count == 0 ? s_noAttributes : [.. attributes];
        _children = children.Count == 0 ? s_noChildren : [.. children];
        Text = text;
    }

    // The arrays are the element's own: the builder hands them over without a copy.
    private OdfStyleElement(string namespaceUri, string localName, string prefix, OdfStyleAttribute[] attributes, OdfStyleElement[] children, string text)
    {
        NamespaceUri = namespaceUri;
        Namespace = OdfNamespaces.Identify(namespaceUri);
        LocalName = localName;
        Prefix = prefix;
        _attributes = attributes;
        _children = children;
        Text = text;
    }

    /// <summary>Gets the namespace name of the element as written; empty for none.</summary>
    public string NamespaceUri { get; }

    /// <summary>Gets the namespace of the element, or <see cref="OdfNamespace.Unknown"/> for a foreign one (FR-ODP-033).</summary>
    public OdfNamespace Namespace { get; }

    /// <summary>Gets the local name of the element.</summary>
    public string LocalName { get; }

    /// <summary>Gets the prefix the document used; empty for none.</summary>
    public string Prefix { get; }

    /// <summary>Gets the attributes in document order. Namespace declarations are not among them.</summary>
    public IReadOnlyList<OdfStyleAttribute> Attributes => _attributes;

    /// <summary>Gets the child elements in document order.</summary>
    public IReadOnlyList<OdfStyleElement> Children => _children;

    /// <summary>Gets the character data directly inside the element, see the remarks of the type.</summary>
    public string Text { get; }

    /// <summary>Tells whether the element is in a namespace of the table and has a local name.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when both match; the comparison of the name is ordinal.</returns>
    public bool Is(OdfNamespace ns, string localName)
    {
        return Namespace == ns && ns != OdfNamespace.Unknown && string.Equals(LocalName, localName, StringComparison.Ordinal);
    }

    /// <summary>Gets the value of an attribute of a namespace of the table.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The value, or <see langword="null"/> when the element has no such attribute.</returns>
    public string? GetAttribute(OdfNamespace ns, string localName)
    {
        if (ns == OdfNamespace.Unknown)
        {
            return null;
        }

        foreach (OdfStyleAttribute attribute in _attributes)
        {
            if (attribute.Namespace == ns && string.Equals(attribute.LocalName, localName, StringComparison.Ordinal))
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <summary>Gets the value of an attribute by namespace name, for a foreign namespace or an attribute without one.</summary>
    /// <param name="namespaceUri">The namespace name; empty for an attribute without a namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The value, or <see langword="null"/> when the element has no such attribute.</returns>
    public string? GetAttribute(string namespaceUri, string localName)
    {
        foreach (OdfStyleAttribute attribute in _attributes)
        {
            if (string.Equals(attribute.NamespaceUri, namespaceUri, StringComparison.Ordinal)
                && string.Equals(attribute.LocalName, localName, StringComparison.Ordinal))
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <summary>Gets the first child element in a namespace of the table with a local name.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The child, or <see langword="null"/> when there is none.</returns>
    public OdfStyleElement? FindChild(OdfNamespace ns, string localName)
    {
        foreach (OdfStyleElement child in _children)
        {
            if (child.Is(ns, localName))
            {
                return child;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads the element the reader is on, with everything below it, and moves the reader behind it, as <see cref="XmlReader.Skip"/> does: a loop that
    /// reads on must look at the node the reader is on before it calls <see cref="XmlReader.Read"/>.
    /// </summary>
    /// <param name="reader">The reader, on the start tag of an element (or an empty element).</param>
    /// <param name="scope">The operation scope; its cancellation is honoured at every element.</param>
    /// <returns>The element. The depth of the tree is bounded by the XML depth limit that the reader enforces, and the reading does not recurse.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reader"/> is not on an element.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static OdfStyleElement Read(XmlReader reader, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(scope);
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on an element.", nameof(reader));
        }

        scope.Cancellation.ThrowIfCancellationRequested();
        var root = new Builder(reader);
        if (reader.IsEmptyElement)
        {
            _ = reader.Read();
            return root.Build();
        }

        var open = new Stack<Builder>();
        open.Push(root);
        _ = reader.Read();
        while (open.Count > 0 && !reader.EOF)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    scope.Cancellation.ThrowIfCancellationRequested();
                    var child = new Builder(reader);
                    if (reader.IsEmptyElement)
                    {
                        open.Peek().Add(child.Build());
                    }
                    else
                    {
                        open.Push(child);
                    }

                    _ = reader.Read();
                    break;
                case XmlNodeType.EndElement:
                    OdfStyleElement finished = open.Pop().Build();
                    if (open.Count > 0)
                    {
                        open.Peek().Add(finished);
                    }
                    else
                    {
                        _ = reader.Read();
                        return finished;
                    }

                    _ = reader.Read();
                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    open.Peek().AddText(reader.Value);
                    _ = reader.Read();
                    break;
                default:
                    _ = reader.Read();
                    break;
            }
        }

        // The reader ended inside the element: it is not well-formed, which the reader reports itself. Close what is open so that nothing is lost.
        OdfStyleElement last = open.Pop().Build();
        while (open.Count > 0)
        {
            open.Peek().Add(last);
            last = open.Pop().Build();
        }

        return last;
    }

    /// <summary>Collects the parts of an element while the reader is inside it.</summary>
    private sealed class Builder
    {
        private readonly string _namespaceUri;
        private readonly string _localName;
        private readonly string _prefix;
        private readonly OdfStyleAttribute[] _attributes;
        private List<OdfStyleElement>? _children;
        private StringBuilder? _text;

        public Builder(XmlReader reader)
        {
            _namespaceUri = reader.NamespaceURI;
            _localName = reader.LocalName;
            _prefix = reader.Prefix;
            _attributes = ReadAttributes(reader);
        }

        public void Add(OdfStyleElement child)
        {
            (_children ??= []).Add(child);
        }

        public void AddText(string text)
        {
            _ = (_text ??= new StringBuilder()).Append(text);
        }

        public OdfStyleElement Build()
        {
            string text = string.Empty;
            if (_text is { Length: > 0 })
            {
                text = _text.ToString();
                if (_children is { Count: > 0 } && IsXmlWhiteSpace(text))
                {
                    text = string.Empty;
                }
            }

            return new OdfStyleElement(_namespaceUri, _localName, _prefix, _attributes, _children is { Count: > 0 } ? [.. _children] : s_noChildren, text);
        }

        private static OdfStyleAttribute[] ReadAttributes(XmlReader reader)
        {
            if (!reader.HasAttributes)
            {
                return s_noAttributes;
            }

            var attributes = new List<OdfStyleAttribute>(reader.AttributeCount);
            try
            {
                if (reader.MoveToFirstAttribute())
                {
                    do
                    {
                        if (string.Equals(reader.NamespaceURI, "http://www.w3.org/2000/xmlns/", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        string uri = reader.NamespaceURI;
                        attributes.Add(new OdfStyleAttribute(OdfNamespaces.Identify(uri), uri, reader.LocalName, reader.Prefix, reader.Value));
                    }
                    while (reader.MoveToNextAttribute());
                }
            }
            finally
            {
                _ = reader.MoveToElement();
            }

            return attributes.Count == 0 ? s_noAttributes : [.. attributes];
        }

        private static bool IsXmlWhiteSpace(string text)
        {
            foreach (char c in text)
            {
                if (c is not (' ' or '\t' or '\r' or '\n'))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
