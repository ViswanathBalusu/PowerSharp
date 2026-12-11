// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// A forward-only, read-only stream that first returns the bytes that detection read from a stream that cannot seek, then continues
/// with that stream (FR-PKG-402). Disposing it returns the head buffer to the pool and leaves the inner stream open, because the caller
/// owns it.
/// </summary>
/// <remarks>
/// The same idea exists as an internal type of <c>PowerSharp.Imaging</c> (<c>Codecs/ReplayStream.cs</c>), which cannot reference this
/// assembly (spec 01 layering). A common owner would be <c>PowerSharp.Primitives</c>; the two are small and independent until then.
/// </remarks>
internal sealed class ReplayStream : Stream
{
    private readonly Stream _inner;
    private readonly bool _pooled;
    private byte[]? _head;
    private int _headLength;
    private int _headPosition;
    private long _position;

    /// <summary>Initializes the stream.</summary>
    /// <param name="head">The bytes to return first. When <paramref name="pooled"/> is <see langword="true"/> the stream owns the array and returns it to <see cref="ArrayPool{T}.Shared"/> when it is disposed.</param>
    /// <param name="headLength">The number of bytes of <paramref name="head"/> to return.</param>
    /// <param name="inner">The stream that continues after the head; it is never closed by this stream.</param>
    /// <param name="pooled">Whether <paramref name="head"/> was rented from the shared pool.</param>
    internal ReplayStream(byte[] head, int headLength, Stream inner, bool pooled)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegative(headLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(headLength, head.Length);
        _head = head;
        _headLength = headLength;
        _inner = inner;
        _pooled = pooled;
    }

    /// <inheritdoc/>
    public override bool CanRead => _head is not null;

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
        int read = ReadHead(buffer, out bool fromHead);
        if (!fromHead)
        {
            read = _inner.Read(buffer);
            _position += read;
        }

        return read;
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<int>(cancellationToken);
        }

        int read = ReadHead(buffer.Span, out bool fromHead);
        return fromHead ? new ValueTask<int>(read) : ReadInnerAsync(buffer, cancellationToken);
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

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            byte[]? head = _head;
            _head = null;
            _headLength = 0;
            if (head is not null && _pooled)
            {
                ArrayPool<byte>.Shared.Return(head);
            }
        }

        base.Dispose(disposing);
    }

    // Copies from the head while it lasts. fromHead is false when the head is used up (or the buffer is empty), so the caller reads the
    // inner stream; an empty buffer reads nothing from either.
    private int ReadHead(Span<byte> buffer, out bool fromHead)
    {
        byte[] head = _head ?? throw new ObjectDisposedException(nameof(ReplayStream));
        if (_headPosition >= _headLength || buffer.IsEmpty)
        {
            fromHead = buffer.IsEmpty && _headPosition < _headLength;
            return 0;
        }

        int read = Math.Min(buffer.Length, _headLength - _headPosition);
        head.AsSpan(_headPosition, read).CopyTo(buffer);
        _headPosition += read;
        _position += read;
        fromHead = true;
        return read;
    }

    private async ValueTask<int> ReadInnerAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        _position += read;
        return read;
    }
}
