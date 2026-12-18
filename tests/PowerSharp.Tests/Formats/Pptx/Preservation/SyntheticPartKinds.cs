// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>The made-up part kinds that the injection test of TR-ARC-002 reads and writes through the preservation framework (T21.03.07).</summary>
internal enum SyntheticKind
{
    /// <summary>
    /// <c>p:synFlat</c>: a root with <c>p:item</c> children, each of which may hold an <c>p:extLst</c>, and a <c>p:extLst</c> of its own. Every child that the
    /// kind does not read is kept by the recorder itself, at <c>BeforeChild</c>, with the numbering that the recorder derives from the dispatch.
    /// </summary>
    Flat,

    /// <summary>
    /// <c>p:synPaged</c>: a root with the children <c>p:head</c>, <c>p:body</c> and <c>p:foot</c> and a <c>p:extLst</c>; the body holds <c>p:item</c> children and
    /// a <c>p:extLst</c>. Its mapper places two children of the PresentationML namespace itself: a <c>p:aside</c> in the body stays with the known child in front of
    /// it (<c>AfterChild</c>), and a <c>p:meta</c> of the root belongs to the part as a whole (<c>PartLevel</c>, written in front of the root's extension list).
    /// </summary>
    Paged,
}

/// <summary>The namespaces and names of the synthetic part kinds.</summary>
internal static class SyntheticNames
{
    public const string PartName = "/ppt/synthetic/part1.xml";

    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>An ignorable namespace that nothing understands.</summary>
    public const string X = "urn:powersharp:test:x";

    /// <summary>A second ignorable namespace that nothing understands.</summary>
    public const string Y = "urn:powersharp:test:y";

    /// <summary>A namespace that is neither understood nor ignorable.</summary>
    public const string Z = "urn:powersharp:test:z";

    /// <summary>The namespace of the content that the extension of the kinds models (<c>e:known</c>).</summary>
    public const string E = "urn:powersharp:test:e";

    /// <summary>The URI of the extension that the kinds model, under every element that has an extension list.</summary>
    public const string KnownUri = "{5C0A0D01-3E2B-4A59-9C61-7D3E1F00A001}";

    /// <summary>The URI of an extension that no kind models.</summary>
    public const string UnknownUri = "{5C0A0D01-3E2B-4A59-9C61-7D3E1F00B002}";

    public static string RootName(SyntheticKind kind)
    {
        return kind == SyntheticKind.Flat ? "synFlat" : "synPaged";
    }
}

/// <summary>
/// A node of a synthetic part: the element's local name, its <c>v</c> attribute, and its known children in document order. The children are adopted, not
/// attached through a model collection, because a collection shifts the anchors of the node's preserved content for every child it takes (see the
/// report of T21.03.07): a reader that attached each child as it read it would move the payloads in front of it behind it.
/// </summary>
internal sealed class SyntheticNode : ModelNode
{
    private readonly List<SyntheticNode> _children = [];

    public SyntheticNode(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public int Value { get; set; }

    public IReadOnlyList<SyntheticNode> Children => _children;

    internal override string DiagnosticName => "SyntheticNode '" + Name + "'";

    public SyntheticNode AddChild(SyntheticNode child)
    {
        _children.Add(child);
        return Adopt(child);
    }
}
/// <summary>A synthetic part as read: the model, the layouts that the part keeps beside it for the save, and the operation that read it.</summary>
internal sealed class SyntheticPart
{
    public SyntheticPart(SyntheticKind kind, OperationScope scope, CollectingDiagnosticsSink sink)
    {
        Kind = kind;
        Scope = scope;
        Sink = sink;
        Root = new SyntheticNode(SyntheticNames.RootName(kind));
    }

    public SyntheticKind Kind { get; }

    public OperationScope Scope { get; }

    public CollectingDiagnosticsSink Sink { get; }

    /// <summary>Gets the root node; the other nodes are its descendants, <see cref="SyntheticNode.Name"/> is the local name of their element and <see cref="SyntheticNode.Value"/> their <c>v</c> attribute.</summary>
    public SyntheticNode Root { get; }

    /// <summary>Gets or sets the markup-compatibility values of the part as read, which order the tokens on the root of the save.</summary>
    public McePartContext? Context { get; set; }

    /// <summary>Gets or sets the alternate-content blocks of the part.</summary>
    public AlternateContentLayout Layout { get; set; } = AlternateContentLayout.Empty;

    /// <summary>Gets the extension list layout of each node that had one.</summary>
    public Dictionary<SyntheticNode, ExtensionListLayout> Extensions { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the <c>n</c> attribute of the modelled extension (<c>e:known</c>) of each node that has one.</summary>
    public Dictionary<SyntheticNode, string> KnownExtensions { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the nodes in document order, the root first.</summary>
    public IEnumerable<SyntheticNode> Nodes()
    {
        var pending = new Stack<SyntheticNode>();
        pending.Push(Root);
        while (pending.Count > 0)
        {
            SyntheticNode node = pending.Pop();
            yield return node;
            for (int i = node.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(node.Children[i]);
            }
        }
    }

    /// <summary>Counts the diagnostics with a code that the operation of the part reported.</summary>
    public int Count(string code)
    {
        return Sink.Diagnostics.Count(d => d.Code.Value == code);
    }
}

/// <summary>
/// Reads and writes the synthetic part kinds through the preservation framework, as a part mapper of an area chapter does (spec 21 sections 6.2, 6.3 and 5.6): the
/// recorder and the alternate-content preserver on the read, the extension list handler, and the emitter and the alternate-content save on the write. The kinds read
/// and write only what they model, which is the <c>v</c> attribute, the <c>p:item</c>, <c>p:head</c>, <c>p:body</c> and <c>p:foot</c> elements and one extension;
/// everything else is the framework's.
/// </summary>
internal static class SyntheticPartKinds
{
    private const string NodeAttribute = "v";

    // The namespace of the content of the modelled extension is understood: the kinds read what they read from it.
    private static readonly MceOptions s_mceOptions = PptxUnderstoodNamespaces.MceOptions with { Understood = PptxUnderstoodNamespaces.Default.With(SyntheticNames.E) };

    /// <summary>Reads the text of a part of a synthetic kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="xml">The part, as text.</param>
    /// <returns>The model and the layouts of the read.</returns>
    public static SyntheticPart Read(SyntheticKind kind, string xml)
    {
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var part = new SyntheticPart(kind, scope, sink);
        new Reading(part).Run(xml);
        return part;
    }

    /// <summary>Writes a part of a synthetic kind as a part writer does and returns the bytes of the part.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Write(SyntheticPart part)
    {
        using var stream = new MemoryStream();
        new Writing(part, stream).Run();
        return stream.ToArray();
    }

    /// <summary>The canonical serialization of a node, which the alternate-content strategy hashes: its element with its value.</summary>
    internal static void Canonical(XmlWriter writer, ModelNode node)
    {
        var test = (SyntheticNode)node;
        writer.WriteStartElement("p", test.Name, SyntheticNames.P);
        writer.WriteAttributeString(NodeAttribute, test.Value.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    private static PptxExtensionTable CreateExtensionTable(SyntheticPart part)
    {
        ImmutableArray<PptxExtensionParent> parents =
        [
            new(SyntheticNames.P, "synFlat"),
            new(SyntheticNames.P, "synPaged"),
            new(SyntheticNames.P, "item"),
            new(SyntheticNames.P, "head"),
            new(SyntheticNames.P, "body"),
            new(SyntheticNames.P, "foot"),
        ];
        var known = new PptxExtensionRow(
            parents,
            SyntheticNames.KnownUri,
            "e:known",
            SyntheticNames.E,
            PptxExtensionStatus.Confirmed,
            "test",
            [7],
            (context, reader, owner) =>
            {
                // The ext element: the value of the n attribute of its e:known child.
                string? value = null;
                if (!reader.IsEmptyElement)
                {
                    int depth = reader.Depth;
                    while (reader.Read() && reader.Depth > depth)
                    {
                        if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "known" && reader.NamespaceURI == SyntheticNames.E)
                        {
                            value ??= reader.GetAttribute("n");
                        }
                    }
                }

                part.KnownExtensions[(SyntheticNode)owner] = value ?? string.Empty;
            },
            (writer, owner) =>
            {
                writer.StartElement("e", "known");
                writer.WriteAttribute("n", part.KnownExtensions[(SyntheticNode)owner]);
                writer.EndElement();
            },
            owner => part.KnownExtensions.ContainsKey((SyntheticNode)owner));
        return new PptxExtensionTable([known]);
    }

    // What the mapper knows of the children of the container that it is reading: for each element of the processed view, whether it is a known child of the node.
    private sealed class Container
    {
        public Container(SyntheticNode node, bool mapped)
        {
            Node = node;
            Mapped = mapped;
        }

        public SyntheticNode Node { get; }

        /// <summary>Gets a value indicating whether the mapper places some children itself and so gives the recorder a child-index map.</summary>
        public bool Mapped { get; }

        public List<bool> Known { get; } = [];

        public int KnownBefore(int childIndex)
        {
            int count = 0;
            for (int i = 0; i < childIndex && i < Known.Count; i++)
            {
                if (Known[i])
                {
                    count++;
                }
            }

            return count;
        }
    }

    private sealed class Reading
    {
        private readonly SyntheticPart _part;
        private readonly List<Container> _containers = [];
        private PptxReadContext _context = null!;
        private PptxPartReader _reader = null!;
        private PreservedXmlRecorder _recorder = null!;
        private AlternateContentPreserver _preserver = null!;
        private PptxElementHandlerTable _table = null!;
        private ExtensionListHandler _extensions = null!;

        public Reading(SyntheticPart part)
        {
            _part = part;
        }

        private Container Current => _containers[^1];

        public void Run(string xml)
        {
            _context = new PptxReadContext(_part.Scope, mceOptions: s_mceOptions);
            using PptxPartReader reader = _context.OpenStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)), SyntheticNames.PartName, ownsStream: true);
            _reader = reader;
            _recorder = new PreservedXmlRecorder(reader, _part.Root, _part.Scope);
            _preserver = new AlternateContentPreserver(_recorder, reader);
            _extensions = new ExtensionListHandler(CreateExtensionTable(_part));
            _table = CreateTable();
            while (reader.Read() && reader.NodeType != XmlNodeType.Element)
            {
            }

            ReadNode(_part.Root);
            while (reader.Read())
            {
            }

            _part.Layout = _preserver.Complete(Canonical);
            _part.Context = reader.Mce.PartContext;
        }

        private PptxElementHandlerTable CreateTable()
        {
            ImmutableArray<PartKind> kinds = [PartKind.Unknown];
            PptxElementReadHandler node = (context, reader, owner) => ReadChild((SyntheticNode)owner);
            PptxElementReadHandler list = (context, reader, owner) => ReadExtensionList((SyntheticNode)owner);
            return new PptxElementHandlerTable(
            [
                new PptxElementHandlerRow(kinds, null, "item", 7, node),
                new PptxElementHandlerRow(kinds, null, "head", 7, node),
                new PptxElementHandlerRow(kinds, null, "body", 7, node),
                new PptxElementHandlerRow(kinds, null, "foot", 7, node),
                new PptxElementHandlerRow(kinds, "body", "item", 7, node),
                new PptxElementHandlerRow(kinds, null, "extLst", 7, list),
                new PptxElementHandlerRow(kinds, "item", "extLst", 7, list),
                new PptxElementHandlerRow(kinds, "head", "extLst", 7, list),
                new PptxElementHandlerRow(kinds, "body", "extLst", 7, list),
                new PptxElementHandlerRow(kinds, "foot", "extLst", 7, list),
            ]);
        }

        // The element with the reader's current start tag is the node: enter its frame, read what the kind models, keep the attributes it does not, and dispatch its children.
        private void ReadNode(SyntheticNode node)
        {
            bool mapped = _part.Kind == SyntheticKind.Paged && (ReferenceEquals(node, _part.Root) || node.Name == "body");
            var container = new Container(node, mapped);
            _containers.Add(container);
            using (_preserver.Enter(node, mapped ? container.KnownBefore : null))
            {
                node.Value = int.Parse(_reader.GetAttribute(NodeAttribute) ?? "0", CultureInfo.InvariantCulture);
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0 && localName == NodeAttribute);
                PptxUnhandledChildHandler unhandled = _preserver.UnhandledChild;
                if (mapped)
                {
                    unhandled = (in PptxUnhandledChild child, PptxPartReader reader) => Route(container, in child, reader);
                }

                _ = _table.ReadChildren(_context, _reader, PartKind.Unknown, node, unhandled);
            }

            _containers.RemoveAt(_containers.Count - 1);
        }

        private void ReadChild(SyntheticNode parent)
        {
            Current.Known.Add(true);
            var child = new SyntheticNode(_reader.LocalName);
            _ = parent.AddChild(child);
            ReadNode(child);
        }

        private void ReadExtensionList(SyntheticNode owner)
        {
            Current.Known.Add(false);
            _part.Extensions[owner] = _extensions.Read(_context, _reader, _recorder, SyntheticNames.P, owner.Name, owner);
        }

        // The mapper of the paged kind: a p:aside of the body stays with the known child in front of it, a p:meta of the root belongs to the part, and the
        // recorder keeps every other child in front of the next known child.
        private void Route(Container container, in PptxUnhandledChild child, PptxPartReader reader)
        {
            int knownBefore = container.KnownBefore(child.ChildIndex);
            container.Known.Add(false);
            if (child.Namespace == SyntheticNames.P && child.LocalName == "aside" && container.Node.Name == "body")
            {
                _ = _recorder.RecordElement(knownBefore > 0 ? PreservedAnchor.AfterChild(knownBefore - 1) : PreservedAnchor.BeforeChild(0));
            }
            else if (child.Namespace == SyntheticNames.P && child.LocalName == "meta" && ReferenceEquals(container.Node, _part.Root))
            {
                _ = _recorder.RecordElement(PreservedAnchor.PartLevel);
            }
            else
            {
                _preserver.UnhandledChild(in child, reader);
            }
        }
    }

    private sealed class Writing
    {
        private readonly SyntheticPart _part;
        private readonly Stream _stream;
        private PptxXmlWriter _writer = null!;
        private PreservedXmlEmitter _emitter = null!;
        private AlternateContentSave _save = null!;
        private ExtensionListHandler _extensions = null!;

        public Writing(SyntheticPart part, Stream stream)
        {
            _part = part;
            _stream = stream;
        }

        public void Run()
        {
            using var writer = new PptxXmlWriter(_stream, _part.Scope, SyntheticNames.PartName);
            _writer = writer;
            _emitter = new PreservedXmlEmitter(_part.Scope, _part.Context, SyntheticNames.PartName);
            _save = _part.Layout.PrepareSave(Canonical, _part.Scope, SyntheticNames.PartName);
            _extensions = new ExtensionListHandler(CreateExtensionTable(_part));

            // Every payload of the part is planned before the root is written, as the root declares what the payloads need.
            foreach (SyntheticNode node in _part.Nodes())
            {
                _ = _save.Plan(_emitter, node);
            }

            var order = new NamespaceOrder("p", SyntheticNames.P);
            _ = order.UseKnown("a");
            _ = order.UseKnown("r");
            if (_part.KnownExtensions.Count > 0)
            {
                _ = order.Use("e", SyntheticNames.E);
            }

            _emitter.StartRoot(writer, _part.Root.Name, order);
            WriteContent(_part.Root, isRoot: true);
            writer.EndElement();
            writer.Complete();
        }

        // The start tag is open: the value, the preserved attributes, then the gaps and the known children, the part-level payloads of the root and the extension list.
        private void WriteContent(SyntheticNode node, bool isRoot)
        {
            _writer.WriteInt32("v", node.Value);
            _ = _emitter.WriteAttributes(_writer.Writer, node);
            int count = node.Children.Count;
            for (int i = 0; i < count; i++)
            {
                _ = _save.WriteGap(_writer.Writer, _emitter, node, i, Canonical);
                SyntheticNode child = node.Children[i];
                if (!_save.IsCovered(child))
                {
                    _writer.StartElement("p", child.Name);
                    WriteContent(child, isRoot: false);
                    _writer.EndElement();
                }
            }

            _ = _save.WriteGap(_writer.Writer, _emitter, node, count, Canonical);
            if (isRoot)
            {
                _ = _emitter.WritePartLevel(_writer.Writer, node);
            }

            _part.Extensions.TryGetValue(node, out ExtensionListLayout? layout);
            _ = _extensions.Write(_writer, "p", SyntheticNames.P, node.Name, node, node.Preserved, layout, _emitter.WritePreserved);
        }
    }
}
