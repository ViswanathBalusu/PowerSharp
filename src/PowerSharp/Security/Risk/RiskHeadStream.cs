// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Security.Risk;

/// <summary>
/// The first bytes of a compressed part as a stream that can seek (FR-SEC-212). It inflates no more than somebody asks for and at most a fixed number of bytes; a
/// read behind them fails and sets <see cref="IsExceeded"/>.
/// </summary>
/// <param name="inner">The part, which can only be read forward. The caller disposes it.</param>
/// <param name="length">The length of the part.</param>
/// <param name="maxBytes">How many of its bytes may be read.</param>
internal sealed class RiskHeadStream(Stream inner, long length, int maxBytes) : Stream
{
    private byte[] _head = [];
    private int _filled;
    private long _position;

    /// <summary>Gets a value that tells whether a read needed bytes behind the first ones.</summary>
    internal bool IsExceeded { get; private set; }

    /// <summary>Reads the first bytes, all that may be read.</summary>
    /// <returns>The bytes.</returns>
    internal ReadOnlyMemory<byte> ReadHead()
    {
        Fill((int)Math.Min(length, maxBytes));
        return _head.AsMemory(0, _filled);
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        int count = (int)Math.Min(buffer.Length, Math.Max(length - _position, 0));
        if (count == 0)
        {
            return 0;
        }

        if (_position + count > maxBytes)
        {
            IsExceeded = true;
            throw new RiskReadBudgetException();
        }

        int end = (int)_position + count;
        Fill(end);
        int available = Math.Max(Math.Min(end, _filled) - (int)_position, 0);
        _head.AsSpan((int)_position, available).CopyTo(buffer);
        _position += available;
        return available;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = offset + (origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => _position, _ => length });
        return _position;
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    private void Fill(int end)
    {
        if (end <= _filled)
        {
            return;
        }

        if (end > _head.Length)
        {
            Array.Resize(ref _head, Math.Min(Math.Max(end, 2 * _head.Length), maxBytes));
        }

        // A part that is shorter than it says ends here, and the reader finds the end of the stream.
        _filled += inner.ReadAtLeast(_head.AsSpan(_filled, end - _filled), end - _filled, throwOnEndOfStream: false);
    }
}
