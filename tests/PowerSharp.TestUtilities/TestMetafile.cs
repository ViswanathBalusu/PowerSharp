// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Testing;

/// <summary>A small EMF, written by hand from [MS-EMF] section 2.3: 100 by 50 pixels of 1/100 inch, the left half lime and the right half blue.</summary>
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
}
