// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Bmp;

/// <summary>The compression of a DIB ([MS-WMF] 2.1.1.7; BI_ALPHABITFIELDS from the Windows CE BITMAPINFOHEADER).</summary>
internal enum DibCompression
{
    Rgb = 0,
    Rle8 = 1,
    Rle4 = 2,
    BitFields = 3,
    Jpeg = 4,
    Png = 5,
    AlphaBitFields = 6,
}

/// <summary>
/// The header of a device-independent bitmap with what follows it up to the pixels: the masks, the colour table and, in a V5 header,
/// the colour profile (spec 14 FR-IMG-310, FR-IMG-316, FR-IMG-317). Offsets are from the first byte of the header.
/// </summary>
internal sealed class DibHeader
{
    private const uint ProfileLinked = 0x4C494E4B;
    private const uint ProfileEmbedded = 0x4D424544;

    internal int Size { get; private init; }

    internal long Width { get; private init; }

    /// <summary>The number of rows; a top-down bitmap has a negative height in the file.</summary>
    internal long Height { get; private init; }

    internal bool TopDown { get; private init; }

    internal int BitCount { get; private init; }

    internal DibCompression Compression { get; private init; }

    internal uint RedMask { get; private set; }

    internal uint GreenMask { get; private set; }

    internal uint BlueMask { get; private set; }

    internal uint AlphaMask { get; private set; }

    internal int PixelsPerMetreX { get; private init; }

    internal int PixelsPerMetreY { get; private init; }

    /// <summary>The number of colour table entries that the header names.</summary>
    internal long ColourCount { get; private init; }

    internal int ColourEntryBytes { get; private init; }

    /// <summary>Where the colour table starts.</summary>
    internal int PaletteOffset { get; private set; }

    /// <summary>Where the pixels start when nothing else says so (a packed DIB).</summary>
    internal long PackedPixelOffset => PaletteOffset + (ColourCount * ColourEntryBytes);

    internal long ProfileOffset { get; private init; }

    internal long ProfileSize { get; private init; }

    internal bool HasLinkedProfile { get; private init; }

    /// <summary>Reads the header of a DIB; returns what is wrong, or <see langword="null"/>.</summary>
    /// <param name="dib">The bytes from the first byte of the header.</param>
    /// <param name="header">The header.</param>
    /// <param name="unsupported">Tells whether what is wrong is a feature that is not decoded.</param>
    internal static string? Read(ReadOnlySpan<byte> dib, out DibHeader header, out bool unsupported)
    {
        header = null!;
        unsupported = false;
        if (dib.Length < 4)
        {
            return "The data ends before the bitmap header.";
        }

        int size = BinaryPrimitives.ReadInt32LittleEndian(dib);
        if (size is not (12 or 40 or 52 or 56 or 108 or 124))
        {
            unsupported = size is 16 or 64;
            return unsupported ? "The OS/2 2.x bitmap header is not decoded." : "The bitmap header has an unknown size.";
        }

        if (dib.Length < size)
        {
            return "The data ends inside the bitmap header.";
        }

        DibHeader result;
        if (size == 12)
        {
            int bits = BinaryPrimitives.ReadUInt16LittleEndian(dib[10..]);
            result = new DibHeader
            {
                Size = size,
                Width = BinaryPrimitives.ReadUInt16LittleEndian(dib[4..]),
                Height = BinaryPrimitives.ReadUInt16LittleEndian(dib[6..]),
                BitCount = bits,
                ColourCount = bits is > 0 and <= 8 ? 1 << bits : 0,
                ColourEntryBytes = 3,
                PaletteOffset = size,
            };
        }
        else
        {
            long height = BinaryPrimitives.ReadInt32LittleEndian(dib[8..]);
            int bits = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
            uint used = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);
            uint space = size >= 108 ? BinaryPrimitives.ReadUInt32LittleEndian(dib[56..]) : 0;
            bool profile = size >= 124 && space == ProfileEmbedded;
            result = new DibHeader
            {
                Size = size,
                Width = BinaryPrimitives.ReadInt32LittleEndian(dib[4..]),
                Height = Math.Abs(height),
                TopDown = height < 0,
                BitCount = bits,
                Compression = (DibCompression)BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]),
                PixelsPerMetreX = BinaryPrimitives.ReadInt32LittleEndian(dib[24..]),
                PixelsPerMetreY = BinaryPrimitives.ReadInt32LittleEndian(dib[28..]),
                ColourCount = used != 0 ? used : bits is > 0 and <= 8 ? 1 << bits : 0,
                ColourEntryBytes = 4,
                PaletteOffset = size,
                ProfileOffset = profile ? BinaryPrimitives.ReadUInt32LittleEndian(dib[112..]) : 0,
                ProfileSize = profile ? BinaryPrimitives.ReadUInt32LittleEndian(dib[116..]) : 0,
                HasLinkedProfile = size >= 124 && space == ProfileLinked,
            };
        }

        if (result.Width <= 0 || result.Height <= 0)
        {
            return "The bitmap has no pixels.";
        }

        if (result.BitCount == 64)
        {
            unsupported = true;
            return "Bitmaps of 64 bits per pixel are not decoded.";
        }

        bool jpegOrPng = result.Compression is DibCompression.Jpeg or DibCompression.Png;
        if (!jpegOrPng && result.BitCount is not (1 or 2 or 4 or 8 or 16 or 24 or 32))
        {
            return "The bit count of the bitmap is not defined.";
        }

        bool fields = result.Compression is DibCompression.BitFields or DibCompression.AlphaBitFields;
        bool fits = result.Compression switch
        {
            DibCompression.Rgb or DibCompression.Jpeg or DibCompression.Png => true,
            DibCompression.Rle8 => result.BitCount == 8,
            DibCompression.Rle4 => result.BitCount == 4,
            DibCompression.BitFields or DibCompression.AlphaBitFields => result.BitCount is 16 or 32,
            _ => false,
        };
        if (!fits)
        {
            unsupported = true;
            return "The compression of the bitmap is not decoded.";
        }

        if (result.TopDown && result.Compression is DibCompression.Rle8 or DibCompression.Rle4)
        {
            unsupported = true;
            return "A top-down bitmap cannot be run-length encoded.";
        }

        if (fields)
        {
            // In a 40-byte header the masks follow it; a longer header holds them at the same offsets.
            int masks = result.Compression == DibCompression.AlphaBitFields || size >= 56 ? 4 : 3;
            if (dib.Length < 40 + (masks * 4))
            {
                return "The data ends inside the bit-field masks.";
            }

            result.RedMask = BinaryPrimitives.ReadUInt32LittleEndian(dib[40..]);
            result.GreenMask = BinaryPrimitives.ReadUInt32LittleEndian(dib[44..]);
            result.BlueMask = BinaryPrimitives.ReadUInt32LittleEndian(dib[48..]);
            result.AlphaMask = masks == 4 ? BinaryPrimitives.ReadUInt32LittleEndian(dib[52..]) : 0;
            if (size == 40)
            {
                result.PaletteOffset = 40 + (masks * 4);
            }
        }
        else if (result.BitCount == 16)
        {
            result.RedMask = 0x7C00;
            result.GreenMask = 0x03E0;
            result.BlueMask = 0x001F;
        }
        else if (result.BitCount == 32)
        {
            result.RedMask = 0x00FF0000;
            result.GreenMask = 0x0000FF00;
            result.BlueMask = 0x000000FF;
        }

        header = result;
        return null;
    }
}
