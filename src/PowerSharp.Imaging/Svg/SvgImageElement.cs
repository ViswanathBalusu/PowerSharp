// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;
using ImageInterpolation = PowerSharp.Graphics.Images.ImageInterpolation;

namespace PowerSharp.Imaging.Svg;

/// <summary>The kind of picture that an <c>image</c> element refers to.</summary>
internal enum SvgImageKind : byte
{
    /// <summary>A raster image, decoded: <see cref="SvgImageContent.Raster"/> (RR-IMG-012: an <c>ImageResource</c>).</summary>
    Raster,

    /// <summary>An SVG document, loaded but not interpreted: <see cref="SvgImageContent.Document"/> (RR-IMG-012: a nested <c>DrawList</c>).</summary>
    Svg,
}

/// <summary>
/// The picture that an <c>image</c> element refers to, ready to be placed (spec 14 section 6.9.1, FR-IMG-518, RR-IMG-012): a decoded
/// raster image, or a loaded SVG document that the interpreter interprets into a nested sub-list.
/// </summary>
/// <remarks>
/// <see cref="Width"/> and <see cref="Height"/> are the natural size in user units, which is pixels for a raster image (resolution
/// does not matter to SVG) and the intrinsic size of spec 14 section 6.1.9 in pixels for an SVG. Content that a <see cref="SvgImageSource"/>
/// created is owned by it and is valid until the source is disposed.
/// </remarks>
internal sealed class SvgImageContent : IDisposable
{
    private SvgImageContent(SvgImageKind kind, RasterImage? raster, SvgDocument? document, double width, double height, int nestingLevel)
    {
        Kind = kind;
        Raster = raster;
        Document = document;
        Width = width;
        Height = height;
        NestingLevel = nestingLevel;
    }

    /// <summary>Gets the kind of picture.</summary>
    internal SvgImageKind Kind { get; }

    /// <summary>Gets the decoded image of a <see cref="SvgImageKind.Raster"/> picture, otherwise <see langword="null"/>.</summary>
    internal RasterImage? Raster { get; }

    /// <summary>Gets the document of a <see cref="SvgImageKind.Svg"/> picture, otherwise <see langword="null"/>.</summary>
    internal SvgDocument? Document { get; }

    /// <summary>Gets the natural width in user units: pixels, or the intrinsic width of the SVG in pixels.</summary>
    internal double Width { get; }

    /// <summary>Gets the natural height in user units.</summary>
    internal double Height { get; }

    /// <summary>
    /// Gets the number of SVG documents that lie inside each other down to and including this content when it is an SVG: 1 for an SVG
    /// that the root document references. The interpreter passes it as the depth when it loads the images of that document.
    /// For a raster image it is the depth of the document that references it.
    /// </summary>
    internal int NestingLevel { get; }

    /// <summary>Gets a value that tells whether the content may load external resources: never for a nested SVG, which is in the secure static mode of SVG 2 (only <c>data:</c> URIs).</summary>
    internal bool AllowsExternalResources => NestingLevel == 0;

    /// <summary>Creates the content of a raster image; the content owns the image.</summary>
    /// <param name="image">The decoded image.</param>
    /// <param name="depth">The depth of the document that references it.</param>
    /// <returns>The content.</returns>
    internal static SvgImageContent FromRaster(RasterImage image, int depth)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new SvgImageContent(SvgImageKind.Raster, image, null, image.Width, image.Height, depth);
    }

    /// <summary>Creates the content of an SVG document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="width">The intrinsic width in pixels.</param>
    /// <param name="height">The intrinsic height in pixels.</param>
    /// <param name="nestingLevel">The number of SVG documents inside each other down to this one.</param>
    /// <returns>The content.</returns>
    internal static SvgImageContent FromSvg(SvgDocument document, double width, double height, int nestingLevel)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new SvgImageContent(SvgImageKind.Svg, null, document, width, height, nestingLevel);
    }

    /// <summary>Returns the pixels of a raster image to their pool.</summary>
    public void Dispose()
    {
        Raster?.Dispose();
    }
}

/// <summary>The options of a <see cref="SvgImageSource"/>: how external references of <c>image</c> elements are reached and bounded.</summary>
internal sealed record SvgImageOptions
{
    /// <summary>Gets the resolver through which external references are fetched (FR-DIA-230), or <see langword="null"/> for none: every external reference is then blocked with PS1412.</summary>
    internal IResourceResolver? Resolver { get; init; }

    /// <summary>Gets the base URI against which relative references are resolved, or <see langword="null"/> for none.</summary>
    internal Uri? BaseUri { get; init; }

    /// <summary>Gets the limits: <see cref="ImageLimits.MaxNestedImages"/>, <see cref="ImageLimits.MaxSvgUseExpansions"/> (the most documents that one interpretation loads), the image limits of the decoders and the limit action.</summary>
    internal ImageLimits Limits { get; init; } = ImageLimits.Default;

    /// <summary>Gets the sink that the decoders and loaders of nested pictures report to, or <see langword="null"/>.</summary>
    internal IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Gets the longest time that one resolver call may take before the reference counts as unresolved; the default is 30 seconds (the default of <c>PerResourceTimeout</c>, chapter 05).</summary>
    internal TimeSpan ResolverTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Loads the pictures of the <c>image</c> elements of one interpretation (spec 14 section 6.9.1 and 6.9.11, FR-IMG-518, RR-IMG-012,
/// TR-IMG-013): <c>data:</c> URIs (base64 and percent-encoded) of raster formats and SVG are decoded; any other reference goes
/// through the <see cref="IResourceResolver"/> and is blocked with PS1412 when there is none or it refuses. Nothing here opens a file or
/// a socket.
/// </summary>
/// <remarks>
/// <para>
/// <b>Formats.</b> The format comes from the bytes (<see cref="ImageSniffer.DetectFormat"/>), never from the media type or the file
/// name. An SVG is loaded with <see cref="SvgDocument.Load"/> and handed back for interpretation; every other format goes to
/// <see cref="RasterImage.Decode(ReadOnlySpan{byte}, DecodeOptions?, CancellationToken)"/> with the image limits, which reports PS1404
/// for a format without a decoder (a metafile, for example) and PS1402 for damaged data; the picture is then absent and the element
/// renders nothing.
/// </para>
/// <para>
/// <b>Limits.</b> SVG documents inside each other nest at most <c>MaxNestedImages</c> deep (the catalog limit <c>MaxMetafileNesting</c>),
/// and one source loads at most <c>MaxSvgUseExpansions</c> documents, so that a document that references itself or many copies of a
/// nested document cannot multiply the work: PS1416, and the picture is absent. A nested SVG may only load <c>data:</c> URIs
/// (<see cref="SvgImageContent.AllowsExternalResources"/>), so a cycle through external references cannot form. Content is cached per
/// <c>image</c> element and per short reference, so that a <c>use</c> that instantiates an <c>image</c> many times decodes it once.
/// </para>
/// <para>
/// <b>The resolver is asynchronous, interpretation is not.</b> A call waits for the resolver on the calling thread, bounded by
/// <see cref="SvgImageOptions.ResolverTimeout"/> and the token. Redirects are followed up to five times; content is read through
/// a <see cref="LimitedReadStream"/> of <c>MaxExternalResourceBytes</c>; a resolver that throws or whose content cannot be read counts as
/// not found (PS1405), as chapter 05 FR-DIA-240 says. A caller that runs interpretation under a synchronization context that can
/// deadlock moves the call to a pool thread.
/// </para>
/// <para>An instance belongs to one interpretation, is not safe for concurrent use, and owns the pictures that it returns.</para>
/// </remarks>
internal sealed class SvgImageSource : IDisposable
{
    private const int MaxRedirects = 5;

    // Longer references (data URIs) are cached per element only: hashing them for every lookup would cost more than the cache saves.
    private const int MaxCachedReferenceLength = 1024;

    private const int MaxKeyLength = 256;

    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));
    private static readonly string[] s_acceptedMediaTypes = ["image/*"];

    private readonly SvgImageOptions _options;
    private readonly DiagnosticsReporter _reporter;
    private readonly SvgLimits _limits;
    private readonly long _maxExternalBytes;
    private readonly Dictionary<SvgElement, SvgImageContent?> _byElement = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, SvgImageContent?> _byReference = new(StringComparer.Ordinal);
    private readonly List<SvgImageContent> _owned = [];
    private int _documentCount;
    private bool _disposed;

    /// <summary>Initializes the source of one interpretation, reporting to a reporter made from <see cref="SvgImageOptions.Diagnostics"/>.</summary>
    /// <param name="options">The options.</param>
    internal SvgImageSource(SvgImageOptions options)
        : this(options, new DiagnosticsReporter((options ?? throw new ArgumentNullException(nameof(options))).Diagnostics ?? DiagnosticsSinks.Null))
    {
    }

    /// <summary>Initializes the source of one interpretation.</summary>
    /// <param name="options">The options.</param>
    /// <param name="reporter">The reporter that receives PS1402, PS1405, PS1410, PS1411, PS1412 and PS1416.</param>
    internal SvgImageSource(SvgImageOptions options, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(reporter);
        _options = options;
        _reporter = reporter;
        _limits = new SvgLimits(options.Limits, reporter);
        _maxExternalBytes = options.Limits.ToResourceLimits().MaxExternalResourceBytes;
    }

    /// <summary>Gets the number of SVG documents that this source loaded.</summary>
    internal int LoadedDocumentCount => _documentCount;

    /// <summary>
    /// Loads the picture of an <c>image</c> element (FR-IMG-518).
    /// </summary>
    /// <param name="image">The <c>image</c> element.</param>
    /// <param name="depth">The number of SVG documents that the element lies inside of through <c>image</c> references: 0 for the document that is interpreted, <see cref="SvgImageContent.NestingLevel"/> for a document that was loaded by this source.</param>
    /// <param name="ct">The token that cancels the load.</param>
    /// <returns>The picture, or <see langword="null"/> when the element has no usable reference, it was blocked or could not be read, or a limit stopped it; the element then renders nothing and the cause was reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is negative.</exception>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and <see cref="ImageLimits.Action"/> is <see cref="LimitAction.Fail"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal SvgImageContent? Load(SvgElement image, int depth, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        ObjectDisposedException.ThrowIf(_disposed, this);
        ct.ThrowIfCancellationRequested();
        if (_byElement.TryGetValue(image, out SvgImageContent? known))
        {
            return known;
        }

        SvgImageContent? content = LoadCore(image, depth, ct);
        _byElement[image] = content;
        return content;
    }

    /// <summary>Disposes the pictures that the source loaded.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (SvgImageContent content in _owned)
        {
            content.Dispose();
        }

        _owned.Clear();
        _byElement.Clear();
        _byReference.Clear();
    }

    private static string Truncate(string text)
    {
        return text.Length <= MaxKeyLength ? text : text[..MaxKeyLength];
    }

    private static T Wait<T>(ValueTask<T> task)
    {
        // The resolver is asynchronous and interpretation is not (spec 14 section 3.5): the wait is the one place where they meet.
        return task.IsCompletedSuccessfully ? task.Result : task.AsTask().GetAwaiter().GetResult();
    }

    private SvgImageContent? LoadCore(SvgElement image, int depth, CancellationToken ct)
    {
        string href = image.GetAttribute(SvgNames.Href)?.Trim(' ', '\t', '\r', '\n', '\f') ?? string.Empty;
        if (href.Length == 0)
        {
            return null;
        }

        if (href[0] == '#')
        {
            // A reference to an element of the same document is an SVG 2 feature that images do not need.
            Report(DiagnosticDescriptors.SvgFeatureIgnored, "image fragment");
            return null;
        }

        if (DataUri.IsDataUri(href))
        {
            byte[]? data = DecodeDataUri(href);
            return data is null ? null : Create(data, depth, ct);
        }

        string? key = href.Length <= MaxCachedReferenceLength ? (depth > 0 ? "n:" : "r:") + href : null;
        if (key is not null && _byReference.TryGetValue(key, out SvgImageContent? cached))
        {
            return cached;
        }

        byte[]? bytes = Fetch(href, depth, ct);
        SvgImageContent? content = bytes is null ? null : Create(bytes, depth, ct);
        if (key is not null)
        {
            _byReference[key] = content;
        }

        return content;
    }

    private byte[]? DecodeDataUri(string href)
    {
        switch (DataUri.TryDecode(href, _maxExternalBytes, out DataUriContent? content))
        {
            case DataUriStatus.Decoded:
                return content!.Bytes.ToArray();
            case DataUriStatus.TooLarge:
                _limits.Exceeded(LimitIds.MaxExternalResourceBytes, _maxExternalBytes, _maxExternalBytes + 1, s_location);
                return null;
            default:
                Report(DiagnosticDescriptors.ImageDataCorrupt, "image data uri");
                return null;
        }
    }

    // Reaches an external reference through the resolver (FR-IMG-518, FR-DIA-230): the redirect loop and the answers of FR-DIA-233.
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A resolver exception is isolated and the reference counts as not found (FR-DIA-240).")]
    private byte[]? Fetch(string href, int depth, CancellationToken ct)
    {
        if (depth > 0 || _options.Resolver is not { } resolver)
        {
            // A nested SVG is in the secure static mode and loads nothing external; without a resolver nothing can be loaded.
            Report(DiagnosticDescriptors.ExternalImageResourceBlocked, "image " + Truncate(href));
            return null;
        }

        string target = href;
        Uri? resolvedUri = ResolveUri(href, _options.BaseUri);
        for (int redirects = 0; ; redirects++)
        {
            var request = new ResourceRequest(
                GetKind(target),
                ResourcePurpose.Render,
                target,
                resolvedUri,
                _options.BaseUri,
                null,
                null,
                null,
                s_acceptedMediaTypes,
                _maxExternalBytes);
            ResourceResolution? resolution;
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                linked.CancelAfter(_options.ResolverTimeout);
                try
                {
                    resolution = Wait(resolver.ResolveAsync(request, linked.Token));
                    switch (resolution)
                    {
                        case ResourceResolution.Provided provided:
                            return Read(provided.Content, href, linked.Token);
                        case ResourceResolution.Redirect redirect:
                            if (redirects >= MaxRedirects)
                            {
                                Report(DiagnosticDescriptors.ExternalImageResourceBlocked, "image " + Truncate(href));
                                return null;
                            }

                            target = redirect.Target.OriginalString;
                            resolvedUri = redirect.Target.IsAbsoluteUri
                                ? redirect.Target
                                : (resolvedUri is not null && Uri.TryCreate(resolvedUri, redirect.Target, out Uri? joined) ? joined : null);
                            continue;
                        case ResourceResolution.Skip:
                            return null;
                        case ResourceResolution.NotFound:
                            Report(DiagnosticDescriptors.LinkedImageUnresolved, "image " + Truncate(href));
                            return null;
                        default:
                            // Denied, UseDefault (no resolver of a chain handled it) or a resolver that answered nothing.
                            Report(DiagnosticDescriptors.ExternalImageResourceBlocked, "image " + Truncate(href));
                            return null;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (ResourceLimitExceededException) when (!_limits.IsStrict)
                {
                    // The limited stream reported the limit; the picture is dropped.
                    return null;
                }
                catch (Exception exception) when (exception is not ResourceLimitExceededException)
                {
                    Report(DiagnosticDescriptors.LinkedImageUnresolved, "image " + Truncate(href));
                    return null;
                }
            }
        }
    }

    private byte[]? Read(ResourceContent content, string href, CancellationToken token)
    {
        if (content.Length is { } declared && declared > _maxExternalBytes)
        {
            _limits.Exceeded(LimitIds.MaxExternalResourceBytes, _maxExternalBytes, declared, s_location);
            return null;
        }

        using Stream stream = Wait(content.OpenAsync(token));
        using var limited = new LimitedReadStream(stream, _maxExternalBytes, LimitIds.MaxExternalResourceBytes, _reporter, s_location, leaveOpen: true);
        int capacity = content.Length is { } length ? (int)Math.Min(length, 1 << 24) : 0;
        using var buffer = new MemoryStream(capacity);
        limited.CopyTo(buffer);
        if (buffer.Length == 0)
        {
            Report(DiagnosticDescriptors.LinkedImageUnresolved, "image " + Truncate(href));
            return null;
        }

        return buffer.ToArray();
    }

    private static Uri? ResolveUri(string href, Uri? baseUri)
    {
        if (Uri.TryCreate(href, UriKind.Absolute, out Uri? absolute) && absolute.IsAbsoluteUri && absolute.Scheme.Length > 1)
        {
            return absolute;
        }

        return baseUri is { IsAbsoluteUri: true } && Uri.TryCreate(baseUri, href, out Uri? joined) ? joined : null;
    }

    private static ResourceKind GetKind(string target)
    {
        int end = target.AsSpan().IndexOfAny('?', '#');
        ReadOnlySpan<char> path = end < 0 ? target : target.AsSpan(0, end);
        return path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".svgz", StringComparison.OrdinalIgnoreCase)
            ? ResourceKind.SvgImage
            : ResourceKind.Image;
    }

    private SvgImageContent? Create(byte[] data, int depth, CancellationToken ct)
    {
        return ImageSniffer.DetectFormat(data) == ImageFormat.Svg ? CreateSvg(data, depth, ct) : CreateRaster(data, depth, ct);
    }

    private SvgImageContent? CreateRaster(byte[] data, int depth, CancellationToken ct)
    {
        var options = new DecodeOptions { Limits = _options.Limits, Diagnostics = _options.Diagnostics, ApplyOrientation = true };
        try
        {
            return Own(SvgImageContent.FromRaster(RasterImage.Decode(data, options, ct), depth));
        }
        catch (ImageDecodeException)
        {
            // The decoder reported PS1402 or PS1404 before it threw.
            return null;
        }
    }

    private SvgImageContent? CreateSvg(byte[] data, int depth, CancellationToken ct)
    {
        int level = depth + 1;
        if (level > _options.Limits.MaxNestedImages)
        {
            _limits.Exceeded(LimitIds.MaxMetafileNesting, _options.Limits.MaxNestedImages, level, s_location);
            return null;
        }

        if (_documentCount >= _options.Limits.MaxSvgUseExpansions)
        {
            _limits.Exceeded(SvgUseExpander.ExpansionsId, _options.Limits.MaxSvgUseExpansions, (long)_documentCount + 1, s_location);
            return null;
        }

        _documentCount++;
        try
        {
            var document = SvgDocument.Load(data, new SvgLoadOptions { Limits = _options.Limits, Diagnostics = _options.Diagnostics }, ct);
            (double width, double height) = SvgImageElement.GetIntrinsicSize(document);
            return Own(SvgImageContent.FromSvg(document, width, height, level));
        }
        catch (ImageDecodeException)
        {
            // The loader reported PS1402: a nested SVG that cannot be read has no raster fallback and renders nothing.
            return null;
        }
    }

    private SvgImageContent Own(SvgImageContent content)
    {
        _owned.Add(content);
        return content;
    }

    private void Report(DiagnosticDescriptor descriptor, string key)
    {
        if (_reporter.IsEnabled(descriptor))
        {
            _reporter.Report(descriptor, s_location, deduplicationKey: key);
        }
    }
}

/// <summary>Where an <c>image</c> element puts its picture: the viewport transform and clip, and the interpolation (spec 14 section 6.9.4, FR-IMG-518, RR-IMG-012).</summary>
/// <remarks>
/// <see cref="Viewport"/>'s transform maps the pixel space of the picture, <c>(0, 0)</c> to <c>(Width, Height)</c>, to the user space of the
/// element; when <see cref="SvgViewport.Clips"/> is set the picture is clipped to <see cref="SvgViewport.Bounds"/>.
/// </remarks>
/// <param name="Viewport">The viewport that places the picture; not renderable when the element has a zero or negative size.</param>
/// <param name="Interpolation">The resampling filter that <c>image-rendering</c> asks for.</param>
internal readonly record struct SvgImagePlacement(SvgViewport Viewport, ImageInterpolation Interpolation)
{
    /// <summary>Gets a value that tells whether the picture is drawn.</summary>
    internal bool IsRenderable => Viewport.IsRenderable;
}

/// <summary>The <c>image</c> element: placement of its picture by <c>x</c>, <c>y</c>, <c>width</c>, <c>height</c> and <c>preserveAspectRatio</c>, and the intrinsic size of an SVG.</summary>
internal static class SvgImageElement
{
    private const double DefaultWidth = 300.0;
    private const double DefaultHeight = 150.0;

    /// <summary>
    /// Places the picture of an <c>image</c> element (FR-IMG-518, spec 14 section 6.9.4): <c>x</c> and <c>y</c> default to 0; a <c>width</c>
    /// or <c>height</c> that is absent, <c>auto</c> or not a length is the natural size (SVG 2), or follows from the other side and the
    /// natural aspect ratio; zero or negative disables rendering. The picture is fitted by <c>preserveAspectRatio</c> and clipped by
    /// <c>overflow</c> (<c>hidden</c> by the user-agent style sheet).
    /// </summary>
    /// <param name="image">The <c>image</c> element.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="context">The length context of the element.</param>
    /// <param name="naturalWidth">The natural width of the picture in pixels.</param>
    /// <param name="naturalHeight">The natural height of the picture in pixels.</param>
    /// <returns>The placement.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    internal static SvgImagePlacement Place(SvgElement image, SvgStyle style, in SvgLengthContext context, double naturalWidth, double naturalHeight)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(style);
        double x = context.Resolve(image.GetAttribute("x"), SvgLengthAxis.X, 0.0);
        double y = context.Resolve(image.GetAttribute("y"), SvgLengthAxis.Y, 0.0);
        bool hasWidth = TryResolveSize(image.GetAttribute("width"), context, SvgLengthAxis.X, out double width);
        bool hasHeight = TryResolveSize(image.GetAttribute("height"), context, SvgLengthAxis.Y, out double height);
        if (!(naturalWidth > 0.0 && naturalHeight > 0.0))
        {
            return new SvgImagePlacement(default, ImageInterpolation.Bilinear);
        }

        if (!hasWidth && !hasHeight)
        {
            width = naturalWidth;
            height = naturalHeight;
        }
        else if (!hasWidth)
        {
            width = height * naturalWidth / naturalHeight;
        }
        else if (!hasHeight)
        {
            height = width * naturalHeight / naturalWidth;
        }

        var viewport = SvgViewport.Create(
            x,
            y,
            width,
            height,
            new SvgViewBox(0.0, 0.0, naturalWidth, naturalHeight),
            SvgViewport.GetAspectRatio(image),
            SvgViewport.ClipsOverflow(style.GetValue(CssProperty.Overflow)));
        return new SvgImagePlacement(viewport, GetInterpolation(style.GetValue(CssProperty.ImageRendering)));
    }

    /// <summary>Maps an <c>image-rendering</c> value to the resampling filter (RR-IMG-012): <c>pixelated</c>, <c>crisp-edges</c> and <c>optimizeSpeed</c> sample the nearest pixel, <c>optimizeQuality</c> is bicubic, <c>high-quality</c> is the high-quality filter, anything else (<c>auto</c>, <c>smooth</c>) is bilinear.</summary>
    /// <param name="value">The computed value of the property.</param>
    /// <returns>The filter.</returns>
    internal static ImageInterpolation GetInterpolation(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ReadOnlySpan<char> keyword = value.AsSpan().Trim();
        if (keyword.Equals("pixelated", StringComparison.OrdinalIgnoreCase)
            || keyword.Equals("crisp-edges", StringComparison.OrdinalIgnoreCase)
            || keyword.Equals("optimizeSpeed", StringComparison.OrdinalIgnoreCase))
        {
            return ImageInterpolation.Nearest;
        }

        if (keyword.Equals("optimizeQuality", StringComparison.OrdinalIgnoreCase))
        {
            return ImageInterpolation.Bicubic;
        }

        return keyword.Equals("high-quality", StringComparison.OrdinalIgnoreCase) ? ImageInterpolation.HighQuality : ImageInterpolation.Bilinear;
    }

    /// <summary>
    /// Gets the intrinsic size of an SVG document in pixels (spec 14 section 6.1.9): the root <c>width</c> and <c>height</c> when they
    /// are absolute lengths; a missing side follows from the other and the <c>viewBox</c>; without them the size of the <c>viewBox</c>;
    /// else 300 by 150.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The width and the height; both positive and finite.</returns>
    internal static (double Width, double Height) GetIntrinsicSize(SvgDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        SvgElement root = document.Root;
        double width = ReadAbsoluteLength(root.GetAttribute("width"));
        double height = ReadAbsoluteLength(root.GetAttribute("height"));
        bool hasWidth = !double.IsNaN(width);
        bool hasHeight = !double.IsNaN(height);
        if (hasWidth && hasHeight)
        {
            return (width, height);
        }

        if (SvgViewport.GetViewBox(root) is { IsEmpty: false } box)
        {
            double w = hasWidth ? width : (hasHeight ? height * box.Width / box.Height : box.Width);
            double h = hasHeight ? height : (hasWidth ? width * box.Height / box.Width : box.Height);
            if (double.IsFinite(w) && double.IsFinite(h) && w > 0.0 && h > 0.0)
            {
                return (w, h);
            }
        }

        return (hasWidth ? width : DefaultWidth, hasHeight ? height : DefaultHeight);
    }

    private static bool TryResolveSize(string? text, in SvgLengthContext context, SvgLengthAxis axis, out double size)
    {
        size = 0.0;
        if (text is null || !SvgLength.TryParse(text, out SvgLength length))
        {
            return false;
        }

        size = context.Resolve(length, axis);
        return true;
    }

    // An absolute length (no em, ex or percentage) as pixels, or NaN.
    private static double ReadAbsoluteLength(string? text)
    {
        if (text is null || !SvgLength.TryParse(text, out SvgLength length)
            || length.Unit is SvgLengthUnit.Em or SvgLengthUnit.Ex or SvgLengthUnit.Percent || !(length.Value > 0.0))
        {
            return double.NaN;
        }

        double pixels = length.Value * SvgUnits.GetAbsoluteFactor(length.Unit);
        return double.IsFinite(pixels) && pixels > 0.0 ? pixels : double.NaN;
    }
}

/// <summary>
/// The raster fallback of an SVG reference (spec 14 section 4.21, FR-IMG-096, RR-IMG-013): an SVG that cannot be loaded, because of a
/// fatal error before any content, renders as the raster image of the reference.
/// </summary>
internal static class SvgRootFallback
{
    /// <summary>
    /// Loads the SVG of a reference, or its raster fallback (RR-IMG-013). The SVG is preferred when it loads (FR-IMG-096); a fatal error
    /// (<see cref="ImageDecodeException"/>, PS1402, reported by the loader) selects the fallback, which is decoded with the same limits.
    /// </summary>
    /// <param name="svg">The bytes of the SVG or SVGZ document.</param>
    /// <param name="fallback">The bytes of the raster fallback; empty when the reference has none.</param>
    /// <param name="limits">The limits of the load and of the decode.</param>
    /// <param name="diagnostics">The sink of the load, or <see langword="null"/>.</param>
    /// <param name="preferSvg"><see langword="false"/> to use the fallback even though the SVG would load (<c>RenderOptions.PreferSvg</c>); an SVG is still used when there is no fallback.</param>
    /// <param name="ct">The token that cancels the load.</param>
    /// <returns>The picture, which the caller disposes; <see langword="null"/> when neither the SVG nor a fallback can be used.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and <see cref="ImageLimits.Action"/> is <see cref="LimitAction.Fail"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static SvgImageContent? Load(ReadOnlySpan<byte> svg, ReadOnlySpan<byte> fallback, ImageLimits limits, IDiagnosticsSink? diagnostics, bool preferSvg, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(limits);
        if (preferSvg || fallback.IsEmpty)
        {
            try
            {
                var document = SvgDocument.Load(svg, new SvgLoadOptions { Limits = limits, Diagnostics = diagnostics }, ct);
                (double width, double height) = SvgImageElement.GetIntrinsicSize(document);
                return SvgImageContent.FromSvg(document, width, height, 0);
            }
            catch (ImageDecodeException) when (!fallback.IsEmpty)
            {
                // A fatal error before content: the raster fallback stands in for the SVG.
            }
            catch (ImageDecodeException)
            {
                return null;
            }
        }

        try
        {
            return SvgImageContent.FromRaster(RasterImage.Decode(fallback, new DecodeOptions { Limits = limits, Diagnostics = diagnostics, ApplyOrientation = true }, ct), 0);
        }
        catch (ImageDecodeException)
        {
            return null;
        }
    }
}
