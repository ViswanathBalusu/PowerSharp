// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>The colour space of the ICC profile of an image, as far as the PNG encoder needs it (PNG section 11.3.2.3).</summary>
internal enum PngProfileKind
{
    /// <summary>The image has no profile, or one that cannot be written to a PNG.</summary>
    None,

    /// <summary>An RGB profile: it goes with the colour types 2, 3 and 6.</summary>
    Rgb,

    /// <summary>A gray profile: it goes with the colour types 0 and 4.</summary>
    Gray,
}

/// <summary>
/// Reads the pixels of a <see cref="RasterImage"/> row by row as four 16-bit samples each: red, green, blue and alpha, with straight alpha.
/// An 8-bit sample v becomes v × 257, so that the reduction back to 8 bits is exact (FR-IMG-225).
/// </summary>
internal static class PngPixels
{
    /// <summary>Tells whether a pixel format has more than 8 bits per sample.</summary>
    /// <param name="format">The pixel format.</param>
    /// <returns><see langword="true"/> for <see cref="PixelFormat.Gray16"/>, <see cref="PixelFormat.Rgb48"/> and <see cref="PixelFormat.Rgba64"/>.</returns>
    internal static bool IsWide(PixelFormat format)
    {
        return format is PixelFormat.Gray16 or PixelFormat.Rgb48 or PixelFormat.Rgba64;
    }

    /// <summary>Reads one row.</summary>
    /// <param name="image">The image; its pixel format is one that the PNG encoder accepts.</param>
    /// <param name="y">The row.</param>
    /// <param name="samples">Receives four samples per pixel; <c>4 × Width</c> long.</param>
    internal static void ReadRow(RasterImage image, int y, Span<ushort> samples)
    {
        ReadOnlySpan<byte> row = image.GetRowSpan(y);
        int width = image.Width;
        for (int x = 0; x < width; x++)
        {
            Span<ushort> pixel = samples.Slice(x * 4, 4);
            switch (image.PixelFormat)
            {
                case PixelFormat.Gray8:
                    Set(pixel, row[x] * 257, row[x] * 257, row[x] * 257, 65535);
                    break;
                case PixelFormat.Gray16:
                    int gray = BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]);
                    Set(pixel, gray, gray, gray, 65535);
                    break;
                case PixelFormat.GrayAlpha16:
                    Set(pixel, row[x * 2] * 257, row[x * 2] * 257, row[x * 2] * 257, row[(x * 2) + 1] * 257);
                    break;
                case PixelFormat.Rgb24:
                    Set(pixel, row[x * 3] * 257, row[(x * 3) + 1] * 257, row[(x * 3) + 2] * 257, 65535);
                    break;
                case PixelFormat.Rgb48:
                    ReadOnlySpan<byte> rgb = row[(x * 6)..];
                    Set(pixel, BinaryPrimitives.ReadUInt16LittleEndian(rgb), BinaryPrimitives.ReadUInt16LittleEndian(rgb[2..]), BinaryPrimitives.ReadUInt16LittleEndian(rgb[4..]), 65535);
                    break;
                case PixelFormat.Rgba32:
                    Set(pixel, row[x * 4] * 257, row[(x * 4) + 1] * 257, row[(x * 4) + 2] * 257, row[(x * 4) + 3] * 257);
                    break;
                case PixelFormat.Rgba64:
                    ReadOnlySpan<byte> rgba = row[(x * 8)..];
                    Set(
                        pixel,
                        BinaryPrimitives.ReadUInt16LittleEndian(rgba),
                        BinaryPrimitives.ReadUInt16LittleEndian(rgba[2..]),
                        BinaryPrimitives.ReadUInt16LittleEndian(rgba[4..]),
                        BinaryPrimitives.ReadUInt16LittleEndian(rgba[6..]));
                    break;
                case PixelFormat.Rgba32Premultiplied:
                    SetPremultiplied(pixel, row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]);
                    break;
                default:
                    // Bgra32Premultiplied; the encoder admits no other format here.
                    SetPremultiplied(pixel, row[(x * 4) + 2], row[(x * 4) + 1], row[x * 4], row[(x * 4) + 3]);
                    break;
            }
        }
    }

    private static void Set(Span<ushort> pixel, int red, int green, int blue, int alpha)
    {
        pixel[0] = (ushort)red;
        pixel[1] = (ushort)green;
        pixel[2] = (ushort)blue;
        pixel[3] = (ushort)alpha;
    }

    // Divides the premultiplied colour by alpha, rounding to the nearest value; a transparent pixel has no colour.
    private static void SetPremultiplied(Span<ushort> pixel, int red, int green, int blue, int alpha)
    {
        if (alpha == 0)
        {
            Set(pixel, 0, 0, 0, 0);
            return;
        }

        Set(pixel, Straight(red, alpha) * 257, Straight(green, alpha) * 257, Straight(blue, alpha) * 257, alpha * 257);
    }

    private static int Straight(int premultiplied, int alpha)
    {
        return Math.Min(255, ((premultiplied * 255) + (alpha / 2)) / alpha);
    }
}

/// <summary>
/// What the PNG encoder writes for one image: the colour type and bit depth, the palette, and the packing of the pixels of a row into the
/// bytes of a scanline (FR-IMG-230). <see cref="Create"/> scans the pixels and applies <see cref="PngEncoderOptions.ColorMode"/>.
/// </summary>
internal sealed class PngEncodingPlan
{
    private const int MaxPaletteEntries = 256;

    private readonly PngProfileKind _profile;

    private PngEncodingPlan(byte colorType, int bitDepth, PngPalette? palette, PngProfileKind profile)
    {
        ColorType = colorType;
        BitDepth = bitDepth;
        Palette = palette;
        _profile = profile;
    }

    /// <summary>Gets the PNG colour type: 0 gray, 2 RGB, 3 palette, 4 gray and alpha, 6 RGBA.</summary>
    internal byte ColorType { get; }

    /// <summary>Gets the bits per sample (per index for a palette image).</summary>
    internal int BitDepth { get; }

    /// <summary>Gets the palette of a colour type 3 image; <see langword="null"/> for the other types.</summary>
    internal PngPalette? Palette { get; }

    /// <summary>Gets the number of samples of one pixel.</summary>
    internal int Channels => ColorType switch
    {
        2 => 3,
        4 => 2,
        6 => 4,
        _ => 1,
    };

    /// <summary>Gets the bits of one pixel in a scanline.</summary>
    internal int BitsPerPixel => Channels * BitDepth;

    /// <summary>Gets a value that tells whether the colour space of the ICC profile of the image fits the colour type, so that iCCP can be written.</summary>
    internal bool ProfileFits => (_profile == PngProfileKind.Rgb && ColorType is 2 or 3 or 6) || (_profile == PngProfileKind.Gray && ColorType is 0 or 4);

    /// <summary>Gets the bytes of a packed scanline of <paramref name="width"/> pixels, without its filter byte.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The bytes.</returns>
    internal int GetRowBytes(int width)
    {
        return (int)(((long)width * BitsPerPixel) + 7) / 8;
    }

    /// <summary>
    /// Looks at all the pixels and decides the colour type, the bit depth and the palette (spec 14 section 4.11, FR-IMG-230).
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="options">The options of the encoder.</param>
    /// <param name="profile">The kind of the ICC profile of the image, which limits the colour types that suit it.</param>
    /// <param name="cancellationToken">The token that cancels the scan.</param>
    /// <returns>The plan.</returns>
    internal static PngEncodingPlan Create(RasterImage image, PngEncoderOptions options, PngProfileKind profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);
        var scan = Scan.Read(image, cancellationToken);
        bool grayAllowed = profile != PngProfileKind.Rgb;
        bool grayOnly = profile == PngProfileKind.Gray && scan.IsGray;
        bool lossless16 = scan.Needs16;
        int losslessDepth = lossless16 ? 16 : 8;
        switch (options.ColorMode)
        {
            case PngColorMode.Gray:
                return new PngEncodingPlan(0, options.BitDepth, null, profile);
            case PngColorMode.GrayAlpha:
                return new PngEncodingPlan(4, options.BitDepth, null, profile);
            case PngColorMode.Rgb:
                return new PngEncodingPlan(2, options.BitDepth, null, profile);
            case PngColorMode.Rgba:
                return new PngEncodingPlan(6, options.BitDepth, null, profile);
            case PngColorMode.Palette:
                if (!scan.Needs16 && !scan.TooManyColors)
                {
                    return CreatePalette(scan, profile);
                }

                return new PngEncodingPlan((byte)(scan.HasAlpha ? 6 : 2), losslessDepth, null, profile);
            default:
                break;
        }

        // Auto: the direct model that holds the pixels exactly, against a palette when there is one that is smaller.
        PngEncodingPlan direct;
        if (scan.IsGray && grayAllowed)
        {
            int depth = scan.HasAlpha ? losslessDepth : (lossless16 ? 16 : scan.GetGrayDepth());
            direct = new PngEncodingPlan((byte)(scan.HasAlpha ? 4 : 0), depth, null, profile);
        }
        else
        {
            direct = new PngEncodingPlan((byte)(scan.HasAlpha ? 6 : 2), losslessDepth, null, profile);
        }

        if (scan.Needs16 || scan.TooManyColors || grayOnly)
        {
            return direct;
        }

        PngEncodingPlan palette = CreatePalette(scan, profile);
        return palette.GetTotalBytes(image.Width, image.Height) < direct.GetTotalBytes(image.Width, image.Height) ? palette : direct;
    }

    /// <summary>
    /// Packs the pixels of one row into the bytes of a scanline (without the filter byte): samples are big-endian, pixels smaller than a
    /// byte start at the most significant bit (PNG section 7.2). A colour image written as gray takes the luminance of spec 14 section
    /// 6.11.1, a sample reduced from 16 to 8 bits is round(v × 255 ÷ 65,535) (FR-IMG-225).
    /// </summary>
    /// <param name="samples">Four 16-bit samples per pixel, as <see cref="PngPixels.ReadRow"/> gives them.</param>
    /// <param name="width">The number of pixels.</param>
    /// <param name="raw">Receives <see cref="GetRowBytes"/> bytes.</param>
    internal void PackRow(ReadOnlySpan<ushort> samples, int width, Span<byte> raw)
    {
        raw.Clear();
        int sample = 0;
        for (int x = 0; x < width; x++, sample += 4)
        {
            int red = samples[sample];
            int green = samples[sample + 1];
            int blue = samples[sample + 2];
            int alpha = samples[sample + 3];
            switch (ColorType)
            {
                case 0:
                    if (BitDepth < 8)
                    {
                        int step = 255 / ((1 << BitDepth) - 1);
                        SetPacked(raw, x, BitDepth, (Gray(red, green, blue) >> 8) / step);
                    }
                    else
                    {
                        Write(raw, x, 1, BitDepth, Gray(red, green, blue));
                    }

                    break;
                case 4:
                    Write(raw, x, 2, BitDepth, Gray(red, green, blue), 0);
                    Write(raw, x, 2, BitDepth, alpha, 1);
                    break;
                case 2:
                    Write(raw, x, 3, BitDepth, red, 0);
                    Write(raw, x, 3, BitDepth, green, 1);
                    Write(raw, x, 3, BitDepth, blue, 2);
                    break;
                case 3:
                    uint key = ((uint)(red >> 8) << 24) | ((uint)(green >> 8) << 16) | ((uint)(blue >> 8) << 8) | (uint)(alpha >> 8);
                    int index = Palette!.IndexOf(key);
                    if (BitDepth == 8)
                    {
                        raw[x] = (byte)index;
                    }
                    else
                    {
                        SetPacked(raw, x, BitDepth, index);
                    }

                    break;
                default:
                    Write(raw, x, 4, BitDepth, red, 0);
                    Write(raw, x, 4, BitDepth, green, 1);
                    Write(raw, x, 4, BitDepth, blue, 2);
                    Write(raw, x, 4, BitDepth, alpha, 3);
                    break;
            }
        }
    }

    private static PngEncodingPlan CreatePalette(Scan scan, PngProfileKind profile)
    {
        List<uint> translucent = [];
        List<uint> opaque = [];
        foreach (uint color in scan.Colors)
        {
            (((color & 0xFF) == 0xFF) ? opaque : translucent).Add(color);
        }

        uint[] ordered = [.. translucent, .. opaque];
        int count = ordered.Length;
        int depth = count <= 2 ? 1 : count <= 4 ? 2 : count <= 16 ? 4 : 8;
        return new PngEncodingPlan(3, depth, new PngPalette(ordered, translucent.Count), profile);
    }

    // The bytes before compression: one filter byte and the packed samples per row, plus the PLTE and tRNS chunks of a palette image.
    private long GetTotalBytes(int width, int height)
    {
        long total = (long)height * (1 + GetRowBytes(width));
        if (Palette is { } palette)
        {
            total += 12 + (3L * palette.Count);
            if (palette.TranslucentCount > 0)
            {
                total += 12 + palette.TranslucentCount;
            }
        }

        return total;
    }

    private static int Gray(int red, int green, int blue)
    {
        return red == green && green == blue ? red : ((77 * red) + (150 * green) + (29 * blue) + 128) >> 8;
    }

    // Reduces a 16-bit sample to 8 bits (FR-IMG-225).
    private static int To8(int sample)
    {
        return ((sample * 255) + 32_767) / 65_535;
    }

    // Writes sample number "channel" of pixel x, of channels samples per pixel, at 8 or 16 bits.
    private static void Write(Span<byte> raw, int x, int channels, int depth, int value, int channel = 0)
    {
        int at = ((x * channels) + channel) * (depth / 8);
        if (depth == 16)
        {
            raw[at] = (byte)(value >> 8);
            raw[at + 1] = (byte)value;
        }
        else
        {
            raw[at] = (byte)To8(value);
        }
    }

    private static void SetPacked(Span<byte> raw, int index, int depth, int value)
    {
        int bit = index * depth;
        raw[bit >> 3] |= (byte)(value << (8 - depth - (bit & 7)));
    }

    /// <summary>What a pass over the pixels found (FR-IMG-230).</summary>
    private sealed class Scan
    {
        private readonly Dictionary<uint, bool> _seen = [];
        private readonly bool[] _grayLevels = new bool[256];

        /// <summary>Gets a value that tells whether red, green and blue are equal in every pixel.</summary>
        internal bool IsGray { get; private set; } = true;

        /// <summary>Gets a value that tells whether some alpha is below the maximum.</summary>
        internal bool HasAlpha { get; private set; }

        /// <summary>Gets a value that tells whether a sample of a 16-bit source is not a multiple of 257, so that 8 bits would lose precision.</summary>
        internal bool Needs16 { get; private set; }

        /// <summary>Gets a value that tells whether the image has more than 256 distinct RGBA values.</summary>
        internal bool TooManyColors { get; private set; }

        /// <summary>Gets the distinct RGBA values as 0xRRGGBBAA, in the order of their first pixel.</summary>
        internal List<uint> Colors { get; } = [];

        /// <summary>Gets the bit depth that holds the gray levels of an opaque gray image exactly: 1, 2 or 4 when every level is a multiple of 255, 85 or 17, otherwise 8.</summary>
        internal int GetGrayDepth()
        {
            bool one = true;
            bool two = true;
            bool four = true;
            for (int level = 0; level < _grayLevels.Length; level++)
            {
                if (!_grayLevels[level])
                {
                    continue;
                }

                one &= level is 0 or 255;
                two &= level % 85 == 0;
                four &= level % 17 == 0;
            }

            return one ? 1 : two ? 2 : four ? 4 : 8;
        }

        internal static Scan Read(RasterImage image, CancellationToken cancellationToken)
        {
            var scan = new Scan();
            bool wide = PngPixels.IsWide(image.PixelFormat);
            ushort[] samples = ArrayPool<ushort>.Shared.Rent(image.Width * 4);
            try
            {
                uint last = 0;
                bool haveLast = false;
                for (int y = 0; y < image.Height; y++)
                {
                    if ((y % PartialDecodePolicy.CancellationRowInterval) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    PngPixels.ReadRow(image, y, samples.AsSpan(0, image.Width * 4));
                    for (int x = 0; x < image.Width; x++)
                    {
                        int red = samples[x * 4];
                        int green = samples[(x * 4) + 1];
                        int blue = samples[(x * 4) + 2];
                        int alpha = samples[(x * 4) + 3];
                        if (red != green || green != blue)
                        {
                            scan.IsGray = false;
                        }

                        if (alpha != 65535)
                        {
                            scan.HasAlpha = true;
                        }

                        if (wide && !scan.Needs16 && (((red ^ (red >> 8)) | (green ^ (green >> 8)) | (blue ^ (blue >> 8)) | (alpha ^ (alpha >> 8))) & 0xFF) != 0)
                        {
                            scan.Needs16 = true;
                        }

                        if (scan.IsGray && !scan.Needs16)
                        {
                            scan._grayLevels[red >> 8] = true;
                        }

                        if (scan.TooManyColors || scan.Needs16)
                        {
                            continue;
                        }

                        uint key = ((uint)(red >> 8) << 24) | ((uint)(green >> 8) << 16) | ((uint)(blue >> 8) << 8) | (uint)(alpha >> 8);
                        if (haveLast && key == last)
                        {
                            continue;
                        }

                        last = key;
                        haveLast = true;
                        if (scan._seen.TryAdd(key, true))
                        {
                            if (scan.Colors.Count == MaxPaletteEntries)
                            {
                                scan.TooManyColors = true;
                            }
                            else
                            {
                                scan.Colors.Add(key);
                            }
                        }
                    }
                }
            }
            finally
            {
                ArrayPool<ushort>.Shared.Return(samples);
            }

            return scan;
        }
    }
}
