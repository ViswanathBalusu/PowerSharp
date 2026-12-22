// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Imaging.Metafiles.Wmf;

/// <summary>
/// The Bitmap16 object of [MS-WMF] section 2.2.2.1, which has the pixels in the format of some device. Only a bitmap of one bit per pixel can be
/// read without that device (FR-IMG-485).
/// </summary>
internal static class DeviceBitmap
{
    private const int InfoBytes = 40;
    private const int TableBytes = 8;

    /// <summary>Turns a bitmap of one bit per pixel into a device-independent one.</summary>
    /// <param name="data">The bitmap.</param>
    /// <param name="pixels">The offset of the pixels: 10, or 32 in a pattern brush.</param>
    /// <param name="zero">The color of zero bits, 0xBBGGRR.</param>
    /// <param name="one">The color of one bits, 0xBBGGRR.</param>
    /// <param name="isUnsupported">Receives whether the bitmap has more than one bit per pixel.</param>
    /// <returns>The bitmap, or <see langword="null"/>.</returns>
    internal static byte[]? ToDib(ReadOnlySpan<byte> data, int pixels, uint zero, uint one, out bool isUnsupported)
    {
        var cursor = new MetafileCursor(data);
        cursor.Skip(2);
        int width = cursor.I16();
        int height = cursor.I16();
        int stride = cursor.I16();
        int planes = cursor.U8();
        int depth = cursor.U8();
        isUnsupported = !cursor.Failed && (planes != 1 || depth != 1);
        if (cursor.Failed || isUnsupported || width <= 0 || height <= 0 || stride < (width + 7) / 8 || pixels + ((long)stride * height) > data.Length)
        {
            return null;
        }

        int target = (width + 31) / 32 * 4;
        byte[] dib = new byte[InfoBytes + TableBytes + (target * height)];
        BinaryPrimitives.WriteInt32LittleEndian(dib, InfoBytes);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), -height);
        dib[12] = 1;
        dib[14] = 1;
        WriteColor(dib.AsSpan(InfoBytes), zero);
        WriteColor(dib.AsSpan(InfoBytes + 4), one);
        for (int y = 0; y < height; y++)
        {
            data.Slice(pixels + (y * stride), Math.Min(stride, target)).CopyTo(dib.AsSpan(InfoBytes + TableBytes + (y * target)));
        }

        return dib;
    }

    private static void WriteColor(Span<byte> entry, uint color)
    {
        entry[0] = (byte)(color >> 16);
        entry[1] = (byte)(color >> 8);
        entry[2] = (byte)color;
    }
}
