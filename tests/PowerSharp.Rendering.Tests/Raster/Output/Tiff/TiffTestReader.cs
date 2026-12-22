// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Rendering.Tests.Raster.Output.Tiff;

// Reads the tags of a classic little-endian TIFF file, independently of the library.
internal static class TiffTestReader
{
    internal static List<SortedDictionary<int, long[]>> Pages(byte[] file)
    {
        Assert.AreEqual("II*\0", Encoding.ASCII.GetString(file, 0, 4));
        var pages = new List<SortedDictionary<int, long[]>>();
        for (uint at = U32(file, 4); at != 0;)
        {
            var tags = new SortedDictionary<int, long[]>();
            int count = U16(file, (int)at);
            for (int i = 0; i < count; i++)
            {
                int entry = (int)at + 2 + (i * 12);
                int type = U16(file, entry + 2);
                int values = (int)U32(file, entry + 4);
                int size = type switch { 3 => 2, 4 => 4, 5 => 8, _ => 1 };
                int from = values * size <= 4 ? entry + 8 : (int)U32(file, entry + 8);
                long[] read = new long[values];
                for (int v = 0; v < values; v++)
                {
                    int p = from + (v * size);
                    read[v] = type switch { 3 => U16(file, p), 4 => U32(file, p), 5 => U32(file, p) / Math.Max(1, U32(file, p + 4)), _ => file[p] };
                }

                tags.Add(U16(file, entry), read);
            }

            pages.Add(tags);
            at = U32(file, (int)at + 2 + (count * 12));
        }

        return pages;
    }

    internal static string? Name(SortedDictionary<int, long[]> page)
    {
        if (!page.TryGetValue(285, out long[]? bytes))
        {
            return null;
        }

        return Encoding.UTF8.GetString(Array.ConvertAll(bytes, static value => (byte)value)).TrimEnd('\0');
    }

    private static int U16(byte[] file, int at)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at));
    }

    private static uint U32(byte[] file, int at)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
    }
}
