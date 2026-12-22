// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Bmp;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>An image of the display list with its size in pixels.</summary>
internal readonly record struct MetafileImage(ImageId Id, int Width, int Height);

/// <summary>What is done to the pixels of a bitmap before it is drawn.</summary>
internal enum PixelTreatment
{
    None,

    /// <summary>Every color becomes its complement.</summary>
    Invert,

    /// <summary>The unused byte of 32-bit pixels is the opacity and the colors are multiplied by it (AC_SRC_ALPHA).</summary>
    PremultipliedAlpha,

    /// <summary>Pixels of the key color become transparent.</summary>
    KeyColor,

    /// <summary>Every color is multiplied by the key color.</summary>
    Multiply,

    /// <summary>A bitmap of one bit per pixel takes the key color for its zero bits and the second one for its one bits.</summary>
    Monochrome,
}

/// <summary>A source rectangle of the bitmap records: the header with its colors, and the pixels.</summary>
internal readonly ref struct DibSource
{
    internal DibSource(ReadOnlySpan<byte> info, ReadOnlySpan<byte> bits, uint usage)
    {
        Info = info;
        Bits = bits;
        Usage = usage;
    }

    /// <summary>Gets the bitmap header and the color table.</summary>
    internal ReadOnlySpan<byte> Info { get; }

    internal ReadOnlySpan<byte> Bits { get; }

    /// <summary>Gets the meaning of the color table: 0 colors, 1 indexes of the logical palette, 2 no table.</summary>
    internal uint Usage { get; }

    internal bool IsEmpty => Info.IsEmpty;

    /// <summary>Splits a bitmap whose parts follow each other. The result is empty when the header is damaged.</summary>
    internal static DibSource FromPacked(ReadOnlySpan<byte> dib, uint usage)
    {
        if (DibHeader.Read(dib, out DibHeader header, out _) is not null)
        {
            return default;
        }

        // Palette indexes take two bytes and not four.
        long offset = usage == 1 && header.BitCount <= 8 ? header.PaletteOffset + (header.ColourCount * 2L) : header.PackedPixelOffset;
        return offset > dib.Length ? default : new DibSource(dib[..(int)offset], dib[(int)offset..], usage);
    }

    /// <summary>
    /// Gets a value that tells whether the bitmap has one bit per pixel, black for 0 and white for 1. GDI makes a monochrome bitmap of such a
    /// source in some records, which has the text and the background color; any other color table is used as it is (measured).
    /// </summary>
    internal bool IsMonochrome
    {
        get
        {
            const int HeaderBytes = 40;
            return Info.Length == HeaderBytes + 8 && Info[0] == HeaderBytes && Info[14] == 1 && Info[15] == 0
                && Info[HeaderBytes..].SequenceEqual<byte>([0, 0, 0, 0, 255, 255, 255, 0]);
        }
    }

    /// <summary>Writes the colors of a monochrome bitmap, 0xBBGGRR, into a copy of its color table.</summary>
    internal byte[] Recolor(uint zero, uint one)
    {
        byte[] info = Info.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(info.AsSpan(info.Length - 8), (zero & 0xFFFFFF) << 8);
        BinaryPrimitives.WriteUInt32BigEndian(info.AsSpan(info.Length - 4), (one & 0xFFFFFF) << 8);
        return info;
    }

    /// <summary>Reads the size that the header states.</summary>
    internal bool TryGetSize(out int width, out int height, out bool topDown)
    {
        width = 0;
        height = 0;
        topDown = false;
        var cursor = new MetafileCursor(Info);
        bool core = cursor.U32() == 12;
        width = core ? cursor.U16() : cursor.I32();
        int stored = core ? cursor.U16() : cursor.I32();
        topDown = stored < 0;
        height = stored == int.MinValue ? 0 : Math.Abs(stored);
        return !cursor.Failed && width > 0 && height > 0;
    }
}

/// <summary>
/// Turns the bitmaps of a metafile into image resources (FR-IMG-402): the BMP decoder reads them, their bytes go to the blob store as PNG
/// files, and equal bitmaps are decoded once, by the SHA-256 of their content.
/// </summary>
internal sealed class MetafileImages
{
    private readonly MetafileSession _session;
    private readonly DisplayListBuilder _builder;
    private readonly Dictionary<Key, MetafileImage?> _images = [];
    private readonly BlobStoreFilterImageSink? _sink;

    internal MetafileImages(MetafileSession session, DisplayListBuilder builder)
    {
        _session = session;
        _builder = builder;
        _sink = session.Blobs is { } blobs ? new BlobStoreFilterImageSink(blobs) : null;
    }

    /// <summary>Gets the image of a bitmap, or <see langword="null"/> when it cannot be decoded; that is then reported.</summary>
    internal MetafileImage? Get(in DibSource source, LogicalPalette palette, PixelTreatment treatment, long offset, uint color = 0, uint second = 0)
    {
        byte[] dib = Assemble(source, palette);
        long pixelOffset = dib.Length - source.Bits.Length;
        Span<byte> settings = stackalloc byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(settings, (int)treatment);
        BinaryPrimitives.WriteUInt32LittleEndian(settings[4..], color);
        BinaryPrimitives.WriteUInt32LittleEndian(settings[8..], second);
        BinaryPrimitives.WriteInt32LittleEndian(settings[12..], (int)pixelOffset);
        Key key = Hash(dib, settings);
        if (!_images.TryGetValue(key, out MetafileImage? image))
        {
            image = Decode(dib, pixelOffset, treatment, color, second);
            _images[key] = image;
        }

        if (image is null)
        {
            _session.Malformed(offset);
        }

        return image;
    }

    /// <summary>Decodes a complete image file, or returns <see langword="null"/> when that fails.</summary>
    internal RasterImage? DecodeFile(ReadOnlySpan<byte> file)
    {
        try
        {
            var image = RasterImage.Decode(file, new DecodeOptions { Limits = _session.Limits }, _session.CancellationToken);
            if (_session.ChargePixels((long)image.Width * image.Height))
            {
                return image;
            }

            image.Dispose();
            return null;
        }
        catch (Exception exception) when (exception is ImageDecodeException or ResourceLimitExceededException)
        {
            return null;
        }
    }

    /// <summary>Adds pixels to the display list, or returns <see langword="null"/> without a blob store.</summary>
    internal MetafileImage? Add(RasterImage image)
    {
        if (_sink is null)
        {
            _session.Approximated("bitmap without a blob store");
            return null;
        }

        return new MetafileImage(_sink.AddImage(_builder, image, _session.CancellationToken), image.Width, image.Height);
    }

    private static Key Hash(ReadOnlySpan<byte> dib, ReadOnlySpan<byte> settings)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(settings);
        hash.AppendData(dib);
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        _ = hash.GetHashAndReset(digest);
        return new Key(BinaryPrimitives.ReadUInt128LittleEndian(digest), BinaryPrimitives.ReadUInt128LittleEndian(digest[16..]));
    }

    // Puts the header, a table of colors and the pixels one after the other, as the BMP decoder reads them.
    private static byte[] Assemble(in DibSource source, LogicalPalette palette)
    {
        ReadOnlySpan<byte> info = source.Info;
        if (source.Usage is not (1 or 2) || info.Length < 16)
        {
            return [.. info, .. source.Bits];
        }

        int size = BinaryPrimitives.ReadInt32LittleEndian(info);
        bool core = size == 12;
        if (!(core || (size >= 40 && size <= info.Length)))
        {
            return [.. info, .. source.Bits];
        }

        int depth = BinaryPrimitives.ReadUInt16LittleEndian(info[(core ? 10 : 14)..]);
        if (depth is not (1 or 2 or 4 or 8))
        {
            return [.. info, .. source.Bits];
        }

        int used = core ? 0 : (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(info[32..]), 256);
        int count = used == 0 ? 1 << depth : used;
        int entryBytes = core ? 3 : 4;
        byte[] result = new byte[size + (count * entryBytes) + source.Bits.Length];
        info[..size].CopyTo(result);
        for (int i = 0; i < count; i++)
        {
            int index = i;
            int at = size + (i * 2);
            if (source.Usage == 1)
            {
                index = at + 2 <= info.Length ? BinaryPrimitives.ReadUInt16LittleEndian(info[at..]) : 0;
            }

            uint color = palette[index];
            Span<byte> entry = result.AsSpan(size + (i * entryBytes));
            entry[0] = (byte)(color >> 16);
            entry[1] = (byte)(color >> 8);
            entry[2] = (byte)color;
        }

        source.Bits.CopyTo(result.AsSpan(size + (count * entryBytes)));
        return result;
    }

    private MetafileImage? Decode(byte[] dib, long pixelOffset, PixelTreatment treatment, uint color, uint second)
    {
        if (DibHeader.Read(dib, out DibHeader header, out _) is null && !_session.ChargePixels(header.Width * Math.Min(header.Height, int.MaxValue)))
        {
            return null;
        }

        try
        {
            using var request = DecodeRequest.Create(new DecodeOptions { Limits = _session.Limits }, _session.CancellationToken);
            using RasterImage decoded = BmpDecoder.DecodeDib(dib, pixelOffset, false, request);
            if (treatment == PixelTreatment.None)
            {
                return Add(decoded);
            }

            using RasterImage pixels = PixelConverter.Convert(decoded, PixelFormat.Rgba32);
            for (int y = 0; y < pixels.Height; y++)
            {
                Span<byte> row = pixels.GetRowSpan(y)[..(pixels.Width * 4)];
                switch (treatment)
                {
                    case PixelTreatment.Invert:
                        Invert(row);
                        break;
                    case PixelTreatment.PremultipliedAlpha:
                        ApplyAlpha(row, dib, pixelOffset, header, pixels, y);
                        break;
                    case PixelTreatment.KeyColor:
                        ApplyKey(row, color);
                        break;
                    case PixelTreatment.Multiply:
                        Multiply(row, color);
                        break;
                    default:
                        Recolor(row, color, second);
                        break;
                }
            }

            return Add(pixels);
        }
        catch (Exception exception) when (exception is ImageDecodeException or ResourceLimitExceededException)
        {
            return null;
        }
    }

    private static void Invert(Span<byte> row)
    {
        for (int i = 0; i < row.Length; i++)
        {
            if ((i & 3) != 3)
            {
                row[i] = (byte)~row[i];
            }
        }
    }

    // The color is known exactly only from 32-bit pixels; the opacity is the byte that BI_RGB leaves unused.
    private static void ApplyAlpha(Span<byte> row, byte[] dib, long pixelOffset, DibHeader header, RasterImage pixels, int y)
    {
        if (header.BitCount != 32 || pixels.Width != header.Width || pixels.Height != header.Height
            || header.Compression is not (DibCompression.Rgb or DibCompression.BitFields))
        {
            return;
        }

        long storedRow = header.TopDown ? y : header.Height - 1 - y;
        long at = pixelOffset + (storedRow * header.Width * 4) + 3;
        for (int i = 0; i < row.Length; i += 4, at += 4)
        {
            int alpha = at < dib.Length ? dib[at] : 0;
            row[i + 3] = (byte)alpha;
            for (int c = 0; c < 3; c++)
            {
                row[i + c] = alpha == 0 ? (byte)0 : (byte)Math.Min(255, ((row[i + c] * 255) + (alpha / 2)) / alpha);
            }
        }
    }

    private static void ApplyKey(Span<byte> row, uint key)
    {
        for (int i = 0; i < row.Length; i += 4)
        {
            if ((uint)(row[i] | (row[i + 1] << 8) | (row[i + 2] << 16)) == key)
            {
                row.Slice(i, 4).Clear();
            }
        }
    }

    private static void Multiply(Span<byte> row, uint color)
    {
        for (int i = 0; i < row.Length; i += 4)
        {
            for (int c = 0; c < 3; c++)
            {
                row[i + c] = (byte)(((row[i + c] * (int)((color >> (8 * c)) & 0xFF)) + 127) / 255);
            }
        }
    }

    private static void Recolor(Span<byte> row, uint zero, uint one)
    {
        for (int i = 0; i < row.Length; i += 4)
        {
            uint color = row[i] < 128 ? zero : one;
            row[i] = (byte)color;
            row[i + 1] = (byte)(color >> 8);
            row[i + 2] = (byte)(color >> 16);
        }
    }

    private readonly record struct Key(UInt128 Low, UInt128 High);
}
