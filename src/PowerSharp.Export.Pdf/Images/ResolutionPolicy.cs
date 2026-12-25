// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>The sizes of pictures in pixels (spec 27 FR-PDF-149, FR-PDF-150, FR-PDF-158).</summary>
internal static class ResolutionPolicy
{
    /// <summary>A picture is reduced when it has more than this many times the pixels that suffice.</summary>
    public const double Threshold = 1.1;

    /// <summary>Gets the side lengths in inches of the parallelogram that the unit square becomes.</summary>
    /// <param name="placed">The matrix from the unit square to the space of the page.</param>
    /// <param name="userUnit">The size of one unit of that space in points.</param>
    /// <returns>The lengths of the sides along the first and the second axis of the picture.</returns>
    public static (double Width, double Height) PlacedInches(in PdfMatrix placed, double userUnit)
    {
        return (DeterministicMath.Hypot(placed.A, placed.B) * userUnit / 72, DeterministicMath.Hypot(placed.C, placed.D) * userUnit / 72);
    }

    /// <summary>Gets the pixels that a whole picture needs when a part of it fills a placed size.</summary>
    /// <param name="inches">The placed size.</param>
    /// <param name="source">The part of the picture that fills it.</param>
    /// <param name="resolution">The dots per inch that suffice.</param>
    /// <returns>The pixels, not rounded.</returns>
    public static (double Width, double Height) Needed((double Width, double Height) inches, RectangleF source, double resolution)
    {
        return (inches.Width * resolution / source.Width, inches.Height * resolution / source.Height);
    }

    /// <summary>Tells whether a placement covers less than a pixel along one of its sides (FR-PDF-158).</summary>
    /// <param name="inches">The placed size.</param>
    /// <param name="resolution">The dots per inch.</param>
    /// <returns>Whether the picture is left out.</returns>
    public static bool IsBelowOnePixel((double Width, double Height) inches, double resolution)
    {
        return inches.Width * resolution < 1 || inches.Height * resolution < 1;
    }

    /// <summary>Gets the size to embed: the size of the source, or the needed one in the same proportion when the source is much larger.</summary>
    /// <param name="source">The pixels of the source.</param>
    /// <param name="needed">The pixels that the largest use needs.</param>
    /// <returns>The size; never larger than the source.</returns>
    public static Size2I Target(Size2I source, (double Width, double Height) needed)
    {
        if (source.Width <= needed.Width * Threshold && source.Height <= needed.Height * Threshold)
        {
            return source;
        }

        double scale = Math.Min(1, Math.Max(needed.Width / source.Width, needed.Height / source.Height));
        return new Size2I(Round(source.Width * scale), Round(source.Height * scale));
    }

    /// <summary>Reduces a size to the limits of raster images, keeping the proportion (FR-PDF-158).</summary>
    /// <param name="size">The size.</param>
    /// <param name="maxPixels">The most pixels.</param>
    /// <param name="maxSide">The longest side.</param>
    /// <returns>The size itself when it is within the limits.</returns>
    public static Size2I Cap(Size2I size, long maxPixels, long maxSide)
    {
        double scale = Math.Min(1, Math.Sqrt(maxPixels / ((double)size.Width * size.Height)));
        scale = Math.Min(scale, (double)maxSide / Math.Max(size.Width, size.Height));
        return scale >= 1
            ? size
            : new Size2I(Math.Max(1, (int)(size.Width * scale)), Math.Max(1, (int)(size.Height * scale)));
    }

    /// <summary>Rounds a number of pixels up, forgiving the rounding errors of matrices.</summary>
    /// <param name="value">The number.</param>
    /// <returns>At least 1.</returns>
    public static int Round(double value)
    {
        return double.IsNaN(value) ? 1 : (int)Math.Clamp(Math.Ceiling(value - 1e-3), 1, int.MaxValue);
    }
}
