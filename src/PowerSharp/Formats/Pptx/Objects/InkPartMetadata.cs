// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Formats.InkML;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>What an <see cref="InkMetadataItem"/> is.</summary>
internal enum InkMetadataKind
{
    /// <summary>An <c>inkml:annotation</c> with text content.</summary>
    Annotation = 0,

    /// <summary>An <c>inkml:annotationXML</c>: XML content, which Office fills with <c>emma</c> and <c>msink</c> markup.</summary>
    AnnotationXml = 1,

    /// <summary>An element of a namespace other than InkML (<c>msink</c> and <c>emma</c> elements, for example), kept as written.</summary>
    ForeignElement = 2,

    /// <summary>An element of the InkML namespace that InkML 1.0 does not define, kept as written.</summary>
    UnknownInkMlElement = 3,
}

/// <summary>
/// Where an item of <see cref="InkPartMetadata"/> stood in the InkML part: the path of the InkML elements that held it, the <c>xml:id</c> of the nearest one that has one,
/// and its position among the child elements of its parent, so that a writer can put it back where it was (spec 15 FR-MED-186).
/// </summary>
/// <param name="Path">The local names of the elements from the root to the parent, separated by <c>/</c>, for example <c>ink/traceGroup</c>.</param>
/// <param name="OwnerId">The <c>xml:id</c> of the parent element, or <see langword="null"/> when it has none.</param>
/// <param name="ChildIndex">The zero-based position of the item among all child elements of its parent, known and unknown ones.</param>
internal sealed record InkMetadataAnchor(string Path, string? OwnerId, int ChildIndex);

/// <summary>One annotation or foreign element of an InkML part with its place (spec 15 FR-MED-186, SR-MED-071).</summary>
/// <param name="Kind">What the item is.</param>
/// <param name="Anchor">Where it stood.</param>
/// <param name="NamespaceUri">The namespace of the element; empty for none.</param>
/// <param name="LocalName">The local name of the element.</param>
/// <param name="Xml">The element with its content as the safe reader gives it back (attribute order and content kept; the quote style and the empty-element form are normalized).</param>
/// <param name="Namespaces">The namespace declarations in scope where the element stood, <c>xml</c> excluded; the element's own declarations are in <paramref name="Xml"/>.</param>
/// <param name="Type">The <c>type</c> attribute of an annotation, or <see langword="null"/>.</param>
internal sealed record InkMetadataItem(
    InkMetadataKind Kind,
    InkMetadataAnchor Anchor,
    string NamespaceUri,
    string LocalName,
    string Xml,
    IReadOnlyList<PreservedNamespace> Namespaces,
    string? Type);

/// <summary>An attribute in a namespace other than none, XML and XMLNS on an InkML element, such as an Office <c>msink</c> attribute (spec 15 FR-MED-186).</summary>
/// <param name="Owner">The element that carries the attribute: its path, <c>xml:id</c> and position among the children of its parent.</param>
/// <param name="OwnerLocalName">The local name of the element that carries the attribute.</param>
/// <param name="NamespaceUri">The namespace of the attribute.</param>
/// <param name="Prefix">The prefix as written.</param>
/// <param name="LocalName">The local name of the attribute.</param>
/// <param name="Value">The value, unescaped.</param>
internal sealed record InkForeignAttribute(InkMetadataAnchor Owner, string OwnerLocalName, string NamespaceUri, string Prefix, string LocalName, string Value);

/// <summary>
/// What an InkML part holds besides the traces and brushes that the ink model describes: the annotations, the elements of other namespaces that Office writes (<c>msink</c>, <c>emma</c>),
/// the attributes of other namespaces, and the namespace declarations of the root (spec 15 FR-MED-186). The part itself is preserved as a whole while nothing changes; this snapshot is
/// what a writer needs to carry that content into a part it rewrites (FR-MED-187).
/// </summary>
internal sealed class InkPartMetadata
{
    /// <summary>Gets a snapshot of a part that has nothing of the kind.</summary>
    public static InkPartMetadata Empty { get; } = new(null, [], [], []);

    /// <summary>Initializes a snapshot.</summary>
    /// <param name="documentId">The <c>documentID</c> attribute of the root, or <see langword="null"/>.</param>
    /// <param name="rootNamespaces">The namespace declarations of the start tag of the root, in order.</param>
    /// <param name="items">The annotations and foreign elements in document order.</param>
    /// <param name="attributes">The attributes of other namespaces in document order.</param>
    public InkPartMetadata(
        string? documentId,
        IReadOnlyList<PreservedNamespace> rootNamespaces,
        IReadOnlyList<InkMetadataItem> items,
        IReadOnlyList<InkForeignAttribute> attributes)
    {
        DocumentId = documentId;
        RootNamespaces = rootNamespaces;
        Items = items;
        Attributes = attributes;
    }

    /// <summary>Gets the <c>documentID</c> attribute of the root, or <see langword="null"/>.</summary>
    public string? DocumentId { get; }

    /// <summary>Gets the namespace declarations of the root, in order: the prefixes the Office elements use (<c>msink</c>, <c>emma</c>) are declared there.</summary>
    public IReadOnlyList<PreservedNamespace> RootNamespaces { get; }

    /// <summary>Gets the annotations and foreign elements in document order.</summary>
    public IReadOnlyList<InkMetadataItem> Items { get; }

    /// <summary>Gets the attributes of other namespaces in document order.</summary>
    public IReadOnlyList<InkForeignAttribute> Attributes { get; }

    /// <summary>Gets a value indicating whether there is nothing besides the root declarations.</summary>
    public bool IsEmpty => Items.Count == 0 && Attributes.Count == 0;

    /// <summary>
    /// Writes one item where the writer is: the element with the declarations of the namespaces it needs, as an element of the part being written.
    /// </summary>
    /// <param name="writer">The writer, inside the element that holds the item.</param>
    /// <param name="item">The item.</param>
    /// <param name="scope">The operation, which gives the limits for reading the item back.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(XmlWriter writer, InkMetadataItem item, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(scope);
        // The item was read from a well-formed part, so its text parses again once the declarations that were in scope are put around it. The safe reader gives the
        // limits and refuses a document type declaration; the wrapper is an element of this method, never written.
        var wrapper = new StringBuilder("<w");
        foreach (PreservedNamespace declaration in item.Namespaces)
        {
            _ = wrapper.Append(declaration.Prefix.Length == 0 ? " xmlns=\"" : " xmlns:" + declaration.Prefix + "=\"")
                .Append(System.Net.WebUtility.HtmlEncode(declaration.NamespaceUri))
                .Append('"');
        }

        _ = wrapper.Append('>').Append(item.Xml).Append("</w>");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(wrapper.ToString()), writable: false);
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope);
        _ = reader.Read();
        _ = reader.Read();
        _ = reader.MoveToContent();
        writer.WriteNode(reader, defattr: true);
    }

    /// <summary>
    /// Collects the metadata of an InkML part in one pass with the safe XML reader (<see cref="SafeXml"/>): no document type declaration, no resolver, the XML limits of the operation.
    /// </summary>
    /// <param name="content">The bytes of the part.</param>
    /// <param name="scope">The operation, which gives the XML limits and the cancellation.</param>
    /// <param name="partName">The part name that limit failures name, or <see langword="null"/>.</param>
    /// <returns>The snapshot, or <see cref="Empty"/> when the part is not well-formed InkML (the InkML reader has reported it).</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static InkPartMetadata Collect(byte[] content, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, partName);
            return new Collector(reader).Run();
        }
        catch (XmlException)
        {
            return Empty;
        }
    }

    // The elements of InkML 1.0 (W3C Recommendation 2011-09-20, section 3 and the schema in appendix A). An element of the InkML namespace that is not here is kept as an unknown element.
    private static readonly HashSet<string> s_inkMlElements = new(StringComparer.Ordinal)
    {
        "ink", "definitions", "context", "brush", "brushProperty", "canvas", "canvasTransform", "traceFormat", "channel", "intermittentChannels", "regularChannels",
        "inkSource", "sampleRate", "latency", "activeArea", "sourceProperty", "channelProperties", "channelProperty", "timestamp", "mapping", "bind", "matrix", "affine",
        "trace", "traceGroup", "traceView", "annotation", "annotationXML",
    };

    private sealed class Collector
    {
        private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
        private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

        private readonly XmlReader _reader;
        private readonly List<InkMetadataItem> _items = [];
        private readonly List<InkForeignAttribute> _attributes = [];
        private readonly List<Frame> _stack = [];
        private string? _documentId;
        private List<PreservedNamespace> _rootNamespaces = [];

        public Collector(XmlReader reader)
        {
            _reader = reader;
        }

        public InkPartMetadata Run()
        {
            if (!_reader.Read() || _reader.MoveToContent() != XmlNodeType.Element
                || !string.Equals(_reader.NamespaceURI, InkMLReader.Namespace, StringComparison.Ordinal)
                || !string.Equals(_reader.LocalName, "ink", StringComparison.Ordinal))
            {
                return Empty;
            }

            ReadRoot();
            if (_reader.IsEmptyElement)
            {
                return Build();
            }

            _ = _reader.Read();
            while (_stack.Count > 0 && !_reader.EOF)
            {
                switch (_reader.NodeType)
                {
                    case XmlNodeType.Element:
                        ReadElement();
                        break;
                    case XmlNodeType.EndElement:
                        _stack.RemoveAt(_stack.Count - 1);
                        _ = _reader.Read();
                        break;
                    default:
                        _ = _reader.Read();
                        break;
                }
            }

            return Build();
        }

        private InkPartMetadata Build()
        {
            return new InkPartMetadata(_documentId, _rootNamespaces, _items, _attributes);
        }

        private void ReadRoot()
        {
            _documentId = _reader.GetAttribute("documentID");
            var declarations = new List<PreservedNamespace>();
            if (_reader.MoveToFirstAttribute())
            {
                do
                {
                    if (string.Equals(_reader.NamespaceURI, XmlnsNamespace, StringComparison.Ordinal))
                    {
                        declarations.Add(new PreservedNamespace(_reader.Prefix.Length == 0 ? string.Empty : _reader.LocalName, _reader.Value));
                    }
                }
                while (_reader.MoveToNextAttribute());
                _ = _reader.MoveToElement();
            }

            _rootNamespaces = declarations;
            var root = new Frame("ink", _reader.GetAttribute("id", XmlNamespace));
            CollectForeignAttributes(new InkMetadataAnchor(string.Empty, null, 0), "ink");
            if (!_reader.IsEmptyElement)
            {
                _stack.Add(root);
            }
        }

        // The reader is on an element inside the root. It is either taken whole (and the reader moves past it) or entered.
        private void ReadElement()
        {
            Frame parent = _stack[^1];
            var anchor = new InkMetadataAnchor(parent.Path, parent.Id, parent.Children++);
            string namespaceUri = _reader.NamespaceURI;
            string localName = _reader.LocalName;
            bool isInkMl = string.Equals(namespaceUri, InkMLReader.Namespace, StringComparison.Ordinal);
            if (isInkMl && localName is "annotation" or "annotationXML")
            {
                TakeWhole(anchor, localName == "annotation" ? InkMetadataKind.Annotation : InkMetadataKind.AnnotationXml);
                return;
            }

            if (!isInkMl)
            {
                TakeWhole(anchor, InkMetadataKind.ForeignElement);
                return;
            }

            if (!s_inkMlElements.Contains(localName))
            {
                TakeWhole(anchor, InkMetadataKind.UnknownInkMlElement);
                return;
            }

            CollectForeignAttributes(anchor, localName);
            var frame = new Frame(parent.Path + "/" + localName, _reader.GetAttribute("id", XmlNamespace));
            if (_reader.IsEmptyElement)
            {
                _ = _reader.Read();
                return;
            }

            _stack.Add(frame);
            _ = _reader.Read();
        }

        private void TakeWhole(InkMetadataAnchor anchor, InkMetadataKind kind)
        {
            string namespaceUri = _reader.NamespaceURI;
            string localName = _reader.LocalName;
            string? type = kind is InkMetadataKind.Annotation or InkMetadataKind.AnnotationXml ? _reader.GetAttribute("type") : null;
            IReadOnlyList<PreservedNamespace> namespaces = NamespacesInScope();
            string xml = _reader.ReadOuterXml();
            _items.Add(new InkMetadataItem(kind, anchor, namespaceUri, localName, xml, namespaces, type));
        }

        // Attributes of an InkML element that are in a namespace of their own: not xml:, not xmlns.
        private void CollectForeignAttributes(InkMetadataAnchor owner, string ownerLocalName)
        {
            if (_reader.AttributeCount == 0 || !_reader.MoveToFirstAttribute())
            {
                return;
            }

            do
            {
                string namespaceUri = _reader.NamespaceURI;
                if (namespaceUri.Length != 0
                    && !string.Equals(namespaceUri, XmlnsNamespace, StringComparison.Ordinal)
                    && !string.Equals(namespaceUri, XmlNamespace, StringComparison.Ordinal))
                {
                    _attributes.Add(new InkForeignAttribute(owner, ownerLocalName, namespaceUri, _reader.Prefix, _reader.LocalName, _reader.Value));
                }
            }
            while (_reader.MoveToNextAttribute());
            _ = _reader.MoveToElement();
        }

        private List<PreservedNamespace> NamespacesInScope()
        {
            var list = new List<PreservedNamespace>();
            if (_reader is IXmlNamespaceResolver resolver)
            {
                foreach (KeyValuePair<string, string> pair in resolver.GetNamespacesInScope(XmlNamespaceScope.ExcludeXml))
                {
                    list.Add(new PreservedNamespace(pair.Key, pair.Value));
                }

                list.Sort(static (a, b) => string.CompareOrdinal(a.Prefix, b.Prefix));
            }

            return list;
        }

        private sealed class Frame
        {
            public Frame(string path, string? id)
            {
                Path = path;
                Id = id;
            }

            public string Path { get; }

            public string? Id { get; }

            public int Children { get; set; }
        }
    }
}
