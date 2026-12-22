// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Bmp;

/// <summary>
/// The BMP encoder (spec 14 section 4.14, FR-IMG-320): bottom-up rows; 1, 4 and 8 bits with a palette and 24 bits with a
/// BitmapInfoHeader, 32 bits with a BitmapV5Header and bit-field masks. An ICC profile of the image is embedded only at 32 bits,
/// where the header can hold one.
/// </summary>
internal sealed class BmpEncoder : IImageEncoder
{
    private const int FileHeaderBytes = 14;

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Bmp;

    /// <inheritdoc />
    public void Encode(RasterImage image, Stream output, EncoderOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (options is not BmpEncoderOptions bmp)
        {
            throw new ArgumentException("The options are not BmpEncoderOptions.", nameof(options));
        }

        cancellationToken.ThrowIfCancellationRequested();
        CodecSupport.RequireEncodable(image, "BMP");
        int bits = (int)bmp.BitsPerPixel;
        if (bits <= 8)
        {
            using IndexedImage indexed = CodecSupport.Palettize(image, 1 << bits, null, QuantizerKind.Wu, DitherKind.None, cancellationToken);
            Write(output, image, bmp, indexed, cancellationToken);
        }
        else
        {
            Write(output, image, bmp, null, cancellationToken);
        }
    }

    private static void Write(Stream output, RasterImage image, BmpEncoderOptions options, IndexedImage? indexed, CancellationToken cancellationToken)
    {
        int bits = (int)options.BitsPerPixel;
        int width = image.Width;
        long rowBytes = (((long)width * bits) + 31) / 32 * 4;
        long pixelBytes = rowBytes * image.Height;
        int headerBytes = bits == 32 ? 124 : 40;
        int colours = indexed?.PaletteCount ?? 0;
        ReadOnlyMemory<byte> profile = bits == 32 && image.Profile is { ColorSpace: IccColorSpace.Rgb } attached ? attached.Data : default;
        long dataOffset = FileHeaderBytes + headerBytes + (colours * 4L);
        long total = dataOffset + pixelBytes + profile.Length;
        if (total > uint.MaxValue || rowBytes > Array.MaxLength)
        {
            throw new ArgumentException("The image is too large for a BMP file.", nameof(image));
        }

        Span<byte> header = stackalloc byte[FileHeaderBytes + 124];
        header = header[..(FileHeaderBytes + headerBytes)];
        header.Clear();
        header[0] = (byte)'B';
        header[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(header[2..], (uint)total);
        BinaryPrimitives.WriteUInt32LittleEndian(header[10..], (uint)dataOffset);
        Span<byte> info = header[FileHeaderBytes..];
        BinaryPrimitives.WriteInt32LittleEndian(info, headerBytes);
        BinaryPrimitives.WriteInt32LittleEndian(info[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(info[8..], image.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(info[12..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(info[14..], (ushort)bits);
        BinaryPrimitives.WriteUInt32LittleEndian(info[16..], bits == 32 ? 3u : 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(info[20..], (uint)pixelBytes);
        if (CodecSupport.TryGetDpi(image, options.Dpi, out double dpiX, out double dpiY))
        {
            BinaryPrimitives.WriteInt32LittleEndian(info[24..], (int)Math.Round(dpiX / CodecSupport.InchesPerMetre, MidpointRounding.AwayFromZero));
            BinaryPrimitives.WriteInt32LittleEndian(info[28..], (int)Math.Round(dpiY / CodecSupport.InchesPerMetre, MidpointRounding.AwayFromZero));
        }

        BinaryPrimitives.WriteUInt32LittleEndian(info[32..], (uint)colours);
        if (bits == 32)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(info[40..], 0x00FF0000);
            BinaryPrimitives.WriteUInt32LittleEndian(info[44..], 0x0000FF00);
            BinaryPrimitives.WriteUInt32LittleEndian(info[48..], 0x000000FF);
            BinaryPrimitives.WriteUInt32LittleEndian(info[52..], 0xFF000000);

            // LCS_sRGB, or PROFILE_EMBEDDED with the profile after the pixels; the intent is LCS_GM_IMAGES ([MS-WMF] 2.1.1).
            BinaryPrimitives.WriteUInt32LittleEndian(info[56..], profile.IsEmpty ? 0x73524742u : 0x4D424544u);
            BinaryPrimitives.WriteUInt32LittleEndian(info[108..], 4);
            if (!profile.IsEmpty)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(info[112..], (uint)(headerBytes + pixelBytes));
                BinaryPrimitives.WriteUInt32LittleEndian(info[116..], (uint)profile.Length);
            }
        }

        output.Write(header);
        for (int i = 0; i < colours; i++)
        {
            Primitives.Colors.Rgba32 colour = indexed!.GetColor(i);
            output.Write([colour.B, colour.G, colour.R, 0]);
        }

        WriteRows(output, image, indexed, bits, (int)rowBytes, cancellationToken);
        output.Write(profile.Span);
    }

    private static void WriteRows(Stream output, RasterImage image, IndexedImage? indexed, int bits, int rowBytes, CancellationToken cancellationToken)
    {
        int width = image.Width;
        byte[] row = ArrayPool<byte>.Shared.Rent(rowBytes);
        try
        {
            for (int y = image.Height - 1; y >= 0; y--)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Span<byte> target = row.AsSpan(0, rowBytes);
                target.Clear();
                if (indexed is not null)
                {
                    ReadOnlySpan<byte> indices = indexed.Indices.GetRowSpan(y);
                    int perByte = 8 / bits;
                    for (int x = 0; x < width; x++)
                    {
                        target[x / perByte] |= (byte)(indices[x] << (8 - (bits * ((x % perByte) + 1))));
                    }
                }
                else
                {
                    PixelFormat format = bits == 32 ? PixelFormat.Rgba32 : PixelFormat.Rgb24;
                    PixelConverter.ConvertRow(image.GetRowSpan(y), image.PixelFormat, target, format, width);
                    int step = bits / 8;
                    for (int x = 0; x < width * step; x += step)
                    {
                        (target[x], target[x + 2]) = (target[x + 2], target[x]);
                    }
                }

                output.Write(target);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }
    }
}
