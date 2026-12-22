// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>The bits per pixel of a BMP file that the encoder writes (spec 14 section 4.14, FR-IMG-320).</summary>
public enum BmpBitsPerPixel
{
    /// <summary>One bit: a palette of two colours.</summary>
    Bpp1 = 1,

    /// <summary>Four bits: a palette of up to 16 colours.</summary>
    Bpp4 = 4,

    /// <summary>Eight bits: a palette of up to 256 colours.</summary>
    Bpp8 = 8,

    /// <summary>Red, green and blue bytes; alpha is dropped.</summary>
    Bpp24 = 24,

    /// <summary>Red, green, blue and alpha bytes, with a BitmapV5Header and bit-field masks.</summary>
    Bpp32 = 32,
}

/// <summary>The options of the BMP encoder (spec 14 section 3.5, FR-IMG-320).</summary>
/// <remarks>
/// A palette holds the colours of the image when there are few enough, and otherwise the colours that the Wu quantizer picks, without
/// dithering. A palette has no alpha, so 1, 4, 8 and 24 bits drop it.
/// </remarks>
/// <param name="BitsPerPixel">The bits per pixel.</param>
/// <param name="Dpi">The resolution to write; <see langword="null"/> writes the resolution of the image when it is not the default of 96 and zero otherwise.</param>
public sealed record BmpEncoderOptions(BmpBitsPerPixel BitsPerPixel = BmpBitsPerPixel.Bpp24, double? Dpi = null) : EncoderOptions
{
    private readonly BmpBitsPerPixel _bitsPerPixel = Require(BitsPerPixel, nameof(BitsPerPixel));
    private readonly double? _dpi = CodecSupport.CheckDpi(Dpi, nameof(Dpi));

    /// <summary>Gets the bits per pixel. The default is 24.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="BmpBitsPerPixel"/>.</exception>
    public BmpBitsPerPixel BitsPerPixel
    {
        get => _bitsPerPixel;
        init => _bitsPerPixel = Require(value, nameof(BitsPerPixel));
    }

    /// <summary>Gets the resolution in dots per inch, or <see langword="null"/> to take the one of the image.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or is outside 1 to 100,000.</exception>
    public double? Dpi
    {
        get => _dpi;
        init => _dpi = CodecSupport.CheckDpi(value, nameof(Dpi));
    }

    /// <inheritdoc />
    internal override ImageFormat Format => ImageFormat.Bmp;

    private static BmpBitsPerPixel Require(BmpBitsPerPixel value, string name)
    {
        return Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, "Not a bit count of the BMP encoder.");
    }
}
