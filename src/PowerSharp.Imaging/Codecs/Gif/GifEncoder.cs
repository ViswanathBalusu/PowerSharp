// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Gif;

/// <summary>
/// The GIF encoder of a still image (GIF89a; spec 14 FR-IMG-300): a global colour table, a graphic control extension when a pixel is
/// transparent, one image and the trailer.
/// </summary>
internal sealed class GifEncoder : IImageEncoder
{
    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Gif;

    /// <inheritdoc />
    public void Encode(RasterImage image, Stream output, EncoderOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (options is not GifEncoderOptions gif)
        {
            throw new ArgumentException("The options are not GifEncoderOptions.", nameof(options));
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var frame = GifFrame.Create(image, gif, cancellationToken);
        WriteScreen(output, image.Width, image.Height, frame.Table);
        if (frame.Transparent >= 0)
        {
            WriteControl(output, 0, GifDisposal.None, frame.Transparent);
        }

        frame.WriteImage(output, default, false, cancellationToken);
        output.WriteByte(0x3B);
    }

    /// <summary>Writes the header and the logical screen descriptor with the global colour table.</summary>
    internal static void WriteScreen(Stream output, int width, int height, ReadOnlySpan<byte> table)
    {
        if (width > ushort.MaxValue || height > ushort.MaxValue)
        {
            throw new ArgumentException("A GIF screen is at most 65,535 pixels wide and high.", nameof(width));
        }

        Span<byte> header = stackalloc byte[13];
        "GIF89a"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)height);
        header[10] = (byte)(0xF0 | SizeCode(table));
        header[11] = 0;
        header[12] = 0;
        output.Write(header);
        output.Write(table);
    }

    /// <summary>Writes a graphic control extension.</summary>
    internal static void WriteControl(Stream output, int delayCentiseconds, GifDisposal disposal, int transparent)
    {
        Span<byte> block =
        [
            0x21, 0xF9, 4,
            (byte)(((int)disposal << 2) | (transparent >= 0 ? 1 : 0)),
            (byte)delayCentiseconds,
            (byte)(delayCentiseconds >> 8),
            (byte)Math.Max(transparent, 0),
            0,
        ];
        output.Write(block);
    }

    // The size code n of a table of 2^(n+1) entries of three bytes.
    internal static int SizeCode(ReadOnlySpan<byte> table)
    {
        return System.Numerics.BitOperations.Log2((uint)table.Length / 3) - 1;
    }
}

/// <summary>A frame reduced to a palette: its indices, its colour table padded to a power of two, and its transparent index.</summary>
internal sealed class GifFrame : IDisposable
{
    private readonly IndexedImage _indexed;

    private readonly int _count;

    private GifFrame(IndexedImage indexed, byte[] table, int transparent, int count)
    {
        _indexed = indexed;
        Table = table;
        Transparent = transparent;
        _count = count;
    }

    internal byte[] Table { get; }

    /// <summary>The transparent index, or -1 when no pixel is transparent.</summary>
    internal int Transparent { get; }

    internal static GifFrame Create(RasterImage image, GifEncoderOptions options, CancellationToken cancellationToken)
    {
        CodecSupport.RequireEncodable(image, "GIF");
        IndexedImage indexed = CodecSupport.Palettize(image, options.MaxColors, options.AlphaThreshold, options.Quantizer, options.Dither, cancellationToken);
        int count = indexed.PaletteCount;
        int size = 2;
        while (size < count)
        {
            size *= 2;
        }

        byte[] table = new byte[size * 3];
        int transparent = -1;
        for (int i = 0; i < count; i++)
        {
            Primitives.Colors.Rgba32 colour = indexed.GetColor(i);
            table[i * 3] = colour.R;
            table[(i * 3) + 1] = colour.G;
            table[(i * 3) + 2] = colour.B;
            if (colour.A == 0 && transparent < 0)
            {
                transparent = i;
            }
        }

        return new GifFrame(indexed, table, transparent, count);
    }

    /// <summary>Maps the opaque colours of the table (0xRRGGBBAA) to their indices, and gives an index for transparent pixels: that of the frame, else a free entry, else -1.</summary>
    internal Dictionary<uint, byte> CreateIndex(out int transparent)
    {
        var colors = new Dictionary<uint, byte>(_count);
        for (int i = 0; i < _count; i++)
        {
            if (i != Transparent)
            {
                colors.TryAdd(((uint)Table[i * 3] << 24) | ((uint)Table[(i * 3) + 1] << 16) | ((uint)Table[(i * 3) + 2] << 8) | 255, (byte)i);
            }
        }

        transparent = Transparent >= 0 ? Transparent : _count < Table.Length / 3 ? _count : -1;
        return colors;
    }

    /// <summary>Makes a frame of an image whose pixels are opaque or 0, with a table that exists; <see langword="null"/> when a colour is not in it.</summary>
    internal static GifFrame? TryCreate(RasterImage image, byte[] table, Dictionary<uint, byte> colors, int transparent, CancellationToken cancellationToken)
    {
        var indices = RasterImage.Create(image.Width, image.Height, PixelFormat.Indexed8);
        bool complete = false;
        bool used = false;
        try
        {
            for (int y = 0; y < image.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadOnlySpan<byte> row = image.GetRowSpan(y);
                Span<byte> target = indices.GetRowSpan(y);
                for (int x = 0; x < image.Width; x++)
                {
                    uint color = BinaryPrimitives.ReadUInt32BigEndian(row[(x * 4)..]);
                    if (color == 0 && transparent >= 0)
                    {
                        target[x] = (byte)transparent;
                        used = true;
                    }
                    else if (color != 0 && colors.TryGetValue(color, out byte index))
                    {
                        target[x] = index;
                    }
                    else
                    {
                        return null;
                    }
                }
            }

            complete = true;
            return new GifFrame(new IndexedImage(indices, []), table, used ? transparent : -1, 0);
        }
        finally
        {
            if (!complete)
            {
                indices.Dispose();
            }
        }
    }

    /// <summary>Writes the image descriptor, the local colour table when it is asked for, and the image data.</summary>
    internal void WriteImage(Stream output, PixelPoint offset, bool local, CancellationToken cancellationToken)
    {
        RasterImage indices = _indexed.Indices;
        Span<byte> descriptor = stackalloc byte[10];
        descriptor[0] = 0x2C;
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor[1..], (ushort)offset.X);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor[3..], (ushort)offset.Y);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor[5..], (ushort)indices.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor[7..], (ushort)indices.Height);
        descriptor[9] = local ? (byte)(0x80 | GifEncoder.SizeCode(Table)) : (byte)0;
        output.Write(descriptor);
        if (local)
        {
            output.Write(Table);
        }

        LzwEncoder.Write(output, indices, Math.Max(2, GifEncoder.SizeCode(Table) + 1), cancellationToken);
    }

    public void Dispose()
    {
        _indexed.Dispose();
    }
}
