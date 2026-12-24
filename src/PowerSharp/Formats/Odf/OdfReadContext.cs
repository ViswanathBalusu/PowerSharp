// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Animation;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Objects;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf;

/// <summary>What the readers of masters, pages and shapes share for one document: the presentation that is built, the styles and the options.</summary>
internal sealed class OdfReadContext
{
    /// <summary>Initializes the context.</summary>
    /// <param name="presentation">The presentation that the readers fill.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="index">The styles of both parts, read before (FR-ODP-050).</param>
    /// <param name="options">The load options, or <see langword="null"/> for the defaults.</param>
    /// <param name="generator">The producer of the document, for the rules that depend on it, or <see langword="null"/> when it is unknown.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/>, <paramref name="scope"/> or <paramref name="index"/> is <see langword="null"/>.</exception>
    public OdfReadContext(Presentation presentation, OperationScope scope, OdfStyleIndex index, OdpLoadOptions? options = null, OdfGenerator? generator = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(index);
        Presentation = presentation;
        Scope = scope;
        Index = index;
        Options = options ?? new OdpLoadOptions();
        Generator = generator ?? OdfGenerator.Unknown;
        Losses = new OdfLoadReportBuilder(scope, Options.ReportConversion);
        Limits = OdpLimits.From(scope.Limits);
        Resolver = new OdfStyleResolver(index, scope, Limits);
        ShapeStyles = new ShapeStyleEmitter(Resolver, index);
        TextStyles = new TextStyleEmitter(Resolver, index);
        Gradients = new OdfGradientMapper();
        Markers = [];
        CellStyles = new OdfCellStyleMapper(this);
        TableTemplates = new TableTemplateMapper(this, CellStyles);
    }

    /// <summary>Gets the presentation that the readers fill.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the operation scope.</summary>
    public OperationScope Scope { get; }

    /// <summary>Gets the index of the styles.</summary>
    public OdfStyleIndex Index { get; }

    /// <summary>Gets the load options.</summary>
    public OdpLoadOptions Options { get; }

    /// <summary>
    /// Gets what is asked before the data of an embedded object is kept: <see langword="true"/> leaves it out, and the frame shows its replacement picture
    /// (<see cref="LoadOptions.DropEmbeddedBinaries"/>). <see langword="null"/> keeps every object.
    /// </summary>
    public Func<bool>? DropsObject { get; init; }

    /// <summary>Gets where the readers report what they approximate, for the load report.</summary>
    public OdfLoadReportBuilder Losses { get; init; }

    /// <summary>Gets the producer of the document.</summary>
    public OdfGenerator Generator { get; }

    /// <summary>Gets the ODP limits of the operation.</summary>
    public OdpLimits Limits { get; }

    /// <summary>Gets the resolver of style chains.</summary>
    public OdfStyleResolver Resolver { get; }

    /// <summary>Gets the emitter of shape properties.</summary>
    public ShapeStyleEmitter ShapeStyles { get; }

    /// <summary>Gets the emitter of paragraph and text properties.</summary>
    public TextStyleEmitter TextStyles { get; }

    /// <summary>Gets the mapper of gradients, which remembers the fills it made.</summary>
    public OdfGradientMapper Gradients { get; }

    /// <summary>Gets the mapper of the styles of table cells.</summary>
    public OdfCellStyleMapper CellStyles { get; }

    /// <summary>Gets the mapper of table templates, which makes one table style for each.</summary>
    public TableTemplateMapper TableTemplates { get; }

    /// <summary>Gets the line markers recognized so far, by their resource.</summary>
    public Dictionary<OdfStyleResource, OdfMarkerShape> Markers { get; }

    /// <summary>
    /// Gets or sets what gives the picture of an <c>xlink:href</c> inside the package, or <see langword="null"/> for a reference that names nothing. A
    /// document without a package (a test, a fragment) leaves it unset, and every reference is then unresolved (PS2306).
    /// </summary>
    public Func<string, ImageReference?>? ImageLookup { get; set; }

    /// <summary>Gets or sets what finds the sound of an <c>xlink:href</c>, or <see langword="null"/> when sounds are not available.</summary>
    public Func<string, HyperlinkSound?>? SoundLookup { get; set; }

    /// <summary>
    /// Gets or sets what reads the content of a frame that is an object, an OLE object, a medium or a table: it returns the detached shape and leaves the
    /// reader on the node after the element, or returns <see langword="null"/> without moving the reader. The frame then shows its replacement image and
    /// keeps the element.
    /// </summary>
    public Func<XmlReader, OdfPageContext, OdfShapeAttributes, Shape?>? FrameContentReader { get; set; } = OdfObjectReader.ReadContent;

    /// <summary>Gets or sets the files of the document; <see cref="OdfImageReader.Attach"/> sets it. Without them a page has no images, media or objects.</summary>
    public OdfDocumentContent? Content { get; set; }

    /// <summary>Gets or sets the reader of the images of <see cref="Content"/>.</summary>
    public OdfImageReader? Images { get; set; }

    /// <summary>Gets the playback of the media frames read so far, which goes into the timing of their slides once that is complete.</summary>
    public List<(MediaFrame Frame, MediaPlayback Playback)> Playbacks { get; } = [];

    /// <summary>
    /// Writes the playback of the media frames into the timing of their slides. Call it once, after the animations of all slides are read: what an animation
    /// says about the start of a medium stays; a medium that no animation starts is started by a click on it.
    /// </summary>
    public void ApplyPlayback()
    {
        foreach ((MediaFrame frame, MediaPlayback playback) in Playbacks)
        {
            // A layout or master has no show of its own.
            if (frame.FindAncestor<SlideBase>() is Slide slide)
            {
                // A frame that nothing starts has the default start, and so has one that a click of the slide starts.
                bool started = frame.Playback.Start != MediaPlayback.Default.Start
                    || slide.Timing?.MainSequence.GetEffects(frame).Any(static effect => effect.Node.Timing.PresetClass == EffectClass.MediaCall) == true;
                frame.Playback = playback with { Start = started ? MediaStart.Custom : MediaStart.WhenClicked };
            }
        }

        Playbacks.Clear();
    }
}

/// <summary>What the readers share for one part of a document: preservation, style names, fields and text (one instance for <c>styles.xml</c>, one for <c>content.xml</c>).</summary>
internal sealed class OdfPartContext
{
    private readonly OdfTextFormatter _formatter;
    private readonly OdfTextReader _text;

    /// <summary>Initializes the context of a part.</summary>
    /// <param name="document">The context of the document.</param>
    /// <param name="source">The part: automatic style names are scoped to it.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public OdfPartContext(OdfReadContext document, OdfStyleSource source, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        Document = document;
        Source = source;
        PartName = partName;
        Capture = new OdfPreservationCapture(document.Scope, document.Options, partName);
        Names = new StyleNameMemory(document.Scope, partName);
        ShapeIds = new OdfIdTable<Shape>(document.Scope);
        ParagraphIds = new OdfIdTable<Paragraph>(document.Scope);
        _formatter = new OdfTextFormatter(document);
        Fields = new OdfFieldMapper(document.Scope, Capture, Names, document.Index, source, partName, _formatter, losses: document.Losses) { UsesMarkers = document.Options.UseRoundTripMarkers };
        _text = new OdfTextReader(document.Scope, source, Capture, Names, partName, new OdfTextComposition(_formatter, Fields, InlineImages), document.Losses) { ParagraphIds = ParagraphIds };
    }

    /// <summary>Gets the converter of the images in texts.</summary>
    public InlineImageConverter InlineImages { get; } = new();

    /// <summary>Gets the context of the document.</summary>
    public OdfReadContext Document { get; }

    /// <summary>Gets the operation scope.</summary>
    public OperationScope Scope => Document.Scope;

    /// <summary>Gets the part.</summary>
    public OdfStyleSource Source { get; }

    /// <summary>Gets the part name, or <see langword="null"/>.</summary>
    public string? PartName { get; }

    /// <summary>Gets the preservation of the part.</summary>
    public OdfPreservationCapture Capture { get; }

    /// <summary>Gets the memory of the style names of the part.</summary>
    public StyleNameMemory Names { get; }

    /// <summary>Gets the shapes of the part by <c>xml:id</c> and <c>draw:id</c> (FR-ODP-035).</summary>
    public OdfIdTable<Shape> ShapeIds { get; }

    /// <summary>Gets the paragraphs of the part by <c>xml:id</c> or <c>text:id</c>, the targets of animations by paragraph (FR-ODP-295).</summary>
    public OdfIdTable<Paragraph> ParagraphIds { get; }

    /// <summary>Gets the mapper of fields, links and header and footer declarations.</summary>
    public OdfFieldMapper Fields { get; }

    /// <summary>Gets where the reader is, for diagnostics.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The location, or <see langword="null"/> when nothing is known.</returns>
    public DiagnosticLocation? Locate(XmlReader reader)
    {
        return _text.Locate(reader);
    }

    /// <summary>Starts the text body of a shape.</summary>
    /// <param name="styles">The style names of the shape.</param>
    /// <param name="inherited">The style names whose formatting the model inherits for the text (the outline style of a placeholder), or <see langword="null"/> for a shape that inherits the default text style.</param>
    /// <param name="inheritedLevels">The list style whose levels the text inherits, or <see langword="null"/>.</param>
    /// <returns>The builder, which takes the children of the shape one by one.</returns>
    public OdfTextBodyBuilder BeginText(OdfShapeStyleRefs styles, OdfShapeStyleRefs? inherited, ListStyle? inheritedLevels)
    {
        _formatter.Begin(styles, inherited, inheritedLevels);
        return _text.CreateBody();
    }

    /// <summary>Starts the text body of a table cell. An image in it stays a preserved item, because a cell has no shapes.</summary>
    /// <param name="container">The formatting that the style of the cell gives its text, or <see langword="null"/>.</param>
    /// <returns>The builder, which takes the children of the cell one by one.</returns>
    public OdfTextBodyBuilder BeginCellText(OdfStyleLayers? container)
    {
        InlineImages.Begin(null, null);
        _formatter.BeginCell(container);
        return _text.CreateBody();
    }

    /// <summary>Reads the children of the element the reader is on as text; a child that is not text is preserved with the body.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="body">The builder.</param>
    public static void ReadTextChildren(XmlReader reader, OdfTextBodyBuilder body)
    {
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (!body.TryReadChild(child))
            {
                body.PreserveChild(child);
            }
        });
    }
}

/// <summary>Walks the children of an element with the convention of the ODF readers: a callback takes the reader on a start tag and leaves it on the node after the element.</summary>
internal static class OdfXmlWalk
{
    /// <summary>Calls <paramref name="read"/> for every child element of the element the reader is on.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="read">Consumes one child element.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void ReadChildren(XmlReader reader, Action<XmlReader> read)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(read);
        bool empty = reader.IsEmptyElement;
        int depth = reader.Depth;
        _ = reader.Read();
        if (empty)
        {
            return;
        }

        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                read(reader);
            }
            else
            {
                _ = reader.Read();
            }
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }
    }

    /// <summary>Reads the text of the element the reader is on, without the markup in it.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="part">The part.</param>
    /// <returns>The text, empty for an element without any.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The text is longer than <see cref="ResourceLimits.MaxTextLength"/> (PS0511).</exception>
    public static string ReadText(XmlReader reader, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(part);
        DiagnosticLocation? location = part.Locate(reader);
        bool empty = reader.IsEmptyElement;
        int depth = reader.Depth;
        _ = reader.Read();
        if (empty)
        {
            return string.Empty;
        }

        long limit = part.Scope.Limits.MaxTextLength;
        var text = new StringBuilder();
        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
            {
                string value = reader.Value;
                if (text.Length + (long)value.Length > limit)
                {
                    part.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxTextLength, limit, text.Length + (long)value.Length, location);
                }

                _ = text.Append(value);
            }

            _ = reader.Read();
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }

        return text.ToString();
    }
}
