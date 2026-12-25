// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Samples.RasterOutput;

/// <summary>Reads enough of the written files to show that they are what was asked for.</summary>
internal static class FileChecks
{
    public static void Png(ReadOnlySpan<byte> file)
    {
        Require(file.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), "not a PNG file");
    }

    public static void Gif(ReadOnlySpan<byte> file)
    {
        Require(file.StartsWith("GIF89a"u8) || file.StartsWith("GIF87a"u8), "not a GIF file");
    }

    public static void OneBitBmp(ReadOnlySpan<byte> file)
    {
        Require(file.Length > 30 && file.StartsWith("BM"u8), "not a BMP file");
        Require(BinaryPrimitives.ReadUInt16LittleEndian(file[28..]) == 1, "the BMP is not 1 bit for each pixel");
    }

    /// <summary>The number of pages of a TIFF file whose pages all are 1 bit for each pixel and compressed with CCITT Group 4.</summary>
    public static int CountGroup4Pages(ReadOnlySpan<byte> file)
    {
        Require(file.Length > 8 && (file.StartsWith("II*\0"u8) || file.StartsWith("MM\0*"u8)), "not a TIFF file");
        bool little = file[0] == (byte)'I';
        HashSet<uint> seen = [];
        uint offset = ReadUInt32(file, 4, little);
        while (offset != 0)
        {
            Require(seen.Add(offset) && offset + 2L <= file.Length, "the TIFF page chain is broken");
            int entries = ReadUInt16(file, (int)offset, little);
            Require(offset + 2L + (12L * entries) + 4 <= file.Length, "a TIFF page is cut off");
            int bits = 1;
            int compression = 1;
            for (int i = 0; i < entries; i++)
            {
                int entry = (int)offset + 2 + (12 * i);
                int tag = ReadUInt16(file, entry, little);
                if (tag == 258)
                {
                    bits = ReadUInt16(file, entry + 8, little);
                }
                else if (tag == 259)
                {
                    compression = ReadUInt16(file, entry + 8, little);
                }
            }

            Require(bits == 1 && compression == 4, "a TIFF page is not 1 bit with CCITT Group 4");
            offset = ReadUInt32(file, (int)offset + 2 + (12 * entries), little);
        }

        return seen.Count;
    }

    private static int ReadUInt16(ReadOnlySpan<byte> file, int at, bool little)
    {
        return little ? BinaryPrimitives.ReadUInt16LittleEndian(file[at..]) : BinaryPrimitives.ReadUInt16BigEndian(file[at..]);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> file, int at, bool little)
    {
        return little ? BinaryPrimitives.ReadUInt32LittleEndian(file[at..]) : BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException(message);
        }
    }
}
