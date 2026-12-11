// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// A PNG image described by its raw samples, with an encoder written from the PNG specification for the tests: it packs the samples
/// (big-endian 16-bit, sub-byte samples from the most significant bit), filters every scanline forward (section 9), splits the image
/// into Adam7 passes (section 8.2) when asked, compresses with <see cref="ZLibStream"/> and wraps the result in chunks with
/// <see cref="PngBytes"/>. <see cref="Expected"/> computes the pixel that a decoder must produce, again from the specification and spec 14
/// section 6.11.1, so that the tests share no code with the decoder.
/// </summary>
internal sealed class PngTestImage
{
    private static readonly int[] s_startX = [0, 4, 0, 2, 0, 1, 0];
    private static readonly int[] s_startY = [0, 0, 4, 0, 2, 0, 1];
    private static readonly int[] s_stepX = [8, 8, 4, 4, 2, 2, 1];
    private static readonly int[] s_stepY = [8, 8, 8, 4, 4, 2, 2];

    internal PngTestImage(int width, int height, byte colorType, byte depth)
    {
        Width = width;
        Height = height;
        ColorType = colorType;
        Depth = depth;
        Samples = new int[height][];
        int max = (1 << depth) - 1;
        for (int y = 0; y < height; y++)
        {
            Samples[y] = new int[width * SamplesPerPixel];
            for (int index = 0; index < Samples[y].Length; index++)
            {
                uint hash = (uint)((y * 7919) + (index * 104_729) + (colorType * 31) + depth) * 2_654_435_761u;
                Samples[y][index] = (int)((hash >> 7) % (uint)(max + 1));
            }
        }
    }

    internal int Width { get; }

    internal int Height { get; }

    internal byte ColorType { get; }

    internal byte Depth { get; }

    /// <summary>Gets the raw samples, row by row: <c>Samples[y][x × samples per pixel + s]</c>.</summary>
    internal int[][] Samples { get; }

    /// <summary>Gets or sets the PLTE entries (three bytes each) for colour type 3, or <see langword="null"/>.</summary>
    internal byte[]? Palette { get; set; }

    /// <summary>Gets or sets the tRNS data, or <see langword="null"/>.</summary>
    internal byte[]? Transparency { get; set; }

    internal int SamplesPerPixel => ColorType switch
    {
        2 => 3,
        4 => 2,
        6 => 4,
        _ => 1,
    };

    /// <summary>Creates an image whose palette has <paramref name="entries"/> entries and whose indices stay below it.</summary>
    internal static PngTestImage Indexed(int width, int height, byte depth, int entries)
    {
        var image = new PngTestImage(width, height, 3, depth);
        image.Palette = new byte[entries * 3];
        for (int index = 0; index < image.Palette.Length; index++)
        {
            image.Palette[index] = (byte)((index * 53) + 11);
        }

        foreach (int[] row in image.Samples)
        {
            for (int index = 0; index < row.Length; index++)
            {
                row[index] %= entries;
            }
        }

        return image;
    }

    /// <summary>Encodes the image.</summary>
    /// <param name="interlaced">Whether to write Adam7 passes.</param>
    /// <param name="filter">The filter type of each scanline, by pass and scanline; <see langword="null"/> cycles through 0 to 4.</param>
    /// <param name="idatChunkBytes">The most bytes of one IDAT chunk.</param>
    /// <param name="withEnd">Whether to write IEND.</param>
    internal byte[] Encode(bool interlaced = false, Func<int, int, byte>? filter = null, int idatChunkBytes = 1 << 20, bool withEnd = true)
    {
        byte[] compressed = Compress(Scanlines(interlaced, filter));
        List<byte[]> parts = [PngBytes.Ihdr((uint)Width, (uint)Height, Depth, ColorType, interlace: interlaced ? (byte)1 : (byte)0)];
        if (Palette is not null)
        {
            parts.Add(PngBytes.Chunk("PLTE", Palette));
        }

        if (Transparency is not null)
        {
            parts.Add(PngBytes.Trns(Transparency));
        }

        for (int offset = 0; offset < compressed.Length; offset += idatChunkBytes)
        {
            parts.Add(PngBytes.Chunk("IDAT", compressed.AsSpan(offset, Math.Min(idatChunkBytes, compressed.Length - offset))));
        }

        if (withEnd)
        {
            parts.Add(PngBytes.Iend());
        }

        return PngBytes.File([.. parts]);
    }

    /// <summary>The filtered scanlines of every pass, each with its filter type byte: the data that zlib compresses.</summary>
    internal byte[] Scanlines(bool interlaced = false, Func<int, int, byte>? filter = null)
    {
        filter ??= static (pass, row) => (byte)((pass + row) % 5);
        using var output = new MemoryStream();
        int passes = interlaced ? 7 : 1;
        for (int pass = 0; pass < passes; pass++)
        {
            int startX = interlaced ? s_startX[pass] : 0;
            int startY = interlaced ? s_startY[pass] : 0;
            int stepX = interlaced ? s_stepX[pass] : 1;
            int stepY = interlaced ? s_stepY[pass] : 1;
            int passWidth = Math.Max(0, (Width - startX + stepX - 1) / stepX);
            int passHeight = Math.Max(0, (Height - startY + stepY - 1) / stepY);
            if (passWidth == 0 || passHeight == 0)
            {
                continue;
            }

            byte[]? previous = null;
            for (int row = 0; row < passHeight; row++)
            {
                int y = startY + (row * stepY);
                byte[] raw = Pack(y, startX, stepX, passWidth);
                byte type = filter(pass, row);
                output.WriteByte(type);
                output.Write(FilterForward(type, raw, previous));
                previous = raw;
            }
        }

        return output.ToArray();
    }

    internal static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>
    /// The 16-bit red, green, blue and alpha of a pixel, from the PNG specification: bit replication to 8 bits and × 257 for depths
    /// below 16, the palette (index beyond it opaque black), tRNS alpha and colour key.
    /// </summary>
    internal (int Red, int Green, int Blue, int Alpha) Wide(int x, int y)
    {
        int spp = SamplesPerPixel;
        int[] row = Samples[y];
        int Sample(int s)
        {
            return row[(x * spp) + s];
        }

        int Scale(int value)
        {
            return Depth == 16 ? value : Replicate(value, Depth) * 257;
        }

        switch (ColorType)
        {
            case 0:
                {
                    int gray = Scale(Sample(0));
                    bool keyed = Transparency is { Length: 2 } key && (BinaryPrimitives.ReadUInt16BigEndian(key) & ((1 << Depth) - 1)) == Sample(0);
                    return (gray, gray, gray, keyed ? 0 : 65535);
                }

            case 2:
                {
                    bool keyed = Transparency is { Length: 6 } key
                        && BinaryPrimitives.ReadUInt16BigEndian(key) == Sample(0)
                        && BinaryPrimitives.ReadUInt16BigEndian(key.AsSpan(2)) == Sample(1)
                        && BinaryPrimitives.ReadUInt16BigEndian(key.AsSpan(4)) == Sample(2);
                    return (Scale(Sample(0)), Scale(Sample(1)), Scale(Sample(2)), keyed ? 0 : 65535);
                }

            case 3:
                {
                    int index = Sample(0);
                    byte[] palette = Palette ?? [];
                    if (index * 3 >= palette.Length)
                    {
                        return (0, 0, 0, 65535);
                    }

                    int alpha = Transparency is not null && index < Transparency.Length ? Transparency[index] * 257 : 65535;
                    return (palette[index * 3] * 257, palette[(index * 3) + 1] * 257, palette[(index * 3) + 2] * 257, alpha);
                }

            case 4:
                return (Scale(Sample(0)), Scale(Sample(0)), Scale(Sample(0)), Scale(Sample(1)));
            default:
                return (Scale(Sample(0)), Scale(Sample(1)), Scale(Sample(2)), Scale(Sample(3)));
        }
    }

    /// <summary>The bytes of a pixel in <paramref name="format"/>, by spec 14 section 6.11.1.</summary>
    internal byte[] Expected(int x, int y, PixelFormat format)
    {
        (int red, int green, int blue, int alpha) = Wide(x, y);
        static byte To8(int value)
        {
            return (byte)Math.Round(value * 255.0 / 65535.0, MidpointRounding.AwayFromZero);
        }

        static byte[] Le(params int[] values)
        {
            return [.. values.SelectMany(static value => new[] { (byte)value, (byte)(value >> 8) })];
        }

        static int Gray(int r, int g, int b)
        {
            return ((77 * r) + (150 * g) + (29 * b) + 128) >> 8;
        }

        static byte Premultiply(byte c, byte a)
        {
            return (byte)Math.Round(c * a / 255.0, MidpointRounding.AwayFromZero);
        }

        return format switch
        {
            PixelFormat.Gray8 => [(byte)Gray(To8(red), To8(green), To8(blue))],
            PixelFormat.Gray16 => Le(Gray(red, green, blue)),
            PixelFormat.GrayAlpha16 => [(byte)Gray(To8(red), To8(green), To8(blue)), To8(alpha)],
            PixelFormat.Rgb24 => [To8(red), To8(green), To8(blue)],
            PixelFormat.Rgb48 => Le(red, green, blue),
            PixelFormat.Rgba32 => [To8(red), To8(green), To8(blue), To8(alpha)],
            PixelFormat.Rgba64 => Le(red, green, blue, alpha),
            PixelFormat.Rgba32Premultiplied => [Premultiply(To8(red), To8(alpha)), Premultiply(To8(green), To8(alpha)), Premultiply(To8(blue), To8(alpha)), To8(alpha)],
            PixelFormat.Bgra32Premultiplied => [Premultiply(To8(blue), To8(alpha)), Premultiply(To8(green), To8(alpha)), Premultiply(To8(red), To8(alpha)), To8(alpha)],
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "No expectation for this format."),
        };
    }

    /// <summary>Asserts that every pixel of the decoded image is the expected one.</summary>
    internal void AssertPixels(RasterImage image)
    {
        Assert.AreEqual(Width, image.Width);
        Assert.AreEqual(Height, image.Height);
        int bytes = image.PixelFormat.GetBytesPerPixel();
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < Width; x++)
            {
                byte[] expected = Expected(x, y, image.PixelFormat);
                byte[] actual = row.Slice(x * bytes, bytes).ToArray();
                CollectionAssert.AreEqual(expected, actual, $"Pixel ({x}, {y}) of {Width} x {Height}, colour type {ColorType}, depth {Depth}, {image.PixelFormat}.");
            }
        }
    }

    // Bit replication (PNG section 13.12): the bits of the sample repeated from the most significant bit down to fill 8 bits.
    private static int Replicate(int value, int depth)
    {
        int result = 0;
        for (int filled = 0; filled < 8; filled += depth)
        {
            result = (result << depth) | value;
        }

        return result;
    }

    private static int PaethReference(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private byte[] Pack(int y, int startX, int stepX, int count)
    {
        int spp = SamplesPerPixel;
        int bits = count * spp * Depth;
        byte[] packed = new byte[(bits + 7) / 8];
        int bit = 0;
        for (int index = 0; index < count; index++)
        {
            int x = startX + (index * stepX);
            for (int s = 0; s < spp; s++)
            {
                int value = Samples[y][(x * spp) + s];
                if (Depth == 16)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(packed.AsSpan(bit / 8), (ushort)value);
                }
                else if (Depth == 8)
                {
                    packed[bit / 8] = (byte)value;
                }
                else
                {
                    packed[bit / 8] |= (byte)(value << (8 - Depth - (bit % 8)));
                }

                bit += Depth;
            }
        }

        return packed;
    }

    private byte[] FilterForward(byte type, byte[] raw, byte[]? previous)
    {
        int unit = Math.Max(1, SamplesPerPixel * Depth / 8);
        byte[] filtered = new byte[raw.Length];
        for (int index = 0; index < raw.Length; index++)
        {
            int a = index >= unit ? raw[index - unit] : 0;
            int b = previous is null ? 0 : previous[index];
            int c = previous is not null && index >= unit ? previous[index - unit] : 0;
            int predictor = type switch
            {
                0 => 0,
                1 => a,
                2 => b,
                3 => (a + b) / 2,
                4 => PaethReference(a, b, c),
                _ => 0,
            };
            filtered[index] = (byte)(raw[index] - predictor);
        }

        return filtered;
    }
}
