// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// A forward-only, read-only stream that first returns bytes that were read from another stream already, then continues with that
/// stream. It lets a decoder read an image from a stream that cannot seek after the format was sniffed from its first bytes. Closing it
/// leaves the inner stream open.
/// </summary>
internal sealed class ReplayStream : Stream
{
    private readonly byte[] _head;
    private readonly int _headLength;
    private readonly Stream _inner;
    private int _headPosition;
    private long _position;

    /// <summary>Initializes the stream.</summary>
    /// <param name="head">The array that holds the bytes to return first; it must stay valid while the stream is used.</param>
    /// <param name="headLength">The number of bytes of <paramref name="head"/> to return.</param>
    /// <param name="inner">The stream that continues after the head.</param>
    internal ReplayStream(byte[] head, int headLength, Stream inner)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegative(headLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(headLength, head.Length);
        _head = head;
        _headLength = headLength;
        _inner = inner;
    }

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => _position;
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        int read;
        if (_headPosition < _headLength)
        {
            read = Math.Min(buffer.Length, _headLength - _headPosition);
            _head.AsSpan(_headPosition, read).CopyTo(buffer);
            _headPosition += read;
        }
        else
        {
            read = _inner.Read(buffer);
        }

        _position += read;
        return read;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}
