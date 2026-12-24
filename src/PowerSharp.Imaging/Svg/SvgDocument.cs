// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// A loaded SVG document: the element tree of an SVG file or SVGZ file, read safely from bytes (spec 14 section 4.21, FR-IMG-500,
/// FR-IMG-501, FR-IMG-523, FR-IMG-525), which <see cref="Interpret"/> turns into drawing commands.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Load"/> parses with <c>XmlReader</c> with DTD processing on, so that the internal entities of Illustrator and Inkscape
/// files expand, and with no resolver, so that nothing external is ever fetched; the characters that entities may produce and the size of
/// the document are limited, and a gzip-compressed document (SVGZ) is inflated under the limits of chapter 05.
/// </para>
/// <para>
/// The tree has the elements of the SVG namespace only, recognized by local name; a root <c>svg</c> without a namespace is accepted
/// (PS1410) and its descendants without a namespace count as SVG. Elements of other namespaces are skipped with their subtrees; scripts,
/// event attributes, animation, <c>foreignObject</c> (PS1410), <c>cursor</c>, <c>view</c> and SVG fonts are dropped. An element's
/// <c>href</c> is the SVG 2 attribute when the element has one and the <c>xlink:href</c> value otherwise. The first element with a given
/// <c>id</c> owns it. A document is immutable once loaded and safe to read from several threads (NFR-IMG-012).
/// </para>
/// <para>
/// A document that is damaged after its root element began (a truncated file, an XML error) keeps the elements read so far and reports
/// PS1402; one without a usable root element fails with <see cref="ImageDecodeException"/>, so that the caller can fall back to the raster
/// image of the reference (RR-IMG-013).
/// </para>
/// </remarks>
public sealed class SvgDocument
{
    /// <summary>A CSS pixel is 1/96 inch, a point 1/72.</summary>
    private const double PointsPerPixel = 0.75;

    /// <summary>The longest side in points; larger images are interpreted at a smaller scale.</summary>
    private const double MaxSide = 100_000;

    private readonly Dictionary<string, SvgElement> _ids;

    internal SvgDocument(SvgElement root, Dictionary<string, SvgElement> ids, int elementCount, bool wasCompressed, bool hadSvgNamespace, bool isPartial)
    {
        Root = root;
        _ids = ids;
        ElementCount = elementCount;
        WasCompressed = wasCompressed;
        HadSvgNamespace = hadSvgNamespace;
        IsPartial = isPartial;
    }

    /// <summary>Gets the root <c>svg</c> element.</summary>
    internal SvgElement Root { get; }

    /// <summary>Gets the number of elements in the tree, the root included.</summary>
    internal int ElementCount { get; }

    /// <summary>Gets a value that tells whether the document came gzip-compressed (SVGZ).</summary>
    internal bool WasCompressed { get; }

    /// <summary>Gets a value that tells whether the root element was in the SVG namespace; <see langword="false"/> for a root accepted without a namespace.</summary>
    internal bool HadSvgNamespace { get; }

    /// <summary>Gets a value that tells whether the tree is cut short: the data was damaged, or a limit dropped part of the document.</summary>
    internal bool IsPartial { get; }

    /// <summary>
    /// Loads an SVG or SVGZ document from its bytes (FR-IMG-500).
    /// </summary>
    /// <param name="data">The bytes of the document: XML in any encoding that the XML declaration or the byte order mark states, or a gzip stream of it.</param>
    /// <param name="options">The options.</param>
    /// <param name="ct">The token that cancels the load; it is looked at every few hundred nodes, so cancellation takes effect within 100 ms (FR-IMG-704).</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ImageDecodeException">The data is empty, is not well-formed XML before the root element ends its start tag, has a root element that is not <c>svg</c>, or is a gzip stream that holds nothing (PS1402).</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The document is larger than <c>MaxXmlPartBytes</c> or inflates beyond the decompression limits, or a limit was exceeded and
    /// <see cref="ImageLimits.Action"/> is <c>Fail</c> (PS1416, PS0511).
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static SvgDocument Load(ReadOnlySpan<byte> data, SvgLoadOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return SvgLoader.Load(data, options, ct);
    }

    /// <summary>
    /// Gets the natural size in points: the absolute <c>width</c> and <c>height</c> of the root, else those that follow from the <c>viewBox</c>, else 300 by
    /// 150 pixels (spec 14 section 6.1.9). A side is at most 100,000 points; the other one shrinks with it.
    /// </summary>
    public SizeF IntrinsicSize
    {
        get
        {
            (double width, double height) = SvgImageElement.GetIntrinsicSize(this);
            double scale = GetScale(width, height);
            return new SizeF((float)(width * scale), (float)(height * scale));
        }
    }

    /// <summary>Interprets the document at its natural size (RR-IMG-001, RR-IMG-010).</summary>
    /// <remarks>
    /// Nothing outside of the document is read. The <c>image</c> elements in it are not drawn, and filters that need pixels are left out with PS1410.
    /// </remarks>
    /// <param name="options">The options.</param>
    /// <param name="ct">The token that cancels the interpretation.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and <see cref="ImageLimits.Action"/> is <c>Fail</c>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public VectorImage Interpret(SvgInterpretOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        (double width, double height) = SvgImageElement.GetIntrinsicSize(this);
        double scale = GetScale(width, height);
        SizeF size = IntrinsicSize;
        var reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
        var builder = new DisplayListBuilder(size, diagnostics: reporter);
        var tree = new SvgRenderTree(
            this,
            new SvgRenderOptions
            {
                Limits = options.Limits,
                SystemLanguages = options.SystemLanguages,
                PaintServers = new SvgPaintServers(),
                Markers = new SvgMarkers(),
                Text = options.Fonts is { } fonts ? new SvgTextSource(new SvgFontTextShaper(fonts)) : null,
                Filters = new SvgFilterSettings(),
            },
            reporter,
            ct);

        // Without a using statement: a cancellation or a limit leaves inner scopes open, and closing this one would throw in its place.
        builder.PushTransform(Matrix3x2.CreateScale((float)scale));
        tree.Render(builder, width, height);
        builder.PopTransform();
        return new VectorImage(builder.Build(), size, new RectangleF(0, 0, size.Width, size.Height));
    }

    /// <summary>
    /// Interprets one glyph of a document of an <c>SVG</c> font table (FR-LYT-336). Text, pictures, scripts, animations and references to
    /// other files are not drawn (FR-LYT-432).
    /// </summary>
    /// <param name="elementId">The ID of the element that is the glyph: <c>glyph</c> followed by the glyph ID.</param>
    /// <param name="options">The colors, the font units per em and the limits.</param>
    /// <param name="ct">Cancels the interpretation.</param>
    /// <returns>
    /// The glyph in font units with the glyph origin at 0, 0 and the y axis down; its size and bounds are the em square, which content may
    /// exceed. <see langword="null"/> when the document has no such element.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="elementId"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and <see cref="ImageLimits.Action"/> is <c>Fail</c>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public VectorImage? InterpretGlyph(string elementId, SvgGlyphOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(elementId);
        ArgumentNullException.ThrowIfNull(options);
        if (GetElementById(elementId) is not { } element)
        {
            return null;
        }

        var size = new SizeF(options.UnitsPerEm, options.UnitsPerEm);
        var reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
        var builder = new DisplayListBuilder(size, diagnostics: reporter);
        var tree = new SvgRenderTree(
            this,
            new SvgRenderOptions { Limits = options.Limits, PaintServers = new SvgPaintServers(), Filters = new SvgFilterSettings(), Glyph = options },
            reporter,
            ct);
        tree.RenderGlyph(builder, element, options.UnitsPerEm);
        return new VectorImage(builder.Build(), size, new RectangleF(0, -options.UnitsPerEm, options.UnitsPerEm, options.UnitsPerEm));
    }

    private static double GetScale(double width, double height)
    {
        return Math.Min(PointsPerPixel, MaxSide / Math.Max(width, height));
    }

    /// <summary>Gets the element that owns an <c>id</c>: the first element in document order with that value (task T14.06.01).</summary>
    /// <param name="id">The identifier, without <c>#</c>.</param>
    /// <returns>The element, or <see langword="null"/> when no element has the identifier.</returns>
    internal SvgElement? GetElementById(string id)
    {
        return _ids.TryGetValue(id, out SvgElement? element) ? element : null;
    }
}
