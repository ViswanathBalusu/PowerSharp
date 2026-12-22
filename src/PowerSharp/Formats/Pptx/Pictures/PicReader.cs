// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Pictures;

/// <summary>What the <c>p:nvPr</c> of a <c>p:pic</c> says about the kind of the frame (FR-IMG-023).</summary>
internal enum PictureMediaKind
{
    /// <summary>No media element: the element is a picture.</summary>
    None = 0,

    /// <summary>A legacy audio element (<c>a:audioFile</c>, <c>a:wavAudioFile</c> or <c>a:audioCd</c>): an audio frame of chapter 15.</summary>
    Audio,

    /// <summary>A legacy video element (<c>a:videoFile</c> or <c>a:quickTimeFile</c>): a video frame of chapter 15.</summary>
    Video,

    /// <summary>
    /// The Office media extension (<c>p14:media</c>) without a legacy element: audio or video, which chapter 15 tells from the content type of the media part.
    /// </summary>
    Unspecified,
}

/// <summary>
/// Gives the frame class of a <c>p:pic</c> whose <c>p:nvPr</c> holds media (chapter 15, FR-IMG-023). It is called once, after the whole element was read.
/// </summary>
/// <param name="services">The services of the shape tree.</param>
/// <param name="reader">The reader of the part, which has read the element.</param>
/// <param name="staging">The picture frame that the element was read into: its fill, locks, non-visual properties and everything that was kept for the element are on it.</param>
/// <param name="kind">What the media elements say; never <see cref="PictureMediaKind.None"/>.</param>
/// <returns>
/// The frame to put in the tree, which derives from <see cref="PictureFrame"/> and takes the state of <paramref name="staging"/> over, as the handler of a graphic data kind takes over the
/// state of its staging frame; or <see langword="null"/> to keep <paramref name="staging"/> as a picture frame.
/// </returns>
internal delegate PictureFrame? PictureMediaFrameFactory(ShapeReadServices services, PptxPartReader reader, PictureFrame staging, PictureMediaKind kind);

/// <summary>
/// What <see cref="PicReader"/> kept of one <c>p:pic</c> besides the values that the model holds (spec 14 section 5.1, SR-IMG-001 to SR-IMG-005, FR-IMG-022). The writer of the picture (T14.01.04)
/// puts each part back into its element. The payloads of the element are also on <see cref="ModelNode.Preserved"/> of the frame, which owns them in the model, with anchors that count the known
/// children of <c>p:pic</c> (<c>p:nvPicPr</c>, <c>p:blipFill</c> and the <c>p:spPr</c> and <c>p:style</c> that a registered reader read); what the non-visual container kept is described by
/// <see cref="NonVisualPreservation"/> of the same frame and is not part of the list of <c>p:pic</c>.
/// </summary>
internal sealed class PicPreservation
{
    /// <summary>
    /// Gets what the picture fill cannot hold: the unknown attributes and children of <c>p:blipFill</c> and of its parts, and what <c>a:blip</c> keeps (SR-FMT-032, SR-FMT-033). The writer gives it to
    /// <c>BlipWriter</c>. <see cref="FillReadDetails.Empty"/> when the element has no <c>p:blipFill</c> or nothing was kept.
    /// </summary>
    public FillReadDetails FillDetails { get; internal set; } = FillReadDetails.Empty;

    /// <summary>
    /// Gets a value indicating whether the file had no <c>p:blipFill</c>. The fill of the frame is then the empty fill, and the writer emits <c>&lt;p:blipFill/&gt;</c> so that the output is
    /// schema-valid (SR-IMG-002); PS1423 was reported.
    /// </summary>
    public bool IsBlipFillMissing { get; internal set; }

    /// <summary>Gets the order of the extensions of the <c>p:extLst</c> of <c>p:pic</c>, or <see langword="null"/> when it had none.</summary>
    public ExtensionListLayout? Extensions { get; internal set; }

    /// <summary>Gets the media kind that <c>p:nvPr</c> declares; <see cref="PictureMediaKind.None"/> for a picture.</summary>
    public PictureMediaKind Media { get; internal set; }
}

/// <summary>
/// Reads <c>p:pic</c> into a <see cref="PictureFrame"/> (spec 14 section 5.1, SR-IMG-001 to SR-IMG-006, FR-IMG-022, FR-IMG-023, T14.01.03): the factory of <see cref="ShapeTreeSeams.PictureFactory"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Children.</b> The children are taken by name, in any order, once each: <c>p:nvPicPr</c> goes to the <see cref="NonVisualPropertiesReader"/> (the <c>p:cNvPr</c> values, <c>cNvPicPr</c> with
/// <c>preferRelativeResize</c> and <c>a:picLocks</c>, and <c>p:nvPr</c> with <c>isPhoto</c>, the placeholder and the extension lists, each keeping its own unknown content), <c>p:blipFill</c> goes to
/// <see cref="BlipReader"/> and becomes <see cref="PictureFrame.Fill"/> with its relationships resolved through the blip host of the part, <c>p:spPr</c> and <c>p:style</c> go to the readers that
/// the shape-tree seams register for them, and <c>p:extLst</c> goes through the extension table. Every other child, a repeated one and a child whose reader declines is kept verbatim at its anchor.
/// The model does not hold a transform yet: until it does, the frame extent that <see cref="PictureFrame.RelativeScale"/> divides is taken from the <c>a:ext</c> of the <c>a:xfrm</c> of a
/// <c>p:spPr</c> that no reader took, which stays verbatim on the frame.
/// </para>
/// <para>
/// <b>Missing fill.</b> A <c>p:pic</c> without <c>p:blipFill</c> keeps the empty fill of a new frame (a blip without an image) and reports PS1423 (SR-IMG-002); the writer repairs the output.
/// </para>
/// <para>
/// <b>Media.</b> When <c>p:nvPr</c> holds a legacy media element or the <c>p14:media</c> extension, the element is a chapter 15 frame (FR-IMG-023), which
/// <see cref="MediaFrameFactory"/> creates once the element was read. Without a factory, or when it declines, the frame is a <see cref="PictureFrame"/> with <see cref="PicPreservation.Media"/> set.
/// </para>
/// <para>
/// <b>Use.</b> <see cref="Register"/> sets the picture factory of the shape-tree seams; a reader serves one part, on one thread, with the blip host of that part.
/// </para>
/// </remarks>
internal sealed class PicReader
{
    private const string P = PptxNames.PresentationMl;
    private const string A = PptxNames.DrawingMl;
    private const string NvPicPr = "nvPicPr";
    private const string BlipFillName = "blipFill";
    private const string SpPr = "spPr";
    private const string Style = "style";

    /// <summary>The URI of the <c>p14:media</c> extension of <c>p:nvPr</c> ([MS-PPTX] 2.3.1).</summary>
    internal const string MediaExtensionUri = "{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}";

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly Func<string, string, bool> s_noKnownAttributes = static (_, _) => false;

    private readonly NonVisualPropertiesReader _nonVisual;
    private readonly KeptImageReadHost _blipHost;
    private readonly Dictionary<Shape, PicPreservation> _preservation = new(ReferenceEqualityComparer.Instance);
    private ShapeTreeSeams? _seams;

    /// <summary>Initializes the reader of the pictures of one part.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part's shapes; the same one is registered with the shape-tree seams.</param>
    /// <param name="blipHost">The relationships of the part and the image handles they lead to, which <c>p:blipFill</c> needs.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public PicReader(NonVisualPropertiesReader nonVisual, IBlipReadHost blipHost)
    {
        ArgumentNullException.ThrowIfNull(nonVisual);
        ArgumentNullException.ThrowIfNull(blipHost);
        _nonVisual = nonVisual;
        _blipHost = new KeptImageReadHost(blipHost);
    }

    /// <summary>Gets or sets the factory of the frame classes of chapter 15, or <see langword="null"/> while none exists.</summary>
    public PictureMediaFrameFactory? MediaFrameFactory { get; set; }

    /// <summary>Gets or sets what makes a camera-feed frame of a picture that is marked as one; it declines with <see langword="null"/>.</summary>
    public Func<PictureFrame, PictureFrame?>? CameraFeedFactory { get; set; }

    /// <summary>Sets the picture factory of the seams to this reader, and takes the seams for the readers of <c>p:spPr</c> and <c>p:style</c> that others register for <c>p:pic</c>.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A picture factory is registered already.</exception>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (seams.PictureFactory is not null)
        {
            throw new InvalidOperationException("A reader for p:pic is registered already.");
        }

        _seams = seams;
        seams.PictureFactory = Read;
    }

    /// <summary>Gets what the read of a picture kept besides its values.</summary>
    /// <param name="shape">The frame.</param>
    /// <param name="preservation">The parts, or <see langword="null"/> when the shape was not read by this reader.</param>
    /// <returns><see langword="true"/> when the frame was read by this reader.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public bool TryGetPreservation(Shape shape, [NotNullWhen(true)] out PicPreservation? preservation)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _preservation.TryGetValue(shape, out preservation);
    }

    /// <summary>Copies what was kept for a frame to another frame, in this reader or in that of another write. The images that the preserved content uses are recorded by the clone itself.</summary>
    /// <param name="from">The frame that was read.</param>
    /// <param name="to">The frame that gets the entry; nothing changes when <paramref name="from"/> has none.</param>
    /// <param name="target">The reader that gets the entry.</param>
    internal void CopyPreservation(Shape from, Shape to, PicReader target)
    {
        if (_preservation.TryGetValue(from, out PicPreservation? kept))
        {
            target._preservation[to] = kept;
        }
    }

    /// <summary>Reads the <c>p:pic</c> that the reader is on.</summary>
    /// <param name="services">The services of the shape-tree read.</param>
    /// <param name="reader">The reader, on the start tag of <c>p:pic</c>. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <returns>The frame; never <see langword="null"/>, because every <c>p:pic</c> is read, whatever it lacks.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public Shape Read(ShapeReadServices services, PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of p:pic.", nameof(reader));
        }

        DiagnosticLocation start = reader.CurrentLocation();
        var frame = new PictureFrame();
        var preservation = new PicPreservation();
        var tracker = new ShapeChildTracker();
        using (services.Enter(frame, tracker))
        {
            _ = services.Recorder.RecordUnknownAttributes(s_noKnownAttributes);
            var walk = new Walk(this, services, frame, preservation, tracker);
            _ = s_noRows.ReadChildren(services.Context, reader, PartKind.Unknown, frame, walk.OnChild);
            if (!walk.FillSeen)
            {
                // SR-IMG-002: the schema requires p:blipFill; the frame keeps its empty fill and the writer repairs the element.
                preservation.IsBlipFillMissing = true;
                string key = string.Create(CultureInfo.InvariantCulture, $"picfill:{start.Line}:{start.Column}");
                reader.Report(DiagnosticDescriptors.PictureFillRepaired, default, key);
            }
        }

        preservation.Media = GetMediaKind(frame);
        Shape result = frame;
        if (preservation.Media != PictureMediaKind.None && MediaFrameFactory?.Invoke(services, reader, frame, preservation.Media) is { } media && !ReferenceEquals(media, frame))
        {
            _nonVisual.TransferPreservation(frame, media);
            _ = services.Preserver?.Bind(media);
            result = media;
        }
        else if (preservation.Media == PictureMediaKind.None && CameraFeedFactory?.Invoke(frame) is { } camera)
        {
            _nonVisual.TransferPreservation(frame, camera);
            _ = services.Preserver?.Bind(camera);
            result = camera;
        }

        _preservation[result] = preservation;

        // The images that only the preserved content of the fill refers to are used by the frame (FR-IMG-047).
        _blipHost.RecordFor(result);
        return result;
    }

    // The legacy elements decide; without one, the Office extension says that the frame is media but not which.
    private PictureMediaKind GetMediaKind(PictureFrame frame)
    {
        if (_nonVisual.TryGetLegacyMediaElement(frame, out string? legacy))
        {
            return legacy is "videoFile" or "quickTimeFile" ? PictureMediaKind.Video : PictureMediaKind.Audio;
        }

        if (_nonVisual.TryGetPreservation(frame, out NonVisualPreservation? nonVisual))
        {
            foreach (PreservedPayload payload in nonVisual.Application)
            {
                if (payload.Kind == PreservedKind.Extension && IsMediaExtension(payload.ExtensionUri))
                {
                    return PictureMediaKind.Unspecified;
                }
            }
        }

        return PictureMediaKind.None;
    }

    private static bool IsMediaExtension(string? uri)
    {
        return uri is not null
            && string.Equals(uri.Trim('{', '}'), MediaExtensionUri.Trim('{', '}'), StringComparison.OrdinalIgnoreCase);
    }

    // The a:ext of the a:xfrm of a p:spPr that was kept as text (the model has no transform yet); null when there is none or it is not a pair of non-negative coordinates.
    private static Size2D? TryReadExtent(PreservedPayload payload)
    {
        if (payload.Text is not { } text)
        {
            return null;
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
            bool inTransform = false;
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element && xml.Depth == 1 && IsDrawingMl(xml, "xfrm"))
                {
                    inTransform = !xml.IsEmptyElement;
                }
                else if (xml.NodeType == XmlNodeType.EndElement && xml.Depth == 1)
                {
                    inTransform = false;
                }
                else if (inTransform && xml.NodeType == XmlNodeType.Element && xml.Depth == 2 && IsDrawingMl(xml, "ext"))
                {
                    return TryReadSize(xml.GetAttribute("cx"), xml.GetAttribute("cy"));
                }
            }
        }
        catch (XmlException)
        {
            // The text was read from a well-formed part, so this only happens for a fragment whose prefixes are declared in no payload namespace.
        }

        return null;
    }

    private static bool IsDrawingMl(XmlReader xml, string localName)
    {
        return string.Equals(xml.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(OoxmlNamespaces.ToTransitional(xml.NamespaceURI), A, StringComparison.Ordinal);
    }

    private static Size2D? TryReadSize(string? width, string? height)
    {
        const long MaxPositiveCoordinate = 27_273_042_316_900;
        if (long.TryParse(width, NumberStyles.None, CultureInfo.InvariantCulture, out long cx)
            && long.TryParse(height, NumberStyles.None, CultureInfo.InvariantCulture, out long cy)
            && cx <= MaxPositiveCoordinate
            && cy <= MaxPositiveCoordinate)
        {
            return new Size2D(new Length(cx), new Length(cy));
        }

        return null;
    }

    // The children of p:pic.
    private sealed class Walk
    {
        private readonly PicReader _owner;
        private readonly ShapeReadServices _services;
        private readonly PictureFrame _frame;
        private readonly PicPreservation _preservation;
        private readonly ShapeChildTracker _tracker;
        private bool _nonVisualSeen;
        private bool _propertiesSeen;
        private bool _styleSeen;
        private bool _extensionsSeen;

        public Walk(PicReader owner, ShapeReadServices services, PictureFrame frame, PicPreservation preservation, ShapeChildTracker tracker)
        {
            _owner = owner;
            _services = services;
            _frame = frame;
            _preservation = preservation;
            _tracker = tracker;
        }

        /// <summary>Gets a value indicating whether <c>p:blipFill</c> was read.</summary>
        public bool FillSeen { get; private set; }

        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            // known: the model holds the child, so the anchors of preserved content count it; handled: nothing is left for the unhandled-child callback.
            bool known = false;
            bool handled = false;
            if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
            {
                switch (child.LocalName)
                {
                    case NvPicPr when !_nonVisualSeen:
                        _nonVisualSeen = true;
                        known = _owner._nonVisual.Read(ShapeElementKind.Pic, _services, reader, _frame);
                        handled = known;
                        break;
                    case BlipFillName when !FillSeen:
                        FillSeen = true;
                        ReadFill(reader);
                        known = true;
                        handled = true;
                        break;
                    case SpPr when !_propertiesSeen:
                        _propertiesSeen = true;
                        known = ReadRegistered(in child, reader, deriveExtent: true);
                        handled = true;
                        break;
                    case Style when !_styleSeen:
                        _styleSeen = true;
                        known = ReadRegistered(in child, reader, deriveExtent: false);
                        handled = true;
                        break;
                    case PptxNames.ExtLst when !_extensionsSeen:
                        _extensionsSeen = true;
                        _preservation.Extensions = ExtensionListHandler.Default.Read(
                            _services.Context,
                            reader,
                            _services.Recorder,
                            child.ParentNamespace,
                            child.ParentLocalName,
                            _frame);
                        handled = true;
                        break;
                    default:
                        break;
                }
            }

            if (!handled)
            {
                _services.Unhandled(in child, reader);
            }

            _tracker.Add(known);
        }

        // p:blipFill through the chapter 10 mapping (SR-IMG-006); the fill of a frame is never null.
        private void ReadFill(PptxPartReader reader)
        {
            FillReadResult result = BlipReader.ReadBlipFill(_services.Context, reader, _owner._blipHost);
            if (result.Fill is PictureFill fill)
            {
                _frame.Fill = fill;
            }

            _preservation.FillDetails = result.Details;
        }

        // p:spPr and p:style belong to chapters 09 and 10: a registered reader reads them; without one, or when it declines, the element is kept verbatim.
        private bool ReadRegistered(in PptxUnhandledChild child, PptxPartReader reader, bool deriveExtent)
        {
            if (_owner._seams is { } seams && seams.TryGetChild(ShapeElementKind.Pic, child.LocalName, out ShapeChildReader? read) && read(_services, reader, _frame))
            {
                return true;
            }

            PreservedContent content = _frame.Preserved;
            int before = content.Count;
            _services.Unhandled(in child, reader);
            if (deriveExtent)
            {
                for (int i = before; i < content.Count; i++)
                {
                    if (string.Equals(content[i].LocalName, SpPr, StringComparison.Ordinal) && TryReadExtent(content[i]) is { } extent)
                    {
                        _frame.FrameExtent = extent;
                        break;
                    }
                }
            }

            return false;
        }
    }
}
