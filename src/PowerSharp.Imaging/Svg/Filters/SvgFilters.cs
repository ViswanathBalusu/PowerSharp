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

        FilterImage result = _graph.Evaluate(source, _frame, ct);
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
    /// <param name="ct">The token that cancels the interpretation.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="text"/> and <paramref name="settings"/> is <see langword="null"/>.</exception>
    internal SvgFilters(
        SvgDocument document,
        Cascade cascade,
        SvgLimits limits,
        ImageLimits imageLimits,
        DiagnosticsReporter reporter,
        IReadOnlyList<string> languages,
        ISvgTextClipSource? text,
        SvgFilterSettings? settings,
        CancellationToken ct)
    {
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
    /// <param name="session">The session when the result is <see cref="SvgFilterStatus.Opened"/>.</param>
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
        out SvgFilterSession? session)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        session = null;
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

        if (Settings is not { Rasterizer: not null, Images: not null })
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
