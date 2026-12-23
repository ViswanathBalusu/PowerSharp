// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>The elements whose children the shape-tree reader dispatches, which select the registered readers of their children (spec 09 section 3.3).</summary>
internal enum ShapeElementKind
{
    /// <summary><c>p:spTree</c>: the root of a page's shapes.</summary>
    SpTree,

    /// <summary><c>p:sp</c>: an auto shape or text box.</summary>
    Sp,

    /// <summary><c>p:grpSp</c>: a group.</summary>
    GrpSp,

    /// <summary><c>p:cxnSp</c>: a connector.</summary>
    CxnSp,

    /// <summary><c>p:pic</c>: a picture, video or audio frame.</summary>
    Pic,

    /// <summary><c>p:graphicFrame</c>: a table, chart, diagram, OLE object, zoom or model.</summary>
    GraphicFrame,

    /// <summary><c>p:contentPart</c> or <c>p14:contentPart</c>: ink and other content in a part of its own.</summary>
    ContentPart,
}

/// <summary>
/// Reads one child of a shape element that a later task of chapter 09 or another chapter owns: <c>p:nvSpPr</c> and its siblings (T09.02.04),
/// <c>p:spPr</c> and <c>p:grpSpPr</c> (T09.02.05 with chapters 10 and S09.03), <c>p:style</c> (chapter 8), <c>p:txBody</c> (chapter 11) and
/// <c>p:xfrm</c> of a graphic frame (T09.02.05).
/// </summary>
/// <param name="services">The services of the shape-tree read.</param>
/// <param name="reader">The reader of the part, on the start tag of the child.</param>
/// <param name="shape">The shape that owns the child; the current frame of the recorder targets it.</param>
/// <returns>
/// <see langword="true"/> when the reader read the child, which counts as a known child of the shape for the anchors of preserved content; <see langword="false"/> to
/// have the dispatcher preserve the child verbatim, which the reader may do only before it reads anything.
/// </returns>
internal delegate bool ShapeChildReader(ShapeReadServices services, PptxPartReader reader, Shape shape);

/// <summary>Reads a whole shape element that a later chapter owns (<c>p:pic</c>, chapters 14 and 15; <c>p:contentPart</c>, chapter 15).</summary>
/// <param name="services">The services of the shape-tree read.</param>
/// <param name="reader">The reader of the part, on the start tag of the element.</param>
/// <returns>
/// The shape, with the reader inside or on the end of the element, or <see langword="null"/> to decline before reading anything, which makes the dispatcher
/// preserve the element verbatim. The factory enters the frame of the shape with <see cref="ShapeReadServices.Enter"/>.
/// </returns>
internal delegate Shape? ShapeElementFactory(ShapeReadServices services, PptxPartReader reader);

/// <summary>Resolves the relationship of a <c>p:contentPart</c> to the part it targets.</summary>
/// <param name="relationshipId">The <c>r:id</c> of the element.</param>
/// <returns>The target, or <see langword="null"/> when the relationship does not lead to a part of the package.</returns>
internal delegate PartReference? ContentPartResolver(string relationshipId);

/// <summary>
/// Tells the recorder which children of an element the model holds as known children, so that preserved payloads are anchored to the gaps between them
/// (spec 01 section 6.4). The shape-tree reader adds one entry for each child element of a container, in document order, and the recorder asks, for the
/// child it is about to keep, how many known children precede it.
/// </summary>
internal sealed class ShapeChildTracker
{
    // _prefix[i] is the number of known children among the first i children.
    private readonly List<int> _prefix = [0];

    /// <summary>Gets the number of children added.</summary>
    public int Count => _prefix.Count - 1;

    /// <summary>Records the child that was just dispatched.</summary>
    /// <param name="known"><see langword="true"/> when the model holds the child (a shape of a group, or a child that a registered reader read).</param>
    public void Add(bool known)
    {
        _prefix.Add(_prefix[^1] + (known ? 1 : 0));
    }

    /// <summary>Gives the number of known children in front of the child at <paramref name="childIndex"/>; a position beyond the children added counts all of them.</summary>
    /// <param name="childIndex">The position of the child among the child elements of the container.</param>
    /// <returns>The number of known children before it.</returns>
    public int KnownBefore(int childIndex)
    {
        if (childIndex <= 0)
        {
            return 0;
        }

        return _prefix[Math.Min(childIndex, _prefix.Count - 1)];
    }
}

/// <summary>What a registered reader of the shape-tree dispatch needs: the context of the load and the recorder and preserver of the part.</summary>
internal sealed class ShapeReadServices
{
    internal ShapeReadServices(PptxReadContext context, PreservedXmlRecorder recorder, AlternateContentPreserver? preserver)
    {
        Context = context;
        Recorder = recorder;
        Preserver = preserver;
        Unhandled = preserver is null ? recorder.UnhandledChild : preserver.UnhandledChild;
    }

    /// <summary>Gets the read context of the load.</summary>
    public PptxReadContext Context { get; }

    /// <summary>Gets the recorder of the part, which keeps what no reader takes.</summary>
    public PreservedXmlRecorder Recorder { get; }

    /// <summary>Gets the alternate-content preserver of the part, or <see langword="null"/> when blocks are not tracked.</summary>
    public AlternateContentPreserver? Preserver { get; }

    /// <summary>Gets the callback for the children that no reader takes: the preserver's, which also binds the child to its block, or the recorder's.</summary>
    public PptxUnhandledChildHandler Unhandled { get; }

    /// <summary>
    /// Makes <paramref name="node"/> the target of preserved content until the frame is disposed, and binds it to the alternate-content block the reader is
    /// in, if any. Call it on the start tag of the element that the node represents.
    /// </summary>
    /// <param name="node">The model node.</param>
    /// <param name="tracker">The tracker of the node's children, which gives the anchors of what is preserved.</param>
    /// <returns>The frame.</returns>
    public PreservedXmlRecorder.FrameScope Enter(ModelNode node, ShapeChildTracker tracker)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(tracker);
        return Preserver is null ? Recorder.Enter(node, tracker.KnownBefore) : Preserver.Enter(node, tracker.KnownBefore);
    }
}

/// <summary>
/// The readers that the shape-tree dispatch calls for the parts of a shape that other tasks own, by element (spec 09 section 5.1). Nothing is registered
/// at first: a child without a reader is preserved verbatim, a picture without a factory and a content part without a resolver become an
/// <see cref="UnknownShape"/>, and a graphic frame whose kind has no handler becomes an <see cref="UnknownGraphicFrame"/>, so a file still round-trips while the owner
/// chapters add their readers.
/// </summary>
internal sealed class ShapeTreeSeams
{
    private readonly Dictionary<(ShapeElementKind Owner, string Child), ShapeChildReader> _children = [];

    /// <summary>Initializes the seams.</summary>
    /// <param name="graphicData">The table of graphic-data handlers, or <see langword="null"/> for an empty one.</param>
    public ShapeTreeSeams(GraphicDataUriTable? graphicData = null)
    {
        GraphicData = graphicData ?? new GraphicDataUriTable();
    }

    /// <summary>Gets the table of <c>a:graphicData@uri</c> values and their handlers.</summary>
    public GraphicDataUriTable GraphicData { get; }

    /// <summary>Gets or sets the reader of <c>p:pic</c> (chapters 14 and 15), or <see langword="null"/> while none exists.</summary>
    public ShapeElementFactory? PictureFactory { get; set; }

    /// <summary>Gets or sets the reader of content parts that have their own kind, such as ink (chapter 15), or <see langword="null"/> while none exists.</summary>
    public ShapeElementFactory? ContentPartFactory { get; set; }

    /// <summary>Gets or sets the resolver of the relationship of a <c>p:contentPart</c>; without one, a content part is an <see cref="UnknownShape"/>.</summary>
    public ContentPartResolver? ContentPartResolver { get; set; }

    /// <summary>Registers the reader of a child element in the PresentationML namespace.</summary>
    /// <param name="owner">The element that holds the child.</param>
    /// <param name="childLocalName">The local name of the child, for example <c>spPr</c>.</param>
    /// <param name="reader">The reader.</param>
    /// <returns>These seams, for chaining.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A reader is registered for the child already.</exception>
    public ShapeTreeSeams RegisterChild(ShapeElementKind owner, string childLocalName, ShapeChildReader reader)
    {
        ArgumentNullException.ThrowIfNull(childLocalName);
        ArgumentNullException.ThrowIfNull(reader);
        if (!_children.TryAdd((owner, childLocalName), reader))
        {
            throw new InvalidOperationException("A reader for " + owner + "/" + childLocalName + " is registered already.");
        }

        return this;
    }

    /// <summary>Gets the reader of a child element.</summary>
    /// <param name="owner">The element that holds the child.</param>
    /// <param name="childLocalName">The local name of the child in the PresentationML namespace.</param>
    /// <param name="reader">The reader, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a reader is registered.</returns>
    public bool TryGetChild(ShapeElementKind owner, string childLocalName, [NotNullWhen(true)] out ShapeChildReader? reader)
    {
        return _children.TryGetValue((owner, childLocalName), out reader);
    }
}

/// <summary>What <see cref="ShapeTreeReader.Read"/> found besides the shapes in the tree.</summary>
internal sealed class ShapeTreeReadResult
{
    internal ShapeTreeReadResult(int shapeCount, IReadOnlyDictionary<ModelNode, ExtensionListLayout> extensionLists, IReadOnlySet<Shape>? declaredBackgroundFill = null)
    {
        ShapeCount = shapeCount;
        ExtensionLists = extensionLists;
        DeclaredBackgroundFill = declaredBackgroundFill ?? NoShapes;
    }

    /// <summary>Gets an empty set of shapes.</summary>
    internal static IReadOnlySet<Shape> NoShapes { get; } = new HashSet<Shape>(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the number of shapes read, at any depth, unknown ones included.</summary>
    public int ShapeCount { get; }

    /// <summary>
    /// Gets the order of the extensions of each node whose <c>p:extLst</c> was read (the tree, groups and shapes), compared by reference, for the writer
    /// to put back (FR-PPTX-104). The model has no slot for it.
    /// </summary>
    public IReadOnlyDictionary<ModelNode, ExtensionListLayout> ExtensionLists { get; }

    /// <summary>
    /// Gets the shapes whose <c>p:sp</c> declared <c>useBgFill</c>, compared by reference, so that the writer puts back an attribute that holds its default
    /// (<c>useBgFill="0"</c>) only where the file had it (T09.02.07). The model has no slot for it.
    /// </summary>
    public IReadOnlySet<Shape> DeclaredBackgroundFill { get; }
}

/// <summary>
/// Reads the <c>p:spTree</c> of a slide, layout, master, notes slide, notes master or handout master into a <see cref="ShapeTree"/> (spec 09 sections 3.3
/// and 5.1, SR-SHP-001, SR-SHP-002, FR-SHP-002).
/// </summary>
/// <remarks>
/// <para>
/// <b>Dispatch.</b> The reader walks the children of <c>p:spTree</c> and of every <c>p:grpSp</c> with the streaming reader of the part, in document order, and
/// creates the model class of each: <c>p:sp</c> an <see cref="AutoShape"/>, <c>p:grpSp</c> a <see cref="GroupShape"/> that holds its children, <c>p:cxnSp</c> a
/// <see cref="Connector"/>, <c>p:graphicFrame</c> the <see cref="GraphicFrame"/> that the <c>a:graphicData@uri</c> selects through the
/// <see cref="GraphicDataUriTable"/> (an <see cref="UnknownGraphicFrame"/> for a URI without a handler), <c>p:pic</c> through the picture factory,
/// <c>p:contentPart</c> and <c>p14:contentPart</c> through the content-part factory or resolver (an <see cref="UnknownContentPart"/>), and every other element,
/// including one that a later edition adds, an <see cref="UnknownShape"/> that keeps it verbatim at its z position (SR-SHP-002, FR-SHP-007). The root's
/// <c>p:nvGrpSpPr</c> and <c>p:grpSpPr</c> are kept as <see cref="ShapeTree.RootProperties"/>, and its ID as <see cref="ShapeTree.RootId"/>. A group nests at most
/// <c>MaxGroupDepth</c> levels and a tree holds at most <c>MaxShapesPerSlide</c> shapes (see Limits).
/// </para>
/// <para>
/// <b>Limits</b> (FR-SHP-300 to FR-SHP-302). A tree with more shapes than <c>MaxShapesPerSlide</c> (the <c>MaxShapesPerTree</c> of spec 09 section 8), at any depth and unknown shapes included, fails the load with the
/// limit failure of chapter 05 (PS0511), whose location names the part. A group that would nest deeper than <c>MaxGroupDepth</c> is not modeled: the element is kept verbatim, as any other element that
/// no reader takes, on the deepest modeled group at its position among that group's shapes; it counts no shape, it is written back as it was, and one <c>PS0911</c> is reported for the tree. The reader looks
/// at the cancellation token of the operation when it starts and at every 64th shape, and throws <see cref="OperationCanceledException"/>.
/// </para>
/// <para>
/// <b>Seams.</b> The parts of a shape that other tasks read are called through <see cref="ShapeTreeSeams"/>, and what no reader is registered for is kept
/// verbatim by the recorder at the anchor of the known children before it. Not yet registered: the non-visual properties (<c>p:nvSpPr</c>, <c>p:nvGrpSpPr</c> of
/// a group, <c>p:nvCxnSpPr</c>, <c>p:nvGraphicFramePr</c>), the shape properties (<c>p:spPr</c>, <c>p:grpSpPr</c> of a group), <c>p:style</c>, <c>p:txBody</c> and
/// the <c>p:xfrm</c> of a graphic frame, the picture and content-part readers and the handlers of every graphic data kind.
/// </para>
/// <para>
/// <b>Graphic frames.</b> The URI that selects the class of a frame follows its non-visual properties and transform in the file. The reader creates a staging
/// <see cref="UnknownGraphicFrame"/> for the element, reads those children into it through the seams, and, at <c>a:graphicData</c>, either keeps the element
/// verbatim in the staging frame (<see cref="UnknownGraphicFrame.SetContent"/>) or hands the staging frame to the handler of the kind, which creates its class and
/// takes the state of the staging frame over. A frame without <c>a:graphic</c> or without <c>a:graphicData</c> is dropped, as the file is invalid and PowerPoint
/// repairs it the same way. The specification leaves this order open (spec gap, reported with T09.02.03).
/// </para>
/// <para>
/// <b>Alternate content.</b> The markup-compatibility reader flattens <c>mc:AlternateContent</c>: the shape of the selected branch arrives in place, and the
/// block is recorded after it. With a preserver, each shape that the reader creates in a branch is bound to its block (<see cref="AlternateContentPreserver.Bind"/>);
/// the <see cref="AlternateContentInfo"/> of the shapes, and the check that a branch holds one shape, are made after the part is complete by
/// <see cref="AlternateContentShapeReader.Apply"/> (T09.02.06), which the page mapper calls after <see cref="AlternateContentPreserver.Complete"/>.
/// </para>
/// <para>
/// <b>Shape IDs.</b> While the tree is read, shapes keep the ID they were read with and the allocator of the tree is not touched (<see cref="ShapeTree.IsIdAssignmentDeferred"/>).
/// When the last child is read, <see cref="DuplicateIdRepair"/> settles the IDs of the whole tree at once: the first shape with an ID keeps it, the ID 0 included, a later
/// duplicate gets the next ID above the largest of the tree and the aliases of its alternate-content blocks, and each repair is reported with PS0902 (FR-SHP-270, FR-SHP-271,
/// FR-SHP-275).
/// </para>
/// <para>
/// <b>Anchors.</b> A shape is attached to its parent as soon as it is read, without moving the payloads already kept on the parent (the shapes in front of a payload
/// are the known children that its anchor counts). Only shapes are known children of a tree or a group; the header children are not. A reader of a shape's child
/// counts as known the children that a registered reader read. A reader serves one part, on one thread, and may read the trees of several slides in turn.
/// </para>
/// </remarks>
internal sealed class ShapeTreeReader
{
    private const string P14Namespace = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string NvGrpSpPr = "nvGrpSpPr";
    private const string GrpSpPr = "grpSpPr";
    private const string Graphic = "graphic";
    private const string GraphicDataName = "graphicData";
    private const string BwMode = "bwMode";
    private const string UseBgFill = "useBgFill";

    // The URI of a staging frame until its a:graphicData is read; no file has it.
    private const string PendingUri = "urn:powersharp:pending-graphic-data";

    // The number of shapes between two looks at the cancellation token.
    private const int CheckInterval = 64;

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly PreservedPayload s_pendingGraphicData = PreservedPayload.CreateXml(
        PreservedFormat.Ooxml,
        PreservedKind.Element,
        PreservedAnchor.BeforeChild(0),
        PptxNames.DrawingMl,
        GraphicDataName,
        "<a:graphicData uri=\"" + PendingUri + "\"/>",
        prefix: "a",
        namespaces: [new PreservedNamespace("a", PptxNames.DrawingMl)]);

    private static readonly Func<string, string, bool> s_noKnownAttributes = static (_, _) => false;

    private static readonly Func<string, string, bool> s_bwModeIsKnown =
        static (namespaceUri, name) => namespaceUri.Length == 0 && string.Equals(name, BwMode, StringComparison.Ordinal);

    private static readonly Func<string, string, bool> s_useBgFillIsKnown =
        static (namespaceUri, name) => namespaceUri.Length == 0 && string.Equals(name, UseBgFill, StringComparison.Ordinal);

    // Everything inside a:graphic that is not the graphic data goes in front of the first known child of the frame.
    private static readonly Func<int, int> s_beforeFirstChild = static _ => 0;

    private readonly PptxReadContext _context;
    private readonly PptxPartReader _reader;
    private readonly PreservedXmlRecorder _recorder;
    private readonly AlternateContentPreserver? _preserver;
    private readonly ShapeReadServices _services;
    private readonly ShapeTreeSeams _seams;
    private readonly Dictionary<ModelNode, ExtensionListLayout> _extensions = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Shape> _declaredBackgroundFill = new(ReferenceEqualityComparer.Instance);
    private int _shapeCount;
    private bool _depthReported;
    private CancellationCheckpoint _checkpoint;

    /// <summary>Initializes the reader of the shape trees of one part.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, which the recorder and the preserver were created over.</param>
    /// <param name="recorder">The recorder of the part.</param>
    /// <param name="preserver">The alternate-content preserver of the part, or <see langword="null"/> to leave blocks to the recorder.</param>
    /// <param name="seams">The readers that other tasks register, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="recorder"/> is <see langword="null"/>.</exception>
    public ShapeTreeReader(
        PptxReadContext context,
        PptxPartReader reader,
        PreservedXmlRecorder recorder,
        AlternateContentPreserver? preserver = null,
        ShapeTreeSeams? seams = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(recorder);
        _context = context;
        _reader = reader;
        _recorder = recorder;
        _preserver = preserver;
        _seams = seams ?? new ShapeTreeSeams();
        _services = new ShapeReadServices(context, recorder, preserver);
    }

    /// <summary>Gets the services that the registered readers receive.</summary>
    public ShapeReadServices Services => _services;

    /// <summary>Reads the <c>p:spTree</c> that the reader is on into <paramref name="tree"/>.</summary>
    /// <param name="tree">The tree of the page, which must not hold shapes yet.</param>
    /// <returns>What was found besides the shapes. The reader is on the end tag of <c>p:spTree</c>, or on its start tag when the tree is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tree"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of <c>p:spTree</c>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="tree"/> holds shapes.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The tree holds more than <c>MaxShapesPerSlide</c> shapes, or every shape ID of the tree is used.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public ShapeTreeReadResult Read(ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        if (_reader.NodeType != XmlNodeType.Element
            || !string.Equals(_reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal)
            || !string.Equals(_reader.LocalName, PptxNames.SpTree, StringComparison.Ordinal))
        {
            throw new ArgumentException("The reader must be on the start tag of p:spTree.", nameof(tree));
        }

        if (tree.Shapes.Count != 0)
        {
            throw new InvalidOperationException("The tree already holds shapes; a tree is read once.");
        }

        _shapeCount = 0;
        _depthReported = false;
        _checkpoint = _context.Scope.CreateCheckpoint(CheckInterval);
        _checkpoint.Check();
        _extensions.Clear();
        _declaredBackgroundFill.Clear();
        var tracker = new ShapeChildTracker();
        tree.IsIdAssignmentDeferred = true;
        try
        {
            using (_services.Enter(tree, tracker))
            {
                _ = _recorder.RecordUnknownAttributes(s_noKnownAttributes);
                var walk = new ContainerWalk(this, tree.Shapes, tree, ShapeElementKind.SpTree, tracker, tree);
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, tree, walk.OnChild);
            }
        }
        finally
        {
            tree.IsIdAssignmentDeferred = false;
        }

        // The IDs of the whole tree are known now: duplicates are renumbered above the largest of them (spec 09 section 6.14, T09.07.02).
        _ = DuplicateIdRepair.Run(tree, _reader);

        return new ShapeTreeReadResult(
            _shapeCount,
            new Dictionary<ModelNode, ExtensionListLayout>(_extensions, ReferenceEqualityComparer.Instance),
            _declaredBackgroundFill.Count == 0 ? null : new HashSet<Shape>(_declaredBackgroundFill, ReferenceEqualityComparer.Instance));
    }

    // ---- elements ----

    private static ShapeElementKind? Classify(string namespaceUri, string localName)
    {
        if (string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal))
        {
            return localName switch
            {
                PptxNames.Sp => ShapeElementKind.Sp,
                PptxNames.GrpSp => ShapeElementKind.GrpSp,
                PptxNames.GraphicFrame => ShapeElementKind.GraphicFrame,
                PptxNames.CxnSp => ShapeElementKind.CxnSp,
                PptxNames.Pic => ShapeElementKind.Pic,
                PptxNames.ContentPart => ShapeElementKind.ContentPart,
                _ => null,
            };
        }

        if (string.Equals(namespaceUri, P14Namespace, StringComparison.Ordinal) && string.Equals(localName, PptxNames.ContentPart, StringComparison.Ordinal))
        {
            return ShapeElementKind.ContentPart;
        }

        return null;
    }

    // Reads the child element of a tree or group that the reader is on as a shape and appends it; false when it was dropped.
    private bool ReadShape(ShapeCollection shapes, in PptxUnhandledChild child)
    {
        _checkpoint.Tick();
        ShapeElementKind? kind = Classify(child.Namespace, child.LocalName);
        if (kind == ShapeElementKind.GrpSp && IsTooDeep())
        {
            // FR-SHP-302: the group is beyond the nesting limit, so it stays in the file as it is, on the deepest modeled group, and no shape is read from it.
            ReportTooDeep();
            _services.Unhandled(in child, _reader);
            return false;
        }

        if (!TryCount())
        {
            return false;
        }

        Shape? shape = kind switch
        {
            ShapeElementKind.Sp => ReadLeaf(new AutoShape(), ShapeElementKind.Sp),
            ShapeElementKind.CxnSp => ReadLeaf(new Connector(), ShapeElementKind.CxnSp),
            ShapeElementKind.GrpSp => ReadGroup(),
            ShapeElementKind.GraphicFrame => ReadGraphicFrame(),
            ShapeElementKind.Pic => ReadPicture(),
            ShapeElementKind.ContentPart => ReadContentPart(),
            _ => ReadUnknown(),
        };

        if (shape is null)
        {
            _shapeCount--;
            return false;
        }

        shapes.AttachLastForRead(shape);
        return true;
    }

    // A group read now would nest deeper than MaxGroupDepth.
    private bool IsTooDeep()
    {
        ResourceBudget budget = _context.Scope.Budget;
        return budget.GetDepth(LimitIds.MaxGroupDepth) >= budget.Limits.MaxGroupDepth;
    }

    // PS0911 once for the tree (RR-SHP-016).
    private void ReportTooDeep()
    {
        if (_depthReported)
        {
            return;
        }

        _depthReported = true;
        _reader.Report(DiagnosticDescriptors.GroupNestingDeeperThanMaxGroupDepth, default, string.Concat("PS0911:", _reader.PartName));
    }

    private bool TryCount()
    {
        _shapeCount++;
        ResourceBudget budget = _context.Scope.Budget;
        if (_shapeCount <= budget.Limits.MaxShapesPerSlide)
        {
            return true;
        }

        if (budget.Check(LimitIds.MaxShapesPerSlide, _shapeCount, _reader.CurrentLocation()) == LimitDecision.WithinLimit)
        {
            return true;
        }

        _shapeCount--;
        return false;
    }

    // p:sp and p:cxnSp: the shape exists before its children are read, and what no registered reader takes is kept on it.
    private Shape ReadLeaf(Shape shape, ShapeElementKind kind)
    {
        shape.IsFromFile = true;
        var tracker = new ShapeChildTracker();
        using (_services.Enter(shape, tracker))
        {
            ReadAttributes(kind, shape);
            var walk = new ShapeWalk(this, kind, shape, tracker);
            _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, shape, walk.OnChild);
        }

        return shape;
    }

    private GroupShape ReadGroup()
    {
        var group = new GroupShape();
        var tracker = new ShapeChildTracker();
        using DepthScope depth = _context.Scope.Budget.EnterDepth(LimitIds.MaxGroupDepth, _reader.CurrentLocation());
        using (_services.Enter(group, tracker))
        {
            ReadAttributes(ShapeElementKind.GrpSp, group);
            var walk = new ContainerWalk(this, group.Shapes, group, ShapeElementKind.GrpSp, tracker, null);
            _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, group, walk.OnChild);
        }

        return group;
    }

    private Shape? ReadPicture()
    {
        return _seams.PictureFactory?.Invoke(_services, _reader) ?? ReadUnknown();
    }

    private Shape ReadContentPart()
    {
        if (_seams.ContentPartFactory?.Invoke(_services, _reader) is { } made)
        {
            return made;
        }

        string? relationshipId = _reader.GetAttribute("id", PptxNames.Relationships);
        PartReference? target = relationshipId is null ? null : _seams.ContentPartResolver?.Invoke(relationshipId);
        if (target is null)
        {
            return ReadUnknown();
        }

        string? bwMode = _reader.GetAttribute(BwMode);
        var part = new UnknownContentPart(target, RecordDetached());
        if (bwMode is not null)
        {
            part.SetBlackWhiteModeFromToken(bwMode);
        }

        _ = _preserver?.Bind(part);
        return part;
    }

    private UnknownShape ReadUnknown()
    {
        var shape = new UnknownShape(RecordDetached());
        _ = _preserver?.Bind(shape);
        return shape;
    }

    // Keeps the element the reader is on verbatim and gives the payload without attaching it to any node: a scratch node takes it for the recorder. The
    // attributes that markup compatibility held for the element are in its text.
    private PreservedPayload RecordDetached()
    {
        var scratch = new GroupShape();
        using (_recorder.Enter(scratch))
        {
            return _recorder.RecordElement(PreservedAnchor.BeforeChild(0));
        }
    }

    private void ReadAttributes(ShapeElementKind kind, Shape shape)
    {
        if (kind == ShapeElementKind.GraphicFrame || kind == ShapeElementKind.ContentPart)
        {
            // SR-SHP-006, SR-SHP-027: bwMode of a graphic frame or content part is the black-and-white mode of the shape.
            if (_reader.GetAttribute(BwMode) is { } token)
            {
                shape.SetBlackWhiteModeFromToken(token);
            }

            _ = _recorder.RecordUnknownAttributes(s_bwModeIsKnown);
            return;
        }

        if (kind == ShapeElementKind.Sp && shape is AutoShape autoShape)
        {
            // SR-SHP-003: useBgFill of p:sp is UseBackgroundFill.
            if (new PptxValueReader(_context, _reader).TryReadBoolean(UseBgFill, out bool useBackgroundFill))
            {
                autoShape.UseBackgroundFill = useBackgroundFill;
                _ = _declaredBackgroundFill.Add(autoShape);
            }

            _ = _recorder.RecordUnknownAttributes(s_useBgFillIsKnown);
            return;
        }

        _ = _recorder.RecordUnknownAttributes(s_noKnownAttributes);
    }

    private void ReadExtensionList(in PptxUnhandledChild child, PptxPartReader reader, ModelNode owner)
    {
        ExtensionListLayout layout = ExtensionListHandler.Default.Read(_context, reader, _recorder, child.ParentNamespace, child.ParentLocalName, owner);
        _extensions[owner] = layout;
    }

    // ---- graphic frames ----

    private GraphicFrame? ReadGraphicFrame()
    {
        var staging = new UnknownGraphicFrame(PendingUri, s_pendingGraphicData);
        var tracker = new ShapeChildTracker();
        GraphicFrame? content;
        using (_services.Enter(staging, tracker))
        {
            ReadAttributes(ShapeElementKind.GraphicFrame, staging);
            var walk = new GraphicFrameWalk(this, staging, tracker);
            _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, staging, walk.OnChild);
            content = walk.Content;
        }

        if (content is null)
        {
            return null;
        }

        if (!ReferenceEquals(content, staging))
        {
            _ = _preserver?.Bind(content);
        }

        return content;
    }

    // a:graphic: its graphicData selects the kind; anything else in it is kept in front of the frame's first known child.
    private GraphicFrame? ReadGraphic(UnknownGraphicFrame staging)
    {
        using (_recorder.Enter(staging, s_beforeFirstChild))
        {
            var walk = new GraphicWalk(this, staging);
            _ = s_noRows.ReadChildren(_context, _reader, PartKind.Unknown, staging, walk.OnChild);
            return walk.Content;
        }
    }

    private GraphicFrame ReadGraphicData(UnknownGraphicFrame staging)
    {
        string? uri = _reader.GetAttribute("uri");
        if (uri is not null && _seams.GraphicData.TryGetHandler(uri, out GraphicDataHandler? handler))
        {
            GraphicFrame? made = handler(_services, _reader, staging, uri);
            if (made is not null)
            {
                return made;
            }
        }

        staging.SetContent(uri ?? string.Empty, RecordDetached());
        return staging;
    }

    // ---- the root ----

    private void ReadRootHeader(ShapeTree tree, string localName)
    {
        PreservedPayload payload = RecordDetached();
        if (string.Equals(localName, NvGrpSpPr, StringComparison.Ordinal))
        {
            tree.SetRootNonVisualPropertiesFromFile(payload, TryReadRootId(payload));
        }
        else
        {
            tree.SetRootGroupPropertiesFromFile(payload);
        }
    }

    // The id attribute of p:cNvPr in the preserved text of p:nvGrpSpPr, or null when it has none that is a shape ID.
    private static uint? TryReadRootId(PreservedPayload payload)
    {
        if (payload.Text is not { } text)
        {
            return null;
        }

        if (RawXmlScan.TryGetFirstChildNumber(text, PptxNames.PresentationMl, "cNvPr", "id", out uint first))
        {
            return first;
        }

        var namespaces = new XmlNamespaceManager(new NameTable());
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            namespaces.AddNamespace(declaration.Prefix, declaration.NamespaceUri);
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            ConformanceLevel = ConformanceLevel.Fragment,
        };

        try
        {
            using var xml = XmlReader.Create(new StringReader(text), settings, new XmlParserContext(null, namespaces, null, XmlSpace.None));
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element
                    && string.Equals(xml.LocalName, "cNvPr", StringComparison.Ordinal)
                    && string.Equals(OoxmlNamespaces.ToTransitional(xml.NamespaceURI), PptxNames.PresentationMl, StringComparison.Ordinal))
                {
                    return uint.TryParse(xml.GetAttribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out uint id) ? id : null;
                }
            }
        }
        catch (XmlException)
        {
            // The text was read from a well-formed part, so this only happens for a fragment whose prefixes are declared in no payload namespace.
        }

        return null;
    }

    // ---- walks ----

    // The children of p:spTree and p:grpSp.
    private sealed class ContainerWalk
    {
        private readonly ShapeTreeReader _owner;
        private readonly ShapeCollection _shapes;
        private readonly ModelNode _node;
        private readonly ShapeElementKind _kind;
        private readonly ShapeChildTracker _tracker;
        private readonly ShapeTree? _root;
        private bool _nonVisualSeen;
        private bool _propertiesSeen;
        private bool _extensionsSeen;

        public ContainerWalk(ShapeTreeReader owner, ShapeCollection shapes, ModelNode node, ShapeElementKind kind, ShapeChildTracker tracker, ShapeTree? root)
        {
            _owner = owner;
            _shapes = shapes;
            _node = node;
            _kind = kind;
            _tracker = tracker;
            _root = root;
        }

        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool known = false;
            if (string.Equals(child.Namespace, PptxNames.PresentationMl, StringComparison.Ordinal) && TryReadHeader(in child, reader))
            {
                // A header child is a property of the container, not a known child that the anchors count.
            }
            else
            {
                known = _owner.ReadShape(_shapes, in child);
            }

            _tracker.Add(known);
        }

        // nvGrpSpPr, grpSpPr and extLst, once each and in the PresentationML namespace; every other element is a shape.
        private bool TryReadHeader(in PptxUnhandledChild child, PptxPartReader reader)
        {
            switch (child.LocalName)
            {
                case NvGrpSpPr when !_nonVisualSeen:
                    _nonVisualSeen = true;
                    ReadHeader(in child, reader);
                    return true;
                case GrpSpPr when !_propertiesSeen:
                    _propertiesSeen = true;
                    ReadHeader(in child, reader);
                    return true;
                case PptxNames.ExtLst when !_extensionsSeen:
                    _extensionsSeen = true;
                    _owner.ReadExtensionList(in child, reader, _node);
                    return true;
                default:
                    return false;
            }
        }

        private void ReadHeader(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (_root is not null)
            {
                _owner.ReadRootHeader(_root, child.LocalName);
            }
            else if (_node is Shape group
                && _owner._seams.TryGetChild(_kind, child.LocalName, out ShapeChildReader? read)
                && read(_owner._services, reader, group))
            {
                // Read by the registered reader.
            }
            else
            {
                _owner._services.Unhandled(in child, reader);
            }
        }
    }

    // The children of p:sp and p:cxnSp.
    private sealed class ShapeWalk
    {
        private readonly ShapeTreeReader _owner;
        private readonly ShapeElementKind _kind;
        private readonly Shape _shape;
        private readonly ShapeChildTracker _tracker;
        private bool _nonVisualSeen;

        public ShapeWalk(ShapeTreeReader owner, ShapeElementKind kind, Shape shape, ShapeChildTracker tracker)
        {
            _owner = owner;
            _kind = kind;
            _shape = shape;
            _tracker = tracker;
        }

        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            _tracker.Add(_owner.ReadShapeChild(_kind, _shape, in child, reader, ref _nonVisualSeen));
        }
    }

    // The children of p:graphicFrame.
    private sealed class GraphicFrameWalk
    {
        private readonly ShapeTreeReader _owner;
        private readonly UnknownGraphicFrame _staging;
        private readonly ShapeChildTracker _tracker;
        private bool _graphicSeen;
        private bool _nonVisualSeen;

        public GraphicFrameWalk(ShapeTreeReader owner, UnknownGraphicFrame staging, ShapeChildTracker tracker)
        {
            _owner = owner;
            _staging = staging;
            _tracker = tracker;
        }

        /// <summary>Gets the frame that the graphic data produced, or <see langword="null"/> when the element has none.</summary>
        public GraphicFrame? Content { get; private set; }

        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (!_graphicSeen
                && string.Equals(child.Namespace, PptxNames.DrawingMl, StringComparison.Ordinal)
                && string.Equals(child.LocalName, Graphic, StringComparison.Ordinal))
            {
                _graphicSeen = true;
                Content = _owner.ReadGraphic(_staging);
                _tracker.Add(true);
                return;
            }

            _tracker.Add(_owner.ReadShapeChild(ShapeElementKind.GraphicFrame, _staging, in child, reader, ref _nonVisualSeen));
        }
    }

    // The children of a:graphic.
    private sealed class GraphicWalk
    {
        private readonly ShapeTreeReader _owner;
        private readonly UnknownGraphicFrame _staging;

        public GraphicWalk(ShapeTreeReader owner, UnknownGraphicFrame staging)
        {
            _owner = owner;
            _staging = staging;
        }

        public GraphicFrame? Content { get; private set; }

        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (Content is null
                && string.Equals(child.Namespace, PptxNames.DrawingMl, StringComparison.Ordinal)
                && string.Equals(child.LocalName, GraphicDataName, StringComparison.Ordinal))
            {
                Content = _owner.ReadGraphicData(_staging);
                return;
            }

            _owner._services.Unhandled(in child, reader);
        }
    }

    // One child of a shape element: its extension list, a child that a registered reader takes (known), or one that is kept verbatim. The first non-visual properties are those of the shape; the schema has no
    // place for more of them, so others are dropped with PS2123: kept, they would stand in for the first ones on save.
    private bool ReadShapeChild(ShapeElementKind kind, Shape shape, in PptxUnhandledChild child, PptxPartReader reader, ref bool nonVisualSeen)
    {
        if (string.Equals(child.Namespace, PptxNames.PresentationMl, StringComparison.Ordinal))
        {
            if (string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
            {
                ReadExtensionList(in child, reader, shape);
                return false;
            }

            bool isNonVisual = child.LocalName is "nvSpPr" or "nvCxnSpPr" or "nvGraphicFramePr";
            if (isNonVisual && nonVisualSeen)
            {
                _reader.Report(DiagnosticDescriptors.DuplicateElementDropped, default, string.Concat("PS2123:", child.LocalName));
                _ = reader.ReadRawElement(out _);
                return false;
            }

            if (_seams.TryGetChild(kind, child.LocalName, out ShapeChildReader? read) && read(_services, reader, shape))
            {
                nonVisualSeen |= isNonVisual;
                return true;
            }
        }

        _services.Unhandled(in child, reader);
        return false;
    }
}
