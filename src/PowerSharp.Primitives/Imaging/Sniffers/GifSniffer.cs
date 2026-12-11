// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads GIF headers (spec 14 section 6.6): the logical screen, then the frames counted by skipping the data sub-blocks,
/// up to <see cref="SniffOptions.MaxFrames"/>.
/// </summary>
internal static class GifSniffer
{
    // Blocks visited while counting frames; a hostile file of empty blocks cannot keep the scan busy for longer.
    private const int MaxBlocks = 1 << 20;

    internal static bool TryRead(ref SniffReader reader, SniffOptions options, ref SniffedImage image)
    {
        if (!reader.TryRead(0, 13, out ReadOnlySpan<byte> screen))
        {
            return false;
        }

        int width = BinaryPrimitives.ReadUInt16LittleEndian(screen.Slice(6));
        int height = BinaryPrimitives.ReadUInt16LittleEndian(screen.Slice(8));
        int packed = screen[10];
        long offset = 13 + ((packed & 0x80) != 0 ? 3L << ((packed & 7) + 1) : 0);

        int frames = 0;
        int firstWidth = 0;
        int firstHeight = 0;
        bool interlaced = false;
        bool transparent = false;
        bool complete = false;
        reader.ReadAhead = 4096;
        for (int block = 0; block < MaxBlocks && frames < options.MaxFrames; block++)
        {
            if (!reader.TryReadByte(offset, out byte introducer))
            {
                break;
            }

            if (introducer == 0x3B)
            {
                complete = true;
                break;
            }

            if (introducer == 0x21)
            {
                // Extension: label, then sub-blocks. The graphic control extension (0xF9) carries the transparency flag.
                if (!reader.TryReadByte(offset + 1, out byte label))
                {
                    break;
                }

                if (label == 0xF9 && reader.TryRead(offset + 2, 2, out ReadOnlySpan<byte> control) && control[0] >= 4 && reader.TryReadByte(offset + 3, out byte flags))
                {
                    transparent |= (flags & 1) != 0;
                }

                if (!TrySkipSubBlocks(ref reader, offset + 2, out offset))
                {
                    break;
                }

                continue;
            }

            if (introducer != 0x2C || !reader.TryRead(offset + 1, 9, out ReadOnlySpan<byte> descriptor))
            {
                break;
            }

            frames++;
            if (frames == 1)
            {
                firstWidth = BinaryPrimitives.ReadUInt16LittleEndian(descriptor.Slice(4));
                firstHeight = BinaryPrimitives.ReadUInt16LittleEndian(descriptor.Slice(6));
            }

            int frameFlags = descriptor[8];
            interlaced |= (frameFlags & 0x40) != 0;
            long data = offset + 10 + ((frameFlags & 0x80) != 0 ? 3L << ((frameFlags & 7) + 1) : 0);

            // The LZW minimum code size byte, then the image data sub-blocks.
            if (!TrySkipSubBlocks(ref reader, data + 1, out offset))
            {
                break;
            }
        }

        if (width == 0 || height == 0)
        {
            // Some writers leave the logical screen empty and size the first frame.
            width = firstWidth;
            height = firstHeight;
        }

        if (width == 0 || height == 0)
        {
            return false;
        }

        image.PixelWidth = width;
        image.PixelHeight = height;
        image.BitsPerSample = 8;
        image.SamplesPerPixel = 1;
        image.ColorType = ImageColorType.Palette;
        image.FrameCount = Math.Max(frames, 1);
        image.IsAnimated = frames > 1;
        image.IsInterlaced = interlaced;
        if (transparent)
        {
            image.HasAlpha = true;
        }
        else if (complete)
        {
            image.HasAlpha = false;
        }

        return true;
    }

    // Skips data sub-blocks (a length byte, then that many bytes) up to and including the zero-length terminator.
    private static bool TrySkipSubBlocks(ref SniffReader reader, long start, out long next)
    {
        long position = start;
        while (reader.TryReadByte(position, out byte length))
        {
            position += 1 + length;
            if (length == 0)
            {
                next = position;
                return true;
            }
        }

        next = position;
        return false;
    }
}
