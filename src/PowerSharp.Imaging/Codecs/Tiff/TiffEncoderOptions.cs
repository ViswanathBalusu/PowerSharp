// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>The compression of a TIFF page (spec 14 section 3.5).</summary>
public enum TiffCompression
{
    /// <summary>No compression (1).</summary>
    None,

    /// <summary>PackBits (32773).</summary>
    PackBits,

    /// <summary>LZW (5).</summary>
    Lzw,

    /// <summary>Deflate in the zlib format (8).</summary>
    Deflate,

    /// <summary>CCITT modified Huffman (2), for 1-bit images.</summary>
    CcittRle,

    /// <summary>CCITT T.4 one-dimensional (3), for 1-bit images.</summary>
    CcittGroup3,

    /// <summary>CCITT T.6 (4), for 1-bit images.</summary>
    CcittGroup4,

    /// <summary>JPEG (7). It is decoded but not written.</summary>
    Jpeg,
}

/// <summary>The options of the TIFF encoder and of <see cref="TiffWriter"/> (spec 14 section 3.5, FR-IMG-340).</summary>
/// <param name="Compression">The compression.</param>
/// <param name="HorizontalPredictor">
/// Whether differences of neighbouring samples are stored (predictor 2): by LZW for 8-bit and 16-bit samples, and by Deflate for 8-bit
/// samples.
/// </param>
/// <param name="StripTargetBytes">About how many uncompressed bytes a strip holds; a strip has at least one row.</param>
/// <param name="Dpi">The resolution; <see langword="null"/> takes the one of the image.</param>
public sealed record TiffEncoderOptions(
    TiffCompression Compression = TiffCompression.Lzw,
    bool HorizontalPredictor = true,
    int StripTargetBytes = 65536,
    double? Dpi = null) : EncoderOptions
{
    private readonly TiffCompression _compression = CheckCompression(Compression);
    private readonly int _stripTargetBytes = CheckStrip(StripTargetBytes);
    private readonly double? _dpi = Codecs.CodecSupport.CheckDpi(Dpi, nameof(Dpi));

    private readonly ReadOnlyMemory<byte> _palette;

    /// <summary>Gets the compression. The default is <see cref="TiffCompression.Lzw"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not defined.</exception>
    public TiffCompression Compression
    {
        get => _compression;
        init => _compression = CheckCompression(value);
    }

    /// <summary>Gets the target size of a strip in bytes. The default is 65,536.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    public int StripTargetBytes
    {
        get => _stripTargetBytes;
        init => _stripTargetBytes = CheckStrip(value);
    }

    /// <summary>Gets the resolution in dots per inch, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 1 to 100,000.</exception>
    public double? Dpi
    {
        get => _dpi;
        init => _dpi = Codecs.CodecSupport.CheckDpi(value, nameof(Dpi));
    }

    /// <summary>
    /// Gets the colours of an <see cref="PixelFormat.Indexed4"/> or <see cref="PixelFormat.Indexed8"/> image, four bytes each in the
    /// order red, green, blue, alpha, as <c>IndexedImage.Palette</c> holds them. Such an image is written as a palette page and needs
    /// this; TIFF has no alpha in its colour map, so alpha is not written. Other images ignore it. The default is empty.
    /// </summary>
    /// <exception cref="ArgumentException">The length is not a multiple of 4 or holds more than 256 colours.</exception>
    public ReadOnlyMemory<byte> Palette
    {
        get => _palette;
        init => _palette = value.Length % 4 == 0 && value.Length <= 256 * 4
            ? value
            : throw new ArgumentException("A palette holds at most 256 colours of four bytes.", nameof(value));
    }

    /// <inheritdoc />
    internal override ImageFormat Format => ImageFormat.Tiff;

    private static TiffCompression CheckCompression(TiffCompression value, string name = nameof(Compression))
    {
        return Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The value is not a defined member of its enumeration.");
    }

    private static int CheckStrip(int value, string name = nameof(StripTargetBytes))
    {
        return value >= 1 ? value : throw new ArgumentOutOfRangeException(name, value, "At least 1.");
    }
}
