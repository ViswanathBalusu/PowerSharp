// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Recognizes the <c>OfficeArtMetafileHeader</c> ([MS-ODRAW] 2.2.31) in front of a PICT, with which the pictures of binary Office files are kept
/// (FR-PPT-175): the size of the picture, its bounds, the size to draw it in, the number of bytes that follow, and whether they are compressed.
/// </summary>
/// <remarks>
/// The header has no signature of its own. It is recognized by its two constants, by bounds and sizes that are not empty, and by the zlib header or
/// the version opcode of the picture behind it. EMF and WMF pictures are never kept with this header.
/// </remarks>
internal static class PictBlipHeader
{
    /// <summary>The number of bytes in front of the picture.</summary>
    internal const int Length = 34;

    /// <summary>The number of bytes that decide.</summary>
    internal const int SignatureLength = Length + VersionOffset + VersionLength;

    private const int VersionOffset = 10;
    private const int VersionLength = 4;
    private const byte Deflated = 0;
    private const byte Stored = 0xFE;
    private const byte NoFilter = 0xFE;
    private const float EmuPerPoint = 12_700;

    private static ReadOnlySpan<byte> Version2 => [0x00, 0x11, 0x02, 0xFF];

    /// <summary>Reads the header.</summary>
    /// <param name="head">The first bytes of the image.</param>
    /// <param name="size">The size to draw the picture in, in points.</param>
    /// <returns><see langword="true"/> when the bytes begin with the header of a PICT.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> head, out SizeF size)
    {
        size = default;
        if (head.Length < SignatureLength || head[33] != NoFilter || head[32] is not (Deflated or Stored))
        {
            return false;
        }

        int width = BinaryPrimitives.ReadInt32LittleEndian(head[20..]);
        int height = BinaryPrimitives.ReadInt32LittleEndian(head[24..]);
        bool isStated = BinaryPrimitives.ReadUInt32LittleEndian(head) != 0
            && BinaryPrimitives.ReadUInt32LittleEndian(head[28..]) != 0
            && BinaryPrimitives.ReadInt32LittleEndian(head[12..]) > BinaryPrimitives.ReadInt32LittleEndian(head[4..])
            && BinaryPrimitives.ReadInt32LittleEndian(head[16..]) > BinaryPrimitives.ReadInt32LittleEndian(head[8..])
            && width > 0
            && height > 0;
        if (!isStated || !(head[32] == Deflated ? IsZlib(head[Length..]) : head.Slice(Length + VersionOffset, VersionLength).SequenceEqual(Version2)))
        {
            return false;
        }

        size = new SizeF(width / EmuPerPoint, height / EmuPerPoint);
        return true;
    }

    // RFC 1950: deflate with a window of at most 32 KiB, no preset dictionary, and a check that makes the two bytes a multiple of 31.
    private static bool IsZlib(ReadOnlySpan<byte> data)
    {
        return (data[0] & 0x0F) == 8 && data[0] >> 4 <= 7 && (data[1] & 0x20) == 0 && ((data[0] << 8) | data[1]) % 31 == 0;
    }
}
