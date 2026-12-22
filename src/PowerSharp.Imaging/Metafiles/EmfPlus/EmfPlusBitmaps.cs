// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>Decodes the bitmaps of EMF+ image objects: files, and raw pixels in the formats of [MS-EMFPLUS] section 2.1.1.25 (FR-IMG-461).</summary>
internal static class EmfPlusBitmaps
{
    /// <summary>Decodes an image, or returns <see langword="null"/> when it is damaged.</summary>
    internal static RasterImage? Decode(MetafileImages images, MetafileSession session, EmfPlusImage image)
    {
        if (image.IsCompressed)
        {
            return images.DecodeFile(image.Data);
        }

        int width = image.Width;
        int height = image.Height;
        int depth = (int)(image.Format >> 8) & 0xFF;
        bool indexed = depth is 1 or 4 or 8;
        ReadOnlySpan<byte> data = image.Data;
        ReadOnlySpan<byte> palette = default;
        if (indexed)
        {
            var cursor = new MetafileCursor(data);
            cursor.Skip(4);
            palette = cursor.Take(cursor.U32() * 4L);
            if (cursor.Failed)
            {
                return null;
            }

            data = data[cursor.Position..];
        }

        // A bitmap with a negative stride would start in its last row; the document allows only the other order.
        long rowBytes = (((long)width * depth) + 7) / 8;
        if (width <= 0 || height <= 0 || width > session.Limits.MaxDimension || height > session.Limits.MaxDimension || image.Stride < rowBytes
            || ((long)image.Stride * (height - 1)) + rowBytes > data.Length || !session.ChargePixels((long)width * height))
        {
            return null;
        }

        var result = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            if (!DecodeRow(data.Slice(y * image.Stride, (int)rowBytes), palette, image.Format, result.GetRowSpan(y)[..(width * 4)]))
            {
                result.Dispose();
                return null;
            }
        }

        return result;
    }

    private static bool DecodeRow(ReadOnlySpan<byte> source, ReadOnlySpan<byte> palette, uint format, Span<byte> target)
    {
        for (int x = 0, at = 0; at < target.Length; x++, at += 4)
        {
            Span<byte> pixel = target.Slice(at, 4);
            switch (format)
            {
                case 0x00030101:
                    Index(palette, (source[x >> 3] >> (7 - (x & 7))) & 1, pixel);
                    break;
                case 0x00030402:
                    Index(palette, (source[x >> 1] >> ((x & 1) == 0 ? 4 : 0)) & 15, pixel);
                    break;
                case 0x00030803:
                    Index(palette, source[x], pixel);
                    break;
                case 0x00101004:
                    byte gray = source[(x * 2) + 1];
                    Set(pixel, gray, gray, gray, 255);
                    break;
                case 0x00021005 or 0x00061007:
                    int value = BinaryPrimitives.ReadUInt16LittleEndian(source[(x * 2)..]);
                    Set(pixel, Widen(value >> 10, 5), Widen(value >> 5, 5), Widen(value, 5), format == 0x00021005 || (value & 0x8000) != 0 ? 255 : 0);
                    break;
                case 0x00021006:
                    value = BinaryPrimitives.ReadUInt16LittleEndian(source[(x * 2)..]);
                    Set(pixel, Widen(value >> 11, 5), Widen(value >> 5, 6), Widen(value, 5), 255);
                    break;
                case 0x00021808:
                    Set(pixel, source[(x * 3) + 2], source[(x * 3) + 1], source[x * 3], 255);
                    break;
                case 0x00022009 or 0x0026200A or 0x000E200B:
                    ReadOnlySpan<byte> s = source.Slice(x * 4, 4);
                    int alpha = format == 0x00022009 ? 255 : s[3];
                    if (format == 0x000E200B)
                    {
                        Set(pixel, Divide(s[2], alpha, 255), Divide(s[1], alpha, 255), Divide(s[0], alpha, 255), alpha);
                    }
                    else
                    {
                        Set(pixel, s[2], s[1], s[0], alpha);
                    }

                    break;
                case 0x0010300C or 0x0034400D or 0x001A400E:
                    DecodeDeep(source, x, format, pixel);
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    // [MS-EMFPLUS] does not say that the values of the formats with 16 bits per channel are linear light of 13 bits, as GDI+ keeps them in memory;
    // they are read as the full range that the document describes.
    private static void DecodeDeep(ReadOnlySpan<byte> source, int x, uint format, Span<byte> pixel)
    {
        int channels = format == 0x0010300C ? 3 : 4;
        ReadOnlySpan<byte> s = source[(x * channels * 2)..];
        int blue = BinaryPrimitives.ReadUInt16LittleEndian(s);
        int green = BinaryPrimitives.ReadUInt16LittleEndian(s[2..]);
        int red = BinaryPrimitives.ReadUInt16LittleEndian(s[4..]);
        int alpha = channels == 4 ? BinaryPrimitives.ReadUInt16LittleEndian(s[6..]) : 65535;
        if (format == 0x001A400E)
        {
            Set(pixel, Divide(red, alpha, 255), Divide(green, alpha, 255), Divide(blue, alpha, 255), alpha >> 8);
        }
        else
        {
            Set(pixel, red >> 8, green >> 8, blue >> 8, alpha >> 8);
        }
    }

    private static int Divide(int value, int alpha, int scale)
    {
        return alpha == 0 ? 0 : (int)Math.Min(scale, (((long)value * scale) + (alpha / 2)) / alpha);
    }

    private static int Widen(int value, int bits)
    {
        int most = (1 << bits) - 1;
        return (((value & most) * 255) + (most / 2)) / most;
    }

    private static void Index(ReadOnlySpan<byte> palette, int index, Span<byte> pixel)
    {
        if ((index * 4) + 4 > palette.Length)
        {
            Set(pixel, 0, 0, 0, 255);
            return;
        }

        ReadOnlySpan<byte> entry = palette.Slice(index * 4, 4);
        Set(pixel, entry[2], entry[1], entry[0], entry[3]);
    }

    private static void Set(Span<byte> pixel, int red, int green, int blue, int alpha)
    {
        pixel[0] = (byte)red;
        pixel[1] = (byte)green;
        pixel[2] = (byte)blue;
        pixel[3] = (byte)alpha;
    }
}
