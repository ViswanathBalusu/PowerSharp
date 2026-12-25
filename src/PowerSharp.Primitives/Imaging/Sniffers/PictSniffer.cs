// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads the picture frame of a version 2 PICT (spec 14 section 6.6): the version opcode follows the 10-byte size and
/// frame header at offset 10, 522 (after a 512-byte application header) or 512. The frame is the eight bytes in front
/// of the opcode (top, left, bottom, right as big-endian 16-bit integers); a PICT is 72 dots per inch. A PICT of a binary
/// Office file has the header that <see cref="PictBlipHeader"/> reads in front, which states the size.
/// </summary>
internal static class PictSniffer
{
    private const int OpcodeLength = 4;
    private const int FrameLength = 8;
    private const double DotsPerInch = 72;

    internal static bool TryRead(ref SniffReader reader, ref SniffedImage image)
    {
        if (reader.TryRead(0, PictBlipHeader.SignatureLength, out ReadOnlySpan<byte> head) && PictBlipHeader.TryRead(head, out SizeF size))
        {
            image.SetDensity(DotsPerInch, DotsPerInch, primary: true);
            image.VectorSize = size;
            return true;
        }

        if (!TryFindOpcode(ref reader, 10, out long opcode)
            && !TryFindOpcode(ref reader, 522, out opcode)
            && !TryFindOpcode(ref reader, 512, out opcode))
        {
            return false;
        }

        if (!reader.TryRead(opcode - FrameLength, FrameLength, out ReadOnlySpan<byte> frame))
        {
            return false;
        }

        int top = BinaryPrimitives.ReadInt16BigEndian(frame);
        int left = BinaryPrimitives.ReadInt16BigEndian(frame.Slice(2));
        int bottom = BinaryPrimitives.ReadInt16BigEndian(frame.Slice(4));
        int right = BinaryPrimitives.ReadInt16BigEndian(frame.Slice(6));
        image.SetDensity(DotsPerInch, DotsPerInch, primary: true);
        if (right > left && bottom > top)
        {
            // At 72 dots per inch one unit is one point.
            image.VectorSize = new SizeF(right - left, bottom - top);
        }

        return true;
    }

    private static bool TryFindOpcode(ref SniffReader reader, long offset, out long found)
    {
        found = offset;
        return reader.TryRead(offset, OpcodeLength, out ReadOnlySpan<byte> bytes) && bytes.SequenceEqual(Version2);
    }

    private static ReadOnlySpan<byte> Version2 => [0x00, 0x11, 0x02, 0xFF];
}
