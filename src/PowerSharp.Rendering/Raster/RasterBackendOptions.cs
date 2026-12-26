// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// The settings of a <see cref="ManagedRasterBackend"/>: its limits, the resource budget that its pooled surfaces are charged to, the
/// materializer that decodes images, the sink of its diagnostics and the budget of the glyph mask cache (spec 25 section 3.3,
/// FR-RAS-001).
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. The backend performs no I/O (FR-RAS-383): images come from
/// <see cref="ImageMaterializer"/> and nothing in these options names a file or a network location.
/// </remarks>
public sealed record RasterBackendOptions
{
    /// <summary>The default of <see cref="GlyphCacheBytes"/>: 16 MiB.</summary>
    public const long DefaultGlyphCacheBytes = 16L * 1024 * 1024;

    /// <summary>The default of <see cref="StrokeOutlineCacheBytes"/>: 4 MiB.</summary>
    public const long DefaultStrokeOutlineCacheBytes = 4L * 1024 * 1024;

    /// <summary>Gets the options with every member at its default.</summary>
    public static RasterBackendOptions Default { get; } = new();

    /// <summary>Gives options that decode pictures with the codecs of PowerSharp, for a host that draws the content of one store, such as the pages that an import reads.</summary>
    /// <param name="blobs">The store with the bytes of the pictures.</param>
    /// <returns>The options with an <see cref="ImageMaterializer"/> and every other member at its default.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="blobs"/> is <see langword="null"/>.</exception>
    public static RasterBackendOptions ForImagesOf(BlobStore blobs)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        return new RasterBackendOptions { ImageMaterializer = new Imaging.ImageMaterializer(new Imaging.ImageMaterializerOptions { Blobs = blobs }) };
    }

    /// <summary>Gets the limits of the rasterizer. The default is <see cref="RasterLimits.Default"/>; no limit may be negative.</summary>
    public RasterLimits Limits { get; init; } = RasterLimits.Default;

    /// <summary>
    /// Gets the resource budget of the operation that the backend renders for, which the pooled surfaces are charged to
    /// (FR-RAS-020, chapter 05), or <see langword="null"/> (the default) when the caller supplies one for each render.
    /// </summary>
    public ResourceBudget? Budget { get; init; }

    /// <summary>
    /// Gets the materializer that turns an image resource into pixels (FR-RAS-383), or <see langword="null"/> (the default) when the
    /// caller supplies the one of the imaging library for each render.
    /// </summary>
    public IImageMaterializer? ImageMaterializer { get; init; }

    /// <summary>
    /// Gets the sink that receives the diagnostics of the backend (<c>PS2501</c> to <c>PS2508</c>), or
    /// <see langword="null"/> (the default) to report nothing.
    /// </summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>
    /// Gets the most bytes of glyph coverage masks that the backend keeps for re-use between renders (FR-RAS-093). The cache is created
    /// with the <see cref="ManagedRasterBackend"/>, shared by all the renders of that instance (on any thread) and holds the 8-bit
    /// coverage of each mask plus a fixed charge for each entry; it evicts the least recently used masks to stay within this size and
    /// never changes the pixels. The default is <see cref="DefaultGlyphCacheBytes"/>; 0 disables the cache. It must not be negative.
    /// </summary>
    public long GlyphCacheBytes { get; init; } = DefaultGlyphCacheBytes;

    /// <summary>
    /// Gets the most bytes of stroke outline (8 bytes for each point and 12 for each contour) that a page keeps for strokes of the same
    /// path and style under the same 2 × 2 transform (FR-RAS-115). The cache is dropped at the end of each page and never changes the pixels.
    /// The default is <see cref="DefaultStrokeOutlineCacheBytes"/>; 0 disables the cache. It must not be negative.
    /// </summary>
    public long StrokeOutlineCacheBytes { get; init; } = DefaultStrokeOutlineCacheBytes;

    /// <summary>
    /// Gets the raster backends that <see cref="RasterOptions.Backend"/> chooses from. The default is
    /// <see cref="RasterBackendRegistry.ManagedOnly"/>; add the factory of the native core to use it (FR-RAS-353).
    /// </summary>
    public RasterBackendRegistry Backends { get; init; } = RasterBackendRegistry.ManagedOnly;

    /// <summary>Gets the output options of the pages of a document (<see cref="ManagedRasterBackend.RenderPage"/>). The default is a PNG at 96 dots per inch.</summary>
    public RasterOptions PageOptions { get; init; } = new();

    /// <summary>
    /// Gets what receives the pages of a document, in page order. It owns the images and disposes them. <see langword="null"/> (the default)
    /// is enough for <see cref="ManagedRasterBackend.Render(PowerSharp.Graphics.DisplayList, RasterOptions?, System.Threading.CancellationToken)"/>.
    /// </summary>
    public Action<RenderedImage>? PageSink { get; init; }

    /// <summary>
    /// Gets the SIMD width that the compositing kernels of the backend are forced to: 0 (scalar), 128, 256 or 512, or
    /// <see langword="null"/> to follow the hardware (FR-RAS-046, TR-RAS-011). The default is the value of the <see cref="AppContext"/>
    /// switch <c>PowerSharp.Rendering.Raster.ForceSimdWidth</c> read when the options are created, or <see langword="null"/> when it is
    /// not set. The output is byte-identical at every width (RR-RAS-012); the option exists for the equivalence tests and for diagnosing.
    /// </summary>
    internal int? ForcedSimdWidth { get; init; } = RasterSimd.ReadForcedWidthSwitch();

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="Backends"/> or <see cref="PageOptions"/> is <see langword="null"/> or not valid, <see cref="Limits"/> is <see langword="null"/> or has a negative or not-a-number limit, <see cref="GlyphCacheBytes"/> is
    /// negative, <see cref="StrokeOutlineCacheBytes"/> is negative, or <see cref="ForcedSimdWidth"/> is not 0, 128, 256 or 512; <see cref="ArgumentException.ParamName"/> is the name of the
    /// property.
    /// </exception>
    public void Validate()
    {
        RasterLimits? limits = Limits;
        if (limits is null)
        {
            throw new ArgumentException("The value must not be null.", nameof(Limits));
        }

        if (Backends is null)
        {
            throw new ArgumentException("The value must not be null.", nameof(Backends));
        }

        if (PageOptions is null)
        {
            throw new ArgumentException("The value must not be null.", nameof(PageOptions));
        }

        PageOptions.Validate();
        string? negative = FindNegativeLimit(limits);
        if (negative is not null)
        {
            throw new ArgumentException(negative, nameof(Limits));
        }

        if (GlyphCacheBytes < 0)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The value must not be negative, but is {GlyphCacheBytes}; use 0 to disable the cache."),
                nameof(GlyphCacheBytes));
        }

        if (StrokeOutlineCacheBytes < 0)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The value must not be negative, but is {StrokeOutlineCacheBytes}; use 0 to disable the cache."),
                nameof(StrokeOutlineCacheBytes));
        }

        if (ForcedSimdWidth is { } width && !RasterSimd.IsValidForcedWidth(width))
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The value must be 0, 128, 256 or 512, but is {width}; use null to follow the hardware."),
                nameof(ForcedSimdWidth));
        }
    }

    private static string? FindNegativeLimit(RasterLimits limits)
    {
        if (limits.MaxRenderPixels < 0)
        {
            return NegativeMessage(nameof(RasterLimits.MaxRenderPixels), limits.MaxRenderPixels);
        }

        if (limits.MaxRenderDimension < 0)
        {
            return NegativeMessage(nameof(RasterLimits.MaxRenderDimension), limits.MaxRenderDimension);
        }

        if (limits.MaxRasterIslandPixels < 0)
        {
            return NegativeMessage(nameof(RasterLimits.MaxRasterIslandPixels), limits.MaxRasterIslandPixels);
        }

        if (limits.MaxRasterLayerDepth < 0)
        {
            return NegativeMessage(nameof(RasterLimits.MaxRasterLayerDepth), limits.MaxRasterLayerDepth);
        }

        if (limits.MaxRasterLayerPixels < 0)
        {
            return NegativeMessage(nameof(RasterLimits.MaxRasterLayerPixels), limits.MaxRasterLayerPixels);
        }

        // Written so that NaN fails: every comparison with NaN is false.
        if (!(limits.MaxEffectRadiusPoints >= 0f))
        {
            return FormattableString.Invariant($"The limit {nameof(RasterLimits.MaxEffectRadiusPoints)} must not be negative or not a number, but is {limits.MaxEffectRadiusPoints}.");
        }

        return null;
    }

    private static string NegativeMessage(string limit, long value)
    {
        return FormattableString.Invariant($"The limit {limit} must not be negative, but is {value}.");
    }
}
