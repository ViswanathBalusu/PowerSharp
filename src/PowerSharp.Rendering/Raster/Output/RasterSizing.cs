// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Output;

/// <summary>The pixel size of an output image and the scales that map the page onto it.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="ScaleX">The pixels per point horizontally: width ÷ page width.</param>
/// <param name="ScaleY">The pixels per point vertically.</param>
internal readonly record struct RasterSize(int Width, int Height, double ScaleX, double ScaleY)
{
    /// <summary>Gets the effective DPI, 72 × the horizontal scale.</summary>
    internal float Dpi => DpiX;

    /// <summary>Gets the horizontal resolution of the file metadata.</summary>
    internal float DpiX => (float)(72.0 * ScaleX);

    /// <summary>Gets the vertical resolution of the file metadata; it differs from the horizontal one only for stretched outputs.</summary>
    internal float DpiY => (float)(72.0 * ScaleY);

    /// <summary>Gets the device transform S(k_x, k_y) of spec 25 section 6.1.</summary>
    internal Matrix3x2 DeviceTransform => Matrix3x2.CreateScale((float)ScaleX, (float)ScaleY);
}

/// <summary>Resolves the pixel size of a page (spec 25 sections 4.13 and 6.1, FR-RAS-280, FR-RAS-281, FR-RAS-284, T25.09.02).</summary>
internal static class RasterSizing
{
    // Sides above this are cut before the conversion to integers; the surface size policy reports them.
    private const double LargestSide = 1L << 40;

    /// <summary>Resolves the size of the output of a page.</summary>
    /// <param name="pageSizePoints">The page size in points.</param>
    /// <param name="options">The validated options.</param>
    /// <param name="limits">The raster limits.</param>
    /// <param name="budget">The budget, which holds the action of the limits.</param>
    /// <param name="location">Where the diagnostics point.</param>
    /// <returns>The pixel size after the surface size policy.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option or the page size is invalid.</exception>
    /// <exception cref="ResourceLimitExceededException">The size exceeds a limit whose action is to fail.</exception>
    internal static RasterSize Resolve(SizeF pageSizePoints, RasterOptions options, RasterLimits limits, ResourceBudget budget, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(budget);
        options.Validate();
        double w = pageSizePoints.Width;
        double h = pageSizePoints.Height;
        if (!(w > 0.0 && h > 0.0 && double.IsFinite(w) && double.IsFinite(h)))
        {
            throw new ArgumentException("The page size must be positive and finite.", nameof(pageSizePoints));
        }

        (double width, double height) = GetSides(w, h, options);
        SurfaceSize size = SurfaceSizePolicy.Resolve(Pixels(width), Pixels(height), limits, budget, location);
        return new RasterSize(size.Width, size.Height, size.Width / w, size.Height / h);
    }

    /// <summary>Gets the unrounded sides in pixels of the output of a page, before the limits.</summary>
    /// <param name="w">The width of the page in points, above 0.</param>
    /// <param name="h">The height of the page in points, above 0.</param>
    /// <param name="options">Options whose sizes are positive.</param>
    internal static (double Width, double Height) GetSides(double w, double h, RasterOptions options)
    {
        // Products are formed before quotients, so that an exact half stays one.
        double width;
        double height;
        if (options.Width is { } wanted && options.Height is { } tall)
        {
            if (!options.PreserveAspectRatio)
            {
                (width, height) = (wanted, tall);
            }
            else if (wanted * h <= tall * w)
            {
                (width, height) = (wanted, h * wanted / w);
            }
            else
            {
                (width, height) = (w * tall / h, tall);
            }
        }
        else if (options.Width is { } only)
        {
            (width, height) = (only, h * only / w);
        }
        else if (options.Height is { } high)
        {
            (width, height) = (w * high / h, high);
        }
        else if (options.Scale is { } scale)
        {
            (width, height) = (w * scale, h * scale);
        }
        else
        {
            (width, height) = (w * options.Dpi / 72.0, h * options.Dpi / 72.0);
        }

        if (options.MaxLongEdge is { } cap && Math.Max(width, height) is var longest && longest > cap)
        {
            (width, height) = (width * cap / longest, height * cap / longest);
        }

        return (width, height);
    }

    private static long Pixels(double side)
    {
        return (long)Math.Clamp(Math.Round(side, MidpointRounding.AwayFromZero), 1.0, LargestSide);
    }
}
