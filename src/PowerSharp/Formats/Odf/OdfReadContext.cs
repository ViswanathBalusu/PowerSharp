// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System;
using System.Xml;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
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
        Limits = OdpLimits.From(scope.Limits);
        Resolver = new OdfStyleResolver(index, scope, Limits);
        ShapeStyles = new ShapeStyleEmitter(Resolver, index);
        TextStyles = new TextStyleEmitter(Resolver, index);
        Gradients = new OdfGradientMapper();
        Markers = [];
    }

    /// <summary>Gets the presentation that the readers fill.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the operation scope.</summary>
    public OperationScope Scope { get; }

    /// <summary>Gets the index of the styles.</summary>
    public OdfStyleIndex Index { get; }

    /// <summary>Gets the load options.</summary>
    public OdpLoadOptions Options { get; }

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
    public Func<XmlReader, OdfPageContext, OdfShapeAttributes, Shape?>? FrameContentReader { get; set; }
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
        _formatter = new OdfTextFormatter(document);
        Fields = new OdfFieldMapper(document.Scope, Capture, Names, document.Index, source, partName, _formatter);
        _text = new OdfTextReader(document.Scope, source, Capture, Names, partName, new OdfTextComposition(_formatter, Fields));
    }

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
}
