// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs.Gif;

namespace PowerSharp.Export.Web;

/// <summary>Writes the blocks of an animated GIF file (T30.23.01, FR-WEB-300, SR-WEB-060, SR-WEB-061): frames that are indices already. A frame is kept until its delay is known.</summary>
internal sealed class GifAnimationWriter : IDisposable
{
    // Where the delay is in a graphic control extension.
    private const int DelayOffset = 4;

    private static readonly byte[] s_blank = new byte[6];

    private readonly Stream _output;
    private readonly bool _hasGlobalTable;
    private readonly MemoryStream _pending = new();
    private int _control = -1;

    /// <summary>Starts a file.</summary>
    /// <param name="output">Receives the file. It is not closed.</param>
    /// <param name="screen">The size of the frames, each side 1 to 65,535.</param>
    /// <param name="loopCount">How many times the frames play; 0 is forever, and 1 needs no extension.</param>
    /// <param name="globalTable">The colors of all frames (<see cref="CreateTable"/>), or <see langword="null"/> when each has its own.</param>
    public GifAnimationWriter(Stream output, PixelSize screen, int loopCount, byte[]? globalTable)
    {
        _output = output;
        _hasGlobalTable = globalTable is not null;
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        "GIF89a"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], (ushort)screen.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)screen.Height);

        // The source has 8 bits for each color.
        header[10] = (byte)(0x70 | (globalTable is null ? 0 : 0x80 | GifEncoder.SizeCode(globalTable)));
        _pending.Write(header);
        _pending.Write(globalTable);
        if (loopCount != 1)
        {
            int repeats = Math.Max(0, loopCount - 1);
            _pending.Write([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8, 3, 1, (byte)repeats, (byte)(repeats >> 8), 0]);
        }
    }

    /// <summary>Gets the number of images in the file.</summary>
    public int FrameCount { get; private set; }

    /// <summary>Gets the size of the file if it ended now.</summary>
    public long Length => Written + _pending.Length + 1;

    /// <summary>Gets the number of bytes that the stream has received.</summary>
    public long Written { get; private set; }

    /// <summary>Makes a color table: three bytes for each color, and black up to the next power of two.</summary>
    /// <param name="palette">The colors, four bytes each.</param>
    /// <param name="spare">The number of entries to add.</param>
    public static byte[] CreateTable(ReadOnlySpan<byte> palette, int spare)
    {
        int count = palette.Length / 4;
        int size = 2;
        while (size < count + spare)
        {
            size *= 2;
        }

        byte[] table = new byte[size * 3];
        for (int i = 0; i < count; i++)
        {
            palette.Slice(i * 4, 3).CopyTo(table.AsSpan(i * 3));
        }

        return table;
    }

    /// <summary>Adds a frame, which stays until <see cref="Commit"/>.</summary>
    /// <param name="indices">The indices of its colors, in an image of <see cref="PixelFormat.Indexed8"/>.</param>
    /// <param name="offset">Where it is on the screen.</param>
    /// <param name="table">Its color table, which has an entry for every index: that of the file, or its own.</param>
    /// <param name="transparent">The index that shows the frame before, or -1.</param>
    /// <param name="disposal">What happens to it before the next one.</param>
    /// <param name="ct">Cancels the encoding.</param>
    public void Add(RasterImage indices, PixelPoint offset, byte[] table, int transparent, GifDisposal disposal, CancellationToken ct)
    {
        Write(indices, offset, table, !_hasGlobalTable, transparent, disposal, ct);
    }

    /// <summary>Writes the frame with the time that it is shown.</summary>
    /// <param name="delay">The time in hundredths of a second, at least 2.</param>
    /// <param name="ct">Cancels the encoding.</param>
    public void Commit(long delay, CancellationToken ct)
    {
        // A delay has 16 bits. After it a frame without a visible pixel goes on showing the picture, and no such frame is too short.
        while (delay > ushort.MaxValue)
        {
            int part = delay - ushort.MaxValue < GifFramePlanner.ShortestDelay ? ushort.MaxValue - GifFramePlanner.ShortestDelay : ushort.MaxValue;
            Flush(part);
            delay -= part;
            using var blank = RasterImage.Create(1, 1, PixelFormat.Indexed8);
            blank.GetRowSpan(0)[0] = 0;
            Write(blank, default, s_blank, isLocal: true, transparent: 0, GifDisposal.Keep, ct);
        }

        Flush((int)delay);
    }

    /// <summary>Ends the file.</summary>
    public void Complete()
    {
        _output.WriteByte(0x3B);
        Written++;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _pending.Dispose();
    }

    private void Write(RasterImage indices, PixelPoint offset, byte[] table, bool isLocal, int transparent, GifDisposal disposal, CancellationToken ct)
    {
        _control = (int)_pending.Length;
        GifEncoder.WriteControl(_pending, 0, disposal, transparent);
        Span<byte> descriptor = stackalloc byte[10];
        descriptor[0] = 0x2C;
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor[1..], (ushort)offset.X);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor[3..], (ushort)offset.Y);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor[5..], (ushort)indices.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor[7..], (ushort)indices.Height);
        int sizeCode = GifEncoder.SizeCode(table);
        descriptor[9] = isLocal ? (byte)(0x80 | sizeCode) : (byte)0;
        _pending.Write(descriptor);
        if (isLocal)
        {
            _pending.Write(table);
        }

        LzwEncoder.Write(_pending, indices, Math.Max(2, sizeCode + 1), ct);
        FrameCount++;
    }

    private void Flush(int delay)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(_pending.GetBuffer().AsSpan(_control + DelayOffset), (ushort)delay);
        _pending.WriteTo(_output);
        Written += _pending.Length;
        _pending.SetLength(0);
    }
}
