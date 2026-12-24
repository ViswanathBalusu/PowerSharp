// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using PowerSharp.Formats.InkML;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Media;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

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
        static writers => writers._read.Ink.RegisterWriter(writers.Seams, writers._isCanonical),
        static writers => writers._pictures.Register(writers.Seams),
        static writers => writers._media.Register(writers.Seams),
        static writers => writers._tables.Register(writers.Seams),
        static writers => writers._read.Zooms.RegisterWriter(writers.Seams, writers._blips, writers._isCanonical),
        static writers => writers._read.SummaryZooms.RegisterWriter(writers.Seams, writers._blips, writers._isCanonical),
        static writers => writers._read.LegacyDiagrams.RegisterWriter(writers.Seams),
        static writers => writers._read.Ole.RegisterWriter(writers.Seams, writers._blips, writers._isCanonical),
        static writers => writers._read.Models.RegisterWriter(writers.Seams, writers._blips, writers._isCanonical, writers._cloned),
        static writers => writers._read.SmartArt.RegisterWriter(writers.Seams, writers._isCanonical),
        static writers => writers._read.Charts.RegisterWriter(writers.Seams, writers._isCanonical),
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
    private readonly MediaWriter _media;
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
        _media = new MediaWriter(isCanonical ? _blips : blips, cloned);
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

    /// <summary>Gets the writer of the blocks around shapes with math, or <see langword="null"/> for a write that only compares.</summary>
    public MathShapeWrapperWriter? Math
    {
        get => Seams.Math;
        init => Seams.Math = value;
    }

    /// <summary>Gets what gives the text that is written for a field of the page, or <see langword="null"/> for the cached text of the model.</summary>
    public Func<TextField, string>? FieldText { get; init; }

    /// <summary>Gets the writer of the fallbacks of extended charts, which the save options configure.</summary>
    public Charts.ChartExFallbackWriter ChartFallbacks => _read.Charts.Writer!.Fallback;

    // What writes the parts of the diagrams, or null for a write that has no parts.
    public SmartArtPartTracker.Page? Diagrams { get; init; }

    // What writes the parts of the charts, or null for a write that has no parts.
    public Charts.ChartPartSaver.Page? Charts { get; init; }

    // SR-IMG-008: the frame that a placeholder has without a transform of its own, which is the one of its placeholder on the layout or, without one, on the master.
    private static ShapeFrame? GetInheritedFrame(Shape shape)
    {
        return (PlaceholderChain.FindLayoutPlaceholder(shape) ?? PlaceholderChain.FindMasterPlaceholder(shape)) is { } source ? EffectiveFrameResolver.Default.GetFrame(source) : null;
    }

    // Collects what the readers kept for the shapes that the tree holds now. The tables belong to this write, so that nothing that a save finds out changes the presentation.
    private void CollectReadState(PageWriteSession session, ShapeTree tree)
    {
        foreach (Shape shape in tree.Descendants())
        {
            CollectReadState(session, tree, shape);
        }
    }

    private void CollectReadState(PageWriteSession session, ShapeTree tree, Shape shape)
    {
        PptxSourcePackage? package = tree.Presentation?.SourcePackage;
        if (_isCanonical)
        {
            CollectForHash(shape, tree.Presentation);
        }
        else if (_source is not null && (_source.Holds(shape) || package is null))
        {
            Func<string, string?>? copy = MapOwnParts(session.Writer.Scope, _source, shape, isElsewhere: false);
            _source.CopyForWrite(shape, _read, session.Layout, WriteOwnPart(shape, _source, tree, copy));
        }
        else if (tree.Presentation is { } presentation && PageShapeReaders.FindHome(presentation, shape) is { } home)
        {
            IBlipReadHost images = home.Readers.Blips;
            Func<string, string?> map = home.Imported is { } imported ? MapImports(images, imported) : MapOwnParts(session.Writer.Scope, home.Readers, shape, isElsewhere: true) ?? (id => RawXmlRelationships.Carry(id, images, _part));
            home.Readers.CopyForWrite(shape, _read, home.Layout, WriteOwnPart(shape, home.Readers, tree, map));
        }
        else
        {
            _ = WriteOwnPart(shape, home: null, tree, map: null);
        }
    }

    // The hash of a shape is the same on every page: its relationships are named by what they lead to, and the lists of the page that it was read from, which the read does not have yet, are left out.
    private void CollectForHash(Shape shape, Presentation? presentation)
    {
        PageShapeReaders? home = _source is not null && (_source.Holds(shape) || presentation?.SourcePackage is null)
            ? _source
            : presentation is null ? null : PageShapeReaders.FindHome(presentation, shape)?.Readers;
        Func<string, string?>? map = home is null ? null : id => RawXmlRelationships.Carry(id, home.Blips, _part);
        if (shape is MediaFrame frame)
        {
            _ = WriteMedia(frame, home, map);
        }

        if (home is null)
        {
            return;
        }

        home.CopyForWrite(shape, _read, PagePartLayout.Empty, mapRelationship: null);
        _read.State.Carried!.Set(shape, new CarriedShape(null, DeclaredBackgroundFill: false, AlternateContentLayout.Empty, map));
    }

    /// <summary>Gives the relationships that the preserved content of a copied page names.</summary>
    /// <param name="home">Where the content was read.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <returns>The map from the identifiers there to those of the part that is written.</returns>
    internal Func<string, string?> MapPage(ShapeHome home, OperationScope scope)
    {
        IBlipReadHost images = home.Readers.Blips;
        return home.Imported is { } imported ? MapImports(images, imported) : _cloned is null ? id => RawXmlRelationships.Carry(id, images, _part) : MapCopies(scope, images, isElsewhere: true, only: null);
    }

    // The part of a shape whose content is new or was edited.
    private Func<string, string?>? WriteOwnPart(Shape shape, PageShapeReaders? home, ShapeTree tree, Func<string, string?>? map)
    {
        return shape switch
        {
            InkShape ink => WriteInkPart(ink, home, tree, map),
            OleObjectFrame ole => WriteOlePart(ole, home, map),
            SmartArtFrame diagram => WriteDiagramParts(diagram, home, map),
            PowerSharp.Charts.ChartFrame chart when Charts is not null => Charts.Write(chart, home?.Charts, _read.Charts, map),
            MediaFrame media => WriteMedia(media, home, map),
            _ => map,
        };
    }

    private Func<string, string?>? WriteDiagramParts(SmartArtFrame frame, PageShapeReaders? home, Func<string, string?>? map)
    {
        Diagrams?.Write(frame, home?.SmartArt, _read.SmartArt, map);
        return map;
    }

    // The media elements name the parts themselves, so the relationships of the rest of the shape stay as they are.
    private Func<string, string?>? WriteMedia(MediaFrame frame, PageShapeReaders? home, Func<string, string?>? map)
    {
        // A writer without parts can only compare; what it writes of a frame is what was read.
        if (_cloned is not null || _isCanonical)
        {
            NonVisualPreservation? kept = null;
            _ = home?.NonVisual.TryGetPreservation(frame, out kept);
            _media.Prepare(frame, home is not null && home.Media.TryGet(frame, out MediaRead? read) ? read : null, ShapeWriteServices.Resolve(frame, kept?.Application), map);
        }

        return map;
    }

    // An object that was read keeps its part, unless it has another source now.
    private Func<string, string?>? WriteOlePart(OleObjectFrame frame, PageShapeReaders? home, Func<string, string?>? map)
    {
        string? before = home?.Ole.GetRelationshipId(frame);
        if (_cloned is null || (before is not null && !frame.IsSourceReplaced))
        {
            return map;
        }

        string id = _part.CarryRelationship(OleObjectWriter.AddPart(frame, _cloned))!;
        _read.Ole.SetWrittenPart(frame, id);
        return before is null ? map : old => string.Equals(old, before, StringComparison.Ordinal) ? id : map is null ? old : map(old);
    }

    // New ink has a part of its own. Ink that was read keeps its part, with the edits in it, and its clones show that part too; as soon as one of the shapes that share a part was edited, each has its own.
    private Func<string, string?>? WriteInkPart(InkShape ink, PageShapeReaders? home, ShapeTree tree, Func<string, string?>? map)
    {
        if (_cloned is null)
        {
            return map;
        }

        string? part = ink.IsNewPart ? home?.Ink.GetSharedPartName(ink) : ink.Target.PartName;
        if (part is not null && !InkMLWriter.IsEdited(ink) && (!ink.IsNewPart || !OthersWith(part, ink, tree.Presentation).Any(InkMLWriter.IsEdited)))
        {
            return map;
        }

        ReadOnlyMemory<byte> content = InkMLWriter.Write(ink, (tree.Parent as SlideBase)?.GetEffectiveTheme());
        if (!ink.IsNewPart && !OthersWith(part!, ink, tree.Presentation).Any() && _cloned.SetContent(PartName.Parse(part!), content.ToArray()))
        {
            return map;
        }

        PartName name = _cloned.Add(PartKind.Ink, InkContentPartMapping.InkMlContentType, "xml", content);
        string id = _part.CarryRelationship(new Relationship(string.Empty, ink.Target.RelationshipType, name.Value, TargetMode.Internal) { ResolvedTarget = name })!;
        _read.Ink.SetWrittenPart(ink, id);
        string? before = home?.Ink.GetRelationshipId(ink);
        return before is null ? map : old => string.Equals(old, before, StringComparison.Ordinal) ? id : map is null ? old : map(old);
    }

    // The other ink on the slides that was read from a part.
    private static IEnumerable<InkShape> OthersWith(string part, InkShape ink, Presentation? presentation)
    {
        return presentation is null
            ? []
            : presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<InkShape>()
                .Where(other => !ReferenceEquals(other, ink) && !other.IsNewPart && string.Equals(other.Target.PartName, part, StringComparison.OrdinalIgnoreCase));
    }

    // The relationships of a shape that cannot share all its parts, or null for one that can: a clone gets a copy of each part that belongs to one shape, and a SmartArt frame of those
    // that another frame of the file shows as well (SR-SMA-006).
    private Func<string, string?>? MapOwnParts(OperationScope scope, PageShapeReaders readers, Shape shape, bool isElsewhere)
    {
        IReadOnlySet<PartName>? shared = readers.SmartArt.GetSharedParts(shape);
        bool isClone = readers.IsClone(shape);
        return _cloned is not null && (isClone || shared is not null) ? MapCopies(scope, readers.Blips, isElsewhere, isClone ? null : shared) : null;
    }

    // A part that the shape names twice, as in two branches, is copied once. Only the parts of a set are copied when there is one.
    private Func<string, string?> MapCopies(OperationScope scope, IBlipReadHost read, bool isElsewhere, IReadOnlySet<PartName>? only)
    {
        var copies = new Dictionary<string, string>(StringComparer.Ordinal);
        return Map;

        string Map(string id)
        {
            if (copies.TryGetValue(id, out string? known))
            {
                return known;
            }

            string? mapped = null;
            if (read.GetRelationship(id) is { ResolvedTarget: { } target } relationship)
            {
                PartName own = only?.Contains(target) == false ? target : _cloned!.Copy(target);
                if (own != target)
                {
                    mapped = _part.CarryRelationship(relationship with { ResolvedTarget = own, Target = own.Value }) ?? id;
                }

                // The data part of a SmartArt names its drawing by a relationship of the page.
                if (_cloned!.GetDrawingLink(scope, own) is { } drawing && read.GetRelationship(drawing) is not null && Map(drawing) is var link && link != drawing)
                {
                    _cloned.SetDrawingLink(scope, own, link);
                }
            }

            mapped ??= isElsewhere ? RawXmlRelationships.Carry(id, read, _part) : id;
            copies.Add(id, mapped);
            return mapped;
        }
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

    /// <summary>
    /// Plans one shape and registers its namespaces, for a part that holds this shape and nothing else of its tree: the work does not grow with the shapes beside it. The kinds that
    /// need no part of their own are served: automatic shapes, connectors, pictures and tables.
    /// </summary>
    /// <param name="session">The write.</param>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="tree">The tree of the shape.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void PlanShape(PageWriteSession session, NamespaceOrder namespaces, ShapeTree tree, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(shape);
        ((TreeWriter)ShapeTree).PlanShape(session, namespaces, tree, shape);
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
            _owner._media.Diagnostics = _owner._isCanonical ? null : session.Writer.Scope.Diagnostics;
            _owner._media.PartName = session.Writer.PartName;
            _owner.CollectReadState(session, tree);
            _tree.Plan(session, tree);
            _owner._media.Plan(session.Emitter, tree);
            _owner._tables.Plan(session.Emitter, tree);
            _owner._read.Zooms.Plan(session.Emitter, tree);
            _owner._read.SummaryZooms.Plan(session.Emitter, tree);
            _owner._read.LegacyDiagrams.Plan(session.Emitter, tree);
            _owner._read.Ole.Plan(session.Emitter, tree);
            _owner._read.Models.Plan(session.Emitter, tree);
            _owner._read.SmartArt.Plan(session.Emitter, tree);
            _owner._read.Charts.Plan(session.Emitter, tree);
            if (_owner is { _source: { } source, _cloned: { } cloned })
            {
                source.Ole.PlanVmlForms(session.Writer.Scope, tree, cloned, source.IsClone);
            }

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

        public void PlanShape(PageWriteSession session, NamespaceOrder namespaces, ShapeTree tree, Shape shape)
        {
            _owner._blips.Emitter = session.Emitter;
            session.Emitter.FieldText = _owner.FieldText;
            _owner.CollectReadState(session, tree, shape);
            _tree.PlanShape(session, shape);
            _tree.RegisterShapeNamespaces(namespaces, shape);
            ShapeStyleMapper.Plan(session.Emitter, shape);
            if (shape is PictureFrame picture)
            {
                _owner._pictures.RegisterPictureNamespaces(namespaces, picture);
            }
            else if (shape is Table table)
            {
                _owner._tables.PlanTable(session.Emitter, table);
                _owner._tables.RegisterTableNamespaces(namespaces, table);
            }

            if (shape is ITextBodyOwner { TextBody: { } body })
            {
                TextBodyWriter.Plan(session.Emitter, body);
                TextBodyWriter.RegisterNamespaces(namespaces, body);
            }
        }

        public override void WriteControls(PageWriteSession session, SlideBase page)
        {
            if (_owner is { _cloned: { } cloned, _isCanonical: false } && _owner._source?.Controls.HasElement(page) != true)
            {
                Objects.ActiveXControlWriter.Write(session, page, _owner._blips, cloned);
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
