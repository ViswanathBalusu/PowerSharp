// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>Turns a device-independent bitmap into a BMP file (FR-PPT-174).</summary>
internal static class BitmapBlip
{
    /// <summary>The size of the header that a BMP file has before the bitmap.</summary>
    internal const int FileHeaderSize = 14;

    /// <summary>The bytes of the bitmap that <see cref="TryCreateFileHeader"/> needs.</summary>
    internal const int PrefixSize = 40;

    private const int CoreHeaderSize = 12;
    private const int InfoHeaderSize = 40;
    private const uint BitFields = 3;
    private const uint AlphaBitFields = 6;

    /// <summary>Makes the file header for a bitmap ([MS-WMF] 2.2.2.9 and the BMP file format).</summary>
    /// <param name="prefix">The first <see cref="PrefixSize"/> bytes of the bitmap, or all when it is shorter.</param>
    /// <param name="length">The size of the bitmap in bytes.</param>
    /// <param name="header">Receives <see cref="FileHeaderSize"/> bytes.</param>
    /// <returns><see langword="false"/> when the bitmap has no header of a known kind or no room for its colors.</returns>
    internal static bool TryCreateFileHeader(ReadOnlySpan<byte> prefix, long length, Span<byte> header)
    {
        if (!TryGetPixelOffset(prefix, length, out uint offset) || length > uint.MaxValue - FileHeaderSize)
        {
            return false;
        }

        header[..FileHeaderSize].Clear();
        header[0] = (byte)'B';
        header[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(header[2..], (uint)length + FileHeaderSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header[10..], offset + FileHeaderSize);
        return true;
    }

    /// <summary>Finds the pixels of a bitmap behind its header, masks and palette.</summary>
    /// <param name="prefix">The start of the bitmap.</param>
    /// <param name="length">The size of the bitmap in bytes.</param>
    /// <param name="offset">The offset of the pixels.</param>
    /// <returns><see langword="false"/> when the bitmap has no header of a known kind or no room for its colors.</returns>
    internal static bool TryGetPixelOffset(ReadOnlySpan<byte> prefix, long length, out uint offset)
    {
        offset = 0;
        if (prefix.Length < CoreHeaderSize)
        {
            return false;
        }

        uint size = BinaryPrimitives.ReadUInt32LittleEndian(prefix);
        ulong pixels;
        if (size == CoreHeaderSize)
        {
            int bits = BinaryPrimitives.ReadUInt16LittleEndian(prefix[10..]);
            pixels = (ulong)CoreHeaderSize + (bits <= 8 ? 3UL << bits : 0);
        }
        else
        {
            if (size < InfoHeaderSize || prefix.Length < InfoHeaderSize)
            {
                return false;
            }

            int bits = BinaryPrimitives.ReadUInt16LittleEndian(prefix[14..]);
            uint compression = BinaryPrimitives.ReadUInt32LittleEndian(prefix[16..]);
            ulong colors = BinaryPrimitives.ReadUInt32LittleEndian(prefix[32..]);
            if (colors == 0 && bits is > 0 and <= 8)
            {
                colors = 1UL << bits;
            }

            // The later headers contain the masks; after the first one they follow it.
            ulong masks = size == InfoHeaderSize ? compression switch { BitFields => 12UL, AlphaBitFields => 16UL, _ => 0UL } : 0UL;
            pixels = size + masks + (colors * 4);
        }

        if (pixels > (ulong)length)
        {
            return false;
        }

        offset = (uint)pixels;
        return true;
    }
}
