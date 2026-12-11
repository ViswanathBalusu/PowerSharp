// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads JPEG XL headers (spec 14 section 6.6): the size header of the codestream, found directly or inside the first
/// <c>jxlc</c> or <c>jxlp</c> box of the container, and the orientation and animation flags of the image metadata that
/// follows it.
/// </summary>
internal static class JpegXlSniffer
{
    private const int MaxBoxes = 64;

    // Enough for the size header (at most 2 + 1 + 30 + 3 + 30 bits) and the metadata flags that follow it.
    private const int CodestreamPrefix = 32;

    // Box types as big-endian four-character codes.
    private const uint Jxlc = 0x6A786C63;
    private const uint Jxlp = 0x6A786C70;

    internal static bool TryRead(ref SniffReader reader, ref SniffedImage image)
    {
        reader.ReadAhead = 0;
        long codestream = 0;
        if (!reader.TryRead(0, 2, out ReadOnlySpan<byte> start))
        {
            return false;
        }

        if (!(start[0] == 0xFF && start[1] == 0x0A) && !TryFindCodestream(ref reader, out codestream))
        {
            return false;
        }

        ReadOnlySpan<byte> bytes = reader.ReadAvailable(codestream, CodestreamPrefix);
        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0x0A)
        {
            return false;
        }

        BitReader bits = new(bytes.Slice(2));
        if (!TryReadSizeHeader(ref bits, out uint width, out uint height) || width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue)
        {
            return false;
        }

        image.PixelWidth = (int)width;
        image.PixelHeight = (int)height;
        ReadMetadata(ref bits, ref image);
        return true;
    }

    // Walks the boxes of the container to the first codestream box; a partial codestream box starts with a 4-byte index.
    private static bool TryFindCodestream(ref SniffReader reader, out long codestream)
    {
        codestream = 0;
        long position = 0;
        long limit = reader.PositionLimit;
        for (int i = 0; i < MaxBoxes; i++)
        {
            if (position + 8 > limit || !reader.TryRead(position, 8, out ReadOnlySpan<byte> header))
            {
                return false;
            }

            uint size32 = BinaryPrimitives.ReadUInt32BigEndian(header);
            uint type = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(4));
            long headerLength = 8;
            long size;
            if (size32 == 1)
            {
                if (!reader.TryReadUInt64(position + 8, bigEndian: true, out ulong large) || large < 16 || large > long.MaxValue)
                {
                    return false;
                }

                size = (long)large;
                headerLength = 16;
            }
            else if (size32 == 0)
            {
                size = limit - position;
            }
            else if (size32 < 8)
            {
                return false;
            }
            else
            {
                size = size32;
            }

            if (type == Jxlc)
            {
                codestream = position + headerLength;
                return true;
            }

            if (type == Jxlp)
            {
                codestream = position + headerLength + 4;
                return true;
            }

            if (size > limit - position)
            {
                return false;
            }

            position += size;
        }

        return false;
    }

    // SizeHeader: small flag; then the height (5 bits in units of 8 when small, else a 32-bit variable-length value);
    // a 3-bit ratio; the width when the ratio is 0 (same two forms), else derived from the height.
    private static bool TryReadSizeHeader(ref BitReader bits, out uint width, out uint height)
    {
        width = 0;
        height = 0;
        if (!bits.TryRead(1, out uint small))
        {
            return false;
        }

        if (small == 1)
        {
            if (!bits.TryRead(5, out uint div8))
            {
                return false;
            }

            height = (div8 + 1) * 8;
        }
        else if (!TryReadLargeDimension(ref bits, out height))
        {
            return false;
        }

        if (!bits.TryRead(3, out uint ratio))
        {
            return false;
        }

        if (ratio == 0)
        {
            if (small == 1)
            {
                if (!bits.TryRead(5, out uint div8))
                {
                    return false;
                }

                width = (div8 + 1) * 8;
                return true;
            }

            return TryReadLargeDimension(ref bits, out width);
        }

        (uint numerator, uint denominator) = ratio switch
        {
            1 => (1u, 1u),
            2 => (12u, 10u),
            3 => (4u, 3u),
            4 => (3u, 2u),
            5 => (16u, 9u),
            6 => (5u, 4u),
            _ => (2u, 1u),
        };

        width = (uint)((ulong)height * numerator / denominator);
        return true;
    }

    // A selector of 2 bits picks 9, 13, 18 or 30 bits of payload, to which 1 is added.
    private static bool TryReadLargeDimension(ref BitReader bits, out uint value)
    {
        value = 0;
        if (!bits.TryRead(2, out uint selector))
        {
            return false;
        }

        int width = selector switch
        {
            0 => 9,
            1 => 13,
            2 => 18,
            _ => 30,
        };

        if (!bits.TryRead(width, out uint payload))
        {
            return false;
        }

        value = payload + 1;
        return true;
    }

    // ImageMetadata: an all-default flag; otherwise an extra-fields flag, and when set the orientation (3 bits), the
    // optional intrinsic size, the preview flag and the animation flag. Reading stops where the layout gets involved.
    private static void ReadMetadata(ref BitReader bits, ref SniffedImage image)
    {
        if (!bits.TryRead(1, out uint allDefault))
        {
            return;
        }

        if (allDefault == 1)
        {
            image.Orientation = ExifOrientation.Normal;
            return;
        }

        if (!bits.TryRead(1, out uint extraFields))
        {
            return;
        }

        if (extraFields == 0)
        {
            image.Orientation = ExifOrientation.Normal;
            return;
        }

        if (!bits.TryRead(3, out uint orientation) || !bits.TryRead(1, out uint intrinsic))
        {
            return;
        }

        image.Orientation = SniffedImage.ToOrientation(orientation + 1);
        if (intrinsic == 1 && !TryReadSizeHeader(ref bits, out _, out _))
        {
            return;
        }

        if (!bits.TryRead(1, out uint preview) || preview == 1 || !bits.TryRead(1, out uint animation))
        {
            return;
        }

        if (animation == 1)
        {
            image.IsAnimated = true;
            image.FrameCount = 0;
        }
    }

    // Reads bits least significant first, as the codestream stores them.
    private ref struct BitReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _position;

        internal BitReader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _position = 0;
        }

        internal bool TryRead(int count, out uint value)
        {
            value = 0;
            if (count < 0 || count > 32 || _position + count > _data.Length * 8)
            {
                return false;
            }

            ulong result = 0;
            for (int i = 0; i < count; i++)
            {
                int bit = (_data[_position >> 3] >> (_position & 7)) & 1;
                result |= (ulong)bit << i;
                _position++;
            }

            value = (uint)result;
            return true;
        }
    }
}
