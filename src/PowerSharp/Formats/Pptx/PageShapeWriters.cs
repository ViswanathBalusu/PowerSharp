// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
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
        static writers => writers._read.Ink.RegisterWriter(writers.Seams),
        static writers => writers._pictures.Register(writers.Seams),
        static writers => writers._tables.Register(writers.Seams),
        static writers => writers._read.Zooms.RegisterWriter(writers.Seams, writers._blips, writers._isCanonical),
        static writers => writers._read.Ole.RegisterWriter(writers.Seams, writers._blips, writers._isCanonical),
        static writers => writers._read.SmartArt.RegisterWriter(writers.Seams),
    ];

    private readonly IBlipWriteHost _part;
    private readonly CarryingBlipWriteHost _blips;
    private readonly IHyperlinkWriteHost _hyperlinks;
    private readonly ListStyleElementWriter _listStyles;
    private readonly PageShapeReaders? _source;
    private readonly ClonedParts? _cloned;
    private readonly bool _isCanonical;
    private readonly PageShapeReaders _read = PageShapeReaders.CreateForWrite();
    private readonly PicWriter _pictures;
    private readonly TableWriter _tables;

    /// <summary>Creates the writers of one page part.</summary>
    /// <param name="blips">What creates the image relationships of the part that is written.</param>
    /// <param name="hyperlinks">What creates the hyperlink relationships of the part that is written.</param>
    /// <param name="read">The readers that read the page (<see cref="SourcePage.Readers"/>), or <see langword="null"/> for a page that was not loaded.</param>
    /// <param name="cloned">What copies the parts that a clone cannot share with its original, or <see langword="null"/> when the caller copies none.</param>
    /// <param name="isCanonical">Whether the output is hashed (<see cref="CanonicalNodeWriter"/>) and must depend on the shapes alone: a frame that a shape inherits is left out, and relationships are named by their targets.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blips"/> or <paramref name="hyperlinks"/> is <see langword="null"/>.</exception>
    public PageShapeWriters(IBlipWriteHost blips, IHyperlinkWriteHost hyperlinks, PageShapeReaders? read = null, ClonedParts? cloned = null, bool isCanonical = false)
    {
        ArgumentNullException.ThrowIfNull(blips);
        ArgumentNullException.ThrowIfNull(hyperlinks);
        _part = blips;
        _blips = new CarryingBlipWriteHost(blips);
        _hyperlinks = hyperlinks;
        _listStyles = ListStyleMapper.CreateWriter(hyperlinks, _blips);
        _source = read;
        _cloned = cloned;
        _isCanonical = isCanonical;
        _pictures = new PicWriter(_blips, _read.Pictures, isCanonical ? static _ => null : GetInheritedFrame);
        _tables = new TableWriter(_blips) { TextBodies = new CellTextBodyMapping(null, hyperlinks, listStyleWriter: _listStyles, imageWriteHost: _blips) };
        foreach (Action<PageShapeWriters> register in s_registrations)
        {
            register(this);
        }

        if (isCanonical)
        {
            Seams.EffectiveFrames = null;
        }

        ShapeTree = new TreeWriter(this, new ShapeTreeWriter(Seams, _read.State));
    }

    /// <summary>Gets the seams of the shape-tree write with every writer of the table.</summary>
    public ShapeTreeWriteSeams Seams { get; } = new();

    /// <summary>Gets the writer of <c>p:spTree</c>, for <see cref="PageWriteOptions.ShapeTree"/>.</summary>
    public PageShapeTreeWriter ShapeTree { get; }

    /// <summary>Gets what gives the text that is written for a field of the page, or <see langword="null"/> for the cached text of the model.</summary>
    public Func<TextField, string>? FieldText { get; init; }

    // SR-IMG-008: the frame that a placeholder has without a transform of its own, which is the one of its placeholder on the layout or, without one, on the master.
    private static ShapeFrame? GetInheritedFrame(Shape shape)
    {
        return (PlaceholderChain.FindLayoutPlaceholder(shape) ?? PlaceholderChain.FindMasterPlaceholder(shape)) is { } source ? EffectiveFrameResolver.Default.GetFrame(source) : null;
    }

    // Collects what the readers kept for the shapes that the tree holds now. The tables belong to this write, so that nothing that a save finds out changes the presentation.
    private void CollectReadState(PageWriteSession session, ShapeTree tree)
    {
        PptxSourcePackage? package = tree.Presentation?.SourcePackage;
        foreach (Shape shape in tree.Descendants())
        {
            if (_isCanonical)
            {
                CollectForHash(shape, tree.Presentation);
            }
            else if (_source is not null && (_source.Holds(shape) || package is null))
            {
                Func<string, string?>? copy = _cloned is not null && _source.IsClone(shape) ? MapCopies(_source.Blips, isElsewhere: false) : null;
                _source.CopyForWrite(shape, _read, session.Layout, copy);
            }
            else if (tree.Presentation is { } presentation && PageShapeReaders.FindHome(presentation, shape) is { } home)
            {
                IBlipReadHost images = home.Readers.Blips;
                Func<string, string?> map = home.Imported is { } imported ? MapImports(images, imported) : _cloned is not null && home.Readers.IsClone(shape) ? MapCopies(images, isElsewhere: true) : id => RawXmlRelationships.Carry(id, images, _part);
                home.Readers.CopyForWrite(shape, _read, home.Layout, map);
            }
        }
    }

    // The hash of a shape is the same on every page: its relationships are named by what they lead to, and the lists of the page that it was read from, which the read does not have yet, are left out.
    private void CollectForHash(Shape shape, Presentation? presentation)
    {
        PageShapeReaders? home = _source is not null && (_source.Holds(shape) || presentation?.SourcePackage is null)
            ? _source
            : presentation is null ? null : PageShapeReaders.FindHome(presentation, shape)?.Readers;
        if (home is null)
        {
            return;
        }

        home.CopyForWrite(shape, _read, PagePartLayout.Empty, mapRelationship: null);
        _read.State.Carried!.Set(shape, new CarriedShape(null, DeclaredBackgroundFill: false, AlternateContentLayout.Empty, id => RawXmlRelationships.Carry(id, home.Blips, _blips)));
    }

    // The relationships of a clone, with a copy of each part that belongs to one shape. A part that the shape names twice, as in two branches, is copied once.
    private Func<string, string?> MapCopies(IBlipReadHost read, bool isElsewhere)
    {
        var copies = new Dictionary<string, string>(StringComparer.Ordinal);
        return id =>
        {
            if (copies.TryGetValue(id, out string? known))
            {
                return known;
            }

            string mapped = read.GetRelationship(id) is { ResolvedTarget: { } target } relationship && _cloned!.Copy(target) is var copy && copy != target
                ? _part.CarryRelationship(relationship with { ResolvedTarget = copy, Target = copy.Value }) ?? id
                : isElsewhere ? RawXmlRelationships.Carry(id, read, _part) : id;
            copies.Add(id, mapped);
            return mapped;
        };
    }

    // The relationships of a shape that was imported from another presentation, with the parts that came with it.
    private Func<string, string?> MapImports(IBlipReadHost read, ImportedParts parts)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var done = new Dictionary<PartName, PartName>();
        return id =>
        {
            if (!ids.TryGetValue(id, out string? mapped))
            {
                mapped = Map(id);
                ids.Add(id, mapped);
            }

            return mapped;
        };

        string Map(string id)
        {
            if (read.GetRelationship(id) is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } relationship || read.TryGetImage(relationship, out _))
            {
                return RawXmlRelationships.Carry(id, read, _part);
            }

            string? drawing = parts.TryGet(target, out ImportedPart? part) && part.DrawingRelationshipId is { } drawingId ? Carry(drawingId, null) ?? RawXmlRelationships.GetMissingId(_part) : null;
            return Carry(id, drawing) ?? RawXmlRelationships.GetMissingId(_part);
        }

        string? Carry(string id, string? drawing)
        {
            return read.GetRelationship(id) is { ResolvedTarget: { } target } relationship && _cloned?.Import(parts, target, done, drawing) is { } name
                ? _part.CarryRelationship(relationship with { ResolvedTarget = name, Target = name.Value })
                : null;
        }
    }

    private bool WriteTextBody(ShapeWriteServices services, Shape shape)
    {
        if (shape is not ITextBodyOwner { TextBody: { } body })
        {
            return false;
        }

        PptxXmlWriter writer = services.Writer;
        TextBodyWriter.Write(writer, writer.Scope, writer.PartName, "p", body, _hyperlinks, services.Emitter, _read.GetTextDetails(shape), _listStyles, elementName: TextBodyName, imageHost: _blips);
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
            _owner._blips.Emitter = session.Emitter;
            session.Emitter.FieldText = _owner.FieldText;
            _owner.CollectReadState(session, tree);
            _tree.Plan(session, tree);
            _owner._tables.Plan(session.Emitter, tree);
            _owner._read.Zooms.Plan(session.Emitter, tree);
            _owner._read.Ole.Plan(session.Emitter, tree);
            _owner._read.SmartArt.Plan(session.Emitter, tree);
            if (tree.Parent is SlideBase page)
            {
                _owner._source?.Controls.Plan(session, page, _owner._blips, _owner._cloned);
            }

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
