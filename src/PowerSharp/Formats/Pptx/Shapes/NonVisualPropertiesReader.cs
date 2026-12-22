// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Xml;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// What <see cref="NonVisualPropertiesReader"/> kept of the non-visual properties of one shape besides the values that the model holds (spec 09 sections 5.2 and 5.3, FR-SHP-028, FR-SHP-044,
/// SR-SHP-023, SR-SHP-036). The model has no slot for any of it; the writer of the shape (T09.02.07) puts each part back into its element.
/// </summary>
/// <remarks>
/// <para>
/// The payloads of every part are also on <see cref="ModelNode.Preserved"/> of the shape, which owns them in the model, in the order they were read, so that the inventory of preserved content
/// sees them. Their anchors count the known children of the element that held them (<c>BeforeChild(k)</c>: the children of that element that the reader took, in file order), so each
/// list is written back inside the element that it came from, and no payload may be written twice: the payloads of the lock element and of the placeholder are not part of the list of the
/// element that holds them.
/// </para>
/// <para>
/// The same holds for the <c>Extension</c> payloads of a list: they are written with the layout of their own list (<c>ExtensionListHandler.Write</c>).
/// </para>
/// </remarks>
internal sealed class NonVisualPreservation
{
    /// <summary>
    /// Gets the boolean attributes of <c>p:cNvPr</c>, <c>p:cNvSpPr</c> and <c>p:nvPr</c> that the file declared, whatever their value, so that the writer puts back one that holds its default
    /// (<c>hidden="0"</c>) only where the file had it (T09.02.07).
    /// </summary>
    public NonVisualAttributes DeclaredAttributes { get; internal set; }

    /// <summary>Gets the flags whose attributes the lock element declared, whatever their value, for the same reason.</summary>
    public ShapeLockFlags DeclaredLockAttributes { get; internal set; }

    /// <summary>Gets the attributes and children of the container element (<c>p:nvSpPr</c> and its kin) that the reader does not take.</summary>
    public ImmutableArray<PreservedPayload> Container { get; internal set; } = [];

    /// <summary>Gets the attributes of <c>p:cNvPr</c> that the reader does not take, its children other than the two hyperlinks and the extension list, and the extensions of its list.</summary>
    public ImmutableArray<PreservedPayload> CommonProperties { get; internal set; } = [];

    /// <summary>Gets the order of the extensions of the <c>a:extLst</c> of <c>p:cNvPr</c>, or <see langword="null"/> when it had none. The creation ID and the decorative flag are entries without payload.</summary>
    public ExtensionListLayout? CommonPropertiesExtensions { get; internal set; }

    /// <summary>Gets the extensions of <c>a:hlinkClick</c> as the raw XML of the file (the hyperlink value has no place for them); empty when there are none.</summary>
    public ImmutableArray<string> ClickExtensions { get; internal set; } = [];

    /// <summary>Gets the extensions of <c>a:hlinkHover</c> as the raw XML of the file; empty when there are none.</summary>
    public ImmutableArray<string> HoverExtensions { get; internal set; } = [];

    /// <summary>Gets the attributes of the kind-specific properties (<c>p:cNvSpPr</c> and its kin) that the reader does not take, their other children, and the extensions of their list.</summary>
    public ImmutableArray<PreservedPayload> ShapeProperties { get; internal set; } = [];

    /// <summary>Gets the order of the extensions of the <c>a:extLst</c> of the kind-specific properties, or <see langword="null"/> when it had none.</summary>
    public ExtensionListLayout? ShapePropertiesExtensions { get; internal set; }

    /// <summary>Gets a value indicating whether the file had the lock element of the kind, whether or not it set a flag (FR-SHP-044).</summary>
    public bool HasLockElement { get; internal set; }

    /// <summary>Gets the attributes and children of the lock element that the reader does not take, and the extensions of its list.</summary>
    public ImmutableArray<PreservedPayload> Locks { get; internal set; } = [];

    /// <summary>Gets the order of the extensions of the <c>a:extLst</c> of the lock element, or <see langword="null"/> when it had none.</summary>
    public ExtensionListLayout? LocksExtensions { get; internal set; }

    /// <summary>Gets the attributes of <c>p:nvPr</c> that the reader does not take, its children that no owner reads, and the extensions of its list.</summary>
    public ImmutableArray<PreservedPayload> Application { get; internal set; } = [];

    /// <summary>Gets the order of the extensions of the <c>p:extLst</c> of <c>p:nvPr</c>, or <see langword="null"/> when it had none.</summary>
    public ExtensionListLayout? ApplicationExtensions { get; internal set; }

    /// <summary>Gets what the read of <c>p:ph</c> kept; <see cref="PlaceholderPreservation.None"/> when the shape has no placeholder marker.</summary>
    public PlaceholderPreservation Placeholder { get; internal set; } = PlaceholderPreservation.None;

    /// <summary>Gets a value indicating whether nothing was kept, which is the case for a shape that PowerSharp created.</summary>
    public bool IsEmpty =>
        DeclaredAttributes == NonVisualAttributes.None && DeclaredLockAttributes == ShapeLockFlags.None && Container.IsEmpty && CommonProperties.IsEmpty && CommonPropertiesExtensions is null && ClickExtensions.IsEmpty && HoverExtensions.IsEmpty
        && ShapeProperties.IsEmpty && ShapePropertiesExtensions is null && !HasLockElement && Locks.IsEmpty && LocksExtensions is null
        && Application.IsEmpty && ApplicationExtensions is null && Placeholder.IsEmpty;
}

/// <summary>The boolean attributes of the non-visual properties whose presence <see cref="NonVisualPreservation.DeclaredAttributes"/> records.</summary>
[Flags]
internal enum NonVisualAttributes
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary><c>p:cNvPr@hidden</c>.</summary>
    Hidden = 1,

    /// <summary><c>p:cNvSpPr@txBox</c>.</summary>
    TextBox = 2,

    /// <summary><c>p:nvPr@isPhoto</c>.</summary>
    IsPhoto = 4,

    /// <summary><c>p:nvPr@userDrawn</c>.</summary>
    UserDrawn = 8,

    /// <summary><c>p:cNvPicPr@preferRelativeResize</c> (SR-IMG-003).</summary>
    PreferRelativeResize = 16,
}

/// <summary>
/// Reads the non-visual properties of a shape: the <c>p:nvSpPr</c>, <c>p:nvGrpSpPr</c>, <c>p:nvCxnSpPr</c>, <c>p:nvGraphicFramePr</c>, <c>p:nvPicPr</c> and <c>p14:nvContentPartPr</c> containers with
/// their <c>cNvPr</c>, kind-specific properties (<c>cNvSpPr</c> and its kin, with the lock element) and <c>nvPr</c> (spec 09 section 5.2, SR-SHP-020 to SR-SHP-026, FR-SHP-028, FR-SHP-040).
/// </summary>
/// <remarks>
/// <para>
/// <b>Values.</b> <c>cNvPr</c> maps <c>id</c>, <c>name</c>, <c>descr</c> (an absent attribute is <see langword="null"/>, an empty one is the empty text), <c>hidden</c> and <c>title</c>, the two
/// hyperlinks, and from its extension list <c>a16:creationId</c> and <c>adec:decorative</c> (an explicit <c>val="0"</c> is kept as declared). <c>cNvSpPr</c> maps <c>txBox</c>; the lock element of the
/// kind goes to <see cref="LockReader"/>; the <c>a:stCxn</c> and <c>a:endCxn</c> of <c>cNvCxnSpPr</c> map to the ends of the <see cref="Connector"/>. <c>nvPr</c> maps <c>isPhoto</c> and
/// <c>userDrawn</c>, and gives <c>p:ph</c> to <see cref="PlaceholderMapper"/>. The attribute <c>bwMode</c> is not here: it is on the shape element and on <c>p:spPr</c> (SR-SHP-027).
/// </para>
/// <para>
/// <b>Delegation.</b> The media children of <c>nvPr</c> (chapter 15) and <c>p:custDataLst</c> (chapter 07) go to <see cref="MediaReader"/> and <see cref="CustomDataReader"/> when an owner has
/// registered one; a child without a reader is kept verbatim. The hyperlinks need the relationships of the part: without a host (the constructor argument) they are kept verbatim too. The
/// extension lists of <c>nvPr</c>, of the kind-specific properties and of the lock element go through the shipped extension table, so an owner that registers a row there reads its extension.
/// </para>
/// <para>
/// <b>Preservation.</b> Unknown attributes, unknown children and unknown extensions are recorded with the recorder of the shape-tree read, at the anchors of the element that holds them, and
/// <see cref="TryGetPreservation"/> tells the writer which payloads belong to which element (see <see cref="NonVisualPreservation"/>).
/// </para>
/// <para>
/// <b>Use.</b> <see cref="Register"/> registers the four containers that the shape-tree dispatch reaches; the picture and content-part factories call <see cref="Read"/> for theirs. A reader serves
/// one part, on one thread.
/// </para>
/// </remarks>
internal sealed class NonVisualPropertiesReader
{
    private const string P = PptxNames.PresentationMl;
    private const string A = PptxNames.DrawingMl;
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Adec = "http://schemas.microsoft.com/office/drawing/2017/decorative";
    private const string CNvPr = "cNvPr";
    private const string NvPr = "nvPr";

    /// <summary>The URI of the <c>cNvPr</c> extension of <c>a16:creationId</c> ([MS-ODRAWXML] 2.25.1.2).</summary>
    internal const string CreationIdUri = "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}";

    /// <summary>The URI of the <c>cNvPr</c> extension of <c>adec:decorative</c> ([MS-ODRAWXML] 2.34).</summary>
    internal const string DecorativeUri = "{C183D7F6-B498-43B3-948B-1728B52AA6E4}";

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly ImmutableArray<PptxExtensionParent> s_commonParents = [new(P, CNvPr), new(A, CNvPr), new(P14, CNvPr)];

    private static readonly PptxExtensionRow[] s_commonRows =
    [
        new PptxExtensionRow(
            s_commonParents,
            CreationIdUri,
            "a16:creationId",
            A16,
            PptxExtensionStatus.Observed,
            "[MS-ODRAWXML] 2.25.1.2",
            [9],
            read: ReadCreationId,
            write: NonVisualPropertiesWriter.WriteCreationId,
            isPresent: NonVisualPropertiesWriter.HasCreationId),
        new PptxExtensionRow(
            s_commonParents,
            DecorativeUri,
            "adec:decorative",
            Adec,
            PptxExtensionStatus.Observed,
            "[MS-ODRAWXML] 2.34",
            [9],
            read: ReadDecorative,
            write: NonVisualPropertiesWriter.WriteDecorative,
            isPresent: NonVisualPropertiesWriter.HasDecorative),
    ];

    private static readonly Func<string, string, bool> s_isKnownCommonAttribute =
        static (namespaceUri, name) => namespaceUri.Length == 0 && name is "id" or "name" or "descr" or "hidden" or "title";

    private static readonly Func<string, string, bool> s_isKnownTextBoxAttribute =
        static (namespaceUri, name) => namespaceUri.Length == 0 && name is "txBox";

    private static readonly Func<string, string, bool> s_isKnownApplicationAttribute =
        static (namespaceUri, name) => namespaceUri.Length == 0 && name is "isPhoto" or "userDrawn";

    private static readonly Func<string, string, bool> s_isKnownPictureAttribute =
        static (namespaceUri, name) => namespaceUri.Length == 0 && name is "preferRelativeResize";

    private static readonly Func<string, string, bool> s_noKnownAttributes = static (_, _) => false;

    private readonly IHyperlinkReadHost? _hyperlinks;
    private readonly Dictionary<Shape, NonVisualPreservation> _preservation = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, string> _legacyMedia = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the reader of the non-visual properties of the shapes of one part.</summary>
    /// <param name="hyperlinks">
    /// The relationships of the part and what they lead to, which the hyperlinks of <c>p:cNvPr</c> need; <see langword="null"/> to keep the hyperlinks verbatim (they are then not the
    /// <see cref="Shape.ClickAction"/> and <see cref="Shape.HoverAction"/> of the shape).
    /// </param>
    public NonVisualPropertiesReader(IHyperlinkReadHost? hyperlinks = null)
    {
        _hyperlinks = hyperlinks;
    }

    /// <summary>
    /// Gets the handler over the extension table of <c>p:cNvPr</c>: the two rows that chapter 09 reads (the creation ID and the decorative flag), whose read delegates set the shape. The writer
    /// of the shape reads the layout of the list back through the same handler.
    /// </summary>
    internal static ExtensionListHandler CommonPropertiesExtensionHandler { get; } = new(new PptxExtensionTable(s_commonRows));

    /// <summary>Gets or sets the reader of the media children of <c>nvPr</c> (<c>a:audioCd</c>, <c>a:wavAudioFile</c>, <c>a:audioFile</c>, <c>a:videoFile</c>, <c>a:quickTimeFile</c>), which chapter 15 owns.</summary>
    public ShapeChildReader? MediaReader { get; set; }

    /// <summary>Gets or sets the reader of <c>p:custDataLst</c>, which chapter 07 owns.</summary>
    public ShapeChildReader? CustomDataReader { get; set; }

    /// <summary>Registers the readers of <c>p:nvSpPr</c>, <c>p:nvGrpSpPr</c> of a group, <c>p:nvCxnSpPr</c> and <c>p:nvGraphicFramePr</c>.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A reader is registered for one of the containers already.</exception>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        _ = seams
            .RegisterChild(ShapeElementKind.Sp, "nvSpPr", CreateSeamReader(ShapeElementKind.Sp))
            .RegisterChild(ShapeElementKind.GrpSp, "nvGrpSpPr", CreateSeamReader(ShapeElementKind.GrpSp))
            .RegisterChild(ShapeElementKind.CxnSp, "nvCxnSpPr", CreateSeamReader(ShapeElementKind.CxnSp))
            .RegisterChild(ShapeElementKind.GraphicFrame, "nvGraphicFramePr", CreateSeamReader(ShapeElementKind.GraphicFrame));
    }

    /// <summary>Gets what the read of a shape kept of its non-visual properties.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="preservation">The parts, or <see langword="null"/> when the shape had nothing to keep or was not read by this reader.</param>
    /// <returns><see langword="true"/> when there is something to keep.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public bool TryGetPreservation(Shape shape, [NotNullWhen(true)] out NonVisualPreservation? preservation)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _preservation.TryGetValue(shape, out preservation);
    }

    /// <summary>
    /// Hands what was kept for one shape to another one: the graphic-data handler that creates the class of a frame takes the state of the staging frame over, and the preservation of its
    /// non-visual properties with it.
    /// </summary>
    /// <param name="from">The shape that was read.</param>
    /// <param name="to">The shape that takes its place.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void TransferPreservation(Shape from, Shape to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (_preservation.Remove(from, out NonVisualPreservation? kept))
        {
            _preservation[to] = kept;
        }

        if (_legacyMedia.Remove(from, out string? media))
        {
            _legacyMedia[to] = media;
        }
    }

    /// <summary>Copies what was kept for a shape to another shape, in this reader or in that of another write; the shapes hold the same payloads.</summary>
    /// <param name="from">The shape that has the entry.</param>
    /// <param name="to">The shape that gets it; nothing changes when <paramref name="from"/> has none.</param>
    /// <param name="target">The reader that gets the entry.</param>
    internal void CopyPreservation(Shape from, Shape to, NonVisualPropertiesReader target)
    {
        if (_preservation.TryGetValue(from, out NonVisualPreservation? kept))
        {
            target._preservation[to] = kept;
        }

        if (_legacyMedia.TryGetValue(from, out string? media))
        {
            target._legacyMedia[to] = media;
        }
    }

    /// <summary>
    /// Gets the local name of the first legacy media element that <c>p:nvPr</c> of a shape held (<c>a:audioCd</c>, <c>a:wavAudioFile</c>, <c>a:audioFile</c>, <c>a:videoFile</c> or <c>a:quickTimeFile</c>), whether an
    /// owner registered a media reader for it or it was kept verbatim. The picture reader uses it to tell a media frame from a picture (FR-IMG-023).
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <param name="localName">The local name of the element, or <see langword="null"/> when <c>p:nvPr</c> had none.</param>
    /// <returns><see langword="true"/> when the shape had a legacy media element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public bool TryGetLegacyMediaElement(Shape shape, [NotNullWhen(true)] out string? localName)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _legacyMedia.TryGetValue(shape, out localName);
    }

    /// <summary>Reads the non-visual container of a shape element.</summary>
    /// <param name="kind">The kind of the shape element that holds the container.</param>
    /// <param name="services">The services of the shape-tree read.</param>
    /// <param name="reader">The reader, on the start tag of the container (<c>p:nvSpPr</c> and its kin; <c>p14:nvContentPartPr</c> for a content part). On return it is on the end tag of the container, or on its start tag when it is empty.</param>
    /// <param name="shape">The shape; the current frame of the recorder targets it.</param>
    /// <returns><see langword="true"/> when the container was read; <see langword="false"/>, before anything was read, for a kind without one (<see cref="ShapeElementKind.SpTree"/>).</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public bool Read(ShapeElementKind kind, ShapeReadServices services, PptxPartReader reader, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        string? propertiesName = GetShapePropertiesName(kind);
        if (propertiesName is null)
        {
            return false;
        }

        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of the non-visual container.", nameof(reader));
        }

        var read = new ContainerRead(this, kind, services, reader, shape, propertiesName);
        read.Read();
        if (!read.Preservation.IsEmpty)
        {
            _preservation[shape] = read.Preservation;
        }

        if (read.LegacyMediaElement is { } legacyMedia)
        {
            _legacyMedia[shape] = legacyMedia;
        }

        return true;
    }

    /// <summary>Gets the payloads that the content of a node gained since it held <paramref name="before"/> of them.</summary>
    /// <param name="content">The preserved content of the node.</param>
    /// <param name="before">The count before.</param>
    /// <returns>The payloads from index <paramref name="before"/> on.</returns>
    internal static ImmutableArray<PreservedPayload> PayloadsSince(PreservedContent content, int before)
    {
        if (content.Count <= before)
        {
            return [];
        }

        ImmutableArray<PreservedPayload>.Builder builder = ImmutableArray.CreateBuilder<PreservedPayload>(content.Count - before);
        for (int i = before; i < content.Count; i++)
        {
            builder.Add(content[i]);
        }

        return builder.MoveToImmutable();
    }

    private static string? GetShapePropertiesName(ShapeElementKind kind)
    {
        return kind switch
        {
            ShapeElementKind.Sp => "cNvSpPr",
            ShapeElementKind.GrpSp => "cNvGrpSpPr",
            ShapeElementKind.CxnSp => "cNvCxnSpPr",
            ShapeElementKind.GraphicFrame => "cNvGraphicFramePr",
            ShapeElementKind.Pic => "cNvPicPr",
            ShapeElementKind.ContentPart => "cNvContentPartPr",
            _ => null,
        };
    }

    private ShapeChildReader CreateSeamReader(ShapeElementKind kind)
    {
        return (services, reader, shape) => Read(kind, services, reader, shape);
    }

    // XML text cannot hold U+0000, which an _x0000_ escape of the file decodes to; the model rejects it, so a damaged attribute reads with the replacement character.
    private static string Sanitize(string value)
    {
        return value.Contains('\0', StringComparison.Ordinal) ? value.Replace('\0', '\uFFFD') : value;
    }

    // ---- the extensions of p:cNvPr ----

    // Moves the reader inside the extension that it is on to its first child element with the given name; false when it has none.
    private static bool MoveToExtensionChild(PptxPartReader reader, string namespaceUri, string localName)
    {
        if (reader.NodeType != XmlNodeType.Element || reader.IsEmptyElement)
        {
            return false;
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return false;
            }

            if (reader.NodeType == XmlNodeType.Element
                && reader.Depth == depth + 1
                && string.Equals(reader.NamespaceURI, namespaceUri, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, localName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // a16:creationId@id of the extension (SR-SHP-021).
    private static void ReadCreationId(PptxReadContext context, PptxPartReader reader, object owner)
    {
        if (owner is Shape shape && MoveToExtensionChild(reader, A16, "creationId")
            && new PptxValueReader(context, reader).TryReadGuid("id", out Guid id, required: true))
        {
            shape.CreationId = id;
        }
    }

    // adec:decorative@val of the extension (SR-SHP-022): the value as declared, so that an explicit val="0" is kept. A missing val is false, the default of the attribute.
    private static void ReadDecorative(PptxReadContext context, PptxPartReader reader, object owner)
    {
        if (owner is Shape shape && MoveToExtensionChild(reader, Adec, "decorative"))
        {
            _ = new PptxValueReader(context, reader).TryReadBoolean("val", out bool decorative);
            shape.DeclaredDecorative = decorative;
        }
    }

    // ---- ranges ----

    // The payloads that a section added to the content of the shape, without those of the sections nested in it.
    private sealed class PayloadRanges
    {
        private readonly PreservedContent _content;
        private readonly int _start;
        private readonly List<(int Start, int End)> _children = [];

        public PayloadRanges(PreservedContent content)
        {
            _content = content;
            _start = content.Count;
        }

        public void AddChild(int start, int end)
        {
            if (end > start)
            {
                _children.Add((start, end));
            }
        }

        public ImmutableArray<PreservedPayload> Own()
        {
            ImmutableArray<PreservedPayload>.Builder builder = ImmutableArray.CreateBuilder<PreservedPayload>();
            int next = 0;
            for (int i = _start; i < _content.Count; i++)
            {
                while (next < _children.Count && _children[next].End <= i)
                {
                    next++;
                }

                if (next < _children.Count && i >= _children[next].Start)
                {
                    continue;
                }

                builder.Add(_content[i]);
            }

            return builder.ToImmutable();
        }
    }

    // ---- the container ----

    // The state of the read of one container: its children are the common properties, the kind-specific properties and the application properties, each in a frame of its own.
    private sealed class ContainerRead
    {
        private readonly NonVisualPropertiesReader _owner;
        private readonly ShapeElementKind _kind;
        private readonly ShapeReadServices _services;
        private readonly PptxPartReader _reader;
        private readonly Shape _shape;
        private readonly string _propertiesName;
        private readonly string _containerNamespace;
        private readonly PptxValueReader _values;
        private readonly PreservedContent _content;
        private readonly PayloadRanges _ranges;
        private readonly ShapeChildTracker _tracker = new();
        private bool _commonSeen;
        private bool _propertiesSeen;
        private bool _applicationSeen;

        public ContainerRead(NonVisualPropertiesReader owner, ShapeElementKind kind, ShapeReadServices services, PptxPartReader reader, Shape shape, string propertiesName)
        {
            _owner = owner;
            _kind = kind;
            _services = services;
            _reader = reader;
            _shape = shape;
            _propertiesName = propertiesName;
            _containerNamespace = reader.NamespaceURI;
            _values = new PptxValueReader(services.Context, reader);
            _content = shape.Preserved;
            _ranges = new PayloadRanges(_content);
        }

        public NonVisualPreservation Preservation { get; } = new();

        /// <summary>Gets the local name of the first legacy media element of <c>p:nvPr</c>, or <see langword="null"/>.</summary>
        public string? LegacyMediaElement { get; private set; }

        private PreservedXmlRecorder Recorder => _services.Recorder;

        public void Read()
        {
            using (Recorder.Enter(_shape, _tracker.KnownBefore))
            {
                _ = Recorder.RecordUnknownAttributes(s_noKnownAttributes);
                _ = s_noRows.ReadChildren(_services.Context, _reader, PartKind.Unknown, _shape, OnChild);
            }

            Preservation.Container = _ranges.Own();
        }

        private void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool known = false;
            if (string.Equals(child.Namespace, _containerNamespace, StringComparison.Ordinal))
            {
                int start = _content.Count;
                if (!_commonSeen && string.Equals(child.LocalName, CNvPr, StringComparison.Ordinal))
                {
                    _commonSeen = true;
                    known = true;
                    ReadCommonProperties();
                }
                else if (!_propertiesSeen && string.Equals(child.LocalName, _propertiesName, StringComparison.Ordinal))
                {
                    _propertiesSeen = true;
                    known = true;
                    ReadShapeProperties();
                }
                else if (!_applicationSeen && string.Equals(child.LocalName, NvPr, StringComparison.Ordinal))
                {
                    _applicationSeen = true;
                    known = true;
                    ReadApplicationProperties();
                }

                _ranges.AddChild(start, _content.Count);
            }

            if (!known)
            {
                _services.Unhandled(in child, reader);
            }

            _tracker.Add(known);
        }

        // ---- p:cNvPr ----

        private void ReadCommonProperties()
        {
            var ranges = new PayloadRanges(_content);
            var tracker = new ShapeChildTracker();
            string elementNamespace = _reader.NamespaceURI;
            ReadCommonAttributes();

            bool clickSeen = false;
            bool hoverSeen = false;
            bool extensionsSeen = false;
            using (Recorder.Enter(_shape, tracker.KnownBefore))
            {
                _ = Recorder.RecordUnknownAttributes(s_isKnownCommonAttribute);
                _ = s_noRows.ReadChildren(
                    _services.Context,
                    _reader,
                    PartKind.Unknown,
                    _shape,
                    (in PptxUnhandledChild child, PptxPartReader childReader) =>
                    {
                        bool known = false;
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            if (!clickSeen && _owner._hyperlinks is { } clickHost && string.Equals(child.LocalName, "hlinkClick", StringComparison.Ordinal))
                            {
                                clickSeen = true;
                                known = true;
                                HyperlinkRead link = HyperlinkMapper.Read(_services.Context, childReader, _values, clickHost);
                                _shape.ClickAction = link.Link;
                                Preservation.ClickExtensions = link.Extensions.IsDefault ? [] : link.Extensions;
                            }
                            else if (!hoverSeen && _owner._hyperlinks is { } hoverHost && string.Equals(child.LocalName, "hlinkHover", StringComparison.Ordinal))
                            {
                                hoverSeen = true;
                                known = true;
                                HyperlinkRead link = HyperlinkMapper.Read(_services.Context, childReader, _values, hoverHost);
                                _shape.HoverAction = link.Link;
                                Preservation.HoverExtensions = link.Extensions.IsDefault ? [] : link.Extensions;
                            }
                            else if (!extensionsSeen && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                            {
                                extensionsSeen = true;
                                known = true;
                                Preservation.CommonPropertiesExtensions = CommonPropertiesExtensionHandler.Read(
                                    _services.Context,
                                    childReader,
                                    Recorder,
                                    elementNamespace,
                                    CNvPr,
                                    _shape);
                            }
                        }

                        if (!known)
                        {
                            _services.Unhandled(in child, childReader);
                        }

                        tracker.Add(known);
                    });
            }

            Preservation.CommonProperties = ranges.Own();
        }

        private void ReadCommonAttributes()
        {
            if (_values.TryReadInteger("id", 0, uint.MaxValue, out long id, required: true))
            {
                _shape.SetIdFromFile((uint)id);
            }

            if (_values.TryReadString("name", out string? name, required: true))
            {
                _shape.Name = Sanitize(name);
            }

            if (_values.TryReadString("descr", out string? description))
            {
                _shape.AltText = Sanitize(description);
            }

            if (_values.TryReadString("title", out string? title))
            {
                _shape.AltTextTitle = Sanitize(title);
            }

            if (_values.TryReadBoolean("hidden", out bool hidden))
            {
                _shape.IsHidden = hidden;
                Preservation.DeclaredAttributes |= NonVisualAttributes.Hidden;
            }
        }

        // ---- p:cNvSpPr and its kin ----

        private void ReadShapeProperties()
        {
            var ranges = new PayloadRanges(_content);
            var tracker = new ShapeChildTracker();
            string elementNamespace = _reader.NamespaceURI;
            string elementName = _reader.LocalName;
            Func<string, string, bool> isKnown = s_noKnownAttributes;
            if (_kind == ShapeElementKind.Sp)
            {
                isKnown = s_isKnownTextBoxAttribute;
                if (_shape is AutoShape autoShape && _values.TryReadBoolean("txBox", out bool isTextBox))
                {
                    autoShape.IsTextBox = isTextBox;
                    Preservation.DeclaredAttributes |= NonVisualAttributes.TextBox;
                }
            }
            else if (_kind == ShapeElementKind.Pic)
            {
                // SR-IMG-003: preferRelativeResize of p:cNvPicPr is the picture's PreferRelativeResize; an explicit true (the default) is remembered for the writer.
                isKnown = s_isKnownPictureAttribute;
                if (_shape is PictureFrame picture && _values.TryReadBoolean("preferRelativeResize", out bool preferRelativeResize))
                {
                    picture.PreferRelativeResize = preferRelativeResize;
                    Preservation.DeclaredAttributes |= NonVisualAttributes.PreferRelativeResize;
                }
            }

            bool lockSeen = false;
            bool extensionsSeen = false;
            bool startSeen = false;
            bool endSeen = false;
            ConnectionEnd? start = null;
            ConnectionEnd? end = null;
            using (Recorder.Enter(_shape, tracker.KnownBefore))
            {
                _ = Recorder.RecordUnknownAttributes(isKnown);
                _ = s_noRows.ReadChildren(
                    _services.Context,
                    _reader,
                    PartKind.Unknown,
                    _shape,
                    (in PptxUnhandledChild child, PptxPartReader childReader) =>
                    {
                        bool known = false;
                        if (!lockSeen && LockReader.IsLockElement(_kind, child.Namespace, child.LocalName))
                        {
                            lockSeen = true;
                            known = true;
                            int before = _content.Count;
                            LockRead locks = LockReader.Read(_services, childReader, _kind, _shape);
                            ranges.AddChild(before, _content.Count);
                            Preservation.HasLockElement = true;
                            Preservation.DeclaredLockAttributes = locks.Declared;
                            Preservation.Locks = locks.Preserved;
                            Preservation.LocksExtensions = locks.Extensions;
                        }
                        else if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            if (!extensionsSeen && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                            {
                                extensionsSeen = true;
                                known = true;
                                Preservation.ShapePropertiesExtensions = ExtensionListHandler.Default.Read(
                                    _services.Context,
                                    childReader,
                                    Recorder,
                                    elementNamespace,
                                    elementName,
                                    _shape);
                            }
                            else if (!startSeen && _kind == ShapeElementKind.CxnSp && string.Equals(child.LocalName, "stCxn", StringComparison.Ordinal))
                            {
                                startSeen = true;
                                known = true;
                                start = ReadConnection();
                            }
                            else if (!endSeen && _kind == ShapeElementKind.CxnSp && string.Equals(child.LocalName, "endCxn", StringComparison.Ordinal))
                            {
                                endSeen = true;
                                known = true;
                                end = ReadConnection();
                            }
                        }

                        if (!known)
                        {
                            _services.Unhandled(in child, childReader);
                        }

                        tracker.Add(known);
                    });
            }

            if (_shape is Connector connector && (start is not null || end is not null))
            {
                connector.SetEndsAsRead(start, end);
            }

            Preservation.ShapeProperties = ranges.Own();
        }

        // a:stCxn or a:endCxn (CT_Connection): the shape ID and the index of the connection site. An end without a readable ID is not an end; a missing or unreadable index is 0.
        private ConnectionEnd? ReadConnection()
        {
            if (!_values.TryReadInteger("id", 0, uint.MaxValue, out long id, required: true))
            {
                return null;
            }

            _ = _values.TryReadInteger("idx", 0, int.MaxValue, out long index, required: true);
            return new ConnectionEnd((uint)id, (int)index);
        }

        // ---- p:nvPr ----

        private void ReadApplicationProperties()
        {
            var ranges = new PayloadRanges(_content);
            var tracker = new ShapeChildTracker();
            string elementNamespace = _reader.NamespaceURI;
            if (_values.TryReadBoolean("isPhoto", out bool isPhoto))
            {
                _shape.IsPhoto = isPhoto;
                Preservation.DeclaredAttributes |= NonVisualAttributes.IsPhoto;
            }

            if (_values.TryReadBoolean("userDrawn", out bool isUserDrawn))
            {
                _shape.IsUserDrawn = isUserDrawn;
                Preservation.DeclaredAttributes |= NonVisualAttributes.UserDrawn;
            }

            bool placeholderSeen = false;
            bool mediaSeen = false;
            bool customDataSeen = false;
            bool extensionsSeen = false;
            using (Recorder.Enter(_shape, tracker.KnownBefore))
            {
                _ = Recorder.RecordUnknownAttributes(s_isKnownApplicationAttribute);
                _ = s_noRows.ReadChildren(
                    _services.Context,
                    _reader,
                    PartKind.Unknown,
                    _shape,
                    (in PptxUnhandledChild child, PptxPartReader childReader) =>
                    {
                        bool known = false;
                        if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
                        {
                            if (!placeholderSeen && string.Equals(child.LocalName, "ph", StringComparison.Ordinal))
                            {
                                placeholderSeen = true;
                                known = true;
                                int before = _content.Count;
                                _shape.Placeholder = PlaceholderMapper.Read(_services.Context, childReader, Recorder, out PlaceholderPreservation placeholder);
                                ranges.AddChild(before, _content.Count);
                                Preservation.Placeholder = placeholder;
                            }
                            else if (!customDataSeen && string.Equals(child.LocalName, PptxNames.CustDataLst, StringComparison.Ordinal)
                                && _owner.CustomDataReader is { } customData)
                            {
                                customDataSeen = true;
                                known = customData(_services, childReader, _shape);
                            }
                            else if (!extensionsSeen && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                            {
                                extensionsSeen = true;
                                known = true;
                                Preservation.ApplicationExtensions = ExtensionListHandler.Default.Read(
                                    _services.Context,
                                    childReader,
                                    Recorder,
                                    elementNamespace,
                                    NvPr,
                                    _shape);
                            }
                        }
                        else if (!mediaSeen && string.Equals(child.Namespace, A, StringComparison.Ordinal) && IsMediaElement(child.LocalName))
                        {
                            mediaSeen = true;
                            LegacyMediaElement = child.LocalName;
                            if (_owner.MediaReader is { } media)
                            {
                                known = media(_services, childReader, _shape);
                            }
                        }

                        if (!known)
                        {
                            _services.Unhandled(in child, childReader);
                        }

                        tracker.Add(known);
                    });
            }

            Preservation.Application = ranges.Own();
        }

        private static bool IsMediaElement(string localName)
        {
            return localName is "audioCd" or "wavAudioFile" or "audioFile" or "videoFile" or "quickTimeFile";
        }
    }
}
