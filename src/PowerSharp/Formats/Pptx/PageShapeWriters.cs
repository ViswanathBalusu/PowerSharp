// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The writers of the shapes of one page part, as the saver registers them with the shape-tree write (spec 09 section 5.1, spec 21 section 6.2, FR-PPTX-021, T21.22.03): the counterpart of
/// <see cref="PageShapeReaders"/>, with one instance for each part that is written.
/// </summary>
/// <remarks>
/// <para>
/// <b>Use.</b> The saver creates one instance with the image and hyperlink hosts of the part it writes and, for a page that was loaded, the readers of its source page
/// (<see cref="SourcePage.Readers"/>), and passes <see cref="ShapeTree"/> as <see cref="PageWriteOptions.ShapeTree"/>, together with the layout of the source page and the same image host. Nothing else
/// is needed: the shape tree plans and writes the preserved content of the text, tables and pictures too.
/// </para>
/// <para>
/// <b>Registration.</b> The table below has one line for each mapper, in the order the seams need: ink is asked for whole elements before pictures. Every reader of <see cref="PageShapeReaders"/> has
/// its writer here, because an element with only one of them would be lost or written twice.
/// </para>
/// </remarks>
internal sealed class PageShapeWriters
{
    /// <summary>The local name of the text body of a shape.</summary>
    internal const string TextBodyName = "txBody";

    private static readonly Action<PageShapeWriters>[] s_registrations =
    [
        static writers => writers.Seams.Hyperlinks = writers._hyperlinks,
        static writers => writers.Seams.EffectiveFrames = EffectiveFrameResolver.Default,
        static writers => new ShapeFormatWriter(writers._blips).Register(writers.Seams),
        static writers => ShapeStyleMapper.Register(writers.Seams),
        static writers => writers.Seams.RegisterChild(ShapeElementKind.Sp, TextBodyName, writers.WriteTextBody),
        static writers => writers._ink.RegisterWriter(writers.Seams),
        static writers => writers._pictures.Register(writers.Seams),
        static writers => writers._tables.Register(writers.Seams),
    ];

    private readonly IBlipWriteHost _blips;
    private readonly IHyperlinkWriteHost _hyperlinks;
    private readonly PageShapeReaders? _read;
    private readonly InkContentPartMapping _ink;
    private readonly PicWriter _pictures;
    private readonly TableWriter _tables;

    /// <summary>Creates the writers of one page part.</summary>
    /// <param name="blips">What creates the image relationships of the part that is written.</param>
    /// <param name="hyperlinks">What creates the hyperlink relationships of the part that is written.</param>
    /// <param name="read">The readers that read the page (<see cref="SourcePage.Readers"/>), or <see langword="null"/> for a page that was not loaded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blips"/> or <paramref name="hyperlinks"/> is <see langword="null"/>.</exception>
    public PageShapeWriters(IBlipWriteHost blips, IHyperlinkWriteHost hyperlinks, PageShapeReaders? read = null)
    {
        ArgumentNullException.ThrowIfNull(blips);
        ArgumentNullException.ThrowIfNull(hyperlinks);
        _blips = blips;
        _hyperlinks = hyperlinks;
        _read = read;
        _ink = read?.Ink ?? new InkContentPartMapping(new NonVisualPropertiesReader(null), static _ => null, static _ => null);
        _pictures = new PicWriter(blips, read?.Pictures, GetInheritedFrame);
        _tables = new TableWriter(blips) { TextBodies = new CellTextBodyMapping(null, hyperlinks, imageWriteHost: blips) };
        foreach (Action<PageShapeWriters> register in s_registrations)
        {
            register(this);
        }

        ShapeTree = new TreeWriter(this, new ShapeTreeWriter(Seams, read?.State));
    }

    /// <summary>Gets the seams of the shape-tree write with every writer of the table.</summary>
    public ShapeTreeWriteSeams Seams { get; } = new();

    /// <summary>Gets the writer of <c>p:spTree</c>, for <see cref="PageWriteOptions.ShapeTree"/>.</summary>
    public PageShapeTreeWriter ShapeTree { get; }

    // SR-IMG-008: the frame that a placeholder has without a transform of its own, which is the one of its placeholder on the layout or, without one, on the master.
    private static ShapeFrame? GetInheritedFrame(Shape shape)
    {
        return (PlaceholderChain.FindLayoutPlaceholder(shape) ?? PlaceholderChain.FindMasterPlaceholder(shape)) is { } source ? EffectiveFrameResolver.Default.GetFrame(source) : null;
    }

    private bool WriteTextBody(ShapeWriteServices services, Shape shape)
    {
        if (shape is not ITextBodyOwner { TextBody: { } body })
        {
            return false;
        }

        PptxXmlWriter writer = services.Writer;
        TextBodyWriter.Write(writer, writer.Scope, writer.PartName, "p", body, _hyperlinks, services.Emitter, _read?.GetTextDetails(shape), elementName: TextBodyName, imageHost: _blips);
        return true;
    }

    // The shape-tree writer, with the steps before the root that the text, the tables and the pictures need.
    private sealed class TreeWriter : PageShapeTreeWriter
    {
        private readonly PageShapeWriters _owner;
        private readonly ShapeTreeWriter _tree;

        public TreeWriter(PageShapeWriters owner, ShapeTreeWriter tree)
        {
            _owner = owner;
            _tree = tree;
        }

        public override void Plan(PageWriteSession session, ShapeTree tree)
        {
            _tree.Plan(session, tree);
            _owner._tables.Plan(session.Emitter, tree);
            ShapeStyleMapper.Plan(session.Emitter, tree);
            foreach (Shape shape in tree.Descendants())
            {
                if (shape is ITextBodyOwner { TextBody: { } body })
                {
                    TextBodyWriter.Plan(session.Emitter, body);
                }
            }
        }

        public override void RegisterNamespaces(NamespaceOrder namespaces, ShapeTree tree)
        {
            _tree.RegisterNamespaces(namespaces, tree);
            _owner._pictures.RegisterNamespaces(namespaces, tree);
            _owner._tables.RegisterNamespaces(namespaces, tree);
            foreach (Shape shape in tree.Descendants())
            {
                if (shape is ITextBodyOwner { TextBody: { } body })
                {
                    TextBodyWriter.RegisterNamespaces(namespaces, body);
                }
            }
        }

        public override void Write(PageWriteSession session, ShapeTree tree)
        {
            _tree.Write(session, tree);
        }

        public override void WriteNode(PageWriteSession session, XmlWriter writer, ModelNode node)
        {
            _tree.WriteNode(session, writer, node);
        }
    }
}
