// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs.Bmp;

/// <summary>
/// The BMP decoder (spec 14 section 4.14, FR-IMG-310..318): files with the <c>BM</c> file header and bare DIBs (clipboard, DIB blips,
/// metafile bitmaps and icon entries), with core, info, V2 to V5 headers.
/// </summary>
/// <remarks>
/// The pixels are RGBA when the file can be transparent (an alpha mask, run-length encoding or an icon), gray when every palette entry
/// is gray, and RGB otherwise. Rows that a truncated file lacks stay transparent or black and PS1402 is reported.
/// </remarks>
internal sealed class BmpDecoder : IImageDecoder
{
    private const int FileHeaderBytes = 14;

    private static DiagnosticLocation Location { get; } = new(PartName: nameof(ImageFormat.Bmp));

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Bmp;

    /// <inheritdoc />
    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, ImageFormat.Bmp, out int length);
        try
        {
            return Decode(buffer.AsSpan(0, length), request);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = CodecSupport.SelectFrame(request, ImageFormat.Bmp, 1);
        if (data.Length >= 2 && data[0] == (byte)'B' && data[1] == (byte)'M')
        {
            if (data.Length < FileHeaderBytes)
            {
                request.Fail(ImageFormat.Bmp, "The data ends inside the file header.", data.Length);
            }

            long pixels = (long)BinaryPrimitives.ReadUInt32LittleEndian(data[10..]) - FileHeaderBytes;
            return DecodeDib(data[FileHeaderBytes..], pixels, false, request);
        }

        return DecodeDib(data, 0, false, request);
    }

    /// <summary>Decodes a DIB.</summary>
    /// <param name="dib">The bytes from the header on.</param>
    /// <param name="pixelOffset">Where the pixels start; 0 or an offset inside the header means right after the colour table.</param>
    /// <param name="icon">The DIB of an icon entry: its height counts the colour rows and the AND mask rows.</param>
    /// <param name="request">The request of the decode.</param>
    internal static RasterImage DecodeDib(ReadOnlySpan<byte> dib, long pixelOffset, bool icon, DecodeRequest request)
    {
        if (DibHeader.Read(dib, out DibHeader header, out bool unsupported) is { } wrong)
        {
            if (unsupported)
            {
                request.FailUnsupported(ImageFormat.Bmp, wrong);
            }

            request.Fail(ImageFormat.Bmp, wrong);
        }

        if (pixelOffset < header.PaletteOffset)
        {
            pixelOffset = header.PackedPixelOffset;
        }

        if (pixelOffset >= dib.Length)
        {
            request.Fail(ImageFormat.Bmp, "The data ends before the pixels.", dib.Length);
        }

        ReadOnlySpan<byte> pixels = dib[(int)pixelOffset..];
        if (header.Compression is DibCompression.Jpeg or DibCompression.Png)
        {
            if (icon)
            {
                request.FailUnsupported(ImageFormat.Bmp, "An icon bitmap cannot hold a JPEG or PNG stream.");
            }

            IImageDecoder embedded = header.Compression == DibCompression.Jpeg ? new Jpeg.JpegDecoder() : new Png.PngDecoder();
            return embedded.Decode(pixels, request);
        }

        long width = header.Width;
        long height = header.Height;
        if (icon)
        {
            height /= 2;
            if (height == 0 || header.TopDown || header.Compression is DibCompression.Rle4 or DibCompression.Rle8)
            {
                request.Fail(ImageFormat.Bmp, "The icon bitmap has no mask rows or is not stored bottom-up and uncompressed.");
            }
        }

        Span<byte> palette = stackalloc byte[256 * 4];
        bool gray = ReadPalette(dib, header, pixelOffset, palette);
        bool rle = header.Compression is DibCompression.Rle4 or DibCompression.Rle8;
        bool fields = header.Compression is DibCompression.BitFields or DibCompression.AlphaBitFields;
        bool alpha = icon || rle || (fields && header.AlphaMask != 0);
        PixelFormat format = alpha ? PixelFormat.Rgba32
            : gray && header.BitCount <= 8 && header.ProfileSize == 0 ? PixelFormat.Gray8
            : PixelFormat.Rgb24;

        // Uncompressed rows must be in the data, which bounds the width before a row buffer is allocated.
        long rowBytes = ((width * header.BitCount) + 31) / 32 * 4;
        long usedBytes = ((width * header.BitCount) + 7) / 8;
        if (width > int.MaxValue / 4 || (!rle && usedBytes > pixels.Length))
        {
            request.Fail(ImageFormat.Bmp, "The data holds no complete row of pixels.", pixelOffset);
        }

        DecodeSize size = request.CheckSize(ImageFormat.Bmp, width, height, format);
        using var context = new DecodeContext(request, ImageFormat.Bmp, size, format);
        if (rle)
        {
            bool complete = BmpRleDecoder.Decode(pixels, header.Compression == DibCompression.Rle4, width, height, size.ReductionShift, palette, context, out bool wrote);
            if (!complete)
            {
                context.Damaged("The run-length data ends before the end of the bitmap.", pixelOffset + pixels.Length);
            }

            if (complete || wrote)
            {
                context.CompleteRows(context.Height);
            }
        }
        else
        {
            DecodeRows(pixels, header, palette, width, height, rowBytes, usedBytes, size.ReductionShift, icon, context);
        }

        RasterImage image = context.Finish();
        try
        {
            if (!icon)
            {
                Attach(image, dib, header, request);
            }

            return CodecSupport.ApplyPreferredFormat(image, request, ImageFormat.Bmp);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    // Reads the colour table; returns whether every entry is gray. Entries beyond the table are black.
    private static bool ReadPalette(ReadOnlySpan<byte> dib, DibHeader header, long pixelOffset, Span<byte> palette)
    {
        for (int i = 0; i < 256; i++)
        {
            palette[(i * 4) + 3] = 255;
        }

        if (header.BitCount > 8)
        {
            return false;
        }

        long end = Math.Min(pixelOffset, dib.Length);
        int entryBytes = header.ColourEntryBytes;
        long count = Math.Min(Math.Min(header.ColourCount, 256), Math.Max(0, end - header.PaletteOffset) / entryBytes);
        bool gray = count > 0;
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> entry = dib.Slice(header.PaletteOffset + (i * entryBytes), 3);
            palette[i * 4] = entry[2];
            palette[(i * 4) + 1] = entry[1];
            palette[(i * 4) + 2] = entry[0];
            gray &= entry[0] == entry[1] && entry[1] == entry[2];
        }

        return gray;
    }

    private static void DecodeRows(
        ReadOnlySpan<byte> pixels,
        DibHeader header,
        ReadOnlySpan<byte> palette,
        long width,
        long height,
        long rowBytes,
        long usedBytes,
        int shift,
        bool icon,
        DecodeContext context)
    {
        using RentedBuffer<byte> buffer = context.Request.RentBuffer<byte>((int)width * 4);
        Span<byte> rgba = buffer.Span;

        // The alpha of a 32-bit icon counts only when it is not zero everywhere; the AND mask says otherwise (FR-IMG-371).
        bool iconAlpha = icon && header.BitCount == 32 && HasAlpha(pixels, (int)width, height, rowBytes);
        long maskRowBytes = (width + 31) / 32 * 4;
        long maskStart = rowBytes * height;
        long mask = (1L << shift) - 1;
        long rows = 0;
        for (long i = 0; i < height; i++, rows++)
        {
            if ((i & 63) == 0)
            {
                context.CheckCancellation();
            }

            long at = i * rowBytes;
            if (at + usedBytes > pixels.Length)
            {
                break;
            }

            long y = header.TopDown ? i : height - 1 - i;
            if ((y & mask) != 0)
            {
                continue;
            }

            ConvertRow(pixels.Slice((int)at, (int)usedBytes), header, palette, (int)width, rgba);
            if (iconAlpha)
            {
                ReadOnlySpan<byte> source = pixels.Slice((int)at, (int)usedBytes);
                for (int x = 0; x < width; x++)
                {
                    rgba[(x * 4) + 3] = source[(x * 4) + 3];
                }
            }
            else if (icon)
            {
                long maskAt = maskStart + (i * maskRowBytes);
                long maskBytes = (width + 7) / 8;
                if (maskAt + maskBytes <= pixels.Length)
                {
                    ReadOnlySpan<byte> bits = pixels.Slice((int)maskAt, (int)maskBytes);
                    for (int x = 0; x < width; x++)
                    {
                        rgba[(x * 4) + 3] = (bits[x >> 3] & (0x80 >> (x & 7))) != 0 ? (byte)0 : (byte)255;
                    }
                }
            }

            Store(rgba, context.GetRow((int)(y >> shift)), context.PixelFormat, context.Width, shift);
        }

        if (rows < height)
        {
            context.Damaged("The data ends before the last row.", pixels.Length);
        }

        if (rows > 0)
        {
            // Rows that are missing stay as the image was created; in a bottom-up file they are the top ones.
            context.CompleteRows(context.Height);
        }
    }

    private static bool HasAlpha(ReadOnlySpan<byte> pixels, int width, long height, long rowBytes)
    {
        for (long i = 0; i < height && (i * rowBytes) + (width * 4L) <= pixels.Length; i++)
        {
            ReadOnlySpan<byte> row = pixels.Slice((int)(i * rowBytes), width * 4);
            for (int x = 3; x < row.Length; x += 4)
            {
                if (row[x] != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void ConvertRow(ReadOnlySpan<byte> source, DibHeader header, ReadOnlySpan<byte> palette, int width, Span<byte> rgba)
    {
        int bits = header.BitCount;
        if (bits <= 8)
        {
            int perByte = 8 / bits;
            int mask = (1 << bits) - 1;
            for (int x = 0; x < width; x++)
            {
                int index = (source[x / perByte] >> (8 - (bits * ((x % perByte) + 1)))) & mask;
                palette.Slice(index * 4, 4).CopyTo(rgba[(x * 4)..]);
            }
        }
        else if (bits == 24)
        {
            for (int x = 0; x < width; x++)
            {
                rgba[x * 4] = source[(x * 3) + 2];
                rgba[(x * 4) + 1] = source[(x * 3) + 1];
                rgba[(x * 4) + 2] = source[x * 3];
                rgba[(x * 4) + 3] = 255;
            }
        }
        else
        {
            var red = new Field(header.RedMask);
            var green = new Field(header.GreenMask);
            var blue = new Field(header.BlueMask);
            var alpha = new Field(header.Compression is DibCompression.BitFields or DibCompression.AlphaBitFields ? header.AlphaMask : 0);
            for (int x = 0; x < width; x++)
            {
                uint value = bits == 16
                    ? BinaryPrimitives.ReadUInt16LittleEndian(source[(x * 2)..])
                    : BinaryPrimitives.ReadUInt32LittleEndian(source[(x * 4)..]);
                rgba[x * 4] = red.Read(value);
                rgba[(x * 4) + 1] = green.Read(value);
                rgba[(x * 4) + 2] = blue.Read(value);
                rgba[(x * 4) + 3] = alpha.Mask == 0 ? (byte)255 : alpha.Read(value);
            }
        }
    }

    private static void Store(ReadOnlySpan<byte> rgba, Span<byte> row, PixelFormat format, int width, int shift)
    {
        for (int x = 0; x < width; x++)
        {
            int source = (x << shift) * 4;
            switch (format)
            {
                case PixelFormat.Gray8:
                    row[x] = rgba[source];
                    break;
                case PixelFormat.Rgb24:
                    rgba.Slice(source, 3).CopyTo(row[(x * 3)..]);
                    break;
                default:
                    rgba.Slice(source, 4).CopyTo(row[(x * 4)..]);
                    break;
            }
        }
    }

    private static void Attach(RasterImage image, ReadOnlySpan<byte> dib, DibHeader header, DecodeRequest request)
    {
        image.SetDpi(header.PixelsPerMetreX * CodecSupport.InchesPerMetre, header.PixelsPerMetreY * CodecSupport.InchesPerMetre);
        if (header.HasLinkedProfile)
        {
            request.Reporter.Report(DiagnosticDescriptors.ExternalImageResourceBlocked, Location, deduplicationKey: "linked-profile");
        }

        if (header.ProfileSize == 0)
        {
            return;
        }

        if (header.ProfileSize > request.Limits.MaxIccBytes || header.ProfileOffset + header.ProfileSize > dib.Length)
        {
            request.Reporter.Report(DiagnosticDescriptors.IccProfileIgnored, Location, deduplicationKey: "icc");
            return;
        }

        byte[] profile = dib.Slice((int)header.ProfileOffset, (int)header.ProfileSize).ToArray();
        DecoderColorManagement.Apply(image, profile, IccColorSpace.Rgb, request, Location);
        image.SetMetadata(new ImageMetadata { IccProfile = profile });
    }

    // One bit field of a 16-bit or 32-bit pixel, scaled to 8 bits as round(v × 255 ÷ max) (FR-IMG-315).
    private readonly struct Field
    {
        private readonly int _shift;
        private readonly ulong _max;

        internal Field(uint mask)
        {
            Mask = mask;
            _shift = mask == 0 ? 0 : BitOperations.TrailingZeroCount(mask);
            _max = mask >> _shift;
        }

        internal uint Mask { get; }

        internal byte Read(uint pixel)
        {
            return _max == 0 ? (byte)0 : (byte)((((ulong)((pixel & Mask) >> _shift) * 255) + (_max / 2)) / _max);
        }
    }
}
