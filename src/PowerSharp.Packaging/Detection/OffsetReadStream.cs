// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// A read-only, seekable view of a stream that starts at a position inside it: position 0 of the view is the position where the
/// input began. Detection hands it to readers that address an archive by absolute offsets when the caller's stream was not at its
/// start. Disposing the view leaves the inner stream open, because the caller owns it.
/// </summary>
internal sealed class OffsetReadStream : Stream
{
    private readonly Stream _inner;
    private readonly long _origin;

    /// <summary>Initializes the view.</summary>
    /// <param name="inner">A readable, seekable stream; it stays open when the view is disposed.</param>
    /// <param name="origin">The position in <paramref name="inner"/> that is position 0 of the view.</param>
    internal OffsetReadStream(Stream inner, long origin)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegative(origin);
        _inner = inner;
        _origin = origin;
    }

    /// <inheritdoc/>
    public override bool CanRead => _inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => _inner.CanSeek;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => Math.Max(_inner.Length - _origin, 0);

    /// <inheritdoc/>
    public override long Position
    {
        get => Math.Max(_inner.Position - _origin, 0);
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _inner.Position = _origin + value;
        }
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        return _inner.Read(buffer, offset, count);
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        return _inner.Read(buffer);
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        long target = origin switch
        {
            SeekOrigin.Begin => _origin + offset,
            SeekOrigin.Current => _inner.Position + offset,
            SeekOrigin.End => _inner.Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "The seek origin is not defined."),
        };
        if (target < _origin)
        {
            throw new IOException("An attempt was made to move the position before the start of the input.");
        }

        _inner.Position = target;
        return target - _origin;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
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
