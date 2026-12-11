// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.IO;

/// <summary>
/// A stream that forwards every call to a wrapped stream and counts the bytes that were read from it and written to it. It is the
/// counting wrapper on the compressed input of a decompressor, from which <c>DecompressionMonitorStream</c> reads how many compressed
/// bytes were consumed (spec 05 section 6.3, FR-DIA-165).
/// </summary>
/// <remarks>
/// <para>
/// The counts are the bytes that were transferred, not a position: they only grow, also when the wrapped stream is seekable and is
/// moved backwards, so re-reading a range counts it again. The wrapper is seekable, readable and writable exactly when the wrapped
/// stream is, and forwards <see cref="Length"/>, <see cref="Position"/>, <see cref="Seek"/>, <see cref="SetLength"/> and
/// <see cref="Flush()"/> unchanged.
/// </para>
/// <para>
/// Like any stream it is not safe for concurrent use; the counters are published with volatile writes so that another thread can
/// read them while one thread reads the stream. Reads and writes allocate nothing in addition to what the wrapped stream allocates.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class CountingStream : Stream
{
    private readonly Stream _inner;
    private readonly bool _leaveOpen;
    private long _bytesRead;
    private long _bytesWritten;
    private bool _closed;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The stream to wrap.</param>
    /// <param name="leaveOpen"><see langword="true"/> to leave <paramref name="inner"/> open when this stream is disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    public CountingStream(Stream inner, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _leaveOpen = leaveOpen;
    }

    /// <summary>Gets the number of bytes that reads returned so far.</summary>
    public long BytesRead => Volatile.Read(ref _bytesRead);

    /// <summary>Gets the number of bytes that writes handed to the wrapped stream so far.</summary>
    public long BytesWritten => Volatile.Read(ref _bytesWritten);

    /// <inheritdoc />
    public override bool CanRead => _inner.CanRead;

    /// <inheritdoc />
    public override bool CanSeek => _inner.CanSeek;

    /// <inheritdoc />
    public override bool CanWrite => _inner.CanWrite;

    /// <inheritdoc />
    public override bool CanTimeout => _inner.CanTimeout;

    /// <inheritdoc />
    public override long Length => _inner.Length;

    /// <inheritdoc />
    public override long Position
    {
        get => _inner.Position;
        set => _inner.Position = value;
    }

    /// <inheritdoc />
    public override int ReadTimeout
    {
        get => _inner.ReadTimeout;
        set => _inner.ReadTimeout = value;
    }

    /// <inheritdoc />
    public override int WriteTimeout
    {
        get => _inner.WriteTimeout;
        set => _inner.WriteTimeout = value;
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        int read = _inner.Read(buffer, offset, count);
        AddRead(read);
        return read;
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        int read = _inner.Read(buffer);
        AddRead(read);
        return read;
    }

    /// <inheritdoc />
    public override int ReadByte()
    {
        int value = _inner.ReadByte();
        if (value >= 0)
        {
            AddRead(1);
        }

        return value;
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

#pragma warning disable RS0027 // The override keeps the optional token of Stream; the overload with an array has more parameters.
    /// <inheritdoc />
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        int read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        AddRead(read);
        return read;
    }
#pragma warning restore RS0027

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        _inner.Write(buffer, offset, count);
        AddWritten(count);
    }

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        _inner.Write(buffer);
        AddWritten(buffer.Length);
    }

    /// <inheritdoc />
    public override void WriteByte(byte value)
    {
        _inner.WriteByte(value);
        AddWritten(1);
    }

    /// <inheritdoc />
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

#pragma warning disable RS0027 // The override keeps the optional token of Stream; the overload with an array has more parameters.
    /// <inheritdoc />
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        AddWritten(buffer.Length);
    }
#pragma warning restore RS0027

    /// <inheritdoc />
    public override void Flush()
    {
        _inner.Flush();
    }

    /// <inheritdoc />
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return _inner.FlushAsync(cancellationToken);
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        return _inner.Seek(offset, origin);
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        _inner.SetLength(value);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            if (!_leaveOpen)
            {
                _inner.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        if (!_closed)
        {
            _closed = true;
            if (!_leaveOpen)
            {
                await _inner.DisposeAsync().ConfigureAwait(false);
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    private void AddRead(int count)
    {
        if (count > 0)
        {
            Volatile.Write(ref _bytesRead, _bytesRead + count);
        }
    }

    private void AddWritten(int count)
    {
        if (count > 0)
        {
            Volatile.Write(ref _bytesWritten, _bytesWritten + count);
        }
    }
}
