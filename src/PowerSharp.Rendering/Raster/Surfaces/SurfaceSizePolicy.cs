// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>
/// The size of an output surface after the limits were applied, with the layout of its pixels (spec 25 section 4.2, FR-RAS-022).
/// </summary>
/// <param name="Width">The width in pixels; at least 1 and at most the limit <c>MaxRenderDimension</c>.</param>
/// <param name="Height">The height in pixels; at least 1 and at most the limit <c>MaxRenderDimension</c>.</param>
/// <param name="StrideBytes">The distance in bytes between two rows of an 8-bit surface of this size, a multiple of 64.</param>
/// <param name="LengthBytes">
/// The bytes of such a surface, <paramref name="StrideBytes"/> × <paramref name="Height"/>; <see cref="long.MaxValue"/> when that
/// product would overflow. The surface pool refuses a length that no array can hold (<c>MemoryBudgetBytes</c>, PS0511).
/// </param>
/// <param name="IsReduced"><see langword="true"/> when the size is smaller than the requested one.</param>
internal readonly record struct SurfaceSize(int Width, int Height, long StrideBytes, long LengthBytes, bool IsReduced);

/// <summary>
/// Applies the output-size limits <c>MaxRenderPixels</c> and <c>MaxRenderDimension</c> to a requested surface size before anything
/// is allocated (spec 25 section 4.2, FR-RAS-022, FR-RAS-380, FR-RAS-382; spec 05 RR-DIA-004).
/// </summary>
/// <remarks>
/// <para>
/// A request within both limits is returned unchanged. Otherwise the action of each exceeded limit decides, as it does for every
/// catalog limit (spec 05 section 8): with <c>Fail</c> the request is refused with a <see cref="ResourceLimitExceededException"/>
/// (PS0511) that names the limit, its configured value and the observed value, the pixel count first; with <c>Clamp</c> both
/// sides shrink by the same factor to the largest size that fits (rounded down, at least 1) and one PS2501 reports the requested
/// and the used size. When both limits are exceeded and clamp, the smaller of the two results is used. The limits and their actions
/// are those of the <see cref="ResourceBudget"/>; <see cref="RasterLimits"/> may hold other values than the budget's limits (tests,
/// <see cref="RasterBackendOptions"/>), and then the values of the view win.
/// </para>
/// <para>
/// A limit that is below 1 cannot be met by any surface, so a request that exceeds it fails even under <c>Clamp</c>. All size
/// arithmetic is exact: sides are <see cref="long"/> (so a caller can pass what it computed without narrowing), a product that
/// would overflow <see cref="long"/> saturates for the report, and the scaling of a side uses 128-bit integers.
/// </para>
/// </remarks>
internal static class SurfaceSizePolicy
{
    /// <summary>Applies the limits to a requested size.</summary>
    /// <param name="requestedWidth">The requested width in pixels; at least 1.</param>
    /// <param name="requestedHeight">The requested height in pixels; at least 1.</param>
    /// <param name="limits">The raster limits; <c>MaxRenderPixels</c> and <c>MaxRenderDimension</c> are used.</param>
    /// <param name="budget">The budget of the operation: its limits give the actions, its reporter receives PS2501 and PS0511.</param>
    /// <param name="location">Where the request arose, or <see langword="null"/>.</param>
    /// <returns>The size to allocate, which is within both limits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="budget"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="requestedWidth"/> or <paramref name="requestedHeight"/> is below 1.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// A limit is exceeded and its action is <c>Fail</c>, or no surface can fit its value; PS0511 was reported first.
    /// </exception>
    internal static SurfaceSize Resolve(
        long requestedWidth,
        long requestedHeight,
        RasterLimits limits,
        ResourceBudget budget,
        DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentOutOfRangeException.ThrowIfLessThan(requestedWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(requestedHeight, 1);

        long maxPixels = limits.MaxRenderPixels;
        long maxDimension = limits.MaxRenderDimension;
        long pixels = SaturatingProduct(requestedWidth, requestedHeight);
        long longestSide = Math.Max(requestedWidth, requestedHeight);
        bool pixelsExceeded = pixels > maxPixels;
        bool dimensionExceeded = longestSide > maxDimension;
        if (!pixelsExceeded && !dimensionExceeded)
        {
            return Layout((int)requestedWidth, (int)requestedHeight, reduced: false);
        }

        // The pixel count is judged first, so a request that exceeds both limits names MaxRenderPixels.
        if (pixelsExceeded && (maxPixels < 1 || budget.Limits.GetAction(LimitIds.MaxRenderPixels) == LimitAction.Fail))
        {
            budget.Diagnostics.ThrowLimitExceeded(LimitIds.MaxRenderPixels, maxPixels, pixels, location);
        }

        if (dimensionExceeded && (maxDimension < 1 || budget.Limits.GetAction(LimitIds.MaxRenderDimension) == LimitAction.Fail))
        {
            budget.Diagnostics.ThrowLimitExceeded(LimitIds.MaxRenderDimension, maxDimension, longestSide, location);
        }

        (long Width, long Height) used = (requestedWidth, requestedHeight);
        LimitId governing = pixelsExceeded ? LimitIds.MaxRenderPixels : LimitIds.MaxRenderDimension;
        if (pixelsExceeded)
        {
            used = FitPixels(requestedWidth, requestedHeight, maxPixels);
        }

        if (dimensionExceeded)
        {
            (long Width, long Height) fitted = FitDimension(requestedWidth, requestedHeight, longestSide, maxDimension);
            if (!pixelsExceeded || (UInt128)(ulong)fitted.Width * (ulong)fitted.Height < (UInt128)(ulong)used.Width * (ulong)used.Height)
            {
                governing = LimitIds.MaxRenderDimension;
            }

            // Both results keep the aspect ratio of the request, so the smaller side of each is the smaller scale.
            used = (Math.Min(used.Width, fitted.Width), Math.Min(used.Height, fitted.Height));
        }

        long configured = governing == LimitIds.MaxRenderPixels ? maxPixels : maxDimension;
        budget.Diagnostics.Report(
            DiagnosticDescriptors.RenderDimensionReduced,
            location,
            [
                new KeyValuePair<string, string>("requested", Describe(requestedWidth, requestedHeight)),
                new KeyValuePair<string, string>("used", Describe(used.Width, used.Height)),
                new KeyValuePair<string, string>("limit", governing.Name),
                new KeyValuePair<string, string>("configured", MessageText.Invariant(configured)),
            ]);
        return Layout((int)used.Width, (int)used.Height, reduced: true);
    }

    /// <summary>
    /// Scales a size so that its longer side is <paramref name="maxDimension"/> and the other side keeps the aspect ratio, rounded down to
    /// at least 1. Integer arithmetic: the result is exact.
    /// </summary>
    private static (long Width, long Height) FitDimension(long width, long height, long longestSide, long maxDimension)
    {
        return (ScaleSide(width, maxDimension, longestSide), ScaleSide(height, maxDimension, longestSide));
    }

    private static long ScaleSide(long side, long numerator, long denominator)
    {
        UInt128 scaled = (UInt128)(ulong)side * (ulong)numerator / (ulong)denominator;
        return scaled < 1 ? 1 : (long)(ulong)scaled;
    }

    /// <summary>
    /// Scales a size by the factor √(<paramref name="maxPixels"/> ÷ (width × height)) so that both sides shrink alike and the area is at
    /// most <paramref name="maxPixels"/>. Each side is rounded down to at least 1; a side that stays at 1 leaves the other one at most
    /// <paramref name="maxPixels"/>. The correctly rounded square root and product make the result the same on every platform, and the
    /// final loop removes the one pixel of excess that rounding can leave.
    /// </summary>
    private static (long Width, long Height) FitPixels(long width, long height, long maxPixels)
    {
        double factor = Math.Sqrt((double)maxPixels / ((double)width * (double)height));
        long fittedWidth = Math.Max(1, (long)Math.Floor(width * factor));
        long fittedHeight = Math.Max(1, (long)Math.Floor(height * factor));
        if (fittedWidth == 1)
        {
            fittedHeight = Math.Min(fittedHeight, maxPixels);
        }
        else if (fittedHeight == 1)
        {
            fittedWidth = Math.Min(fittedWidth, maxPixels);
        }

        while ((UInt128)(ulong)fittedWidth * (ulong)fittedHeight > (ulong)maxPixels)
        {
            if (fittedWidth >= fittedHeight)
            {
                fittedWidth--;
            }
            else
            {
                fittedHeight--;
            }
        }

        return (fittedWidth, fittedHeight);
    }

    private static SurfaceSize Layout(int width, int height, bool reduced)
    {
        (long stride, long length) = SurfacePool.ComputeLayout(width, height, Surface.BytesPerPixel);
        return new SurfaceSize(width, height, stride, length, reduced);
    }

    /// <summary>Multiplies two positive sizes; saturates at <see cref="long.MaxValue"/> instead of overflowing (FR-RAS-382).</summary>
    private static long SaturatingProduct(long left, long right)
    {
        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }

    private static string Describe(long width, long height)
    {
        return MessageText.Invariant(width) + " x " + MessageText.Invariant(height);
    }
}
