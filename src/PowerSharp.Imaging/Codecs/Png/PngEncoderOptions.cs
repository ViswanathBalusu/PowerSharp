// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>The colour model that the PNG encoder writes (spec 14 section 3.5, FR-IMG-230).</summary>
public enum PngColorMode
{
    /// <summary>Picks the smallest lossless mode: palette, gray (1, 2, 4, 8 or 16 bits), gray with alpha, RGB or RGBA.</summary>
    Auto = 0,

    /// <summary>One gray sample per pixel (colour type 0); a colour image is converted to gray and alpha is dropped.</summary>
    Gray = 1,

    /// <summary>A gray and an alpha sample per pixel (colour type 4); a colour image is converted to gray.</summary>
    GrayAlpha = 2,

    /// <summary>Red, green and blue samples (colour type 2); alpha is dropped.</summary>
    Rgb = 3,

    /// <summary>Red, green, blue and alpha samples (colour type 6); an image without alpha is written opaque.</summary>
    Rgba = 4,

    /// <summary>A palette of up to 256 entries (colour type 3) with 1, 2, 4 or 8 bits per index; an image with more colours is written as <see cref="Rgb"/> or <see cref="Rgba"/> instead.</summary>
    Palette = 5,
}

/// <summary>How the PNG encoder filters each scanline before it compresses it (spec 14 section 4.11, FR-IMG-232).</summary>
public enum PngFilterStrategy
{
    /// <summary>Per scanline, the filter whose output has the smallest sum of absolute signed byte values (PNG section 12.8).</summary>
    Adaptive = 0,

    /// <summary>Filter type 0 for every scanline.</summary>
    None = 1,

    /// <summary>Filter type 1 (Sub) for every scanline.</summary>
    Sub = 2,

    /// <summary>Filter type 2 (Up) for every scanline.</summary>
    Up = 3,

    /// <summary>Filter type 3 (Average) for every scanline.</summary>
    Average = 4,

    /// <summary>Filter type 4 (Paeth) for every scanline.</summary>
    Paeth = 5,
}

/// <summary>
/// The options of the PNG encoder (spec 14 section 3.5, FR-IMG-196, FR-IMG-230..233, NFR-IMG-010). A value that is out of range is rejected
/// when it is set, so an instance is always valid.
/// </summary>
/// <remarks>
/// <para>
/// The same pixels and options give the same bytes on every platform for one .NET runtime version. The scanlines are compressed with
/// <see cref="ZLibStream"/>, whose Deflate output comes from the runtime's zlib and may change between runtime versions (NFR-IMG-010).
/// </para>
/// <para>
/// <see cref="BitDepth"/> applies to the modes <see cref="PngColorMode.Gray"/>, <see cref="PngColorMode.GrayAlpha"/>,
/// <see cref="PngColorMode.Rgb"/> and <see cref="PngColorMode.Rgba"/>; <see cref="PngColorMode.Auto"/> and
/// <see cref="PngColorMode.Palette"/> choose the depth themselves.
/// </para>
/// </remarks>
/// <param name="ColorMode">The colour model; <see cref="PngColorMode.Auto"/> picks the smallest lossless one.</param>
/// <param name="BitDepth">The bits per sample of the explicit non-palette modes: 8 or 16.</param>
/// <param name="Level">The compression level of the zlib stream.</param>
/// <param name="Filter">The scanline filter strategy; palette and sub-8-bit images always use filter type 0.</param>
/// <param name="WriteSrgbChunk">Whether to write an sRGB chunk when the image has no ICC profile (it is sRGB then).</param>
/// <param name="Dpi">The resolution to write in a pHYs chunk; <see langword="null"/> writes the resolution of the image when it is not the default of 96 and nothing otherwise.</param>
public sealed record PngEncoderOptions(
    PngColorMode ColorMode = PngColorMode.Auto,
    int BitDepth = 8,
    CompressionLevel Level = CompressionLevel.Optimal,
    PngFilterStrategy Filter = PngFilterStrategy.Adaptive,
    bool WriteSrgbChunk = true,
    double? Dpi = null) : EncoderOptions
{
    private const double MinimumDpi = 1.0;
    private const double MaximumDpi = 100_000.0;

    private readonly PngColorMode _colorMode = RequireDefined(ColorMode, nameof(ColorMode));
    private readonly int _bitDepth = CheckBitDepth(BitDepth, nameof(BitDepth));
    private readonly CompressionLevel _level = RequireDefined(Level, nameof(Level));
    private readonly PngFilterStrategy _filter = RequireDefined(Filter, nameof(Filter));
    private readonly double? _dpi = CheckDpi(Dpi, nameof(Dpi));

    /// <summary>Gets the colour model. The default is <see cref="PngColorMode.Auto"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="PngColorMode"/>.</exception>
    public PngColorMode ColorMode
    {
        get => _colorMode;
        init => _colorMode = RequireDefined(value, nameof(ColorMode));
    }

    /// <summary>Gets the bits per sample of the explicit non-palette modes. The default is 8.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not 8 or 16.</exception>
    public int BitDepth
    {
        get => _bitDepth;
        init => _bitDepth = CheckBitDepth(value, nameof(BitDepth));
    }

    /// <summary>Gets the compression level of the zlib stream. The default is <see cref="CompressionLevel.Optimal"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="CompressionLevel"/>.</exception>
    public CompressionLevel Level
    {
        get => _level;
        init => _level = RequireDefined(value, nameof(Level));
    }

    /// <summary>Gets the scanline filter strategy. The default is <see cref="PngFilterStrategy.Adaptive"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="PngFilterStrategy"/>.</exception>
    public PngFilterStrategy Filter
    {
        get => _filter;
        init => _filter = RequireDefined(value, nameof(Filter));
    }

    /// <summary>Gets the resolution in dots per inch for the pHYs chunk, or <see langword="null"/> to take the one of the image.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or is outside 1 to 100,000.</exception>
    public double? Dpi
    {
        get => _dpi;
        init => _dpi = CheckDpi(value, nameof(Dpi));
    }

    /// <inheritdoc />
    internal override ImageFormat Format => ImageFormat.Png;

    private static T RequireDefined<T>(T value, string name)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value is not a defined member of its enumeration.");
        }

        return value;
    }

    private static int CheckBitDepth(int value, string paramName)
    {
        if (value is not (8 or 16))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The bit depth must be 8 or 16.");
        }

        return value;
    }

    private static double? CheckDpi(double? value, string paramName)
    {
        if (value is { } dpi && !(double.IsFinite(dpi) && dpi >= MinimumDpi && dpi <= MaximumDpi))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The resolution must be from 1 to 100,000 dots per inch.");
        }

        return value;
    }
}
