// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.PresentationML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>
/// The schema of the root of a page part that <see cref="CommonSlideDataMapper"/> reads and writes: its element, its part kind, its children in schema order
/// (the first is always <c>p:cSld</c>) and its attributes in schema order.
/// </summary>
internal sealed class PageSchema
{
    private PageSchema(string rootLocalName, PartKind kind, ImmutableArray<string> rootChildren, ImmutableArray<string> rootAttributes)
    {
        RootLocalName = rootLocalName;
        Kind = kind;
        RootChildren = rootChildren;
        RootAttributeNames = rootAttributes;
        RootAttributes = new PptxAttributeOrder([.. rootAttributes]);
    }

    /// <summary>Gets the schema of <c>p:sld</c>: children of SR-PPTX-030, attributes of SR-DOM-020 in the order of <c>CT_Slide</c>.</summary>
    public static PageSchema Slide { get; } = new(
        PptxNames.Sld,
        PartKind.Slide,
        [PptxNames.CSld, PptxNames.ClrMapOvr, PptxNames.Transition, PptxNames.Timing, PptxNames.ExtLst],
        ["showMasterSp", "showMasterPhAnim", "show"]);

    /// <summary>Gets the schema of <c>p:notes</c>: children of SR-PPTX-033, attributes of SR-DOM-023.</summary>
    public static PageSchema Notes { get; } = new(
        PptxNames.Notes,
        PartKind.NotesSlide,
        [PptxNames.CSld, PptxNames.ClrMapOvr, PptxNames.ExtLst],
        ["showMasterSp", "showMasterPhAnim"]);

    /// <summary>Gets the schema of <c>p:sldLayout</c>: children of SR-PPTX-031, attributes of SR-DOM-021 in the order of <c>CT_SlideLayout</c>.</summary>
    public static PageSchema Layout { get; } = new(
        PptxNames.SldLayout,
        PartKind.SlideLayout,
        [PptxNames.CSld, PptxNames.ClrMapOvr, PptxNames.Transition, PptxNames.Timing, PptxNames.Hf, PptxNames.ExtLst],
        ["showMasterSp", "showMasterPhAnim", "matchingName", "type", "preserve", "userDrawn"]);

    /// <summary>Gets the schema of <c>p:sldMaster</c>: children of SR-PPTX-032, attributes of SR-DOM-022.</summary>
    public static PageSchema Master { get; } = new(
        PptxNames.SldMaster,
        PartKind.SlideMaster,
        [PptxNames.CSld, PptxNames.ClrMap, SlideMasterPartMapper.LayoutIdList, PptxNames.Transition, PptxNames.Timing, PptxNames.Hf, PptxNames.TxStyles, PptxNames.ExtLst],
        ["preserve"]);

    /// <summary>Gets the schema of <c>p:notesMaster</c>: children of SR-PPTX-033, no attributes (SR-DOM-023).</summary>
    public static PageSchema NotesMaster { get; } = new(
        PptxNames.NotesMaster,
        PartKind.NotesMaster,
        [PptxNames.CSld, PptxNames.ClrMap, PptxNames.Hf, PptxNames.NotesStyle, PptxNames.ExtLst],
        []);

    /// <summary>Gets the schema of <c>p:handoutMaster</c>: children of SR-PPTX-033, no attributes (SR-DOM-023).</summary>
    public static PageSchema HandoutMaster { get; } = new(
        PptxNames.HandoutMaster,
        PartKind.HandoutMaster,
        [PptxNames.CSld, PptxNames.ClrMap, PptxNames.Hf, PptxNames.ExtLst],
        []);

    /// <summary>Gets the local name of the root element, in the PresentationML namespace.</summary>
    public string RootLocalName { get; }

    /// <summary>Gets the kind of the part, which selects the rows of the element hand-off table.</summary>
    public PartKind Kind { get; }

    /// <summary>Gets the children of the root in schema order; the first is <c>p:cSld</c>.</summary>
    public ImmutableArray<string> RootChildren { get; }

    /// <summary>Gets the attributes of the root in schema order, which the mappers of the page kinds read and write.</summary>
    public ImmutableArray<string> RootAttributeNames { get; }

    /// <summary>Gets the attributes of the root as the order that the writer checks.</summary>
    public PptxAttributeOrder RootAttributes { get; }

    /// <summary>Gets the gap behind the last child of the root (see <see cref="CommonSlideDataMapper"/>).</summary>
    public int EndGap => CommonSlideDataMapper.CommonSlideDataEndGap + RootChildren.Length;

    /// <summary>Gets the gap in front of a child of the root other than <c>p:cSld</c>, or -1 for <c>p:cSld</c> and for an element that the root does not have.</summary>
    /// <param name="localName">The local name of the child, in the PresentationML namespace.</param>
    /// <returns>The gap.</returns>
    public int GapOf(string localName)
    {
        for (int i = 1; i < RootChildren.Length; i++)
        {
            if (string.Equals(RootChildren[i], localName, StringComparison.Ordinal))
            {
                return CommonSlideDataMapper.CommonSlideDataEndGap + i;
            }
        }

        return -1;
    }

    /// <summary>Returns whether the mapper of the page kind reads an attribute of the root.</summary>
    /// <param name="namespaceUri">The namespace URI of the attribute, empty for none.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> for an attribute of <see cref="RootAttributeNames"/>.</returns>
    public bool IsKnownRootAttribute(string namespaceUri, string localName)
    {
        return namespaceUri.Length == 0 && RootAttributeNames.Contains(localName);
    }
}

/// <summary>
/// What the read of a page part keeps beside the model for the save of the part: the markup-compatibility values of the part, its <c>mc:AlternateContent</c>
/// blocks, which of the preserved attributes and extensions of the page belong to <c>p:cSld</c>, and the extension list layouts of the root, of <c>p:cSld</c> and of
/// the shape tree. A page made in memory has <see cref="Empty"/>.
/// </summary>
internal sealed class PagePartLayout
{
    internal PagePartLayout(
        McePartContext? mceContext,
        AlternateContentLayout alternateContent,
        ImmutableArray<PreservedPayload> commonSlideDataAttributes,
        ExtensionListLayout? commonSlideDataExtensions,
        ExtensionListLayout? rootExtensions,
        IReadOnlyDictionary<ModelNode, ExtensionListLayout> shapeExtensionLists,
        IReadOnlySet<Shape>? shapesDeclaringBackgroundFill = null,
        HeaderFooterLayout? headerFooter = null,
        PageColorMapLayout? colorMap = null)
    {
        MceContext = mceContext;
        AlternateContent = alternateContent;
        CommonSlideDataAttributes = commonSlideDataAttributes.IsDefault ? [] : commonSlideDataAttributes;
        CommonSlideDataExtensions = commonSlideDataExtensions;
        RootExtensions = rootExtensions;
        ShapeExtensionLists = shapeExtensionLists;
        ShapesDeclaringBackgroundFill = shapesDeclaringBackgroundFill ?? ShapeTreeReadResult.NoShapes;
        HeaderFooter = headerFooter;
        ColorMap = colorMap;
    }

    /// <summary>Gets the layout of a page that was not read from a part.</summary>
    public static PagePartLayout Empty { get; } = new(
        null,
        AlternateContentLayout.Empty,
        [],
        null,
        null,
        new Dictionary<ModelNode, ExtensionListLayout>(ReferenceEqualityComparer.Instance));

    /// <summary>Gets the markup-compatibility values of the part as read, which order the tokens on the root of the save, or <see langword="null"/>.</summary>
    public McePartContext? MceContext { get; }

    /// <summary>Gets the <c>mc:AlternateContent</c> blocks of the part.</summary>
    public AlternateContentLayout AlternateContent { get; }

    /// <summary>
    /// Gets the payloads at the <see cref="PreservedAnchor.Attributes"/> anchor of the page that were attributes of <c>p:cSld</c>; the others were attributes of
    /// the root. The page stands for both elements.
    /// </summary>
    public ImmutableArray<PreservedPayload> CommonSlideDataAttributes { get; }

    /// <summary>Gets the layout of the <c>p:extLst</c> of <c>p:cSld</c>, or <see langword="null"/> when the part had none.</summary>
    public ExtensionListLayout? CommonSlideDataExtensions { get; }

    /// <summary>Gets the layout of the <c>p:extLst</c> of the root, or <see langword="null"/> when the part had none.</summary>
    public ExtensionListLayout? RootExtensions { get; }

    /// <summary>Gets the extension list layouts of the shape tree, its groups and shapes, as <see cref="ShapeTreeReadResult.ExtensionLists"/> gave them.</summary>
    public IReadOnlyDictionary<ModelNode, ExtensionListLayout> ShapeExtensionLists { get; }

    /// <summary>Gets the shapes whose <c>p:sp</c> declared <c>useBgFill</c>, as <see cref="ShapeTreeReadResult.DeclaredBackgroundFill"/> gave them.</summary>
    public IReadOnlySet<Shape> ShapesDeclaringBackgroundFill { get; }

    /// <summary>
    /// Gets what the read kept of the <c>p:hf</c> element (T07.06.05): which of its attributes the file declared and which payloads of the page were its attributes and extensions, or
    /// <see langword="null"/> when the part had none.
    /// </summary>
    public HeaderFooterLayout? HeaderFooter { get; }

    /// <summary>Gets what the read of <c>p:clrMap</c> or <c>p:clrMapOvr</c> kept, or <see langword="null"/> when the part has none.</summary>
    public PageColorMapLayout? ColorMap { get; }

    /// <summary>Returns whether an attribute payload of the page was an attribute of <c>p:hf</c>.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for an attribute of <c>p:hf</c>.</returns>
    public bool IsHeaderFooterAttribute(PreservedPayload payload)
    {
        return HeaderFooter is not null && HeaderFooter.IsAttribute(payload);
    }

    /// <summary>Returns whether an extension payload of the page was an extension of the <c>p:extLst</c> of <c>p:hf</c>.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for an extension of <c>p:hf</c>.</returns>
    public bool IsHeaderFooterExtension(PreservedPayload payload)
    {
        return HeaderFooter is not null && HeaderFooter.IsExtension(payload);
    }

    /// <summary>Returns whether an attribute payload of the page was an attribute of <c>p:cSld</c>.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for an attribute of <c>p:cSld</c>.</returns>
    public bool IsCommonSlideDataAttribute(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        foreach (PreservedPayload candidate in CommonSlideDataAttributes)
        {
            if (candidate.IsSameEntryAs(payload))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns whether an extension payload of the page was an extension of the <c>p:extLst</c> of <c>p:cSld</c>.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for an extension of <c>p:cSld</c>.</returns>
    public bool IsCommonSlideDataExtension(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (CommonSlideDataExtensions is null)
        {
            return false;
        }

        foreach (ExtensionListEntry entry in CommonSlideDataExtensions.Entries)
        {
            if (entry.Payload is { } candidate && candidate.IsSameEntryAs(payload))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Reads a child of the root of a page part that the mapper of the page kind maps itself, such as the <c>p:sldLayoutIdLst</c> of a master, rather than handing it off
/// or preserving it.
/// </summary>
/// <param name="reader">The reader, on the start tag of the child; the caller skips whatever the delegate leaves unread.</param>
/// <param name="localName">The local name of the child, in the PresentationML namespace; it is one of <see cref="PageSchema.RootChildren"/>.</param>
/// <returns><see langword="true"/> when the delegate read the child; <see langword="false"/> to preserve it.</returns>
internal delegate bool PageRootChildReader(PptxPartReader reader, string localName);

/// <summary>Writes a child of the root of a page part that the mapper of the page kind maps itself (see <see cref="PageRootChildReader"/>).</summary>
/// <param name="writer">The writer, in the content of the root, after the payloads of the gap in front of the child.</param>
/// <param name="localName">The local name of the child, one of <see cref="PageSchema.RootChildren"/> other than <c>p:cSld</c> and <c>p:extLst</c>.</param>
/// <returns><see langword="true"/> when the delegate maps the child (it may have written nothing); <see langword="false"/> to hand it off.</returns>
internal delegate bool PageRootChildWriter(PptxXmlWriter writer, string localName);

/// <summary>What the read of a page part uses besides the part itself; every member is optional.</summary>
internal sealed record PageReadOptions
{
    /// <summary>Gets the options with every member at its default.</summary>
    public static PageReadOptions Default { get; } = new();

    /// <summary>Gets the report of the load, which counts what is preserved and whose repair log takes the repairs of the read, or <see langword="null"/>.</summary>
    public LoadReportBuilder? Report { get; init; }

    /// <summary>Gets the element hand-off table, or <see langword="null"/> for <see cref="PptxElementHandlers.Default"/>.</summary>
    public PptxElementHandlerTable? Handlers { get; init; }

    /// <summary>Gets the extension list handler, or <see langword="null"/> for <see cref="ExtensionListHandler.Default"/>.</summary>
    public ExtensionListHandler? Extensions { get; init; }

    /// <summary>Gets the readers that other tasks register with the shape tree reader, or <see langword="null"/> for none.</summary>
    public ShapeTreeSeams? ShapeSeams { get; init; }

    /// <summary>
    /// Gets what resolves the <c>p:custDataLst</c> of <c>p:cSld</c> (T07.17.05), or <see langword="null"/> to preserve the element: the customer-data mapper needs the
    /// custom XML items and the tags of the load, which the loader has.
    /// </summary>
    public CustomerDataReadScope? CustomerData { get; init; }

    /// <summary>
    /// Gets what resolves the image relationships of the part, which a picture background (<c>p:bg</c>, T10.01.08) needs, or <see langword="null"/> when the caller has none: the
    /// relationships of a blip then lead nowhere (PS1003).
    /// </summary>
    public IBlipReadHost? BlipHost { get; init; }

    /// <summary>Gets what resolves the hyperlink relationships of the part, for the links in the text styles of a master, or <see langword="null"/> to keep such a link as raw XML.</summary>
    public IHyperlinkReadHost? HyperlinkHost { get; init; }

    /// <summary>
    /// Gets the canonical writer of the nodes that an <c>mc:AlternateContent</c> block produces, which the block's content hash is computed with, or
    /// <see langword="null"/> for <see cref="CommonSlideDataMapper.DefaultCanonical"/>. The save must use the same writer.
    /// </summary>
    public PptxNodeContentWriter? Canonical { get; init; }

    /// <summary>Gets what gives the audio that a relationship of the part leads to, for the sounds of the transition and the timing, or <see langword="null"/> when the caller has none.</summary>
    public Func<string, BlobId?>? FindSound { get; init; }
}

/// <summary>What the write of a page part uses besides the page itself; every member is optional.</summary>
internal sealed record PageWriteOptions
{
    /// <summary>Gets the options with every member at its default.</summary>
    public static PageWriteOptions Default { get; } = new();

    /// <summary>Gets what the read of the part kept for the save, or <see langword="null"/> for a page made in memory.</summary>
    public PagePartLayout? Layout { get; init; }

    /// <summary>Gets the conformance class that values are formatted for.</summary>
    public OoxmlConformance Conformance { get; init; } = OoxmlConformance.Transitional;

    /// <summary>
    /// Gets the plan of the customer data of the page (<see cref="CustomerDataMapper.Plan"/>), whose list is written as the <c>p:custDataLst</c> of <c>p:cSld</c>,
    /// or <see langword="null"/> to write none besides a preserved one.
    /// </summary>
    public CustomerDataPlan? CustomerData { get; init; }

    /// <summary>Gets the element hand-off table, or <see langword="null"/> for <see cref="PptxElementHandlers.Default"/>.</summary>
    public PptxElementHandlerTable? Handlers { get; init; }

    /// <summary>Gets the extension list handler, or <see langword="null"/> for <see cref="ExtensionListHandler.Default"/>.</summary>
    public ExtensionListHandler? Extensions { get; init; }

    /// <summary>
    /// Gets what creates the image relationships of the part that is written, which a picture background (<c>p:bg</c>, T10.01.08) needs, or <see langword="null"/> when the caller has
    /// none: a page with a picture background then cannot be written.
    /// </summary>
    public IBlipWriteHost? BlipHost { get; init; }

    /// <summary>Gets what creates the hyperlink relationships of the part that is written, for the links in the text styles of a master, or <see langword="null"/> to write none there.</summary>
    public IHyperlinkWriteHost? HyperlinkHost { get; init; }

    /// <summary>Gets the canonical writer that the read used (<see cref="PageReadOptions.Canonical"/>), or <see langword="null"/> for <see cref="CommonSlideDataMapper.DefaultCanonical"/>.</summary>
    public PptxNodeContentWriter? Canonical { get; init; }

    /// <summary>
    /// Gets what tells whether a shape differs from the shape that a block was read into (<see cref="CanonicalNodeWriter.HasContentEdits"/>), or <see langword="null"/> when the caller cannot tell.
    /// </summary>
    public Func<Shape, Shape, bool>? HasContentEdits { get; init; }

    /// <summary>Gets what creates the relationship of an audio, for the sounds of the transition and the timing, or <see langword="null"/>: a new sound then cannot be written.</summary>
    public Func<BlobId, string>? AddSound { get; init; }

    /// <summary>Gets what gives the relationship of the part that is written for one that the preserved content of a copied page names, or <see langword="null"/> for a page that is no copy.</summary>
    public Func<string, string?>? MapRelationship { get; init; }

    /// <summary>Gets the writer of <c>p:spTree</c>, or <see langword="null"/> for <see cref="ShapeTreeWriter.Default"/>.</summary>
    public PageShapeTreeWriter? ShapeTree { get; init; }
}

/// <summary>The state of the write of one page part that the writer of the shape tree shares.</summary>
internal sealed class PageWriteSession
{
    private readonly PageShapeTreeWriter _shapeTree;

    internal PageWriteSession(
        PptxXmlWriter writer,
        PreservedXmlEmitter emitter,
        AlternateContentSave save,
        ExtensionListHandler extensions,
        PagePartLayout layout,
        PageShapeTreeWriter shapeTree)
    {
        Writer = writer;
        Emitter = emitter;
        Save = save;
        Extensions = extensions;
        Layout = layout;
        _shapeTree = shapeTree;
    }

    /// <summary>Gets the writer of the part.</summary>
    public PptxXmlWriter Writer { get; }

    /// <summary>Gets the payload emitter of the part; every payload is planned with it before the root is written.</summary>
    public PreservedXmlEmitter Emitter { get; }

    /// <summary>Gets the decisions on the <c>mc:AlternateContent</c> blocks of the part.</summary>
    public AlternateContentSave Save { get; }

    /// <summary>Gets the extension list handler.</summary>
    public ExtensionListHandler Extensions { get; }

    /// <summary>Gets what the read of the part kept.</summary>
    public PagePartLayout Layout { get; }

    /// <summary>Gets what tells whether a shape differs from the one that a block was read into (<see cref="PageWriteOptions.HasContentEdits"/>), or <see langword="null"/>.</summary>
    public Func<Shape, Shape, bool>? HasContentEdits { get; init; }

    /// <summary>Writes the payloads of a gap of a node, with its blocks as <see cref="Save"/> decided.</summary>
    /// <param name="node">The node.</param>
    /// <param name="gap">The gap.</param>
    /// <returns>The number of payloads and blocks written.</returns>
    public int WriteGap(ModelNode node, int gap)
    {
        return Save.WriteGap(Writer.Writer, Emitter, node, gap, WriteNode);
    }

    /// <summary>Writes one payload of a node where the writer is, with its block as <see cref="Save"/> decided (<see cref="AlternateContentSave.WritePayload"/>).</summary>
    /// <param name="payload">The payload, as its node holds it now.</param>
    /// <returns><see langword="true"/> when the payload or its block was written.</returns>
    public bool WritePayload(PreservedPayload payload)
    {
        return Save.WritePayload(Writer.Writer, Emitter, payload, WriteNode);
    }

    /// <summary>Writes <c>p:spTree</c> through the writer of the shape tree.</summary>
    /// <param name="tree">The tree.</param>
    public void WriteShapeTree(ShapeTree tree)
    {
        _shapeTree.Write(this, tree);
    }

    /// <summary>Writes the <c>p:controls</c> of a page whose controls no preserved element holds.</summary>
    /// <param name="page">The page.</param>
    public void WriteControls(SlideBase page)
    {
        _shapeTree.WriteControls(this, page);
    }

    /// <summary>Writes a node that a regenerated block holds; the writer of the shape tree knows the nodes that blocks produce.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="node">The node.</param>
    public void WriteNode(XmlWriter writer, ModelNode node)
    {
        _shapeTree.WriteNode(this, writer, node);
    }
}

/// <summary>
/// Writes the <c>p:spTree</c> of a page: the seam through which the shape writers of chapter 09 take the shape tree over from the page mappers (FR-PPTX-132,
/// spec 21 section 6.2). <see cref="ShapeTreeWriter"/> (T09.02.07) is the writer the page mappers use unless the options give another one.
/// </summary>
internal abstract class PageShapeTreeWriter
{
    /// <summary>Plans every payload that <see cref="Write"/> writes, before the root of the part is written.</summary>
    /// <param name="session">The write.</param>
    /// <param name="tree">The tree.</param>
    public abstract void Plan(PageWriteSession session, ShapeTree tree);

    /// <summary>Writes <c>p:controls</c> where the file had none; nothing by default.</summary>
    /// <param name="session">The write.</param>
    /// <param name="page">The page.</param>
    public virtual void WriteControls(PageWriteSession session, SlideBase page)
    {
    }

    /// <summary>Registers the namespaces that <see cref="Write"/> uses besides <c>p</c>, <c>a</c> and <c>r</c> on the root of the part (FR-PPTX-061); none by default.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="tree">The tree.</param>
    public virtual void RegisterNamespaces(NamespaceOrder namespaces, ShapeTree tree)
    {
    }

    /// <summary>Writes <c>p:spTree</c> where the writer is.</summary>
    /// <param name="session">The write.</param>
    /// <param name="tree">The tree.</param>
    public abstract void Write(PageWriteSession session, ShapeTree tree);

    /// <summary>Writes one node of the tree, for the content of a regenerated <c>mc:AlternateContent</c> block.</summary>
    /// <param name="session">The write.</param>
    /// <param name="writer">The writer.</param>
    /// <param name="node">The node.</param>
    public abstract void WriteNode(PageWriteSession session, XmlWriter writer, ModelNode node);
}
/// <summary>
/// Reads and writes the part of a page whose root holds <c>p:cSld</c> (spec 21 section 5.3, FR-PPTX-132, FR-PPTX-135, SR-PPTX-030, SR-PPTX-033, SR-PPTX-034; spec 07
/// SR-DOM-024, SR-DOM-025): the root, with the attributes that the mapper of the page kind reads and writes, <c>p:cSld</c> with its name and creation ID, and the
/// hand-offs of the children of both to their owner chapters. <see cref="SlidePartMapper"/>, <see cref="NotesSlidePartMapper"/>, <see cref="SlideLayoutPartMapper"/>
/// and <see cref="SlideMasterPartMapper"/> are built on it; a mapper maps children of the root that are its own (the <c>p:sldLayoutIdLst</c> of a master) through
/// <see cref="PageRootChildReader"/> and <see cref="PageRootChildWriter"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hand-offs (spec 21 section 6.2).</b> A child with a registered read delegate in the element hand-off table goes to it, with the page as owner; that is how
/// <c>p:bg</c> (chapter 10), <c>p:controls</c> (chapter 15), <c>p:clrMapOvr</c> (chapter 08), <c>p:transition</c> and <c>p:timing</c> (chapter 20) will be read. While a row
/// is a placeholder its child is preserved at its place. <c>p:spTree</c> goes to the <see cref="ShapeTreeReader"/> of chapter 09, which the table cannot call because
/// it needs the recorder of the part, and <c>p:custDataLst</c> to the <see cref="CustomerDataMapper"/> when the options give what resolves it. The extension lists go
/// to the <see cref="ExtensionListHandler"/>; the creation ID (<c>p14:creationId</c>, SR-DOM-025) is the extension of <c>p:cSld</c> that this mapper registers in
/// <see cref="PptxExtensions.Default"/>. On the write, a row with a write delegate writes its child after the payloads of its gap. <c>p:hf</c> of the layout, the master, the notes master and
/// the handout master is mapped here into their <c>HeaderFooter</c> flags by <see cref="HeaderFooterMapper"/> (T07.06.05), as the background is; its row of the table stays a placeholder, and the
/// unknown attributes, the extension list and the unknown children of the element are kept on the page, the last in the gap behind the children of the root (<see cref="PageSchema.EndGap"/> plus one).
/// </para>
/// <para>
/// <b>Anchors.</b> The page node holds the preserved content of both the root and <c>p:cSld</c>, so its child anchors count the slots of the schema rather than the
/// children of the file, as the presentation-part reader does: gap 0 is in front of <c>p:cSld</c>; gaps 1 to 5 are in front of <c>p:bg</c>, <c>p:spTree</c>,
/// <c>p:custDataLst</c>, <c>p:controls</c> and the <c>p:extLst</c> of <c>p:cSld</c>; gap 6 is behind them, inside <c>p:cSld</c>; the gap in front of the root's child at
/// position k of its schema order (k from 1) is 6 + k, and the gap behind the last child is 6 plus the number of children. A preserved child of the schema sits at
/// <c>BeforeChild</c> of its own gap; an unknown element and what markup compatibility leaves out sit at <c>BeforeChild</c> of the gap after the last child of the
/// schema in front of them. The attributes and the extensions of the root and of <c>p:cSld</c> share the anchors of the page; <see cref="PagePartLayout"/> records which
/// belong to <c>p:cSld</c>.
/// </para>
/// <para>
/// <b>Alternate content.</b> One <see cref="AlternateContentPreserver"/> serves the part, so that a block whose selected branch was preserved (an <c>mc:AlternateContent</c>
/// around <c>p:transition</c>, for example) or produced shapes is written once, as recorded while its content is unchanged.
/// </para>
/// </remarks>
internal static class CommonSlideDataMapper
{
    /// <summary>The gap in front of <c>p:cSld</c>.</summary>
    internal const int BeforeCommonSlideDataGap = 0;

    /// <summary>The gap in front of <c>p:bg</c>.</summary>
    internal const int BackgroundGap = 1;

    /// <summary>The gap in front of <c>p:spTree</c>.</summary>
    internal const int ShapeTreeGap = 2;

    /// <summary>The gap in front of <c>p:custDataLst</c>.</summary>
    internal const int CustomerDataGap = 3;

    /// <summary>The gap in front of <c>p:controls</c>.</summary>
    internal const int ControlsGap = 4;

    /// <summary>The gap in front of the <c>p:extLst</c> of <c>p:cSld</c>.</summary>
    internal const int CommonSlideDataExtensionsGap = 5;

    /// <summary>The gap behind the children of <c>p:cSld</c>, inside it.</summary>
    internal const int CommonSlideDataEndGap = 6;

    private const string P = PptxNames.PresentationMl;
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string NameAttribute = "name";
    private const string CreationIdName = "creationId";

    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    private static readonly PptxAttributeOrder s_commonSlideDataAttributes = new(NameAttribute);

    private static readonly Func<string, string, bool> s_isNameAttribute =
        static (namespaceUri, localName) => namespaceUri.Length == 0 && string.Equals(localName, NameAttribute, StringComparison.Ordinal);

    // The raw XML of an extension came from the reader of a well-formed part; it is read again only to find the creation ID in it.
    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Gets the gap in front of a child of <c>p:cSld</c>, or -1 for an element that <c>p:cSld</c> does not have.</summary>
    /// <param name="localName">The local name of the child, in the PresentationML namespace.</param>
    /// <returns>The gap.</returns>
    internal static int CommonSlideDataGapOf(string localName)
    {
        return localName switch
        {
            PptxNames.Bg => BackgroundGap,
            PptxNames.SpTree => ShapeTreeGap,
            PptxNames.CustDataLst => CustomerDataGap,
            PptxNames.Controls => ControlsGap,
            PptxNames.ExtLst => CommonSlideDataExtensionsGap,
            _ => -1,
        };
    }

    /// <summary>Reads a page part into a page; see the remarks of the class.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">
    /// The reader of the part, before its first node (better: the recorder then also receives the attributes of the root in ignored namespaces) or on its root
    /// element. On return it is on the end tag of the root, or on its start tag when the root is empty.
    /// </param>
    /// <param name="page">The page, new: its shape tree holds no shapes.</param>
    /// <param name="schema">The schema of the root.</param>
    /// <param name="readRootAttributes">Reads the attributes of <see cref="PageSchema.RootAttributeNames"/> into the page; the reader is on the root.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="PageReadOptions.Default"/>.</param>
    /// <param name="readRootChild">
    /// Reads the children of the root that the mapper of the page kind maps itself and that the hand-off table has no handler for, or <see langword="null"/> for
    /// none: a child it reads counts as the last child of the schema read so far, one it declines is preserved.
    /// </param>
    /// <returns>What the save of the part needs besides the model.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> and <paramref name="readRootChild"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root element of the part is not the root of <paramref name="schema"/>; the loader checks it first (PS2108).</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    internal static PagePartLayout Read(
        PptxReadContext context,
        PptxPartReader reader,
        SlideBase page,
        PageSchema schema,
        Action<PptxValueReader> readRootAttributes,
        PageReadOptions? options,
        PageRootChildReader? readRootChild = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(readRootAttributes);
        var reading = new PageReading(context, reader, page, schema, options ?? PageReadOptions.Default, readRootChild);
        return reading.Run(readRootAttributes)
            ?? throw new ArgumentException("The reader must be on the p:" + schema.RootLocalName + " root of the part.", nameof(reader));
    }

    /// <summary>Writes a page part; see the remarks of the class.</summary>
    /// <param name="page">The page.</param>
    /// <param name="schema">The schema of the root.</param>
    /// <param name="writeRootAttributes">Writes the attributes of <see cref="PageSchema.RootAttributeNames"/>, in their order, into the open start tag of the root.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part, which diagnostics name.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="PageWriteOptions.Default"/>.</param>
    /// <param name="writeRootChild">Writes the children of the root that the mapper of the page kind maps itself, or <see langword="null"/> for none; a child it declines is handed off.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> and <paramref name="writeRootChild"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The shape tree holds content that its writer cannot write (see <see cref="ShapeTreeWriter"/>).</exception>
    internal static void Write(
        SlideBase page,
        PageSchema schema,
        Action<PptxXmlWriter> writeRootAttributes,
        Stream output,
        OperationScope scope,
        string partName,
        PageWriteOptions? options,
        PageRootChildWriter? writeRootChild = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(writeRootAttributes);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partName);
        options ??= PageWriteOptions.Default;
        PagePartLayout layout = options.Layout ?? PagePartLayout.Empty;
        PptxElementHandlerTable handlers = options.Handlers ?? PptxElementHandlers.Default;
        ExtensionListHandler extensions = options.Extensions ?? ExtensionListHandler.Default;
        PageShapeTreeWriter shapeTree = options.ShapeTree ?? ShapeTreeWriter.Default;

        using var writer = new PptxXmlWriter(output, scope, partName, options.Conformance);
        var emitter = new PreservedXmlEmitter(scope, layout.MceContext, partName) { PageMapRelationship = options.MapRelationship };
        AlternateContentSave save = layout.AlternateContent.PrepareSave(options.Canonical ?? DefaultCanonical, scope, partName);
        var session = new PageWriteSession(writer, emitter, save, extensions, layout, shapeTree) { HasContentEdits = options.HasContentEdits };

        // Every payload of the part is planned before the root is written, as the root declares what the payloads need.
        IReadOnlyDictionary<string, IPageMarkup> animation = PageAnimationMapper.Plan(page, schema, save, writer, options.AddSound);
        _ = save.Plan(emitter, page);
        shapeTree.Plan(session, page.Shapes);
        BackgroundWriter.Plan(session, page.BackgroundOrNull);
        PageColorMapMapper.Plan(session, page);
        PageTextStyleMapper.Plan(emitter, page);

        var namespaces = new NamespaceOrder("p", P);
        _ = namespaces.UseKnown("a");
        _ = namespaces.UseKnown("r");
        shapeTree.RegisterNamespaces(namespaces, page.Shapes);
        BackgroundWriter.RegisterNamespaces(namespaces, page.BackgroundOrNull);
        PageTextStyleMapper.RegisterNamespaces(namespaces, page);
        if (page.CreationId is not null)
        {
            _ = namespaces.UseKnown("p14");
        }

        if (GuideListMapper.HasGuides(page))
        {
            _ = namespaces.UseKnown("p15");
        }

        if (options.CustomerData is { HasContent: true })
        {
            CustomerDataMapper.UseNamespaces(namespaces);
        }

        emitter.StartRoot(writer, schema.RootLocalName, namespaces, schema.RootAttributes);
        writeRootAttributes(writer);
        _ = emitter.WriteAttributes(writer.Writer, page, payload => !layout.IsCommonSlideDataAttribute(payload) && !layout.IsHeaderFooterAttribute(payload) && layout.ColorMap?.IsAttribute(payload) != true);
        _ = session.WriteGap(page, BeforeCommonSlideDataGap);
        WriteCommonSlideData(session, page, schema.Kind, handlers, options.CustomerData, options.BlipHost);

        for (int k = 1; k < schema.RootChildren.Length; k++)
        {
            string child = schema.RootChildren[k];
            _ = session.WriteGap(page, CommonSlideDataEndGap + k);
            if (string.Equals(child, PptxNames.ExtLst, StringComparison.Ordinal))
            {
                _ = emitter.WritePartLevel(writer.Writer, page);
                _ = extensions.Write(
                    writer,
                    "p",
                    P,
                    schema.RootLocalName,
                    page,
                    RootExtensions(page, layout),
                    layout.RootExtensions,
                    emitter.WritePreserved);
            }
            else if (string.Equals(child, PptxNames.Hf, StringComparison.Ordinal))
            {
                // T07.06.05: the flags are mapped here, as the background is; the table row of p:hf stays a placeholder.
                _ = HeaderFooterMapper.Write(session, page, layout.HeaderFooter, schema.EndGap + 1);
            }
            else if (child is PptxNames.ClrMap or PptxNames.ClrMapOvr && !(handlers.TryGet(schema.Kind, null, P, child, out PptxElementHandlerRow? colorMap) && colorMap.Write is not null))
            {
                // SR-THM-030 to SR-THM-032: the color map is mapped here unless a table registers another writer for it, as for the background.
                PageColorMapMapper.Write(session, page, layout.ColorMap, isLoaded: options.Layout is not null, schema.EndGap + 2);
            }
            else if (PageTextStyleMapper.IsMapped(page, child) && !(handlers.TryGet(schema.Kind, null, P, child, out PptxElementHandlerRow? textStyle) && textStyle.Write is not null))
            {
                // SR-TXT-141 and SR-TXT-142: the text styles are mapped here unless a table registers another writer for them, as for the color map.
                PageTextStyleMapper.Write(session, page, options);
            }
            else if (animation.TryGetValue(child, out IPageMarkup? changed))
            {
                // SR-ANI-001 and SR-ANI-140: the transition and the timing where the model has other values than the file.
                changed.WriteTo(writer.Writer);
            }
            else if (writeRootChild is null || !writeRootChild(writer, child))
            {
                WriteHandedOff(writer, handlers, schema.Kind, null, child, page);
            }
        }

        _ = session.WriteGap(page, schema.EndGap);
        writer.EndElement();
        writer.Complete();
    }

    /// <summary>
    /// The canonical serialization of the nodes that a page part's <c>mc:AlternateContent</c> blocks produce, until the node writers of chapters 09 and 20 give
    /// theirs: the type and diagnostic name of the node, and the verbatim text of a shape kept as <see cref="UnknownShape"/>. It is deterministic, so a block whose
    /// nodes are unchanged is written as recorded (spec 21 section 6.3 step 4).
    /// </summary>
    /// <param name="writer">The writer of the hash.</param>
    /// <param name="node">The node.</param>
    internal static void DefaultCanonical(XmlWriter writer, ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);
        writer.WriteStartElement("node");
        writer.WriteAttributeString("type", node.GetType().Name);
        writer.WriteAttributeString(NameAttribute, OoxmlValues.EncodeXstring(node.DiagnosticName));
        if (node is UnknownShape { Element.Text: { } text })
        {
            writer.WriteString(OoxmlValues.EncodeXstring(text));
        }

        writer.WriteEndElement();
    }

    /// <summary>Finds the part that a page part relates to with a relationship of a kind: the first such relationship in relationship order.</summary>
    /// <param name="part">The page part.</param>
    /// <param name="kind">The kind of the target.</param>
    /// <returns>The target, or <see langword="null"/> when the part has no relationship of the kind that the part graph followed.</returns>
    internal static PartGraphNode? FindRelated(PartGraphNode part, PartKind kind)
    {
        ArgumentNullException.ThrowIfNull(part);
        foreach (PartGraphEdge edge in part.Outgoing)
        {
            if (PresentationPartReader.IsKind(edge, kind))
            {
                return edge.Target;
            }
        }

        return null;
    }

    // ---- creation ID (SR-DOM-025), the extension of p:cSld that this mapper owns in the extension table -------------------------------------------------------

    /// <summary>
    /// Reads the <c>p:ext</c> of the creation ID (<c>p14:creationId@val</c>, [MS-PPTX] 2.2.9) into <see cref="SlideBase.CreationId"/> and reserves the value with the
    /// deterministic identifiers of the presentation; a value read from a file round-trips unchanged (FR-DOM-006). An extension without a valid value is reported
    /// with PS0410 and leaves the page without a creation ID. The extension is read as raw XML, so that its content, in a namespace the reader does not understand,
    /// is not reported as unknown content (PS0653).
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">The page; another owner is ignored.</param>
    internal static void ReadCreationId(PptxReadContext context, PptxPartReader reader, object owner)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(owner);
        DiagnosticLocation location = reader.CurrentLocation();
        string raw = reader.ReadRawElement(out _);
        if (owner is not SlideBase page)
        {
            return;
        }

        if (!TryReadCreationId(raw, out uint id))
        {
            context.Scope.Diagnostics.Report(s_invalidValue, location, default, "p14:creationId");
            return;
        }

        page.CreationId = id;

        // A value that another page of the file has, or 0, is kept as read: spec 07 has no repair for it (see the report of T21.04.03).
        _ = page.HomePresentation.Ids.TryReserveCreationId(id);
    }

    /// <summary>Writes the content of the <c>p:ext</c> of the creation ID: <c>p14:creationId@val</c>. The root of the part declares <c>p14</c>.</summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The page.</param>
    internal static void WriteCreationId(PptxXmlWriter writer, object owner)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (owner is SlideBase { CreationId: { } id })
        {
            writer.StartElement("p14", CreationIdName);
            writer.WriteInt64("val", id);
            writer.EndElement();
        }
    }

    /// <summary>Returns whether a page has a creation ID to write.</summary>
    /// <param name="owner">The owner of the extension list.</param>
    /// <returns><see langword="true"/> for a page with a creation ID.</returns>
    internal static bool HasCreationId(object owner)
    {
        return owner is SlideBase { CreationId: not null };
    }

    // The val of the first p14:creationId child of the p:ext element in raw.
    private static bool TryReadCreationId(string raw, out uint id)
    {
        if (RawXmlScan.TryGetFirstChildNumber(raw, P14, CreationIdName, "val", out id))
        {
            return true;
        }

        id = 0;
        try
        {
            using var xml = XmlReader.Create(new StringReader(raw), s_rawSettings);
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element
                    && xml.Depth == 1
                    && string.Equals(xml.LocalName, CreationIdName, StringComparison.Ordinal)
                    && string.Equals(xml.NamespaceURI, P14, StringComparison.Ordinal))
                {
                    string? value = xml.GetAttribute("val");
                    return value is not null
                        && uint.TryParse(value, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out id);
                }
            }
        }
        catch (XmlException)
        {
            // The text came from a well-formed part; a prefix that the raw text does not declare is the only way to get here.
        }

        return false;
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------------------------------------

    // SR-PPTX-034: p:bg, p:spTree (always), p:custDataLst, p:controls and p:extLst, each after the payloads of its gap.
    private static void WriteCommonSlideData(
        PageWriteSession session,
        SlideBase page,
        PartKind kind,
        PptxElementHandlerTable handlers,
        CustomerDataPlan? customerData,
        IBlipWriteHost? blipHost)
    {
        PptxXmlWriter writer = session.Writer;
        PagePartLayout layout = session.Layout;
        writer.StartElement("p", PptxNames.CSld, s_commonSlideDataAttributes);
        if (page.Name is { } name)
        {
            writer.WriteAttribute(NameAttribute, ToAttributeText(name));
        }

        _ = session.Emitter.WriteAttributes(writer.Writer, page, layout.IsCommonSlideDataAttribute);
        _ = session.WriteGap(page, BackgroundGap);
        if (handlers.TryGet(kind, PptxNames.CSld, P, PptxNames.Bg, out PptxElementHandlerRow? background) && background.Write is { } writeBackground)
        {
            writeBackground(writer.Writer, page);
        }
        else
        {
            // T10.01.08: the background is mapped here unless a table registers another writer for it, as for p:spTree.
            _ = BackgroundWriter.Write(session, page.BackgroundOrNull, blipHost);
        }

        _ = session.WriteGap(page, ShapeTreeGap);
        if (handlers.TryGet(kind, PptxNames.CSld, P, PptxNames.SpTree, out PptxElementHandlerRow? tree) && tree.Write is { } writeTree)
        {
            writeTree(writer.Writer, page);
        }
        else
        {
            session.WriteShapeTree(page.Shapes);
        }

        _ = session.WriteGap(page, CustomerDataGap);
        if (customerData is not null)
        {
            CustomerDataMapper.Write(writer, customerData);
        }
        else
        {
            WriteHandedOff(writer, handlers, kind, PptxNames.CSld, PptxNames.CustDataLst, page);
        }

        _ = session.WriteGap(page, ControlsGap);
        WriteHandedOff(writer, handlers, kind, PptxNames.CSld, PptxNames.Controls, page);
        session.WriteControls(page);

        _ = session.WriteGap(page, CommonSlideDataExtensionsGap);
        _ = session.Extensions.Write(
            writer,
            "p",
            P,
            PptxNames.CSld,
            page,
            CommonSlideDataExtensions(page, layout),
            layout.CommonSlideDataExtensions,
            session.Emitter.WritePreserved);
        _ = session.WriteGap(page, CommonSlideDataEndGap);
        writer.EndElement();
    }

    // A child whose owner chapter registered a write delegate; the delegate writes nothing when the page has no such content.
    private static void WriteHandedOff(PptxXmlWriter writer, PptxElementHandlerTable handlers, PartKind kind, string? parent, string child, SlideBase page)
    {
        if (handlers.TryGet(kind, parent, P, child, out PptxElementHandlerRow? row) && row.Write is { } write)
        {
            write(writer.Writer, page);
        }
    }

    private static IEnumerable<PreservedPayload> CommonSlideDataExtensions(SlideBase page, PagePartLayout layout)
    {
        foreach (PreservedPayload payload in page.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList))
        {
            if (layout.IsCommonSlideDataExtension(payload))
            {
                yield return payload;
            }
        }
    }

    private static IEnumerable<PreservedPayload> RootExtensions(SlideBase page, PagePartLayout layout)
    {
        foreach (PreservedPayload payload in page.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList))
        {
            if (!layout.IsCommonSlideDataExtension(payload) && !layout.IsHeaderFooterExtension(payload))
            {
                yield return payload;
            }
        }
    }

    /// <summary>
    /// Gives the text of an <c>xsd:string</c> attribute such as <c>p:cSld@name</c> or <c>p:sldLayout@matchingName</c>: the text as it is, unless the model holds a
    /// character that XML cannot carry, which is then escaped as <c>ST_Xstring</c> does.
    /// </summary>
    /// <param name="text">The text of the model.</param>
    /// <returns>The attribute text.</returns>
    internal static string ToAttributeText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (XmlConvert.IsXmlChar(c))
            {
                continue;
            }

            if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], c))
            {
                i++;
                continue;
            }

            return OoxmlValues.EncodeXstring(text);
        }

        return text;
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------------------------------------

    // The read of one page part: one recorder and one alternate-content preserver, and the slot bookkeeping of the anchors (see the remarks of the class).
    private sealed class PageReading
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly SlideBase _page;
        private readonly PageSchema _schema;
        private readonly PageReadOptions _options;
        private readonly PptxElementHandlerTable _handlers;
        private readonly ExtensionListHandler _extensions;
        private readonly PageRootChildReader? _readRootChild;
        private readonly List<PreservedPayload> _commonSlideDataAttributes = [];

        private PreservedXmlRecorder? _recorder;
        private AlternateContentPreserver? _preserver;
        private CancellationCheckpoint _checkpoint;
        private ExtensionListLayout? _commonSlideDataExtensions;
        private ExtensionListLayout? _rootExtensions;
        private IReadOnlyDictionary<ModelNode, ExtensionListLayout>? _shapeExtensions;
        private IReadOnlySet<Shape>? _shapesDeclaringBackgroundFill;
        private int _lastSlot = -1;
        private int _mappedSlot = -1;
        private bool _commonSlideDataSeen;
        private bool _backgroundSeen;
        private bool _shapeTreeSeen;
        private bool _customerDataSeen;
        private HeaderFooterLayout? _headerFooter;
        private PageColorMapLayout? _colorMap;
        private bool _textStylesSeen;

        public PageReading(PptxReadContext context, PptxPartReader reader, SlideBase page, PageSchema schema, PageReadOptions options, PageRootChildReader? readRootChild)
        {
            _context = context;
            _reader = reader;
            _page = page;
            _schema = schema;
            _options = options;
            _readRootChild = readRootChild;
            _handlers = TrackHandledChildren(options.Handlers ?? PptxElementHandlers.Default);
            _extensions = options.Extensions ?? ExtensionListHandler.Default;
        }

        private PptxNodeContentWriter Canonical => _options.Canonical ?? DefaultCanonical;

        // The layout of the part, or null when the root is not the root of the schema.
        public PagePartLayout? Run(Action<PptxValueReader> readRootAttributes)
        {
            _checkpoint = _context.Scope.CreateCheckpoint();
            _recorder = new PreservedXmlRecorder(_reader, _page, _context.Scope, _options.Report);
            _preserver = new AlternateContentPreserver(_recorder, _reader, _options.Report);
            if (_reader.MoveToContent() != XmlNodeType.Element
                || !string.Equals(_reader.NamespaceURI, P, StringComparison.Ordinal)
                || !string.Equals(_reader.LocalName, _schema.RootLocalName, StringComparison.Ordinal))
            {
                _ = _preserver.Complete(Canonical);
                return null;
            }

            using (_recorder.Enter(_page, MapChild))
            {
                readRootAttributes(new PptxValueReader(_context, _reader));
                _ = _recorder.RecordUnknownAttributes(_schema.IsKnownRootAttribute);
                _ = _handlers.ReadChildren(_context, _reader, _schema.Kind, _page, OnRootChild);
            }

            AlternateContentLayout blocks = _preserver.Complete(Canonical);
            _ = AlternateContentShapeReader.Apply(blocks, _context.Scope, _reader.PartName);
            _ = MathShapeWrapperReader.ReportUnwrapped(_page.Shapes, _context.Scope, _reader.PartName);
            PageAnimationMapper.Read(_page, _schema, _options.FindSound, _context, _reader.PartName, _recorder.Timing);
            RegisterHolders();
            return new PagePartLayout(
                _reader.Mce.PartContext,
                blocks,
                [.. _commonSlideDataAttributes],
                _commonSlideDataExtensions,
                _rootExtensions,
                _shapeExtensions ?? PagePartLayout.Empty.ShapeExtensionLists,
                _shapesDeclaringBackgroundFill,
                _headerFooter,
                _colorMap);
        }

        // The anchor position of a payload of the page: the slot that the walk chose for the child it hands to the recorder, or the slot after the last child of the
        // schema read so far for an unknown child and for what markup compatibility leaves out.
        private int MapChild(int childIndex)
        {
            return _mappedSlot >= 0 ? _mappedSlot : _lastSlot + 1;
        }

        // Wraps the read delegates of the rows of the root and of p:cSld of the page kind, so that a child read by its owner chapter counts as the last child of the
        // schema for the anchors.
        private PptxElementHandlerTable TrackHandledChildren(PptxElementHandlerTable table)
        {
            PartKind kind = _schema.Kind;
            bool any = false;
            var rows = new List<PptxElementHandlerRow>(table.Rows.Length);
            foreach (PptxElementHandlerRow row in table.Rows)
            {
                bool tracked = row.Read is not null
                    && row.Kinds.Contains(kind)
                    && (row.ParentLocalName is null || string.Equals(row.ParentLocalName, PptxNames.CSld, StringComparison.Ordinal));
                if (!tracked)
                {
                    rows.Add(row);
                    continue;
                }

                any = true;
                PptxElementReadHandler read = row.Read!;
                int slot = row.ParentLocalName is null ? _schema.GapOf(row.ChildLocalName) : CommonSlideDataGapOf(row.ChildLocalName);
                rows.Add(new PptxElementHandlerRow(
                    [kind],
                    row.ParentLocalName,
                    row.ChildLocalName,
                    row.Owner,
                    (context, reader, owner) =>
                    {
                        _checkpoint.Tick();
                        if (slot >= 0)
                        {
                            _lastSlot = slot;
                        }

                        read(context, reader, owner);
                    },
                    row.Write));
                ImmutableArray<PartKind> others = row.Kinds.Remove(kind);
                if (!others.IsEmpty)
                {
                    rows.Add(new PptxElementHandlerRow(others, row.ParentLocalName, row.ChildLocalName, row.Owner, row.Read, row.Write));
                }
            }

            return any ? new PptxElementHandlerTable(rows) : table;
        }

        private void OnRootChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            _checkpoint.Tick();
            if (!string.Equals(child.Namespace, P, StringComparison.Ordinal))
            {
                Preserve(in child, reader, -1);
                return;
            }

            if (string.Equals(child.LocalName, PptxNames.CSld, StringComparison.Ordinal) && !_commonSlideDataSeen)
            {
                _commonSlideDataSeen = true;
                ReadCommonSlideData(reader);
                _lastSlot = CommonSlideDataEndGap;
                return;
            }

            int slot = _schema.GapOf(child.LocalName);
            if (string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal) && _rootExtensions is null)
            {
                _rootExtensions = _extensions.Read(_context, reader, _recorder!, P, _schema.RootLocalName, _page);
                _lastSlot = slot;
                return;
            }

            // T07.06.05: p:hf is mapped into the flags of the page; a second one is preserved like any repeated child.
            if (string.Equals(child.LocalName, PptxNames.Hf, StringComparison.Ordinal) && slot >= 0 && _headerFooter is null)
            {
                _headerFooter = HeaderFooterMapper.Read(_context, reader, _page, _schema.Kind, _recorder!, _extensions, _preserver!.UnhandledChild, _schema.EndGap + 1);
                _lastSlot = slot;
                return;
            }

            // SR-THM-030 and SR-THM-031: the color map of a master and the override of another page, unless a table registers a reader for it; a second one is preserved.
            if (child.LocalName is PptxNames.ClrMap or PptxNames.ClrMapOvr && slot >= 0 && _colorMap is null)
            {
                _colorMap = PageColorMapMapper.Read(_context, reader, _page, _schema.Kind, _recorder!, _preserver!.UnhandledChild, _schema.EndGap + 2);
                _lastSlot = slot;
                return;
            }

            // SR-TXT-141 and SR-TXT-142: the text styles of a slide master and a notes master, unless a table registers a reader for them; a second one is preserved.
            if (slot >= 0 && !_textStylesSeen && PageTextStyleMapper.TryRead(_context, reader, _page, _recorder!, _options))
            {
                _textStylesSeen = true;
                _lastSlot = slot;
                return;
            }

            // A child that the mapper of the page kind maps itself, such as p:sldLayoutIdLst (FR-PPTX-134).
            if (slot >= 0 && child.Owner == 0 && _readRootChild is not null && _readRootChild(reader, child.LocalName))
            {
                _lastSlot = slot;
                return;
            }

            // p:transition and p:timing while their rows are placeholders (FR-PPTX-132, FR-PPTX-135), a second p:cSld or p:extLst, and elements that
            // the schema does not have.
            Preserve(in child, reader, slot);
        }

        // SR-DOM-024 and SR-PPTX-034. The reader is on the start tag of p:cSld.
        private void ReadCommonSlideData(PptxPartReader reader)
        {
            _page.Name = reader.GetAttribute(NameAttribute);
            PreservedXmlRecorder recorder = _recorder!;
            IReadOnlyList<PreservedPayload> before = _page.Preserved.GetOfKind(PreservedAnchorKind.Attributes);
            using (recorder.Enter(_page, MapChild))
            {
                _lastSlot = BeforeCommonSlideDataGap;
                _ = recorder.RecordUnknownAttributes(s_isNameAttribute);
                foreach (PreservedPayload payload in _page.Preserved.GetOfKind(PreservedAnchorKind.Attributes))
                {
                    if (!Contains(before, payload))
                    {
                        _commonSlideDataAttributes.Add(payload);
                    }
                }

                _ = _handlers.ReadChildren(_context, reader, _schema.Kind, _page, OnCommonSlideDataChild);
            }
        }

        private void OnCommonSlideDataChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            _checkpoint.Tick();
            if (!string.Equals(child.Namespace, P, StringComparison.Ordinal))
            {
                Preserve(in child, reader, -1);
                return;
            }

            int slot = CommonSlideDataGapOf(child.LocalName);
            switch (child.LocalName)
            {
                case PptxNames.Bg when !_backgroundSeen:
                    // T10.01.08: the background is mapped here unless a table registers another reader for it, which is called before this.
                    _backgroundSeen = true;
                    BackgroundReader.Read(_context, reader, _page.Background, _schema.Kind, _recorder!, _options.BlipHost);
                    _lastSlot = slot;
                    return;
                case PptxNames.SpTree when !_shapeTreeSeen:
                    _shapeTreeSeen = true;
                    ShapeTreeReadResult shapes = new ShapeTreeReader(_context, reader, _recorder!, _preserver, _options.ShapeSeams).Read(_page.Shapes);
                    _shapeExtensions = shapes.ExtensionLists;
                    _shapesDeclaringBackgroundFill = shapes.DeclaredBackgroundFill;
                    _lastSlot = slot;
                    return;
                case PptxNames.CustDataLst when _options.CustomerData is { } scope && !_customerDataSeen:
                    _customerDataSeen = true;
                    CustomerDataMapper.Read(_context, reader, scope, _page.CustomData);
                    _lastSlot = slot;
                    return;
                case PptxNames.ExtLst when _commonSlideDataExtensions is null:
                    _commonSlideDataExtensions = _extensions.Read(_context, reader, _recorder!, P, PptxNames.CSld, _page);
                    _lastSlot = slot;
                    return;
                default:
                    // p:controls while its row is a placeholder, p:custDataLst without its mapper, repeated children and elements the schema does not have.
                    Preserve(in child, reader, slot);
                    return;
            }
        }

        // Keeps a child as raw XML on the page: at its own slot when it is a child of the schema, otherwise after the last one read. The preserver binds it to the
        // alternate-content block it came from.
        private void Preserve(in PptxUnhandledChild child, PptxPartReader reader, int slot)
        {
            _mappedSlot = slot >= 0 ? slot : _lastSlot + 1;
            try
            {
                _preserver!.UnhandledChild(in child, reader);
            }
            finally
            {
                _mappedSlot = -1;
            }

            if (slot >= 0)
            {
                _lastSlot = slot;
            }
        }

        // The nodes of the page that hold payloads go to the inventory of preserved content (FR-PPTX-110).
        private void RegisterHolders()
        {
            Presentation presentation = _page.HomePresentation;
            if (_page.HasPreserved)
            {
                presentation.RegisterPreservedHolder(_page);
            }

            if (_page.BackgroundOrNull is { HasPreserved: true } background)
            {
                presentation.RegisterPreservedHolder(background);
            }

            if (PageColorMapMapper.Of(_page) is { HasPreserved: true } map)
            {
                presentation.RegisterPreservedHolder(map);
            }

            foreach (ModelNode node in PageTextStyleMapper.NodesOf(_page))
            {
                if (node.HasPreserved)
                {
                    presentation.RegisterPreservedHolder(node);
                }
            }

            ShapeTree tree = _page.Shapes;
            if (tree.HasPreserved)
            {
                presentation.RegisterPreservedHolder(tree);
            }

            foreach (Shape shape in tree.Descendants())
            {
                if (shape.HasPreserved)
                {
                    presentation.RegisterPreservedHolder(shape);
                }
            }
        }

        private static bool Contains(IReadOnlyList<PreservedPayload> payloads, PreservedPayload payload)
        {
            foreach (PreservedPayload candidate in payloads)
            {
                if (candidate.IsSameEntryAs(payload))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
