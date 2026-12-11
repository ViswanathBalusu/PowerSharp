// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads Windows bitmap headers (spec 14 section 6.6): the core (12 bytes), OS/2 (16 bytes), info (40) and later
/// DIB header variants behind the 14-byte file header.
/// </summary>
internal static class BmpSniffer
{
    private const int FileHeaderLength = 14;
    private const uint BitFields = 3;
    private const uint AlphaBitFields = 6;

    // Where the alpha mask sits in headers that have one (V3 and later; also after the info header for BI_ALPHABITFIELDS).
    private const int AlphaMaskOffset = FileHeaderLength + 52;

    internal static bool TryRead(ref SniffReader reader, ref SniffedImage image)
    {
        if (!reader.TryReadUInt32(FileHeaderLength, bigEndian: false, out uint headerSize)
            || headerSize is not (12 or 16 or 40 or 52 or 56 or 64 or 108 or 124))
        {
            return false;
        }

        int readLength = (int)Math.Min(headerSize, 40);
        if (!reader.TryRead(FileHeaderLength, readLength, out ReadOnlySpan<byte> header))
        {
            return false;
        }

        long width;
        long height;
        int planes;
        int bitCount;
        uint compression = 0;
        double pelsX = 0;
        double pelsY = 0;
        if (headerSize == 12)
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(4));
            height = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(6));
            planes = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(8));
            bitCount = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(10));
        }
        else if (headerSize == 16)
        {
            width = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(4));
            height = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(8));
            planes = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(12));
            bitCount = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(14));
        }
        else
        {
            width = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(4));
            height = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(8));
            planes = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(12));
            bitCount = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(14));
            compression = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(16));
            pelsX = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(24)) * 0.0254;
            pelsY = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(28)) * 0.0254;
        }

        // A negative height means rows run top-down.
        height = Math.Abs(height);
        bool embedded = compression is 4 or 5;
        if (planes != 1 || width <= 0 || height == 0 || width > int.MaxValue || height > int.MaxValue
            || !(bitCount is 1 or 2 or 4 or 8 or 16 or 24 or 32 || (bitCount == 0 && embedded)))
        {
            return false;
        }

        image.PixelWidth = (int)width;
        image.PixelHeight = (int)height;
        image.SetDensity(pelsX, pelsY, primary: true);
        bool? alpha = bitCount == 32 ? ReadAlpha(ref reader, headerSize, compression) : false;
        image.HasAlpha = alpha;
        SetColor(bitCount, alpha == true, ref image);
        return true;
    }

    // 32-bit pixels carry alpha only when a bit mask says so; plain BI_RGB leaves the fourth byte unstated.
    private static bool? ReadAlpha(ref SniffReader reader, uint headerSize, uint compression)
    {
        bool hasMaskField = headerSize >= 56 || (headerSize == 40 && compression == AlphaBitFields);
        if (hasMaskField && reader.TryReadUInt32(AlphaMaskOffset, bigEndian: false, out uint mask) && mask != 0)
        {
            return true;
        }

        return compression is BitFields or AlphaBitFields ? false : null;
    }

    private static void SetColor(int bitCount, bool alpha, ref SniffedImage image)
    {
        if (bitCount == 0)
        {
            image.ColorType = ImageColorType.Unknown;
            return;
        }

        if (bitCount <= 8)
        {
            image.ColorType = ImageColorType.Palette;
            image.BitsPerSample = bitCount;
            image.SamplesPerPixel = 1;
            return;
        }

        image.ColorType = alpha ? ImageColorType.Rgba : ImageColorType.Rgb;
        image.BitsPerSample = bitCount == 16 ? 5 : 8;
        image.SamplesPerPixel = alpha ? 4 : 3;
    }
}
