// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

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

    /// <summary>Gets the options with every member at its default.</summary>
    public static RasterBackendOptions Default { get; } = new();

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
    /// Gets the sink that receives the diagnostics of the backend (<c>PS2501</c>, <c>PS2502</c>, <c>PS2503</c>), or
    /// <see langword="null"/> (the default) to report nothing.
    /// </summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>
    /// Gets the most bytes of glyph coverage masks that the backend keeps for re-use between renders (FR-RAS-093). The default is
    /// <see cref="DefaultGlyphCacheBytes"/>; 0 disables the cache. It must not be negative.
    /// </summary>
    public long GlyphCacheBytes { get; init; } = DefaultGlyphCacheBytes;

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="Limits"/> is <see langword="null"/> or has a negative or not-a-number limit, or <see cref="GlyphCacheBytes"/> is
    /// negative; <see cref="ArgumentException.ParamName"/> is the name of the property.
    /// </exception>
    public void Validate()
    {
        RasterLimits? limits = Limits;
        if (limits is null)
        {
            throw new ArgumentException("The value must not be null.", nameof(Limits));
        }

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
