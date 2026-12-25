// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Writes one part of a shape that another task or chapter owns: a child element such as <c>p:txBody</c> (chapter 11), <c>p:style</c> (chapter 08), the content of a
/// generated <c>p:spPr</c> after its transform (geometry, S09.03; fill, line and effects, chapter 10), a media child of <c>p:nvPr</c> (chapter 15), or a whole shape element
/// of a class this writer does not know (pictures, media and ink). It is the counterpart of <see cref="ShapeChildReader"/>.
/// </summary>
/// <param name="services">The services of the shape-tree write; <see cref="ShapeWriteServices.Writer"/> is where the content goes.</param>
/// <param name="shape">The shape.</param>
/// <returns><see langword="true"/> when the writer wrote the part; <see langword="false"/> when the shape has nothing to write there, before anything was written.</returns>
internal delegate bool ShapeChildWriter(ShapeWriteServices services, Shape shape);

/// <summary>
/// The writers that the shape-tree writer calls for the parts of a shape that other tasks own (spec 09 section 5.1), the counterpart of <see cref="ShapeTreeSeams"/>. Nothing is
/// registered at first: a child the read kept verbatim is written back verbatim, and a child that the model would have to produce without a writer is left out (a
/// <c>p:spPr</c> or <c>p:grpSpPr</c> is still written, with its transform, because the schema or PowerPoint needs it).
/// </summary>
internal sealed class ShapeTreeWriteSeams
{
    private readonly Dictionary<(ShapeElementKind Owner, string Child), ShapeChildWriter> _children = [];

    /// <summary>
    /// Gets or sets the writer of the content of a <c>p:spPr</c> that the shape-tree writer generates, after its <c>a:xfrm</c>: geometry (S09.03) and fill, line, effects and 3D
    /// (chapter 10, T10.01.06), or <see langword="null"/> while none exists. A <c>p:spPr</c> that the read kept verbatim is written verbatim instead.
    /// </summary>
    public ShapeChildWriter? ShapePropertiesContent { get; set; }

    /// <summary>Gets or sets the writer of the content of a generated <c>p:grpSpPr</c> after its <c>a:xfrm</c> (fill, effects and 3D of chapter 10), or <see langword="null"/>.</summary>
    public ShapeChildWriter? GroupPropertiesContent { get; set; }

    /// <summary>Gets or sets the writer of the <c>a:graphicData</c> of a frame that is not an <see cref="UnknownGraphicFrame"/> (tables, charts, SmartArt, OLE, zoom, 3D models), or <see langword="null"/>.</summary>
    public ShapeChildWriter? GraphicData { get; set; }

    /// <summary>
    /// Gets or sets the writer of a whole shape element, which is asked first for every shape that is not kept verbatim: the owners of pictures, media and ink (chapters 14
    /// and 15) write their classes here; it returns <see langword="false"/> for the classes it leaves to the shape-tree writer.
    /// </summary>
    public ShapeChildWriter? Element { get; set; }

    /// <summary>Gets or sets the writer of the media child of <c>p:nvPr</c> (<c>a:audioCd</c> and its kin), which chapter 15 owns, or <see langword="null"/>.</summary>
    public ShapeChildWriter? Media { get; set; }

    /// <summary>Gets or sets the writer of the <c>p:custDataLst</c> of <c>p:nvPr</c>, which chapter 07 owns, or <see langword="null"/>.</summary>
    public ShapeChildWriter? CustomData { get; set; }

    /// <summary>Gets or sets the function that gives what to write in <c>p:nvPr</c> instead of what the read kept of it, or <see langword="null"/> for a shape whose kept content is right (media frames).</summary>
    public Func<Shape, List<PreservedPayload>?>? ApplicationPayloads { get; set; }

    /// <summary>
    /// Gets or sets the relationships of the part that the hyperlinks of <c>p:cNvPr</c> are written with, or <see langword="null"/> when the write has none: a shape that holds a
    /// hyperlink then cannot be written.
    /// </summary>
    public IHyperlinkWriteHost? Hyperlinks { get; set; }

    /// <summary>
    /// Gets or sets the source of the effective frames of the shapes (spec 09 section 6.1, FR-SHP-051), which supplies the offset or extent that a changed transform does not
    /// declare (SR-SHP-045); <see langword="null"/> to use zero for a shape that is not a placeholder and to leave the component out for a placeholder, which inherits it.
    /// </summary>
    public IShapeFrameSource? EffectiveFrames { get; set; }

    /// <summary>
    /// Gets the generators of the <c>mc:Fallback</c> of modified <c>mc:AlternateContent</c> shapes, by kind (SR-SHP-071, <see cref="AlternateContentShapeWriter"/>); a kind without
    /// one keeps its old fallback with the edits of SR-SHP-072 patched in.
    /// </summary>
    public FallbackGeneratorTable FallbackGenerators { get; } = new();

    /// <summary>Gets or sets the writer of the blocks around shapes with math (SR-MTH-005), or <see langword="null"/> to write such shapes as any other.</summary>
    public MathShapeWrapperWriter? Math { get; set; }

    /// <summary>Registers the writer of a child element of a shape element: <c>spPr</c>, <c>style</c> and <c>txBody</c> of <c>p:sp</c>, <c>grpSpPr</c> of <c>p:grpSp</c>, <c>xfrm</c> of <c>p:graphicFrame</c>, and so on.</summary>
    /// <param name="owner">The element that holds the child.</param>
    /// <param name="childLocalName">The local name of the child in the PresentationML namespace.</param>
    /// <param name="writer">The writer.</param>
    /// <returns>These seams, for chaining.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A writer is registered for the child already.</exception>
    public ShapeTreeWriteSeams RegisterChild(ShapeElementKind owner, string childLocalName, ShapeChildWriter writer)
    {
        ArgumentNullException.ThrowIfNull(childLocalName);
        ArgumentNullException.ThrowIfNull(writer);
        if (!_children.TryAdd((owner, childLocalName), writer))
        {
            throw new InvalidOperationException("A writer for " + owner + "/" + childLocalName + " is registered already.");
        }

        return this;
    }

    /// <summary>Gets the writer of a child element.</summary>
    /// <param name="owner">The element that holds the child.</param>
    /// <param name="childLocalName">The local name of the child.</param>
    /// <param name="writer">The writer, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a writer is registered.</returns>
    public bool TryGetChild(ShapeElementKind owner, string childLocalName, [NotNullWhen(true)] out ShapeChildWriter? writer)
    {
        return _children.TryGetValue((owner, childLocalName), out writer);
    }
}

/// <summary>
/// What the read of a part kept for the shape-tree writer beside the model, which has no slot for it: the side tables of the non-visual properties and of the transforms as read, the
/// order of the extension lists and the shapes that declared <c>useBgFill</c>. A tree made in memory has <see cref="Empty"/>; a member left <see langword="null"/> falls back to
/// the <see cref="PagePartLayout"/> of the write where it has one.
/// </summary>
internal sealed class ShapeReadState
{
    /// <summary>Gets the state of a tree that was not read.</summary>
    public static ShapeReadState Empty { get; } = new();

    /// <summary>Gets the reader of the non-visual properties of the part, whose <see cref="NonVisualPropertiesReader.TryGetPreservation"/> gives what each shape kept, or <see langword="null"/>.</summary>
    public NonVisualPropertiesReader? NonVisual { get; init; }

    /// <summary>
    /// Gets what the read recorded about the transforms of the shapes. The transforms themselves are on the shapes, so a table without records, the default, still writes them;
    /// <see langword="null"/> writes none.
    /// </summary>
    public ShapeTransformTable? Transforms { get; init; } = new();

    /// <summary>
    /// Gets what the read recorded about the geometry of the shapes (<see cref="PresetGeometryWriter"/>). The geometry itself is on the shapes, so a table without records, the default, still writes it;
    /// <see langword="null"/> writes <c>rect</c> for every shape that needs geometry.
    /// </summary>
    public ShapeGeometryTable? Geometries { get; init; } = new();

    /// <summary>Gets the order of the extension lists of the tree, groups and shapes (<see cref="ShapeTreeReadResult.ExtensionLists"/>), or <see langword="null"/> for those of the page layout.</summary>
    public IReadOnlyDictionary<ModelNode, ExtensionListLayout>? ExtensionLists { get; init; }

    /// <summary>Gets the shapes that declared <c>useBgFill</c> (<see cref="ShapeTreeReadResult.DeclaredBackgroundFill"/>), or <see langword="null"/> for those of the page layout.</summary>
    public IReadOnlySet<Shape>? DeclaredBackgroundFill { get; init; }

    /// <summary>Gets the shapes that the part did not hold when it was read (<see cref="CarriedShape"/>), or <see langword="null"/> when nobody recorded them.</summary>
    public CarriedShapes? Carried { get; init; }
}

/// <summary>What the writers of the parts of a shape share: the write of the part, the seams, the read state, and the helpers that put preserved payloads back.</summary>
internal sealed class ShapeWriteServices
{
    internal ShapeWriteServices(PageWriteSession session, ShapeTreeWriteSeams seams, ShapeReadState state)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(seams);
        ArgumentNullException.ThrowIfNull(state);
        Session = session;
        Seams = seams;
        State = state;
    }

    /// <summary>Gets the write of the part.</summary>
    public PageWriteSession Session { get; }

    /// <summary>Gets the elements to write for shapes that are kept as raw XML, where they differ from the ones of the model (FR-SHP-273).</summary>
    public IReadOnlyDictionary<(ModelNode Holder, PreservedPayload Element), PreservedPayload>? KeptElements { get; init; }

    /// <summary>Gets the writer of the part.</summary>
    public PptxXmlWriter Writer => Session.Writer;

    /// <summary>Gets the payload emitter of the part.</summary>
    public PreservedXmlEmitter Emitter => Session.Emitter;

    /// <summary>Gets the writers that other tasks register.</summary>
    public ShapeTreeWriteSeams Seams { get; }

    /// <summary>Gets what the read kept beside the model.</summary>
    public ShapeReadState State { get; }

    /// <summary>Gets the record of the shape that is written (<see cref="Enter"/>) when it is a clone or came from another page, or <see langword="null"/>.</summary>
    public CarriedShape? Current { get; private set; }

    /// <summary>Gets or sets the relationship to the picture that stands for the text of the shape that is written, in the fallback of a shape with math (SR-MTH-006), or <see langword="null"/>.</summary>
    public string? MathPicture { get; set; }

    /// <summary>Gets the record of a shape that is a clone or came from another page.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The record, or <see langword="null"/>.</returns>
    public CarriedShape? GetCarried(Shape shape)
    {
        return State.Carried is { } carried && carried.TryGet(shape, out CarriedShape? found) ? found : null;
    }

    /// <summary>Starts the write of a shape: its preserved content is written for the part that it was read from until <see cref="Leave"/>.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The record of the shape around it, for <see cref="Leave"/>.</returns>
    public CarriedShape? Enter(Shape shape)
    {
        CarriedShape? around = Current;
        Leave(GetCarried(shape));
        return around;
    }

    /// <summary>Ends the write of a shape.</summary>
    /// <param name="around">What <see cref="Enter"/> returned.</param>
    public void Leave(CarriedShape? around)
    {
        Current = around;
        Emitter.MapRelationship = around?.MapRelationship ?? Emitter.PageMapRelationship;
    }

    /// <summary>Gets the identifier to write for a relationship that the shape that is written kept from its read.</summary>
    /// <param name="id">The identifier in the part that was read.</param>
    /// <returns>The identifier in the part that is written.</returns>
    public string MapRelationship(string id)
    {
        return Current?.MapRelationship?.Invoke(id) ?? id;
    }

    /// <summary>Gets what the read of a shape kept of its non-visual properties.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The preservation, or <see langword="null"/> when nothing was kept.</returns>
    public NonVisualPreservation? GetNonVisual(Shape shape)
    {
        return State.NonVisual is { } reader && reader.TryGetPreservation(shape, out NonVisualPreservation? kept) ? kept : null;
    }

    /// <summary>Gets the order of the extension list of a node as it was read.</summary>
    /// <param name="node">The tree, a group or a shape.</param>
    /// <returns>The layout, or <see langword="null"/> when the node had no extension list.</returns>
    public ExtensionListLayout? GetExtensionLayout(ModelNode node)
    {
        if (node is Shape shape && GetCarried(shape) is { } carried)
        {
            return carried.Extensions;
        }

        IReadOnlyDictionary<ModelNode, ExtensionListLayout> lists = State.ExtensionLists ?? Session.Layout.ShapeExtensionLists;
        return lists.TryGetValue(node, out ExtensionListLayout? layout) ? layout : null;
    }

    /// <summary>Returns whether the <c>p:sp</c> of a shape declared <c>useBgFill</c>.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the attribute was in the file.</returns>
    public bool DeclaresBackgroundFill(Shape shape)
    {
        return GetCarried(shape)?.DeclaredBackgroundFill ?? (State.DeclaredBackgroundFill ?? Session.Layout.ShapesDeclaringBackgroundFill).Contains(shape);
    }

    /// <summary>Gets the payloads of a list as their node holds them now, in the order of the list; a payload the node no longer holds is left out.</summary>
    /// <param name="owner">The node that holds the payloads.</param>
    /// <param name="payloads">The payloads as a reader returned them, or default for none.</param>
    /// <returns>The current payloads.</returns>
    public static List<PreservedPayload> Resolve(ModelNode owner, IEnumerable<PreservedPayload>? payloads)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var current = new List<PreservedPayload>();
        if (payloads is null || owner.PreservedOrNull is not { } content)
        {
            return current;
        }

        foreach (PreservedPayload payload in payloads)
        {
            int index = content.IndexOf(payload);
            if (index >= 0)
            {
                current.Add(content[index]);
            }
        }

        return current;
    }

    /// <summary>
    /// Writes one payload where the writer is, with its <c>mc:AlternateContent</c> block as the save decided, or, for a block of a modified shape, as
    /// <see cref="AlternateContentShapeWriter"/> writes it.
    /// </summary>
    /// <param name="payload">The payload, as its node holds it now.</param>
    public void WritePayload(PreservedPayload payload)
    {
        if (Current is not null)
        {
            // The blocks of the page are not those of a shape that it did not hold.
            _ = Emitter.WritePayload(Writer.Writer, payload);
        }
        else if (!AlternateContentShapeWriter.TryWrite(this, payload))
        {
            _ = Session.WritePayload(payload);
        }
    }

    /// <summary>Writes the attribute payloads of a list into the start tag that is open, behind the attributes the writer wrote.</summary>
    /// <param name="payloads">The payloads; those that are not attributes are skipped.</param>
    public void WriteAttributes(IReadOnlyList<PreservedPayload> payloads)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        foreach (PreservedPayload payload in payloads)
        {
            if (payload.Kind == PreservedKind.Attribute)
            {
                _ = Emitter.WritePayload(Writer.Writer, payload);
            }
        }
    }

    /// <summary>Writes the extension list of an element with its preserved extensions in the order of the read (FR-PPTX-104, FR-SHP-028).</summary>
    /// <param name="prefix">The prefix of the list, <c>p</c> or <c>a</c>.</param>
    /// <param name="parentNamespace">The namespace of the element that carries the list.</param>
    /// <param name="parentLocalName">The local name of the element that carries the list.</param>
    /// <param name="owner">The owner of the list, which the rows of the extension table receive.</param>
    /// <param name="payloads">The payloads of the element; those of kind <see cref="PreservedKind.Extension"/> are its preserved extensions.</param>
    /// <param name="layout">The order of the list as read, or <see langword="null"/>.</param>
    /// <param name="handler">The handler whose table the read used, or <see langword="null"/> for <see cref="ExtensionListHandler.Default"/>.</param>
    /// <returns><see langword="true"/> when the list was written.</returns>
    public bool WriteExtensions(
        string prefix,
        string parentNamespace,
        string parentLocalName,
        object owner,
        IReadOnlyList<PreservedPayload> payloads,
        ExtensionListLayout? layout,
        ExtensionListHandler? handler = null)
    {
        return (handler ?? ExtensionListHandler.Default).Write(
            Writer,
            prefix,
            parentNamespace,
            parentLocalName,
            owner,
            payloads,
            layout,
            (_, payload) => WritePayload(payload));
    }
}

/// <summary>
/// Puts the preserved children of one element back between the children that a writer generates from the model (spec 01 section 6.4). The readers keep what no mapper reads
/// at <c>BeforeChild(k)</c>, where k counts the children in front of it that they read into the model; the writer counts the children it generates the same way and, in front of
/// each, writes the payloads of the gaps up to it. Children of the schema that a writer recognizes by name (a <c>p:spPr</c> the read kept whole, for example) are also put in
/// schema order around the generated ones, so that a child the read did not have, such as a required <c>p:spPr</c> the file lacked, lands in its place. What is left is written
/// by <see cref="Finish"/>, so nothing is lost.
/// </summary>
internal sealed class PreservedChildWriter
{
    private readonly ShapeWriteServices _services;
    private readonly List<Entry> _entries = [];
    private readonly bool[] _written;
    private int _known;

    /// <summary>Initializes the walk over the payloads of one element.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="payloads">The current payloads of the element; attributes and extensions are left to their writers.</param>
    /// <param name="slots">The children of the schema that the writer recognizes, in schema order, or empty to recognize none.</param>
    public PreservedChildWriter(ShapeWriteServices services, IReadOnlyList<PreservedPayload> payloads, ReadOnlySpan<(string Namespace, string LocalName)> slots = default)
    {
        _services = services;
        int order = 0;
        foreach (PreservedPayload payload in payloads)
        {
            if (payload.Kind is PreservedKind.Attribute or PreservedKind.Extension)
            {
                continue;
            }

            PreservedAnchor anchor = payload.Anchor;
            (int gap, int side) = anchor.Kind switch
            {
                PreservedAnchorKind.BeforeChild => (anchor.ChildIndex, 1),
                PreservedAnchorKind.AfterChild => (anchor.ChildIndex + 1, 0),
                _ => (int.MaxValue, 0),
            };
            _entries.Add(new Entry(payload, gap, side, order++, RankOf(payload, slots)));
        }

        _entries.Sort(static (x, y) => x.Gap != y.Gap ? x.Gap.CompareTo(y.Gap) : x.Side != y.Side ? x.Side.CompareTo(y.Side) : x.Order.CompareTo(y.Order));
        _written = new bool[_entries.Count];
    }

    /// <summary>Returns whether the read kept a child of the schema whole, so that the writer does not generate it.</summary>
    /// <param name="slot">The position of the child among the recognized ones.</param>
    /// <returns><see langword="true"/> when a payload is that child.</returns>
    public bool Contains(int slot)
    {
        foreach (Entry entry in _entries)
        {
            if (entry.Rank == slot)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Drops the payloads that are a recognized child, because the writer generates that child from the model instead.</summary>
    /// <param name="slot">The position of the child among the recognized ones.</param>
    public void Suppress(int slot)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Rank == slot)
            {
                _written[i] = true;
            }
        }
    }

    /// <summary>
    /// Writes the payloads that come in front of a child that the writer is about to generate: recognized children that precede it in the schema, and, for a child that the
    /// read counted (<paramref name="counting"/>), the payloads of the gaps up to it. The payloads keep their order: the walk stops at the first one that has to wait.
    /// </summary>
    /// <param name="slot">The position of the child among the recognized ones, or of the place it takes among them.</param>
    /// <param name="counting"><see langword="true"/> for a child that the read counted as known; <see langword="false"/> for one it did not (the header children of a group).</param>
    public void Before(int slot, bool counting)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_written[i])
            {
                continue;
            }

            Entry entry = _entries[i];
            bool now = entry.Rank >= 0 ? entry.Rank < slot : counting && entry.Gap <= _known;
            if (!now)
            {
                return;
            }

            Write(i);
        }
    }

    /// <summary>Counts a generated child.</summary>
    /// <param name="counting"><see langword="true"/> for a child that the read counted as known.</param>
    public void After(bool counting)
    {
        if (counting)
        {
            _known++;
        }
    }

    /// <summary>Writes every payload not written yet, in order.</summary>
    public void Finish()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (!_written[i])
            {
                Write(i);
            }
        }
    }

    private static int RankOf(PreservedPayload payload, ReadOnlySpan<(string Namespace, string LocalName)> slots)
    {
        if (payload.Kind != PreservedKind.Element)
        {
            return -1;
        }

        for (int i = 0; i < slots.Length; i++)
        {
            if (string.Equals(payload.LocalName, slots[i].LocalName, StringComparison.Ordinal)
                && string.Equals(payload.NamespaceUri, slots[i].Namespace, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private void Write(int index)
    {
        _written[index] = true;
        _services.WritePayload(_entries[index].Payload);
    }

    private readonly record struct Entry(PreservedPayload Payload, int Gap, int Side, int Order, int Rank);
}

/// <summary>
/// Writes the <c>p:spTree</c> of a slide, layout, master, notes slide, notes master or handout master from its <see cref="ShapeTree"/> (spec 09 sections 3.3 and 5,
/// SR-SHP-003 to SR-SHP-009, SR-SHP-028, SR-SHP-036, SR-SHP-045, SR-SHP-080, SR-SHP-083, FR-SHP-008, FR-SHP-028, FR-SHP-040, FR-SHP-044). It is the counterpart of
/// <see cref="ShapeTreeReader"/> and the writer that the page mappers use (<see cref="PageShapeTreeWriter"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> Shapes are written in z-order, the order of their collections, and the children of each shape element in schema order (SR-SHP-008): <c>p:sp</c> has
/// <c>p:nvSpPr</c>, <c>p:spPr</c>, <c>p:style</c>, <c>p:txBody</c> and <c>p:extLst</c> (SR-SHP-003); <c>p:grpSp</c> <c>p:nvGrpSpPr</c>, <c>p:grpSpPr</c>, its shapes and
/// <c>p:extLst</c> (SR-SHP-004); <c>p:cxnSp</c> <c>p:nvCxnSpPr</c>, <c>p:spPr</c>, <c>p:style</c> and <c>p:extLst</c> (SR-SHP-005); <c>p:graphicFrame</c> <c>bwMode</c>,
/// <c>p:nvGraphicFramePr</c>, <c>p:xfrm</c>, <c>a:graphic</c> and <c>p:extLst</c> (SR-SHP-006). The root's <c>p:nvGrpSpPr</c> and <c>p:grpSpPr</c> are written as
/// <see cref="ShapeTree.RootProperties"/> holds them (FR-SHP-008).
/// </para>
/// <para>
/// <b>Model and preserved content.</b> A child that the read kept whole (because no reader was registered for it) is written back verbatim; every other child is generated from
/// the model: the non-visual properties by <see cref="NonVisualPropertiesWriter"/> with their locks (<see cref="LockWriter"/>), <c>p:spPr</c> and <c>p:grpSpPr</c> with their
/// transform (<see cref="TransformWriter"/>) and the content that <see cref="ShapeTreeWriteSeams.ShapePropertiesContent"/> writes, and <c>p:style</c> and <c>p:txBody</c>
/// through the writers registered for them. Every <c>p:sp</c> and <c>p:cxnSp</c> gets a <c>p:spPr</c> and every frame a <c>p:xfrm</c>, as the schema requires (SR-SHP-083).
/// Unknown attributes, children and extensions go back where they were read, in order (FR-SHP-028); an <see cref="UnknownShape"/>, an <see cref="UnknownContentPart"/> and the
/// <c>a:graphicData</c> of an <see cref="UnknownGraphicFrame"/> are written as read (FR-SHP-007, SR-SHP-009).
/// </para>
/// <para>
/// <b>Payloads of nested elements.</b> The readers of the non-visual properties and of the transforms record what they do not read on the shape, at the anchors of the element
/// that held it, and keep in their side tables (<see cref="ShapeReadState"/>) which payloads belong to which element. The writer writes each list inside its element and leaves
/// those payloads out of the shape's own gaps.
/// </para>
/// <para>
/// <b>Alternate content.</b> A shape that an <c>mc:AlternateContent</c> block produced is written by the block, as the save of the part decides
/// (<see cref="AlternateContentSave"/>): as recorded when nothing changed; a block of one modified shape is written by <see cref="AlternateContentShapeWriter"/>, which
/// regenerates the selected branch with this writer and keeps the other branches with the edits of SR-SHP-072 patched in (T09.02.08); other changed blocks are regenerated by
/// the save, when this writer writes the shape into the selected branch (<see cref="WriteNode"/>).
/// </para>
/// <para>
/// <b>Namespaces.</b> <see cref="RegisterNamespaces"/> declares on the root the prefixes that the <c>Requires</c> of the blocks of the tree name, which the file may have
/// declared only on an ancestor of the block, and those of content parts and hyperlinks.
/// </para>
/// <para>
/// <b>Shape IDs.</b> Before it writes anything the writer checks that no two shapes of the tree, and no shape and the root, have the same ID, and throws
/// <see cref="InvalidOperationException"/> naming the part and the ID if the invariant of the model was ever broken (FR-SHP-273, T09.07.04): a file never leaves with duplicate IDs.
/// </para>
/// <para>The writer holds no state of its own besides its seams and the read state; one writer serves one part at a time.</para>
/// </remarks>
internal sealed class ShapeTreeWriter : PageShapeTreeWriter
{
    private const string P = PptxNames.PresentationMl;
    private const string A = PptxNames.DrawingMl;
    private const string BwMode = "bwMode";

    private static readonly PptxAttributeOrder s_shapeOrder = new("useBgFill");
    private static readonly PptxAttributeOrder s_bwModeOrder = new(BwMode);

    private static readonly (string, string)[] s_spSlots = [(P, "nvSpPr"), (P, "spPr"), (P, "style"), (P, "txBody")];
    private static readonly (string, string)[] s_cxnSpSlots = [(P, "nvCxnSpPr"), (P, "spPr"), (P, "style")];
    private static readonly (string, string)[] s_grpSpSlots = [(P, "nvGrpSpPr"), (P, "grpSpPr")];
    private static readonly (string, string)[] s_graphicFrameSlots = [(P, "nvGraphicFramePr"), (P, "xfrm"), (A, "graphic")];

    private Dictionary<(ModelNode Holder, PreservedPayload Element), PreservedPayload>? _keptElements;

    /// <summary>Initializes a writer.</summary>
    /// <param name="seams">The writers that other tasks register, or <see langword="null"/> for none.</param>
    /// <param name="state">What the read of the part kept, or <see langword="null"/> for <see cref="ShapeReadState.Empty"/> (the page layout still gives the extension lists).</param>
    public ShapeTreeWriter(ShapeTreeWriteSeams? seams = null, ShapeReadState? state = null)
    {
        Seams = seams ?? new ShapeTreeWriteSeams();
        State = state ?? ShapeReadState.Empty;
    }

    /// <summary>
    /// Gets a new writer with no seams and no read state besides the page layout of the write: the writer that the page mappers use when their options give none. Each
    /// call returns a new writer, so registering seams on one changes no other write.
    /// </summary>
    public static ShapeTreeWriter Default => new();

    /// <summary>Gets the writers that other tasks register.</summary>
    public ShapeTreeWriteSeams Seams { get; }

    /// <summary>Gets what the read of the part kept.</summary>
    public ShapeReadState State { get; }

    /// <inheritdoc/>
    public override void Plan(PageWriteSession session, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(tree);
        _ = session.Save.Plan(session.Emitter, tree);
        foreach (PreservedPayload payload in tree.RootProperties)
        {
            _ = session.Emitter.Plan(payload);
        }

        _keptElements = SettleRawIds(tree);
        foreach (((ModelNode holder, _), PreservedPayload element) in _keptElements ?? [])
        {
            if (holder is ShapeTree or GroupShape)
            {
                _ = session.Emitter.Plan(element);
            }
        }

        foreach (Shape shape in tree.Descendants())
        {
            PlanShape(session, shape);
        }

        _ = AlternateContentShapeWriter.Plan(new ShapeWriteServices(session, Seams, State) { KeptElements = _keptElements });
    }

    /// <summary>Plans what one shape writes, for a part that holds nothing else.</summary>
    /// <param name="session">The write.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void PlanShape(PageWriteSession session, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(shape);
        if (State.Carried is { } shapes && shapes.TryGet(shape, out _))
        {
            _ = session.Emitter.Plan(shape);
        }
        else
        {
            _ = session.Save.Plan(session.Emitter, shape);
        }

        if (shape.AlternateContent is { } alternate && AlternateContentShapeWriter.FindBlock(session, State, shape) is not null)
        {
            // For what its text needs on the root, when it is written for this shape (AlternateContentShapeWriter.TryWriteBlock).
            _ = session.Emitter.Plan(alternate.Block);
        }

        ShapeFormatWriter.Plan(session, shape);
        PreservedPayload? whole = shape switch
        {
            UnknownShape or UnknownContentPart => GetKeptElement(_keptElements, shape, RawShapeIds.GetElement(shape)!),
            UnknownGraphicFrame frame => frame.GraphicData,
            _ => null,
        };
        if (whole is not null)
        {
            _ = session.Emitter.Plan(whole);
        }
    }

    /// <inheritdoc/>
    public override void RegisterNamespaces(NamespaceOrder namespaces, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(tree);
        foreach (Shape shape in tree.Descendants())
        {
            RegisterShapeNamespaces(namespaces, shape);
        }
    }

    /// <summary>Registers the namespaces of one shape.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void RegisterShapeNamespaces(NamespaceOrder namespaces, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(shape);
        ShapeFormatWriter.RegisterNamespaces(namespaces, shape);

        // A content part that is not kept verbatim is written by a seam, with p14:nvContentPartPr and a14:cpLocks.
        if (shape is ContentPart and not UnknownContentPart)
        {
            _ = namespaces.UseKnown("p14");
            _ = namespaces.UseKnown("a14");
        }

        // A block that the save regenerates keeps the Requires of its mc:Choice, whose prefixes the file may have declared only on an ancestor (spec 21 section 6.3).
        if (shape.AlternateContent is { } alternate)
        {
            foreach (PreservedNamespace required in alternate.RequiredNamespaces)
            {
                _ = namespaces.Use(required.Prefix, required.NamespaceUri);
            }
        }

        if (Seams.Hyperlinks is not null)
        {
            HyperlinkMapper.RegisterNamespaces(namespaces, shape.ClickAction);
            HyperlinkMapper.RegisterNamespaces(namespaces, shape.HoverAction);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// A shape cannot be written: its class has no writer, or it holds a hyperlink and the seams have no hyperlink host; or two shapes of the tree, or a shape and the root of the tree, have the same ID, which the
    /// model never allows (FR-SHP-273); the message names the part and the ID.
    /// </exception>
    public override void Write(PageWriteSession session, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(tree);
        AssertUniqueIds(session.Writer.PartName, tree, _keptElements);
        var services = new ShapeWriteServices(session, Seams, State) { KeptElements = _keptElements };
        PptxXmlWriter writer = session.Writer;
        writer.StartElement("p", PptxNames.SpTree);
        List<PreservedPayload> own = ShapeWriteServices.Resolve(tree, tree.PreservedOrNull);
        ReplaceKeptGroups(services, tree, own);
        services.WriteAttributes(own);
        WriteAhead(services, own);
        foreach (PreservedPayload payload in tree.RootProperties)
        {
            _ = session.Emitter.WritePayload(writer.Writer, payload);
        }

        var children = new PreservedChildWriter(services, own);
        WriteShapes(services, tree.Shapes, children, 0);
        _ = services.WriteExtensions("p", P, PptxNames.SpTree, tree, own, services.GetExtensionLayout(tree));
        writer.EndElement();
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="writer"/> is not the writer of the part.</exception>
    /// <exception cref="InvalidOperationException">The node is not a shape, or the shape cannot be written.</exception>
    public override void WriteNode(PageWriteSession session, XmlWriter writer, ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);
        if (!ReferenceEquals(writer, session.Writer.Writer))
        {
            throw new ArgumentException("A shape is written through the writer of its part.", nameof(writer));
        }

        if (node is not Shape shape)
        {
            throw new InvalidOperationException("Cannot write " + node.DiagnosticName + " into a shape tree: it is not a shape.");
        }

        WriteShape(new ShapeWriteServices(session, Seams, State) { KeptElements = _keptElements }, shape);
    }

    // The writer never emits two shapes with one ID (FR-SHP-273, SR-SHP-081): the tree keeps its IDs unique, so a duplicate here means that the model invariant was broken, and the
    // part is not written. The root of the tree is part of the set, as it is for the repair of a read (spec 09 section 6.14). The IDs that other branches of a block declare are not:
    // the writer patches them from the shape of the block.
    private static void AssertUniqueIds(string partName, ShapeTree tree, Dictionary<(ModelNode Holder, PreservedPayload Element), PreservedPayload>? keptElements)
    {
        var seen = new HashSet<uint> { tree.RootId };
        foreach (Shape shape in tree.Descendants())
        {
            if (!seen.Add(shape.Id))
            {
                throw new InvalidOperationException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Cannot write {partName}: the shape ID {shape.Id} is used more than once in its shape tree (found again on {shape.DiagnosticName}), which the model never allows."));
            }
        }

        foreach ((ModelNode holder, Shape? shape, PreservedPayload? element) in RawShapeIds.Enumerate(tree))
        {
            if (element is null)
            {
                continue;
            }

            foreach (RawShapeId id in RawShapeIds.Find(GetKeptElement(keptElements, holder, element)))
            {
                bool isUnique = id.Role switch
                {
                    RawShapeIdRole.Own when shape is not null => id.Id == shape.Id,
                    RawShapeIdRole.Own or RawShapeIdRole.Nested => seen.Add(id.Id),
                    _ => true,
                };
                if (!isUnique)
                {
                    throw new InvalidOperationException(
                        string.Create(CultureInfo.InvariantCulture, $"Cannot write {partName}: the raw XML on {holder.DiagnosticName} has the shape ID {id.Id}, which is not its own or is used more than once in its shape tree."));
                }
            }
        }
    }

    private static PreservedPayload GetKeptElement(IReadOnlyDictionary<(ModelNode Holder, PreservedPayload Element), PreservedPayload>? keptElements, ModelNode holder, PreservedPayload element)
    {
        return keptElements is not null && keptElements.TryGetValue((holder, element), out PreservedPayload? settled) ? settled : element;
    }

    private static void ReplaceKeptGroups(ShapeWriteServices services, ModelNode holder, List<PreservedPayload> own)
    {
        if (services.KeptElements is not null)
        {
            for (int i = 0; i < own.Count; i++)
            {
                own[i] = GetKeptElement(services.KeptElements, holder, own[i]);
            }
        }
    }

    // The elements that are kept as raw XML whose IDs have to change: the first ID of the element of a shape is the one of the shape, and an ID inside an element that something else in the tree has, as in a
    // clone of a group that was kept whole, is replaced by one above the largest of the tree (FR-SHP-271).
    private static Dictionary<(ModelNode Holder, PreservedPayload Element), PreservedPayload>? SettleRawIds(ShapeTree tree)
    {
        List<(ModelNode Holder, Shape? Shape, PreservedPayload Element, List<RawShapeId> Ids)>? kept = null;
        HashSet<uint> used = [tree.RootId];
        foreach ((ModelNode holder, Shape? shape, PreservedPayload? element) in RawShapeIds.Enumerate(tree))
        {
            if (shape is not null)
            {
                _ = used.Add(shape.Id);
            }

            if (element is not null && RawShapeIds.Find(element) is { Count: > 0 } ids)
            {
                (kept ??= []).Add((holder, shape, element, ids));
            }
        }

        if (kept is null)
        {
            return null;
        }

        // An ID that any element holds is not given to another one, whether it is written or not.
        HashSet<uint> reserved = [.. used, .. kept.SelectMany(static entry => entry.Ids).Select(static id => id.Id)];
        uint next = reserved.Where(static id => id <= int.MaxValue).DefaultIfEmpty().Max();
        Dictionary<(ModelNode Holder, PreservedPayload Element), PreservedPayload>? result = null;
        foreach ((ModelNode holder, Shape? shape, PreservedPayload element, List<RawShapeId> ids) in kept)
        {
            var replacements = new Dictionary<int, uint>();
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i].Role == RawShapeIdRole.Own && shape is not null)
                {
                    if (ids[i].Id != shape.Id)
                    {
                        replacements.Add(i, shape.Id);
                    }
                }
                else if (ids[i].Role is RawShapeIdRole.Own or RawShapeIdRole.Nested && !used.Add(ids[i].Id))
                {
                    do
                    {
                        next = next >= int.MaxValue ? 1 : next + 1;
                    }
                    while (!reserved.Add(next));

                    _ = used.Add(next);
                    replacements.Add(i, next);
                }
            }

            if (replacements.Count > 0)
            {
                (result ??= []).Add((holder, element), RawShapeIds.Replace(element, ids, replacements));
            }
        }

        return result;
    }

    /// <summary>Gets the payloads of a shape that belong to its own element: those that the side tables give to its nested elements are left out.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns>The payloads, in the order of the shape.</returns>
    internal static List<PreservedPayload> GetOwnPayloads(ShapeWriteServices services, Shape shape)
    {
        var own = new List<PreservedPayload>();
        if (shape.PreservedOrNull is not { } content)
        {
            return own;
        }

        var claimed = new List<PreservedPayload>();
        if (services.GetNonVisual(shape) is { } kept)
        {
            claimed.AddRange(kept.Container);
            claimed.AddRange(kept.CommonProperties);
            claimed.AddRange(kept.ShapeProperties);
            claimed.AddRange(kept.Locks);
            claimed.AddRange(kept.Application);
            if (!kept.Placeholder.Payloads.IsDefaultOrEmpty)
            {
                claimed.AddRange(kept.Placeholder.Payloads);
            }
        }

        if (services.State.Transforms is { } transforms && transforms.TryGetEntry(shape, out ShapeTransformTable.Entry? entry))
        {
            claimed.AddRange(entry.Preserved);
        }

        if (services.State.Geometries is { } geometries && geometries.TryGetEntry(shape, out ShapeGeometryTable.Entry? geometry))
        {
            if (!geometry.Preserved.IsDefaultOrEmpty)
            {
                claimed.AddRange(geometry.Preserved);
            }

            if (!geometry.AdjustmentListPreserved.IsDefaultOrEmpty)
            {
                claimed.AddRange(geometry.AdjustmentListPreserved);
            }

            // The attributes and children that p:spPr itself kept are written inside it (GeometryMapping).
            if (!geometry.PropertiesPreserved.IsDefaultOrEmpty)
            {
                claimed.AddRange(geometry.PropertiesPreserved);
            }

            // The payloads of the elements of custom geometry (a:custGeom, its lists, a:rect and each a:path) are written with the geometry.
            if (geometry.CustomRead is { Preserved.IsDefaultOrEmpty: false } custom)
            {
                foreach (CustomGeometryPreserved element in custom.Preserved)
                {
                    claimed.AddRange(element.Payloads);
                }
            }
        }

        foreach (PreservedPayload payload in content)
        {
            // What a guide, a command or a point of the geometry held is found by the path of that element and written there (GeometryElementContent).
            if (payload.Element is null && !IsClaimed(claimed, payload))
            {
                own.Add(payload);
            }
        }

        return own;
    }

    private static bool IsClaimed(List<PreservedPayload> claimed, PreservedPayload payload)
    {
        foreach (PreservedPayload candidate in claimed)
        {
            if (candidate.IsSameEntryAs(payload))
            {
                return true;
            }
        }

        return false;
    }

    // The shapes of the tree or a group, each after the payloads in front of it; a shape that a written block holds is written by the block.
    private static void WriteShapes(ShapeWriteServices services, ShapeCollection shapes, PreservedChildWriter children, int slot)
    {
        AlternateContentSave save = services.Session.Save;
        foreach (Shape shape in shapes)
        {
            children.Before(slot, counting: true);
            if (!save.IsCovered(shape) && !AlternateContentShapeWriter.TryWriteBlock(services, shape) && services.Seams.Math?.TryWrite(services, shape) != true)
            {
                WriteShape(services, shape);
            }

            children.After(counting: true);
        }

        children.Finish();
    }

    /// <summary>Writes the element of one shape where the writer is, from the model and what the read kept.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="InvalidOperationException">The shape cannot be written: its class has no writer, or it holds a hyperlink and the seams have no hyperlink host.</exception>
    internal static void WriteShape(ShapeWriteServices services, Shape shape)
    {
        CarriedShape? around = services.Enter(shape);
        try
        {
            WriteElement(services, shape);
        }
        finally
        {
            services.Leave(around);
        }
    }

    private static void WriteElement(ShapeWriteServices services, Shape shape)
    {
        switch (shape)
        {
            case UnknownShape or UnknownContentPart:
                _ = services.Emitter.WritePayload(services.Writer.Writer, GetKeptElement(services.KeptElements, shape, RawShapeIds.GetElement(shape)!));
                return;
            default:
                break;
        }

        if (services.Seams.Element is { } element && element(services, shape))
        {
            return;
        }

        switch (shape)
        {
            case AutoShape autoShape:
                WriteAutoShape(services, autoShape);
                return;
            case Connector connector:
                WriteConnector(services, connector);
                return;
            case GroupShape group:
                WriteGroup(services, group);
                return;
            case GraphicFrame frame:
                WriteGraphicFrame(services, frame);
                return;
            default:
                throw new InvalidOperationException(
                    "Cannot write " + shape.DiagnosticName + ": no writer is registered for shapes of kind " + shape.Kind + " (ShapeTreeWriteSeams.Element).");
        }
    }

    // ---- p:sp (SR-SHP-003) ----

    private static void WriteAutoShape(ShapeWriteServices services, AutoShape shape)
    {
        PptxXmlWriter writer = services.Writer;
        List<PreservedPayload> own = GetOwnPayloads(services, shape);
        writer.StartElement("p", PptxNames.Sp, s_shapeOrder);
        if (services.MathPicture is null && (shape.UseBackgroundFill || services.DeclaresBackgroundFill(shape)))
        {
            writer.WriteBoolean("useBgFill", shape.UseBackgroundFill);
        }

        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own, s_spSlots);
        WriteNonVisual(services, children, 0, ShapeElementKind.Sp, shape);
        WriteShapePropertiesSlot(services, children, 1, ShapeElementKind.Sp, shape);
        if (services.MathPicture is not null)
        {
            children.Suppress(2);
            children.Suppress(3);
            MathShapeWrapperWriter.WritePictureText(writer);
        }
        else
        {
            WriteRegisteredChild(services, children, 2, ShapeElementKind.Sp, "style", shape);
            WriteRegisteredChild(services, children, 3, ShapeElementKind.Sp, "txBody", shape);
        }

        children.Finish();
        _ = services.WriteExtensions("p", P, PptxNames.Sp, shape, own, services.GetExtensionLayout(shape));
        writer.EndElement();
    }

    // ---- p:cxnSp (SR-SHP-005) ----

    private static void WriteConnector(ShapeWriteServices services, Connector shape)
    {
        PptxXmlWriter writer = services.Writer;
        List<PreservedPayload> own = GetOwnPayloads(services, shape);
        writer.StartElement("p", PptxNames.CxnSp);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own, s_cxnSpSlots);
        WriteNonVisual(services, children, 0, ShapeElementKind.CxnSp, shape);
        WriteShapePropertiesSlot(services, children, 1, ShapeElementKind.CxnSp, shape);
        WriteRegisteredChild(services, children, 2, ShapeElementKind.CxnSp, "style", shape);
        children.Finish();
        _ = services.WriteExtensions("p", P, PptxNames.CxnSp, shape, own, services.GetExtensionLayout(shape));
        writer.EndElement();
    }

    // ---- p:grpSp (SR-SHP-004) ----

    private static void WriteGroup(ShapeWriteServices services, GroupShape group)
    {
        PptxXmlWriter writer = services.Writer;
        List<PreservedPayload> own = GetOwnPayloads(services, group);
        AlternateContentShapeWriter.RemoveBlocks(services, own);
        ReplaceKeptGroups(services, group, own);
        writer.StartElement("p", PptxNames.GrpSp);
        services.WriteAttributes(own);
        WriteAhead(services, own);
        var children = new PreservedChildWriter(services, own, s_grpSpSlots);

        // The header children of a group are not known children of the read: only its shapes are.
        if (!children.Contains(0))
        {
            children.Before(0, counting: false);
            NonVisualPropertiesWriter.Write(services, ShapeElementKind.GrpSp, group);
        }

        if (!children.Contains(1))
        {
            children.Before(1, counting: false);
            WriteGroupProperties(services, group);
        }

        WriteShapes(services, group.Shapes, children, s_grpSpSlots.Length);
        _ = services.WriteExtensions("p", P, PptxNames.GrpSp, group, own, services.GetExtensionLayout(group));
        writer.EndElement();
    }

    // The header children of a group have no position among the known children, so what markup compatibility kept in front of the first shape can stand around or between them. It is handed over before
    // they are written, and taken off the list; the emitter writes each at its place (spec 21 section 6.3). A block that holds shapes stays with the walk over the shapes.
    private static void WriteAhead(ShapeWriteServices services, List<PreservedPayload> own)
    {
        PreservedXmlEmitter emitter = services.Emitter;
        emitter.IsAhead = true;
        try
        {
            for (int i = 0; i < own.Count;)
            {
                if (own[i].Anchor == PreservedAnchor.BeforeChild(0) && IsAhead(services, own[i]))
                {
                    services.WritePayload(own[i]);
                    own.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }
        }
        finally
        {
            emitter.IsAhead = false;
        }
    }

    private static bool IsAhead(ShapeWriteServices services, PreservedPayload payload)
    {
        return payload.Kind == PreservedKind.AlternateContent
            ? services.Current is not null || !services.Session.Layout.AlternateContent.TryGetBlock(payload, out AlternateContentBlock? block) || services.Session.Save.GetAction(block!) == AlternateContentAction.WriteInPlace
            : payload.Mce?.Placement is { IsIgnored: true };
    }

    // p:grpSpPr: bwMode, the group transform, and the content of chapter 10.
    private static void WriteGroupProperties(ShapeWriteServices services, GroupShape group)
    {
        if (services.Seams.TryGetChild(ShapeElementKind.GrpSp, "grpSpPr", out ShapeChildWriter? registered) && registered(services, group))
        {
            return;
        }

        PptxXmlWriter writer = services.Writer;
        writer.StartElement("p", "grpSpPr", s_bwModeOrder);
        WriteBlackWhiteMode(writer, group);
        if (services.State.Transforms is { } transforms && transforms.GetGroup(group) is { } transform)
        {
            TransformWriter.WriteGroup(services, group, transform);
        }

        _ = services.Seams.GroupPropertiesContent?.Invoke(services, group);
        writer.EndElement();
    }

    // ---- p:graphicFrame (SR-SHP-006, SR-SHP-009) ----

    internal static void WriteGraphicFrame(ShapeWriteServices services, GraphicFrame frame)
    {
        PptxXmlWriter writer = services.Writer;
        List<PreservedPayload> own = GetOwnPayloads(services, frame);
        writer.StartElement("p", PptxNames.GraphicFrame, s_bwModeOrder);
        WriteBlackWhiteMode(writer, frame);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own, s_graphicFrameSlots);
        WriteNonVisual(services, children, 0, ShapeElementKind.GraphicFrame, frame);
        if (!children.Contains(1))
        {
            children.Before(1, counting: true);
            WriteFrameTransform(services, frame);
            children.After(counting: true);
        }

        children.Before(2, counting: true);
        writer.StartElement("a", "graphic");
        if (frame is UnknownGraphicFrame unknown)
        {
            _ = services.Emitter.WritePayload(writer.Writer, unknown.GraphicData);
        }
        else if (services.Seams.GraphicData is not { } graphicData || !graphicData(services, frame))
        {
            throw new InvalidOperationException(
                "Cannot write " + frame.DiagnosticName + ": no writer is registered for the graphic data of kind " + frame.Kind + " (ShapeTreeWriteSeams.GraphicData).");
        }

        writer.EndElement();
        children.After(counting: true);
        children.Finish();
        _ = services.WriteExtensions("p", P, PptxNames.GraphicFrame, frame, own, services.GetExtensionLayout(frame));
        writer.EndElement();
    }

    // p:xfrm of a frame is required (CT_GraphicalObjectFrame); without a transform it is written empty.
    private static void WriteFrameTransform(ShapeWriteServices services, GraphicFrame frame)
    {
        if (services.Seams.TryGetChild(ShapeElementKind.GraphicFrame, "xfrm", out ShapeChildWriter? registered) && registered(services, frame))
        {
            return;
        }

        if (services.State.Transforms?.Get(frame) is { } transform)
        {
            TransformWriter.Write(services, "p", "xfrm", frame, transform);
            return;
        }

        services.Writer.StartElement("p", "xfrm");
        services.Writer.EndElement();
    }

    // ---- shared children ----

    private static void WriteNonVisual(ShapeWriteServices services, PreservedChildWriter children, int slot, ShapeElementKind kind, Shape shape)
    {
        if (children.Contains(slot))
        {
            return;
        }

        children.Before(slot, counting: true);
        NonVisualPropertiesWriter.Write(services, kind, shape);
        children.After(counting: true);
    }

    // p:spPr is required in p:sp and p:cxnSp (SR-SHP-083): a registered writer, or bwMode, the transform and the content of the seams.
    private static void WriteShapePropertiesSlot(ShapeWriteServices services, PreservedChildWriter children, int slot, ShapeElementKind kind, Shape shape)
    {
        if (children.Contains(slot))
        {
            return;
        }

        children.Before(slot, counting: true);
        if (!services.Seams.TryGetChild(kind, "spPr", out ShapeChildWriter? registered) || !registered(services, shape))
        {
            PptxXmlWriter writer = services.Writer;
            writer.StartElement("p", "spPr", s_bwModeOrder);
            WriteBlackWhiteMode(writer, shape);
            GeometryMapping.WriteAttributes(services, shape);
            ShapeFormatWriter.WriteAttributes(services, shape);
            if (services.State.Transforms?.Get(shape) is { } transform)
            {
                TransformWriter.Write(services, "a", "xfrm", shape, transform);
            }

            _ = services.Seams.ShapePropertiesContent?.Invoke(services, shape);
            writer.EndElement();
        }

        children.After(counting: true);
    }

    private static void WriteRegisteredChild(ShapeWriteServices services, PreservedChildWriter children, int slot, ShapeElementKind kind, string localName, Shape shape)
    {
        if (children.Contains(slot) || !services.Seams.TryGetChild(kind, localName, out ShapeChildWriter? registered))
        {
            return;
        }

        children.Before(slot, counting: true);
        if (registered(services, shape))
        {
            children.After(counting: true);
        }
    }

    // SR-SHP-027: the token as read, an unknown one included.
    private static void WriteBlackWhiteMode(PptxXmlWriter writer, Shape shape)
    {
        if (shape.BlackWhiteModeToken is { } token)
        {
            writer.WriteAttribute(BwMode, token);
        }
    }
}
