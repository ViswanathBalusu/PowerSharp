// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads icon and cursor directories (spec 14 section 6.6): the largest entry gives the size. Only entries inside the
/// reader's position limit are examined.
/// </summary>
internal static class IconSniffer
{
    private const int DirectoryLength = 6;
    private const int EntryLength = 16;

    internal static bool TryRead(ref SniffReader reader, SniffOptions options, bool isCursor, ref SniffedImage image)
    {
        if (!reader.TryRead(0, DirectoryLength, out ReadOnlySpan<byte> directory))
        {
            return false;
        }

        int count = BinaryPrimitives.ReadUInt16LittleEndian(directory.Slice(4));
        if (count == 0)
        {
            return false;
        }

        long bestArea = 0;
        int bestWidth = 0;
        int bestHeight = 0;
        int bestBits = 0;
        reader.ReadAhead = 4096;
        for (int i = 0; i < count; i++)
        {
            if (!reader.TryRead(DirectoryLength + ((long)i * EntryLength), EntryLength, out ReadOnlySpan<byte> entry))
            {
                break;
            }

            // A stored width or height of 0 means 256.
            int width = entry[0] == 0 ? 256 : entry[0];
            int height = entry[1] == 0 ? 256 : entry[1];
            int bits = isCursor ? 0 : BinaryPrimitives.ReadUInt16LittleEndian(entry.Slice(6));
            long area = (long)width * height;
            if (area > bestArea || (area == bestArea && bits > bestBits))
            {
                bestArea = area;
                bestWidth = width;
                bestHeight = height;
                bestBits = bits;
            }
        }

        if (bestArea == 0)
        {
            return false;
        }

        image.PixelWidth = bestWidth;
        image.PixelHeight = bestHeight;
        image.FrameCount = Math.Min(count, options.MaxFrames);
        if (!isCursor)
        {
            SetColor(bestBits, ref image);
        }

        return true;
    }

    // The bit count of an icon entry is bits per pixel; 32 means colour with alpha.
    private static void SetColor(int bitCount, ref SniffedImage image)
    {
        if (bitCount is >= 1 and <= 8)
        {
            image.ColorType = ImageColorType.Palette;
            image.BitsPerSample = bitCount;
            image.SamplesPerPixel = 1;
        }
        else if (bitCount == 32)
        {
            image.ColorType = ImageColorType.Rgba;
            image.BitsPerSample = 8;
            image.SamplesPerPixel = 4;
            image.HasAlpha = true;
        }
        else if (bitCount is 16 or 24)
        {
            image.ColorType = ImageColorType.Rgb;
            image.BitsPerSample = bitCount == 16 ? 5 : 8;
            image.SamplesPerPixel = 3;
        }
    }
}
