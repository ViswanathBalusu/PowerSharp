// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;
using PowerSharp.Imaging.Codecs.Tiff;
using PowerSharp.Imaging.Metafiles;

namespace PowerSharp.Imaging.Codecs.Pict;

/// <summary>How the colors of a bitmap become pixels.</summary>
/// <param name="Foreground">The color of the set bits of a bitmap with one bit per pixel and no color table, as 0xBBGGRR.</param>
/// <param name="Background">The color of the other bits.</param>
/// <param name="Mode">The transfer mode.</param>
internal readonly record struct PictColors(uint Foreground, uint Background, int Mode);

/// <summary>The bitmaps and pixel maps of a picture: their header, their color table and their rows.</summary>
internal sealed class PictBitmap
{
    private const int PixelMapFlag = 0x8000;
    private const int RowBytesMask = 0x3FFF;

    // Shorter rows are never packed, and the size of a packed row takes two bytes when a row is longer than this.
    private const int LeastPackedRow = 8;
    private const int LongRow = 250;

    private int _rowBytes;
    private int _packing;
    private int _depth = 1;
    private int _components = 1;
    private bool _isPixelMap;
    private uint[] _colors = [];

    private PictBitmap()
    {
    }

    internal GdiBox Bounds { get; private set; }

    internal int Width => (int)Bounds.Width;

    internal int Height => (int)Bounds.Height;

    /// <summary>Gets a value that tells whether the bitmap has one bit per pixel and takes the colors of the state.</summary>
    internal bool IsMonochrome => !_isPixelMap;

    /// <summary>Reads the header and, unless the pixels hold their colors, the color table.</summary>
    /// <param name="reader">The reader, which fails when the header makes no sense.</param>
    /// <param name="isDirect">Whether the opcode is one of those for pixels that hold their colors.</param>
    internal static PictBitmap ReadHeader(ref PictReader reader, bool isDirect)
    {
        if (isDirect)
        {
            // The address of the pixels in the memory of the application that made the picture.
            _ = reader.U32();
        }

        var result = new PictBitmap();
        int rowBytes = reader.U16();
        result._isPixelMap = (rowBytes & PixelMapFlag) != 0;
        result._rowBytes = rowBytes & RowBytesMask;
        result.Bounds = reader.Box();
        if (result._isPixelMap)
        {
            _ = reader.U16(); // The version,
            result._packing = reader.U16();
            reader.Skip(4 + 8 + 2); // the size of the packed pixels, the resolution and the kind of the pixels.
            result._depth = reader.U16();
            result._components = reader.U16();
            reader.Skip(2 + 12); // The size of a component, and what is not used.
            if (!isDirect)
            {
                result.ReadColors(ref reader);
            }
        }

        bool isKnown = isDirect ? result._isPixelMap && result._depth is 16 or 32 : result._depth is 1 or 2 or 4 or 8;
        if (result.Width <= 0 || result.Height <= 0 || !isKnown || (long)result.Width * result._depth > result._rowBytes * 8L || result._components is < 1 or > 4)
        {
            reader.Fail();
        }

        return result;
    }

    /// <summary>Reads the rows. They are read even when no image can be made of them, because the next opcode comes after them.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="session">The session, which counts the pixels.</param>
    /// <param name="isPacked">Whether the opcode is one of those for packed rows.</param>
    /// <param name="colors">The colors and the mode, which decide which pixels are transparent.</param>
    /// <returns>The image, or <see langword="null"/> when it is over a limit or the data ends.</returns>
    internal RasterImage? ReadPixels(ref PictReader reader, MetafileSession session, bool isPacked, in PictColors colors)
    {
        if (reader.Failed)
        {
            return null;
        }

        int packing = _rowBytes < LeastPackedRow || !isPacked ? 1
            : _depth < 16 ? 0
            : _packing != 0 ? _packing
            : _depth == 16 ? 3 : 4;
        if (packing > 4 || (packing == 2 && _depth != 32) || (packing == 3 && _depth != 16) || (packing == 4 && _depth != 32))
        {
            reader.Fail();
            return null;
        }

        bool isUnpacked = packing is 1 or 2;
        int stored = packing == 2 ? _rowBytes / 4 * 3 : packing == 4 ? _rowBytes / 4 * _components : _rowBytes;
        long least = isUnpacked ? stored : _rowBytes > LongRow ? 2 : 1;
        if (least * Height > reader.Remaining)
        {
            reader.Fail();
            return null;
        }

        RasterImage? image = session.ChargePixels((long)Width * Height) ? RasterImage.Create(Width, Height, PixelFormat.Rgba32) : null;
        byte[] row = new byte[stored];
        for (int y = 0; y < Height && !reader.Failed; y++)
        {
            if ((y & 0xFF) == 0)
            {
                session.CancellationToken.ThrowIfCancellationRequested();
            }

            if (isUnpacked)
            {
                reader.Take(stored).CopyTo(row);
            }
            else
            {
                ReadOnlySpan<byte> packed = reader.Take(_rowBytes > LongRow ? reader.U16() : reader.U8());
                if (image is not null)
                {
                    row.AsSpan(Unpack(packed, row, packing == 3)).Clear();
                }
            }

            if (image is not null)
            {
                Convert(row, image.GetRowSpan(y), packing, colors);
            }
        }

        if (reader.Failed)
        {
            image?.Dispose();
            return null;
        }

        return image;
    }

    private static int Unpack(ReadOnlySpan<byte> packed, Span<byte> row, bool isByWords)
    {
        if (!isByWords)
        {
            return PackBits.Decode(packed, row);
        }

        int at = 0;
        int written = 0;
        while (at < packed.Length && written < row.Length)
        {
            int header = (sbyte)packed[at++];
            if (header >= 0)
            {
                int count = Math.Min(Math.Min((header + 1) * 2, packed.Length - at), row.Length - written);
                packed.Slice(at, count).CopyTo(row[written..]);
                at += count;
                written += count;
            }
            else if (header != -128 && at + 2 <= packed.Length)
            {
                for (int i = 0; i < 1 - header && written + 2 <= row.Length; i++, written += 2)
                {
                    packed.Slice(at, 2).CopyTo(row[written..]);
                }

                at += 2;
            }
        }

        return written;
    }

    // Entries name their index, unless the table is that of a device, whose entries follow each other.
    private void ReadColors(ref PictReader reader)
    {
        _ = reader.U32();
        bool isDevice = (reader.U16() & 0x8000) != 0;
        int count = reader.U16() + 1;
        if (count * 8L > reader.Remaining)
        {
            reader.Fail();
            return;
        }

        _colors = new uint[256];
        for (int i = 0; i < count; i++)
        {
            int index = reader.U16();
            uint color = reader.Color();
            index = isDevice ? i : index;
            if (index < _colors.Length)
            {
                _colors[index] = color;
            }
        }
    }

    private void Convert(ReadOnlySpan<byte> row, Span<byte> target, int packing, in PictColors colors)
    {
        bool isInverted = IsMonochrome && colors.Mode is >= 4 and < 8;
        int operation = colors.Mode < 8 ? colors.Mode & 3 : 0;
        int plane = _rowBytes / 4;
        for (int x = 0; x < Width; x++)
        {
            uint color;
            byte alpha = 255;
            if (IsMonochrome)
            {
                bool isSet = (row[x >> 3] & (0x80 >> (x & 7))) != 0;
                color = isSet != isInverted ? colors.Foreground : colors.Background;
                if (operation != 0)
                {
                    // Only the set bits are drawn: in the foreground color, as an inversion, or in the background color.
                    alpha = isSet != isInverted ? (byte)255 : (byte)0;
                    color = operation switch { 1 => colors.Foreground, 2 => 0xFFFFFF, _ => colors.Background };
                }
            }
            else
            {
                color = _depth switch
                {
                    16 => FromFifteenBits(BinaryPrimitives.ReadUInt16BigEndian(row[(x * 2)..])),
                    32 when packing == 4 => FromPlanes(row, x, plane),
                    32 when packing == 2 => (uint)(row[x * 3] | (row[(x * 3) + 1] << 8) | (row[(x * 3) + 2] << 16)),
                    32 => (uint)(row[(x * 4) + 1] | (row[(x * 4) + 2] << 8) | (row[(x * 4) + 3] << 16)),
                    _ => _colors[(row[x * _depth >> 3] >> (8 - _depth - (x * _depth & 7))) & ((1 << _depth) - 1)],
                };
                if (colors.Mode == PictPainter.TransparentMode && color == colors.Background)
                {
                    alpha = 0;
                }
            }

            Span<byte> pixel = target.Slice(x * 4, 4);
            pixel[0] = alpha == 0 ? (byte)0 : (byte)color;
            pixel[1] = alpha == 0 ? (byte)0 : (byte)(color >> 8);
            pixel[2] = alpha == 0 ? (byte)0 : (byte)(color >> 16);
            pixel[3] = alpha;
        }
    }

    private static uint FromFifteenBits(ushort value)
    {
        uint red = (uint)(value >> 10) & 31;
        uint green = (uint)(value >> 5) & 31;
        uint blue = (uint)value & 31;
        return ((red << 3) | (red >> 2)) | (((green << 3) | (green >> 2)) << 8) | (((blue << 3) | (blue >> 2)) << 16);
    }

    // One row of each component after the other; with four of them the first one is not a color.
    private uint FromPlanes(ReadOnlySpan<byte> row, int x, int plane)
    {
        if (_components < 3)
        {
            uint gray = row[((_components - 1) * plane) + x];
            return gray | (gray << 8) | (gray << 16);
        }

        int red = ((_components - 3) * plane) + x;
        return (uint)(row[red] | (row[red + plane] << 8) | (row[red + (2 * plane)] << 16));
    }
}

/// <summary>An 8 by 8 pattern: a mask that takes the colors of the state, a color, or pixels of its own.</summary>
/// <param name="Mask">The rows from top to bottom, one byte each, with the left pixel in the highest bit.</param>
/// <param name="Color">The color that stands for the pattern, as 0xBBGGRR, or <see langword="null"/>.</param>
/// <param name="Tile">The pixels, or <see langword="null"/>.</param>
internal sealed record PictPattern(ulong Mask, uint? Color = null, MetafileImage? Tile = null)
{
    internal static PictPattern Black { get; } = new(ulong.MaxValue);

    internal static PictPattern White { get; } = new(0);

    /// <summary>Reads a pixel pattern.</summary>
    internal static PictPattern Read(ref PictReader reader, MetafileCanvas canvas)
    {
        const int Pixels = 1;
        const int Dithered = 2;
        int kind = reader.U16();
        ulong mask = reader.U64();
        if (kind == Dithered)
        {
            return new PictPattern(mask, reader.Color());
        }

        if (kind != Pixels)
        {
            return new PictPattern(mask);
        }

        var bitmap = PictBitmap.ReadHeader(ref reader, isDirect: false);
        using RasterImage? image = bitmap.ReadPixels(ref reader, canvas.Session, isPacked: true, new PictColors(0, 0xFFFFFF, 0));
        return new PictPattern(mask, null, image is null ? null : canvas.Images.Add(image));
    }
}
