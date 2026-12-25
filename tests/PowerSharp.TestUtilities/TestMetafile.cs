// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Testing;

/// <summary>A small EMF, written by hand from [MS-EMF] section 2.3: 100 by 50 pixels of 1/100 inch, the left half lime and the right half blue; and a WMF of [MS-WMF] section 2.3 that shows the same.</summary>
public static class TestMetafile
{
    /// <summary>The width in points.</summary>
    public const float Width = 72f;

    /// <summary>The height in points.</summary>
    public const float Height = 36f;

    /// <summary>Creates the file.</summary>
    /// <returns>The bytes.</returns>
    public static byte[] Create()
    {
        int[][] records =
        [
            // EMR_HEADER: bounds, frame in 0.01 mm, signature, version, size, records, handles, description, palette, device in pixels and millimeters.
            [1, 0, 0, 0, 99, 49, 0, 0, 2540, 1270, 0x464D4520, 0x10000, 0, 0, 3, 0, 0, 0, 1000, 1000, 254, 254],

            // EMR_SELECTOBJECT of the stock object NULL_PEN; two solid brushes, each with an EMR_RECTANGLE.
            [37, 0, unchecked((int)0x80000008)],
            [39, 0, 1, 0, 0x00FF00, 0],
            [37, 0, 1],
            [43, 0, 0, 0, 51, 51],
            [39, 0, 2, 0, 0xFF0000, 0],
            [37, 0, 2],
            [43, 0, 50, 0, 101, 51],
            [14, 0, 0, 16, 20],
        ];
        int[] data = [.. records.SelectMany(static record => record)];
        data[12] = data.Length * 4;
        data[13] = records.Length;
        byte[] bytes = new byte[data.Length * 4];
        int start = 0;
        foreach (int[] record in records)
        {
            data[start + 1] = record.Length * 4;
            start += record.Length;
        }

        for (int i = 0; i < data.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 4), data[i]);
        }

        return bytes;
    }

    /// <summary>Creates the WMF with a placeable header.</summary>
    /// <returns>The bytes.</returns>
    public static byte[] CreateWmf()
    {
        ushort[][] records =
        [
            // META_SETMAPMODE (anisotropic), META_SETWINDOWORG and META_SETWINDOWEXT, y before x.
            [0x0103, 8],
            [0x020B, 0, 0],
            [0x020C, 50, 100],

            // A pen of the style PS_NULL; two solid brushes, each with a META_RECTANGLE (bottom, right, top, left).
            [0x02FA, 5, 0, 0, 0, 0],
            [0x012D, 0],
            [0x02FC, 0, 0xFF00, 0, 0],
            [0x012D, 1],
            [0x041B, 51, 51, 0, 0],
            [0x02FC, 0, 0, 0xFF, 0],
            [0x012D, 2],
            [0x041B, 51, 101, 0, 50],
            [0],
        ];
        List<ushort> words = [0xCDD7, 0x9AC6, 0, 0, 0, 100, 50, 100, 0, 0];
        words.Add(words.Aggregate((ushort)0, static (sum, word) => (ushort)(sum ^ word)));

        // META_HEADER: the type, 9 words, version 3.0, the words of the file, 3 objects, the words of the largest record. A record starts with its words.
        int size = 9 + records.Sum(static record => record.Length + 2);
        words.AddRange([1, 9, 0x0300, (ushort)size, 0, 3, (ushort)(records.Max(static record => record.Length) + 2), 0, 0]);
        foreach (ushort[] record in records)
        {
            words.AddRange([(ushort)(record.Length + 2), 0, .. record]);
        }

        byte[] bytes = new byte[words.Count * 2];
        for (int i = 0; i < words.Count; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), words[i]);
        }

        return bytes;
    }
}
