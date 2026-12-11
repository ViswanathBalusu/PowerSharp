// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// The fields a format reader fills while it walks a header. It is a value type so that sniffing allocates only the
/// final <see cref="ImageInfo"/>.
/// </summary>
internal struct SniffedImage
{
    // Where the density came from: a primary source (JFIF, pHYs, a TIFF tag) wins over a secondary one (Exif in a JPEG).
    private const int DensitySecondary = 1;
    private const int DensityPrimary = 2;

    private int _densitySource;

    internal SniffedImage(ImageFormat format)
    {
        Format = format;
        FrameCount = 1;
    }

    internal ImageFormat Format { get; }

    internal int PixelWidth { get; set; }

    internal int PixelHeight { get; set; }

    internal double DpiX { get; private set; }

    internal double DpiY { get; private set; }

    internal int BitsPerSample { get; set; }

    internal int SamplesPerPixel { get; set; }

    internal ImageColorType ColorType { get; set; }

    internal bool? HasAlpha { get; set; }

    internal int FrameCount { get; set; }

    internal bool IsAnimated { get; set; }

    internal bool IsInterlaced { get; set; }

    internal ExifOrientation Orientation { get; set; }

    internal bool HasIccProfile { get; set; }

    internal bool IsHdr { get; set; }

    internal SizeF? VectorSize { get; set; }

    /// <summary>Records a resolution in dots per inch. A primary source replaces a secondary one; a secondary one only fills a gap.</summary>
    /// <param name="dpiX">The horizontal resolution; invalid values are ignored.</param>
    /// <param name="dpiY">The vertical resolution; invalid values are ignored.</param>
    /// <param name="primary">Whether the source is the format's own resolution field.</param>
    internal void SetDensity(double dpiX, double dpiY, bool primary)
    {
        if (!IsValidDpi(dpiX) && !IsValidDpi(dpiY))
        {
            return;
        }

        int source = primary ? DensityPrimary : DensitySecondary;
        if (source <= _densitySource)
        {
            return;
        }

        _densitySource = source;
        DpiX = dpiX;
        DpiY = dpiY;
    }

    /// <summary>Builds the public result: resolutions are normalized (FR-IMG-171, spec 14 section 6.1) and the frame count is capped.</summary>
    /// <param name="options">The limits.</param>
    /// <returns>The result.</returns>
    internal readonly ImageInfo ToImageInfo(SniffOptions options)
    {
        double x = DpiX;
        double y = DpiY;
        bool validX = IsValidDpi(x);
        bool validY = IsValidDpi(y);
        if (validX && !validY)
        {
            y = x;
        }
        else if (validY && !validX)
        {
            x = y;
        }
        else if (!validX)
        {
            x = 0;
            y = 0;
        }

        // TIFF pages are capped by MaxTiffPages (FR-IMG-172), which may be larger than MaxFrames; every other count by MaxFrames.
        int frames = Math.Clamp(FrameCount, 0, Format == ImageFormat.Tiff ? options.MaxTiffPages : options.MaxFrames);
        return new ImageInfo(
            Format,
            PixelWidth,
            PixelHeight,
            x,
            y,
            BitsPerSample,
            SamplesPerPixel,
            ColorType,
            HasAlpha,
            frames,
            IsAnimated,
            IsInterlaced,
            Orientation,
            HasIccProfile,
            IsHdr,
            VectorSize);
    }

    /// <summary>Converts an Exif or TIFF orientation value; values outside 1 to 8 are unspecified.</summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The orientation.</returns>
    internal static ExifOrientation ToOrientation(ulong value)
    {
        return value is >= 1 and <= 8 ? (ExifOrientation)(int)value : ExifOrientation.Unspecified;
    }

    private static bool IsValidDpi(double value)
    {
        return value >= 1 && value <= 100_000;
    }
}
