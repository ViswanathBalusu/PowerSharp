// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Export.Svg.Images;

/// <summary>
/// Tells whether the encoded bytes of a picture can go into an SVG file as they are (spec 29 FR-SVG-053): whether every browser shows them as the image decoder of
/// this library does.
/// </summary>
internal static class SvgSourceImages
{
    private const ushort OrientationTag = 0x0112;

    /// <summary>
    /// Accepts JPEG files that are 8-bit baseline or progressive with Huffman codes and one or three components (FR-PDF-142; four components are CMYK), and that no EXIF
    /// orientation turns: browsers follow the orientation, slides do not.
    /// </summary>
    /// <param name="data">The file.</param>
    /// <returns>Whether the file can be copied.</returns>
    public static bool IsPlainJpeg(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8 || data.LastIndexOf((ReadOnlySpan<byte>)[0xFF, 0xD9]) < 0)
        {
            return false;
        }

        bool frame = false;
        int position = 2;
        while (position + 4 <= data.Length)
        {
            if (data[position] != 0xFF)
            {
                return false;
            }

            byte marker = data[position + 1];
            if (marker == 0xFF)
            {
                position++;
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
            if (length < 2 || position + 2 + length > data.Length)
            {
                return false;
            }

            ReadOnlySpan<byte> segment = data.Slice(position + 4, length - 2);
            switch (marker)
            {
                case 0xDA:
                    return frame;
                case 0xC0 or 0xC1 or 0xC2:
                    if (segment.Length < 6 || segment[0] != 8 || segment[5] is not (1 or 3))
                    {
                        return false;
                    }

                    frame = true;
                    break;
                case >= 0xC3 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC):
                    return false;
                case 0xE1:
                    if (IsTurned(segment))
                    {
                        return false;
                    }

                    break;
                default:
                    break;
            }

            position += 2 + length;
        }

        return false;
    }

    /// <summary>
    /// Accepts PNG files that hold a still image and nothing else than its pixels, palette, transparency and resolution: no animation, no color correction, no text.
    /// </summary>
    /// <param name="data">The file.</param>
    /// <returns>Whether the file can be copied.</returns>
    public static bool IsPlainPng(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return false;
        }

        bool pixels = false;
        int position = 8;
        while (position + 12 <= data.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
            if (length > (uint)(data.Length - position - 12))
            {
                return false;
            }

            ReadOnlySpan<byte> type = data.Slice(position + 4, 4);
            if (type.SequenceEqual("IEND"u8))
            {
                return pixels;
            }

            pixels |= type.SequenceEqual("IDAT"u8);
            if (!type.SequenceEqual("IDAT"u8) && !type.SequenceEqual("IHDR"u8) && !type.SequenceEqual("PLTE"u8)
                && !type.SequenceEqual("tRNS"u8) && !type.SequenceEqual("pHYs"u8) && !type.SequenceEqual("sRGB"u8))
            {
                return false;
            }

            position += 12 + (int)length;
        }

        return false;
    }

    // The orientation entry of the first directory of an EXIF segment (CIPA DC-008, TIFF 6.0 section 2).
    private static bool IsTurned(ReadOnlySpan<byte> segment)
    {
        if (!segment.StartsWith("Exif\0\0"u8) || segment.Length < 14)
        {
            return false;
        }

        ReadOnlySpan<byte> tiff = segment[6..];
        bool little = tiff[0] == (byte)'I';
        uint offset = little ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
        if (offset > (uint)(tiff.Length - 2))
        {
            return false;
        }

        int count = Read16(tiff[(int)offset..], little);
        for (int i = 0; i < count; i++)
        {
            int entry = (int)offset + 2 + (12 * i);
            if (entry + 12 > tiff.Length)
            {
                return false;
            }

            if (Read16(tiff[entry..], little) == OrientationTag)
            {
                return Read16(tiff[(entry + 8)..], little) is > 1 and <= 8;
            }
        }

        return false;
    }

    private static ushort Read16(ReadOnlySpan<byte> data, bool little)
    {
        return little ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);
    }
}
