// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures;

/// <summary>
/// The natural size of an image by the rules of spec 14 section 6.1 (FR-IMG-005): a raster image is its pixel size divided
/// by its resolution, 96 DPI when the header states none; a vector image (EMF, WMF, SVG, PICT) is the intrinsic size in
/// points that the sniffer computed. It works on the header facts of <see cref="ImageSniffer"/>, which <see cref="PresentationImage"/> reads; pixels are never decoded.
/// </summary>
internal static class ImageNaturalSize
{
    /// <summary>The resolution of an image whose header states none (spec 14 section 6.1).</summary>
    internal const double DefaultDpi = 96.0;

    // DPI values outside this range are unspecified (spec 14 section 6.1); the sniffer already reports them as 0.
    private const double MinDpi = 1.0;
    private const double MaxDpi = 100_000.0;

    // The largest extent in points whose EMU value fits comfortably in a Length; larger vector sizes are treated as unknown.
    private const double MaxPoints = 1e12;

    /// <summary>Gets the natural size that header facts describe.</summary>
    /// <param name="info">The header facts.</param>
    /// <returns>The size in EMU, or <see langword="null"/> when the header gives no positive size.</returns>
    internal static Size2D? FromInfo(ImageInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (info.VectorSizePoints is { } points)
        {
            return IsUsablePoints(points.Width) && IsUsablePoints(points.Height)
                ? new Size2D(Length.FromPoints(points.Width), Length.FromPoints(points.Height))
                : null;
        }

        if (info.PixelWidth <= 0 || info.PixelHeight <= 0)
        {
            return null;
        }

        (double dpiX, double dpiY) = Resolution(info);
        return new Size2D(PixelsToLength(info.PixelWidth, dpiX), PixelsToLength(info.PixelHeight, dpiY));
    }

    /// <summary>Gets the resolution of a raster image: what one axis alone states applies to both, and none gives 96 DPI (spec 14 section 6.1).</summary>
    /// <param name="info">The header facts.</param>
    /// <returns>The pixels per inch of the two axes.</returns>
    internal static (double X, double Y) Resolution(ImageInfo info)
    {
        double dpiX = IsValidDpi(info.DpiX) ? info.DpiX : IsValidDpi(info.DpiY) ? info.DpiY : DefaultDpi;
        return (dpiX, IsValidDpi(info.DpiY) ? info.DpiY : dpiX);
    }

    private static bool IsValidDpi(double dpi)
    {
        return dpi >= MinDpi && dpi <= MaxDpi;
    }

    private static bool IsUsablePoints(float points)
    {
        return points > 0f && points <= MaxPoints;
    }

    private static Length PixelsToLength(int pixels, double dpi)
    {
        // At least 1 DPI and at most int.MaxValue pixels, so the product stays far below the range of a long.
        return new Length((long)Math.Round(pixels * (double)Length.EmuPerInch / dpi, MidpointRounding.AwayFromZero));
    }
}
