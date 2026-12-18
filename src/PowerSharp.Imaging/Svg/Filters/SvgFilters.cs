// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>Receives the pixels that a filter evaluated and turns them into an image resource of the display list (the scene pipeline owns the blob store that the encoded bytes go to).</summary>
internal interface ISvgFilterImageSink
{
    /// <summary>Adds the image to the resources of a builder.</summary>
    /// <param name="builder">The builder that draws the image.</param>
    /// <param name="image">The pixels, <see cref="PixelFormat.Rgba32"/> (straight alpha, sRGB). The sink does not keep the image; it is disposed after the call.</param>
    /// <param name="ct">The token that cancels the work.</param>
    /// <returns>The ID of the image in <paramref name="builder"/>.</returns>
    ImageId AddImage(DisplayListBuilder builder, RasterImage image, CancellationToken ct);
}

/// <summary>Renders one element of the document into a builder, as the interpreter renders the target of a <c>use</c>; <c>feImage</c> uses it for a reference to an element (FR-IMG-521).</summary>
internal interface ISvgElementRenderer
{
    /// <summary>Renders an element with its subtree.</summary>
    /// <param name="target">The builder, whose current transform is the user space that the element is rendered in.</param>
    /// <param name="element">The element.</param>
    /// <param name="parentStyle">The style the element inherits from.</param>
    /// <param name="viewportWidth">The width that percentages refer to.</param>
    /// <param name="viewportHeight">The height that percentages refer to.</param>
    /// <param name="userToViewport">The transform from the user space to the nearest viewport space.</param>
    /// <param name="depth">The nesting depth of the element, which counts against <c>MaxSvgDepth</c>.</param>
    void RenderElement(DisplayListBuilder target, SvgElement element, SvgStyle parentStyle, double viewportWidth, double viewportHeight, Matrix3x2 userToViewport, int depth);
}

/// <summary>The services that filters need (spec 14 section 6.9.10): the rasterizer that renders the filtered element, the sink of the result and the resolution.</summary>
internal sealed class SvgFilterSettings
{
    /// <summary>The default <c>FilterResolution</c>: pixels per user unit of the viewport.</summary>
    internal const double DefaultResolution = 2.0;

    private double _resolution = DefaultResolution;

    /// <summary>Gets the injected rasterizer, or <see langword="null"/>: filtered elements are then drawn unfiltered with PS1410.</summary>
    internal IDisplayListRasterizer? Rasterizer { get; init; }

    /// <summary>Gets the sink of evaluated filter images, or <see langword="null"/>: filtered elements are then drawn unfiltered with PS1410.</summary>
    internal ISvgFilterImageSink? Images { get; init; }

    /// <summary>Gets the source of the pictures that <c>feImage</c> references by URL (FR-IMG-521), or <see langword="null"/>: such a reference is then transparent black with PS1410.</summary>
    internal SvgImageSource? ImageSource { get; init; }

    /// <summary>Gets the pixels per user unit at which a filtered element is rasterized (<c>FilterResolution</c>, 2 by default); a value that is not finite and positive is the default.</summary>
    internal double Resolution
    {
        get => _resolution;
        init => _resolution = double.IsFinite(value) && value > 0.0 ? value : DefaultResolution;
    }
}

/// <summary>How the opening of the filter of an element ended.</summary>
internal enum SvgFilterStatus : byte
{
    /// <summary>The element is drawn as it is: it has no filter, the filter is ignored (a missing reference, a primitive that is not supported, no rasterizer) or a limit applied.</summary>
    Unfiltered,

    /// <summary>The filter covers nothing (an empty filter, a region without area): the element is not rendered.</summary>
    NotRendered,

    /// <summary>A session was opened: the content of the element goes to its builder and <see cref="SvgFilterSession.Complete"/> draws the result.</summary>
    Opened,

    /// <summary>The filter is a chain that a display-list effect reproduces (<see cref="FilterEffectMapper"/>): the content is drawn in a layer with the effect, clipped to the filter region.</summary>
    Mapped,
}

/// <summary>
/// The filtering of one element: the builder that records its content in pixels, and what is needed to draw the filtered result once
/// the content is complete (spec 14 section 6.9.10).
/// </summary>
internal sealed class SvgFilterSession
{
    private readonly SvgFilters _owner;
    private readonly SvgFilterGraph _graph;
    private readonly FilterFrame _frame;
    private readonly FilterRegion _region;
    private readonly Matrix3x2 _base;
    private readonly Dictionary<FilterNode, DisplayList> _imageLists = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FilterNode, FilterImage> _imagePixels = new(ReferenceEqualityComparer.Instance);

    internal SvgFilterSession(SvgFilters owner, SvgFilterGraph graph, FilterRegion region, FilterFrame frame, DisplayListBuilder parent)
    {
        _owner = owner;
        _graph = graph;
        _region = region;
        _frame = frame;
        Parent = parent;
        Content = new DisplayListBuilder(new SizeF(frame.PixelWidth, frame.PixelHeight), diagnostics: parent.Diagnostics);

        // User space of the element to pixels of the grid: the filter region maps exactly onto the grid.
        _base = new Matrix3x2(
            (float)frame.ScaleX,
            0f,
            0f,
            (float)frame.ScaleY,
            (float)(-region.X * frame.ScaleX),
            (float)(-region.Y * frame.ScaleY));
        Content.PushTransform(_base);
    }

    /// <summary>Gets the builder that the filtered element is drawn on, in the space of the element; its page is the pixel grid.</summary>
    internal DisplayListBuilder Content { get; }

    /// <summary>Gets the builder that receives the filtered result.</summary>
    internal DisplayListBuilder Parent { get; }

    /// <summary>Gets the transform from the user space of the element to the pixels of the grid.</summary>
    internal Matrix3x2 Base => _base;

    /// <summary>Records the content of an <c>feImage</c> that references an element; it is rasterized on the grid with the content of the element.</summary>
    /// <param name="node">The <c>feImage</c> primitive.</param>
    /// <param name="list">The rendering of the referenced element, in pixels of the grid.</param>
    internal void AddImageList(FilterNode node, DisplayList list)
    {
        _imageLists[node] = list;
    }

    /// <summary>Records the pixels of an <c>feImage</c> that references a picture.</summary>
    /// <param name="node">The <c>feImage</c> primitive.</param>
    /// <param name="pixels">The picture placed on the grid, sRGB, premultiplied.</param>
    internal void AddImagePixels(FilterNode node, FilterImage pixels)
    {
        _imagePixels[node] = pixels;
    }

    /// <summary>
    /// Rasterizes the content, evaluates the filter and draws the result on <see cref="Parent"/> in the space of the element. When the
    /// rasterizer returns an image that cannot be used, the content is drawn unfiltered (PS1410).
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal void Complete()
    {
        Content.PopTransform();
        DisplayList list = Content.Build();
        CancellationToken ct = _owner.Cancellation;
        using RasterImage? raster = _owner.Settings!.Rasterizer!.Rasterize(list, new PixelSize(_frame.PixelWidth, _frame.PixelHeight), ct);
        FilterImage? source = raster is null ? null : SvgFilters.ToFilterImage(raster, _frame.PixelWidth, _frame.PixelHeight);
        if (source is null)
        {
            _owner.ReportIgnored("filter rasterizer result");
            DrawUnfiltered(list);
            return;
        }

        foreach (KeyValuePair<FilterNode, DisplayList> entry in _imageLists)
        {
            using RasterImage? entryRaster = _owner.Settings!.Rasterizer!.Rasterize(entry.Value, new PixelSize(_frame.PixelWidth, _frame.PixelHeight), ct);
            FilterImage? entryPixels = entryRaster is null ? null : SvgFilters.ToFilterImage(entryRaster, _frame.PixelWidth, _frame.PixelHeight);
            if (entryPixels is null)
            {
                _owner.ReportIgnored("filter rasterizer result");
                continue;
            }

            _imagePixels[entry.Key] = entryPixels;
        }

        FilterImage result = _graph.Evaluate(source, _frame, node => _imagePixels.GetValueOrDefault(node), ct);
        using RasterImage pixels = SvgFilters.ToRaster(result, ct);
        ImageId image = _owner.Settings.Images!.AddImage(Parent, pixels, ct);
        var unitToRegion = new Matrix3x2((float)_region.Width, 0f, 0f, (float)_region.Height, (float)_region.X, (float)_region.Y);
        Parent.DrawImage(image, unitToRegion, new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, 1f);
    }

    // The content as it was recorded, back in the space of the element.
    private void DrawUnfiltered(DisplayList list)
    {
        if (Matrix3x2.Invert(_base, out Matrix3x2 back))
        {
            Parent.DrawList(Parent.ImportSubList(list), back);
        }
    }
}

/// <summary>
/// The <c>filter</c> property of the elements of an SVG (spec 14 section 6.9.10, FR-IMG-520): resolves the reference, builds and caches
/// the <see cref="SvgFilterGraph"/> of each <c>filter</c> element, sizes the pixel grid and opens a <see cref="SvgFilterSession"/> that
/// records the element into a display list of its own, which the injected <see cref="IDisplayListRasterizer"/> rasterizes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where it applies.</b> A filter acts first on the rendering of the element: the walk calls <see cref="TryOpen"/> after it has pushed the
/// transform of the element and opened its clip, mask and opacity scopes, and calls <see cref="SvgFilterSession.Complete"/> where it closes
/// the scopes of the element, so the filter result is what clipping, masking and opacity act on (CSS Masking 1, Filter Effects 1).
/// </para>
/// <para>
/// <b>Resolution.</b> The grid covers the filter region exactly with <c>ceil(width × s)</c> by <c>ceil(height × s)</c> pixels, where <c>s</c> is
/// <c>FilterResolution</c> times the scale of the element's transform to the nearest viewport along each axis, so a filtered element keeps
/// <c>FilterResolution</c> pixels per user unit of the viewport (2 by default) however it is scaled or placed. A grid above
/// <c>MaxDimension</c> or <c>MaxPixels</c> is made smaller by the same factor in both directions (PS1416); the filters of one
/// interpretation together may rasterize <c>MaxPixels</c> pixels, and later ones are drawn unfiltered (PS1416).
/// </para>
/// <para>
/// <b>Ignored filters.</b> A <c>filter</c> value that is not <c>none</c> or <c>url(#id)</c> (a filter function or a list), a reference that names no <c>filter</c>
/// element, a filter with a primitive that is not supported (FR-IMG-520), and a missing rasterizer leave the element unfiltered; all but
/// the dangling reference report PS1410. An element without a rendering box (<c>objectBoundingBox</c> units), a region without area and a
/// filter without primitives hide the element. A primitive that names a result that no earlier primitive gave uses the previous result.
/// </para>
/// <para>
/// <b>Not applied.</b> The root <c>svg</c> element's own filter is ignored, like its clip path and mask: the image is placed by its reference.
/// </para>
/// <para>
/// <b>Effects</b> (T14.19.04). A filter that <see cref="FilterEffectMapper"/> recognizes (a blur of the source, a drop shadow) is not
/// rasterized: <see cref="TryOpen"/> returns <see cref="SvgFilterStatus.Mapped"/> with the display-list effect and the filter region, and
/// the walk draws the content in a layer with that effect, clipped to the region. This needs no rasterizer. When the effect cannot
/// reproduce the filter for this element (an anisotropic blur or transform), the filter is evaluated in pixels.
/// </para>
/// <para>
/// <b>feImage</b> (T14.19.05). A reference to an element renders that element through the <see cref="ISvgElementRenderer"/> into a list of
/// its own in the user space of the filtered element, which the rasterizer rasterizes on the grid with the content; a filter that is
/// re-entered while its <c>feImage</c> content renders (a cycle) leaves that inner element unfiltered with PS1410, and the grid counts
/// against the budget of pixels. A reference to a picture goes through <see cref="SvgFilterSettings.ImageSource"/> and is placed in the
/// primitive subregion by <c>preserveAspectRatio</c>; without a source, or for an SVG picture, it is transparent black with PS1410.
/// </para>
/// </remarks>
internal sealed class SvgFilters
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private static readonly LimitId s_primitivesId = new("MaxSvgFilterPrimitives");

    private readonly SvgDocument _document;
    private readonly Cascade _cascade;
    private readonly SvgLimits _limits;
    private readonly ImageLimits _imageLimits;
    private readonly DiagnosticsReporter _reporter;
    private readonly SvgBoundingBox _boxes;
    private readonly Dictionary<SvgElement, SvgFilterGraph> _graphs = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SvgFilterGraph, FilterEffectChain?> _chains = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SvgElement> _active = new(ReferenceEqualityComparer.Instance);
    private readonly ISvgElementRenderer? _renderer;
    private long _pixels;

    /// <summary>Initializes the filters of one interpretation.</summary>
    /// <param name="document">The document, whose <c>filter</c> references are looked up by <c>id</c>.</param>
    /// <param name="cascade">The cascade of the document.</param>
    /// <param name="limits">The limits and the reporter of PS1416.</param>
    /// <param name="imageLimits">The image limits, whose pixel and dimension bounds size the grid.</param>
    /// <param name="reporter">The reporter that receives PS1410 and PS1416.</param>
    /// <param name="languages">The system languages of <c>systemLanguage</c>, for bounding boxes.</param>
    /// <param name="text">The source of text boxes, or <see langword="null"/>.</param>
    /// <param name="settings">The rasterizer, the sink and the resolution, or <see langword="null"/> when there are none.</param>
    /// <param name="renderer">The renderer of the elements that <c>feImage</c> references, or <see langword="null"/>: such references are then transparent black with PS1410.</param>
    /// <param name="ct">The token that cancels the interpretation.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="text"/>, <paramref name="settings"/> and <paramref name="renderer"/> is <see langword="null"/>.</exception>
    internal SvgFilters(
        SvgDocument document,
        Cascade cascade,
        SvgLimits limits,
        ImageLimits imageLimits,
        DiagnosticsReporter reporter,
        IReadOnlyList<string> languages,
        ISvgTextClipSource? text,
        SvgFilterSettings? settings,
        ISvgElementRenderer? renderer,
        CancellationToken ct)
    {
        _renderer = renderer;
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cascade);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(imageLimits);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(languages);
        _document = document;
        _cascade = cascade;
        _limits = limits;
        _imageLimits = imageLimits;
        _reporter = reporter;
        _boxes = new SvgBoundingBox(document, cascade, limits, languages, text);
        Settings = settings;
        Cancellation = ct;
    }

    /// <summary>Gets the rasterizer, the sink and the resolution, or <see langword="null"/>.</summary>
    internal SvgFilterSettings? Settings { get; }

    /// <summary>Gets the token that cancels the interpretation.</summary>
    internal CancellationToken Cancellation { get; }

    /// <summary>Tells whether an element has a <c>filter</c> property that is not <c>none</c>.</summary>
    /// <param name="style">The style of the element.</param>
    /// <returns><see langword="true"/> when <see cref="TryOpen"/> has work to do.</returns>
    internal static bool HasFilter(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return SvgReferences.Parse(style.GetValue(CssProperty.Filter), out _) != SvgReferenceKind.None;
    }

    /// <summary>Converts the pixels that the rasterizer returned into a filter image.</summary>
    /// <param name="raster">The image, premultiplied RGBA or BGRA or any format that converts to them.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    /// <returns>The image in sRGB with premultiplied alpha, or <see langword="null"/> when the size is not the expected one or the format cannot be converted.</returns>
    internal static FilterImage? ToFilterImage(RasterImage raster, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(raster);
        if (raster.Width != width || raster.Height != height)
        {
            return null;
        }

        RasterImage? converted = null;
        try
        {
            RasterImage use = raster;
            bool swap = raster.PixelFormat == PixelFormat.Bgra32Premultiplied;
            if (raster.PixelFormat != PixelFormat.Rgba32Premultiplied && !swap)
            {
                if (!PixelConverter.CanConvert(raster.PixelFormat, PixelFormat.Rgba32Premultiplied))
                {
                    return null;
                }

                converted = PixelConverter.Convert(raster, PixelFormat.Rgba32Premultiplied);
                use = converted;
            }

            var image = new FilterImage(width, height);
            float[] pixels = image.Pixels;
            int red = swap ? 2 : 0;
            int blue = swap ? 0 : 2;
            for (int y = 0; y < height; y++)
            {
                ReadOnlySpan<byte> row = use.GetRowSpan(y);
                int target = y * width * 4;
                for (int x = 0; x < width; x++)
                {
                    int s = x * 4;
                    float alpha = row[s + 3] / 255f;

                    // A colour above its alpha is not premultiplied data; it is clamped.
                    pixels[target] = Math.Min(row[s + red] / 255f, alpha);
                    pixels[target + 1] = Math.Min(row[s + 1] / 255f, alpha);
                    pixels[target + 2] = Math.Min(row[s + blue] / 255f, alpha);
                    pixels[target + 3] = alpha;
                    target += 4;
                }
            }

            return image;
        }
        finally
        {
            converted?.Dispose();
        }
    }

    /// <summary>Converts a filter result to 8-bit sRGB pixels with straight alpha, rounding to the nearest value.</summary>
    /// <param name="image">The image, premultiplied.</param>
    /// <param name="ct">The token that cancels the conversion.</param>
    /// <returns>A new image that the caller disposes.</returns>
    internal static RasterImage ToRaster(FilterImage image, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);
        var raster = RasterImage.Create(image.Width, image.Height, PixelFormat.Rgba32);
        try
        {
            float[] pixels = image.Pixels;
            for (int y = 0; y < image.Height; y++)
            {
                ct.ThrowIfCancellationRequested();
                Span<byte> row = raster.GetRowSpan(y);
                int source = y * image.Width * 4;
                for (int x = 0; x < image.Width; x++)
                {
                    float alpha = pixels[source + 3];
                    byte a = ToByte(alpha);
                    if (a != 0)
                    {
                        float inverse = 1f / alpha;
                        int t = x * 4;
                        row[t] = ToByte(pixels[source] * inverse);
                        row[t + 1] = ToByte(pixels[source + 1] * inverse);
                        row[t + 2] = ToByte(pixels[source + 2] * inverse);
                        row[t + 3] = a;
                    }

                    source += 4;
                }
            }

            return raster;
        }
        catch
        {
            raster.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Opens the filter of an element on a builder whose current transform is the user space of the element.
    /// </summary>
    /// <param name="parent">The builder that receives the filtered result.</param>
    /// <param name="element">The element.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="viewportWidth">The width that percentages refer to.</param>
    /// <param name="viewportHeight">The height that percentages refer to.</param>
    /// <param name="userToViewport">The transform from the user space of the element to the nearest viewport space.</param>
    /// <param name="geometry">The geometry of the element when it is a shape, whose bounds are its bounding box, or <see langword="null"/>.</param>
    /// <param name="depth">The nesting depth of the element; the elements that its <c>feImage</c> primitives reference render one level deeper.</param>
    /// <param name="session">The session when the result is <see cref="SvgFilterStatus.Opened"/>.</param>
    /// <param name="mapped">The effect and region when the result is <see cref="SvgFilterStatus.Mapped"/>.</param>
    /// <returns>How it ended.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="geometry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and the limits are strict.</exception>
    internal SvgFilterStatus TryOpen(
        DisplayListBuilder parent,
        SvgElement element,
        SvgStyle style,
        double viewportWidth,
        double viewportHeight,
        Matrix3x2 userToViewport,
        Path? geometry,
        int depth,
        out SvgFilterSession? session,
        out SvgFilterEffect mapped)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        session = null;
        mapped = default;
        switch (SvgReferences.Parse(style.GetValue(CssProperty.Filter), out string id))
        {
            case SvgReferenceKind.None:
                return SvgFilterStatus.Unfiltered;
            case SvgReferenceKind.Unsupported:
                ReportIgnored("filter value");
                return SvgFilterStatus.Unfiltered;
        }

        if (_document.GetElementById(id) is not { Name: "filter" } filter)
        {
            // Filter Effects 1: a reference to nothing, or to something that is not a filter, ignores the filter.
            return SvgFilterStatus.Unfiltered;
        }

        SvgFilterGraph graph = GetGraph(filter);
        if (graph.UnsupportedPrimitive is { } unsupported)
        {
            ReportIgnored("filter primitive " + unsupported);
            return SvgFilterStatus.Unfiltered;
        }

        if (_active.Contains(filter))
        {
            // An feImage of this filter renders an element that uses the filter again.
            ReportIgnored("filter cycle");
            return SvgFilterStatus.Unfiltered;
        }

        FilterEffectChain? chain = GetChain(graph);
        bool canRasterize = Settings is { Rasterizer: not null, Images: not null };
        if (chain is null && !canRasterize)
        {
            ReportIgnored("filter rasterizer");
            return SvgFilterStatus.Unfiltered;
        }

        if (graph.Nodes.Count == 0)
        {
            return SvgFilterStatus.NotRendered;
        }

        RectangleF? cachedBounds = null;
        bool haveBounds = false;
        RectangleF? GetBounds()
        {
            if (!haveBounds)
            {
                haveBounds = true;
                cachedBounds = geometry is not null && geometry.Bounds is { IsFinite: true } own
                    ? own
                    : _boxes.Compute(element, style, viewportWidth, viewportHeight);
            }

            return cachedBounds;
        }

        Func<RectangleF?> bounds = GetBounds;
        if (SvgFilterGraph.TryResolveRegion(filter, _cascade.GetStyle(filter), bounds, viewportWidth, viewportHeight, out FilterRegion region) != FilterRegionStatus.Ok)
        {
            return SvgFilterStatus.NotRendered;
        }

        if (chain is not null && FilterEffectMapper.TryCreate(chain, region, parent.CurrentTransform, out mapped))
        {
            return SvgFilterStatus.Mapped;
        }

        if (!canRasterize)
        {
            ReportIgnored("filter rasterizer");
            return SvgFilterStatus.Unfiltered;
        }

        if (!TrySizeGrid(region, userToViewport, out int width, out int height))
        {
            return SvgFilterStatus.Unfiltered;
        }

        var frame = new FilterFrame(
            region.X,
            region.Y,
            region.Width,
            region.Height,
            width,
            height,
            region.BoundingBox,
            region.PrimitiveUnitsBoundingBox,
            viewportWidth,
            viewportHeight);
        session = new SvgFilterSession(this, graph, region, frame, parent);
        PrepareImages(session, graph, frame, userToViewport, depth);
        return SvgFilterStatus.Opened;
    }

    /// <summary>Reports PS1410 once for a feature that is ignored.</summary>
    /// <param name="key">What is ignored; the diagnostic is reported once per key.</param>
    internal void ReportIgnored(string key)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            _reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: key);
        }
    }

    private static byte ToByte(float value)
    {
        return !(value > 0f) ? (byte)0 : (value >= 1f ? (byte)255 : (byte)Math.Floor((value * 255f) + 0.5f));
    }

    private FilterEffectChain? GetChain(SvgFilterGraph graph)
    {
        if (!_chains.TryGetValue(graph, out FilterEffectChain? chain))
        {
            chain = FilterEffectMapper.Recognize(graph);
            _chains[graph] = chain;
        }

        return chain;
    }

    // The images of the feImage primitives of a session: elements are rendered into lists that the session rasterizes with the content,
    // pictures are placed on the grid now.
    private void PrepareImages(SvgFilterSession session, SvgFilterGraph graph, in FilterFrame frame, Matrix3x2 userToViewport, int depth)
    {
        foreach (FilterNode node in graph.Nodes)
        {
            if (node.Kind != FilterPrimitiveKind.Image)
            {
                continue;
            }

            string href = node.Element.GetAttribute(SvgNames.Href)?.Trim(' ', '\t', '\r', '\n', '\f') ?? string.Empty;
            if (href.Length == 0)
            {
                continue;
            }

            if (href[0] == '#')
            {
                PrepareElementImage(session, graph, node, href[1..], frame, userToViewport, depth);
                continue;
            }

            if (Settings?.ImageSource is not { } source)
            {
                ReportIgnored("feImage reference");
                continue;
            }

            // The source reports a reference that is blocked, missing or damaged; the image is then transparent black.
            SvgImageContent? content = source.Load(node.Element, 0, Cancellation);
            if (content is null)
            {
                continue;
            }

            if (content.Kind != SvgImageKind.Raster || content.Raster is null)
            {
                ReportIgnored("feImage svg");
                continue;
            }

            FilterImage? pixels = PlacePicture(content.Raster, node, frame);
            if (pixels is null)
            {
                ReportIgnored("feImage format");
                continue;
            }

            session.AddImagePixels(node, pixels);
        }
    }

    private void PrepareElementImage(SvgFilterSession session, SvgFilterGraph graph, FilterNode node, string id, in FilterFrame frame, Matrix3x2 userToViewport, int depth)
    {
        if (_document.GetElementById(id) is not { } target)
        {
            // Filter Effects 1: a reference to nothing is transparent black.
            return;
        }

        if (_renderer is null)
        {
            ReportIgnored("feImage element");
            return;
        }

        long total = _pixels + ((long)frame.PixelWidth * frame.PixelHeight);
        if (total > _imageLimits.MaxPixels)
        {
            _limits.Exceeded(LimitIds.MaxImagePixels, _imageLimits.MaxPixels, total, s_location);
            return;
        }

        _pixels = total;
        var builder = new DisplayListBuilder(new SizeF(frame.PixelWidth, frame.PixelHeight), diagnostics: session.Parent.Diagnostics);
        builder.PushTransform(session.Base);
        _active.Add(graph.Filter);
        try
        {
            _renderer.RenderElement(builder, target, node.Style, frame.ViewportWidth, frame.ViewportHeight, userToViewport, depth + 1);
        }
        finally
        {
            _active.Remove(graph.Filter);
        }

        builder.PopTransform();
        session.AddImageList(node, builder.Build());
    }

    // A decoded picture in the subregion of its feImage, fitted by preserveAspectRatio and clipped to the subregion (Filter Effects 1:
    // rendered as an image element would be); null when its format cannot be converted.
    private FilterImage? PlacePicture(RasterImage picture, FilterNode node, in FilterFrame frame)
    {
        (double x, double y, double width, double height) = SvgFilterGraph.ResolveOwnSubregion(node, frame);
        var viewport = SvgViewport.Create(
            x,
            y,
            width,
            height,
            new SvgViewBox(0.0, 0.0, picture.Width, picture.Height),
            SvgViewport.GetAspectRatio(node.Element),
            clips: true);
        if (!viewport.IsRenderable || !(viewport.Transform.M11 != 0f) || !(viewport.Transform.M22 != 0f))
        {
            return new FilterImage(frame.PixelWidth, frame.PixelHeight);
        }

        // Grid pixel → user unit → picture pixel: u = ((regionX + gx / scaleX) − tx) / sx, and likewise v.
        Matrix3x2 place = viewport.Transform;
        double sx = place.M11;
        double sy = place.M22;
        double[] map =
        [
            1.0 / (frame.ScaleX * sx),
            0.0,
            0.0,
            1.0 / (frame.ScaleY * sy),
            (frame.RegionX - place.M31) / sx,
            (frame.RegionY - place.M32) / sy,
        ];
        bool nearest = SvgRenderingHints.GetInterpolation(node.Style) == ImageInterpolation.Nearest;
        return MorphologyImageTile.Resample(picture, frame.PixelWidth, frame.PixelHeight, map, new PixelRect(0, 0, frame.PixelWidth, frame.PixelHeight), nearest, Cancellation);
    }

    private SvgFilterGraph GetGraph(SvgElement filter)
    {
        if (_graphs.TryGetValue(filter, out SvgFilterGraph? graph))
        {
            return graph;
        }

        graph = SvgFilterGraph.Create(filter, _cascade);
        _graphs[filter] = graph;
        if (graph.IsTruncated)
        {
            _limits.Exceeded(s_primitivesId, SvgFilterGraph.MaxPrimitives, (long)SvgFilterGraph.MaxPrimitives + 1, s_location);
        }

        if (graph.UsesEmptyInput)
        {
            ReportIgnored("filter background input");
        }

        return graph;
    }

    // Sizes the pixel grid of the filter region and charges it to the budget; false when the budget is used up (the element is then unfiltered).
    private bool TrySizeGrid(FilterRegion region, Matrix3x2 userToViewport, out int width, out int height)
    {
        double resolution = Settings!.Resolution;
        double scaleX = resolution * Math.Sqrt(((double)userToViewport.M11 * userToViewport.M11) + ((double)userToViewport.M12 * userToViewport.M12));
        double scaleY = resolution * Math.Sqrt(((double)userToViewport.M21 * userToViewport.M21) + ((double)userToViewport.M22 * userToViewport.M22));
        if (!(scaleX > 0.0) || !double.IsFinite(scaleX))
        {
            scaleX = resolution;
        }

        if (!(scaleY > 0.0) || !double.IsFinite(scaleY))
        {
            scaleY = resolution;
        }

        double wanted = Math.Ceiling(region.Width * scaleX);
        double tall = Math.Ceiling(region.Height * scaleY);
        double maxPixels = Math.Min(_imageLimits.MaxPixels, FilterImage.MaxPixels);
        double maxDimension = _imageLimits.MaxDimension;
        double factor = 1.0;
        if (!(wanted * tall <= maxPixels) || wanted > maxDimension || tall > maxDimension)
        {
            double byPixels = double.IsFinite(wanted * tall) ? Math.Sqrt(maxPixels / (wanted * tall)) : 0.0;
            factor = Math.Min(byPixels, Math.Min(maxDimension / wanted, maxDimension / tall));
            if (!(factor > 0.0))
            {
                factor = 0.0;
            }

            _limits.Exceeded(LimitIds.MaxImagePixels, (long)maxPixels, double.IsFinite(wanted * tall) ? (long)Math.Min(wanted * tall, long.MaxValue / 2.0) : long.MaxValue, s_location);
        }

        width = (int)Math.Max(1.0, Math.Floor(wanted * factor));
        height = (int)Math.Max(1.0, Math.Floor(tall * factor));
        while ((long)width * height > (long)maxPixels && (width > 1 || height > 1))
        {
            // Rounding of the product, not of the factor, could leave the grid a pixel row over the limit.
            if (width >= height)
            {
                width--;
            }
            else
            {
                height--;
            }
        }

        long total = _pixels + ((long)width * height);
        if (total > _imageLimits.MaxPixels)
        {
            _limits.Exceeded(LimitIds.MaxImagePixels, _imageLimits.MaxPixels, total, s_location);
            return false;
        }

        _pixels = total;
        return true;
    }
}
