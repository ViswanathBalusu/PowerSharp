// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// A bounds-checked random-access reader over a byte span or a stream (FR-IMG-172, FR-IMG-176). Every read returns
/// <see langword="false"/> instead of throwing when the data is too short, the offset is outside the position limit or
/// the read budget of a stream is spent, so the format readers never index out of range on hostile input.
/// </summary>
/// <remarks>
/// <para>
/// A span reader allocates nothing. A stream reader keeps one window in a caller-supplied buffer and refills it on
/// demand: it seeks when the stream can, and reads and discards otherwise (never going backwards on a stream that
/// cannot seek). The window never holds more than <see cref="WindowCapacity"/> bytes, so a returned span is valid
/// only until the next read.
/// </para>
/// </remarks>
internal ref struct SniffReader
{
    /// <summary>The most bytes a single read can return, and the size of the stream window.</summary>
    internal const int WindowCapacity = 64 * 1024;

    /// <summary>The most bytes a stream reader reads in total unless the format raises it (FR-IMG-172).</summary>
    internal const long DefaultBudget = 64 * 1024;

    private const int DefaultReadAhead = 512;

    private readonly ReadOnlySpan<byte> _all;
    private readonly Stream? _stream;
    private readonly byte[]? _buffer;
    private readonly long _origin;
    private readonly bool _seekable;
    private long _start;
    private int _count;
    private long _streamPosition;
    private long _bytesRead;
    private long _budget;

    /// <summary>Creates a reader over a buffer that is entirely in memory.</summary>
    /// <param name="data">The image bytes.</param>
    /// <param name="positionLimit">The offset (exclusive) beyond which nothing is readable.</param>
    internal SniffReader(ReadOnlySpan<byte> data, long positionLimit)
    {
        _all = data;
        _stream = null;
        _buffer = null;
        _origin = 0;
        _seekable = false;
        _start = 0;
        _count = 0;
        _streamPosition = 0;
        _bytesRead = 0;
        _budget = long.MaxValue;
        PositionLimit = positionLimit;
        ReadAhead = DefaultReadAhead;
    }

    /// <summary>Creates a reader over a stream.</summary>
    /// <param name="stream">The stream, positioned at the first image byte.</param>
    /// <param name="buffer">The window buffer, at least <see cref="WindowCapacity"/> bytes.</param>
    /// <param name="origin">The stream position of the first image byte, used when the stream can seek.</param>
    /// <param name="seekable">Whether the stream can seek.</param>
    /// <param name="positionLimit">The offset (exclusive) beyond which nothing is readable.</param>
    /// <param name="budget">The most bytes that are read from the stream in total.</param>
    internal SniffReader(Stream stream, byte[] buffer, long origin, bool seekable, long positionLimit, long budget)
    {
        _all = default;
        _stream = stream;
        _buffer = buffer;
        _origin = origin;
        _seekable = seekable;
        _start = 0;
        _count = 0;
        _streamPosition = 0;
        _bytesRead = 0;
        _budget = budget;
        PositionLimit = positionLimit;
        ReadAhead = DefaultReadAhead;
    }

    /// <summary>Gets or sets the offset (exclusive) beyond which nothing is readable.</summary>
    internal long PositionLimit { get; set; }

    /// <summary>Gets or sets how many bytes past a request a refill of the stream window reads, to batch sequential reads.</summary>
    internal int ReadAhead { get; set; }

    /// <summary>Gets the number of bytes read from the stream so far; 0 for a span.</summary>
    internal readonly long BytesRead => _bytesRead;

    /// <summary>Gets a value that tells whether the reader works on a buffer in memory.</summary>
    internal readonly bool IsSpan => _buffer is null;

    /// <summary>Sets the total number of bytes the reader may read from the stream.</summary>
    /// <param name="budget">The budget in bytes.</param>
    internal void SetBudget(long budget)
    {
        _budget = budget;
    }

    /// <summary>Raises the read budget; no effect on a span.</summary>
    /// <param name="extra">The bytes to add.</param>
    internal void ExtendBudget(long extra)
    {
        if (extra > 0 && _budget <= long.MaxValue - extra)
        {
            _budget += extra;
        }
    }

    /// <summary>
    /// Returns the bytes that are available at an offset, up to a count: fewer at the end of the data, the position limit
    /// or the read budget. The span is valid until the next read.
    /// </summary>
    /// <param name="offset">The offset from the first image byte.</param>
    /// <param name="count">The most bytes wanted, at most <see cref="WindowCapacity"/> (larger requests are cut).</param>
    /// <returns>The available bytes; empty when none.</returns>
    internal ReadOnlySpan<byte> ReadAvailable(long offset, int count)
    {
        if (offset < 0 || count <= 0 || offset >= PositionLimit)
        {
            return default;
        }

        long room = PositionLimit - offset;
        if (count > room)
        {
            count = (int)room;
        }

        if (_buffer is null)
        {
            if (offset >= _all.Length)
            {
                return default;
            }

            int start = (int)offset;
            return _all.Slice(start, Math.Min(count, _all.Length - start));
        }

        if (count > _buffer.Length)
        {
            count = _buffer.Length;
        }

        if (offset < _start || offset + count > _start + _count)
        {
            Fill(offset, count);
        }

        long end = _start + _count;
        if (offset < _start || offset >= end)
        {
            return default;
        }

        return new ReadOnlySpan<byte>(_buffer, (int)(offset - _start), (int)Math.Min(count, end - offset));
    }

    /// <summary>Reads exactly <paramref name="count"/> bytes.</summary>
    /// <param name="offset">The offset from the first image byte.</param>
    /// <param name="count">The number of bytes.</param>
    /// <param name="bytes">The bytes, valid until the next read.</param>
    /// <returns><see langword="true"/> when all the bytes are available.</returns>
    internal bool TryRead(long offset, int count, out ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> available = ReadAvailable(offset, count);
        if (available.Length < count)
        {
            bytes = default;
            return false;
        }

        bytes = available;
        return true;
    }

    /// <summary>Reads one byte.</summary>
    /// <param name="offset">The offset from the first image byte.</param>
    /// <param name="value">The byte.</param>
    /// <returns><see langword="true"/> when the byte is available.</returns>
    internal bool TryReadByte(long offset, out byte value)
    {
        ReadOnlySpan<byte> bytes = ReadAvailable(offset, 1);
        if (bytes.Length < 1)
        {
            value = 0;
            return false;
        }

        value = bytes[0];
        return true;
    }

    /// <summary>Reads a 16-bit unsigned integer.</summary>
    /// <param name="offset">The offset from the first image byte.</param>
    /// <param name="bigEndian">Whether the integer is stored most significant byte first.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the two bytes are available.</returns>
    internal bool TryReadUInt16(long offset, bool bigEndian, out ushort value)
    {
        ReadOnlySpan<byte> bytes = ReadAvailable(offset, 2);
        if (bytes.Length < 2)
        {
            value = 0;
            return false;
        }

        value = bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        return true;
    }

    /// <summary>Reads a 32-bit unsigned integer.</summary>
    /// <param name="offset">The offset from the first image byte.</param>
    /// <param name="bigEndian">Whether the integer is stored most significant byte first.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the four bytes are available.</returns>
    internal bool TryReadUInt32(long offset, bool bigEndian, out uint value)
    {
        ReadOnlySpan<byte> bytes = ReadAvailable(offset, 4);
        if (bytes.Length < 4)
        {
            value = 0;
            return false;
        }

        value = bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        return true;
    }

    /// <summary>Reads a 64-bit unsigned integer.</summary>
    /// <param name="offset">The offset from the first image byte.</param>
    /// <param name="bigEndian">Whether the integer is stored most significant byte first.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the eight bytes are available.</returns>
    internal bool TryReadUInt64(long offset, bool bigEndian, out ulong value)
    {
        ReadOnlySpan<byte> bytes = ReadAvailable(offset, 8);
        if (bytes.Length < 8)
        {
            value = 0;
            return false;
        }

        value = bigEndian ? BinaryPrimitives.ReadUInt64BigEndian(bytes) : BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        return true;
    }

    // Makes the window cover the request where the stream, the budget and the position limit allow it.
    private void Fill(long offset, int count)
    {
        byte[] buffer = _buffer!;
        Stream stream = _stream!;
        int want = (int)Math.Min((long)count + ReadAhead, Math.Min(buffer.Length, PositionLimit - offset));
        long windowEnd = _start + _count;

        if (_count > 0 && offset >= _start && offset <= windowEnd && (offset - _start) + want <= buffer.Length)
        {
            // The request starts inside the window and continues past its end: append what follows.
            int target = (int)(offset - _start) + want;
            if (target > _count)
            {
                _count += ReadInto(buffer, _count, target - _count);
            }

            return;
        }

        if (_seekable)
        {
            if (offset != _streamPosition)
            {
                // Nothing can be read at or beyond the end; seeking there is pointless and may be refused.
                if (offset > long.MaxValue - _origin || _origin + offset >= stream.Length)
                {
                    _start = offset;
                    _count = 0;
                    return;
                }

                stream.Seek(_origin + offset, SeekOrigin.Begin);
                _streamPosition = offset;
            }
        }
        else
        {
            if (offset < _streamPosition)
            {
                return;
            }

            if (offset > _streamPosition && !Discard(offset - _streamPosition))
            {
                return;
            }
        }

        _start = offset;
        _count = 0;
        _count = ReadInto(buffer, 0, want);
    }

    // Reads and drops bytes of a stream that cannot seek. When the skip succeeds the window is left empty at the new
    // position. When the data ends first, the window keeps what it holds (the dropped bytes go behind it) so that fields
    // before the missing data stay readable, as they are on a span.
    private bool Discard(long count)
    {
        byte[] buffer = _buffer!;
        int scratch = buffer.Length - _count >= 4096 ? _count : 0;
        while (count > 0)
        {
            int step = (int)Math.Min(count, buffer.Length - scratch);
            int got = ReadInto(buffer, scratch, step);
            count -= got;
            if (got < step)
            {
                if (scratch == 0)
                {
                    _count = 0;
                    _start = _streamPosition;
                }

                return false;
            }
        }

        _count = 0;
        _start = _streamPosition;
        return true;
    }

    private int ReadInto(byte[] buffer, int index, int count)
    {
        long allowed = Math.Min(count, _budget - _bytesRead);
        if (allowed <= 0)
        {
            return 0;
        }

        int total = 0;
        int remaining = (int)allowed;
        while (remaining > 0)
        {
            int read = _stream!.Read(buffer, index + total, remaining);
            if (read <= 0)
            {
                break;
            }

            total += read;
            remaining -= read;
        }

        _bytesRead += total;
        _streamPosition += total;
        return total;
    }
}
