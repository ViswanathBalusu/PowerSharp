// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Testing.Imaging;

/// <summary>
/// A small PNG reader and writer (PNG 3rd edition) of the harnesses, so that a comparison never depends on the codecs of PowerSharp (T36.04.01). It reads 8-bit RGB
/// and RGBA images and palette images of 1 to 8 bits, all without interlacing, the forms in which baselines are stored and PowerPoint exports slides, and refuses everything else.
/// </summary>
public static class TestPng
{
    private const int MaxPixels = 100_000_000;

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Encodes an image as 8-bit RGBA. The same image always gives the same bytes on one runtime.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The file.</returns>
    public static byte[] Write(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        int stride = image.Width * 4;
        using MemoryStream data = new();
        using (ZLibStream zlib = new(data, CompressionLevel.Fastest, leaveOpen: true))
        {
            // Filter "Up": rendered pages have large equal areas.
            byte[] row = new byte[stride + 1];
            row[0] = 2;
            for (int y = 0; y < image.Height; y++)
            {
                ReadOnlySpan<byte> current = image.Pixels.AsSpan(y * stride, stride);
                for (int i = 0; i < stride; i++)
                {
                    row[i + 1] = (byte)(current[i] - (y == 0 ? 0 : image.Pixels[((y - 1) * stride) + i]));
                }

                zlib.Write(row);
            }
        }

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), image.Height);
        header[8] = 8;
        header[9] = 6;
        using MemoryStream file = new();
        file.Write(Signature);
        WriteChunk(file, "IHDR"u8, header);
        WriteChunk(file, "IDAT"u8, data.ToArray());
        WriteChunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    /// <summary>Decodes a file.</summary>
    /// <param name="file">The bytes of the file.</param>
    /// <returns>The image; the pixels of an RGB file are opaque.</returns>
    /// <exception cref="InvalidDataException">The file is damaged or has a form that this reader does not read.</exception>
    public static RgbaImage Read(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith(Signature))
        {
            throw new InvalidDataException("The file is not a PNG file.");
        }

        int width = 0;
        int height = 0;
        int channels = 0;
        int depth = 8;
        byte[] palette = [];
        byte[] paletteAlpha = [];
        using MemoryStream data = new();
        int position = Signature.Length;
        bool ended = false;
        while (!ended)
        {
            if (file.Length - position < 12)
            {
                throw new InvalidDataException("The PNG file ends before its IEND chunk.");
            }

            uint length = BinaryPrimitives.ReadUInt32BigEndian(file[position..]);
            if (length > file.Length - position - 12)
            {
                throw new InvalidDataException("A PNG chunk is longer than the file.");
            }

            ReadOnlySpan<byte> typed = file.Slice(position + 4, (int)length + 4);
            string type = System.Text.Encoding.Latin1.GetString(typed[..4]);
            ReadOnlySpan<byte> content = typed[4..];
            position += (int)length + 12;
            if (ZipCrc32.Compute(typed) != BinaryPrimitives.ReadUInt32BigEndian(file[(position - 4)..]))
            {
                throw new InvalidDataException($"The CRC of the PNG chunk {type} is wrong.");
            }

            switch (type)
            {
                case "IHDR":
                    (width, height, channels, depth) = ReadHeader(content);
                    break;
                case "PLTE":
                    palette = content.ToArray();
                    break;
                case "tRNS" when channels == 1:
                    paletteAlpha = content.ToArray();
                    break;
                case "IDAT":
                    data.Write(content);
                    break;
                case "IEND":
                    ended = true;
                    break;
                default:
                    if (char.IsAsciiLetterUpper(type[0]))
                    {
                        throw new InvalidDataException($"The PNG file has the unknown critical chunk {type}.");
                    }

                    break;
            }
        }

        return channels == 0 ? throw new InvalidDataException("The PNG file has no IHDR chunk.") : Unfilter(data, width, height, channels, depth, palette, paletteAlpha);
    }

    private static (int Width, int Height, int Channels, int Depth) ReadHeader(ReadOnlySpan<byte> header)
    {
        if (header.Length != 13)
        {
            throw new InvalidDataException("The IHDR chunk of the PNG file has a wrong length.");
        }

        int width = BinaryPrimitives.ReadInt32BigEndian(header);
        int height = BinaryPrimitives.ReadInt32BigEndian(header[4..]);
        if (width < 1 || height < 1 || (long)width * height > MaxPixels)
        {
            throw new InvalidDataException($"The PNG file has the size {width} x {height}.");
        }

        if (header[9] == 3 ? header[8] is not (1 or 2 or 4 or 8) : header[8] != 8 || header[9] is not (2 or 6))
        {
            throw new InvalidDataException($"The harness reads PNG files with 8-bit RGB or RGBA pixels or a palette only; this one has bit depth {header[8]} and color type {header[9]}.");
        }

        if (header[12] != 0)
        {
            throw new InvalidDataException("The harness does not read interlaced PNG files; save the image without interlacing.");
        }

        return (width, height, header[9] switch { 2 => 3, 3 => 1, _ => 4 }, header[8]);
    }

    private static RgbaImage Unfilter(MemoryStream data, int width, int height, int channels, int depth, byte[] palette, byte[] paletteAlpha)
    {
        // Pixels of less than a byte are packed from the left, and the filters work on whole bytes.
        int stride = (int)((((long)width * channels * depth) + 7) / 8);
        byte[] rows = new byte[(long)height * (stride + 1)];
        data.Position = 0;
        using (ZLibStream zlib = new(data, CompressionMode.Decompress))
        {
            try
            {
                zlib.ReadExactly(rows);
            }
            catch (EndOfStreamException exception)
            {
                throw new InvalidDataException("The image data of the PNG file is too short.", exception);
            }
        }

        RgbaImage image = new(width, height);
        byte[] zero = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            byte filter = rows[y * (stride + 1)];
            Span<byte> row = rows.AsSpan((y * (stride + 1)) + 1, stride);
            ReadOnlySpan<byte> above = y == 0 ? zero : rows.AsSpan(((y - 1) * (stride + 1)) + 1, stride);
            for (int i = 0; i < stride; i++)
            {
                int left = i < channels ? 0 : row[i - channels];
                int up = above[i];
                int corner = i < channels ? 0 : above[i - channels];
                int predicted = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, corner),
                    _ => throw new InvalidDataException($"The PNG file has the unknown filter {filter}."),
                };
                row[i] = (byte)(row[i] + predicted);
            }

            for (int x = 0; x < width; x++)
            {
                int from = x * channels;
                if (channels == 1)
                {
                    int bit = x * depth;
                    int entry = (row[bit / 8] >> (8 - depth - (bit % 8))) & ((1 << depth) - 1);
                    if ((3 * entry) + 2 >= palette.Length)
                    {
                        throw new InvalidDataException($"The PNG file has no palette entry {entry}.");
                    }

                    image[x, y] = (palette[3 * entry], palette[(3 * entry) + 1], palette[(3 * entry) + 2], entry < paletteAlpha.Length ? paletteAlpha[entry] : (byte)255);
                    continue;
                }

                image[x, y] = (row[from], row[from + 1], row[from + 2], channels == 4 ? row[from + 3] : (byte)255);
            }
        }

        return image;
    }

    private static int Paeth(int left, int up, int corner)
    {
        int estimate = left + up - corner;
        (int a, int b, int c) = (Math.Abs(estimate - left), Math.Abs(estimate - up), Math.Abs(estimate - corner));
        return a <= b && a <= c ? left : b <= c ? up : corner;
    }

    private static void WriteChunk(MemoryStream file, ReadOnlySpan<byte> type, byte[] content)
    {
        byte[] typed = [.. type, .. content];
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, content.Length);
        file.Write(number);
        file.Write(typed);
        BinaryPrimitives.WriteUInt32BigEndian(number, ZipCrc32.Compute(typed));
        file.Write(number);
    }
}
