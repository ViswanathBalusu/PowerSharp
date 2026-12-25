// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// The forward-only output of the PDF writer: an <see cref="IBufferWriter{T}"/> of bytes that collects writes in a pooled buffer, hands
/// them to a <see cref="Stream"/> in order, and counts every byte itself, so that byte offsets for the cross-reference section come
/// from <see cref="Position"/> and not from the stream (spec 27 FR-PDF-038).
/// </summary>
/// <remarks>
/// <para>
/// The writer never reads <see cref="Stream.Position"/>, <see cref="Stream.Length"/> or <see cref="Stream.CanSeek"/> and never seeks, so a
/// pipe, a network stream or a hashing stream works exactly like a <see cref="MemoryStream"/>. <see cref="Position"/> starts at 0 whatever
/// the stream's own position is: offsets in a PDF are relative to the first byte of the file, which is the first byte this writer writes.
/// </para>
/// <para>
/// Bytes that sit in the buffer reach the stream when the buffer is full, on <see cref="Flush"/> and on <see cref="FlushAsync"/>.
/// <see cref="Dispose"/> returns the buffer (cleared) and neither writes the pending bytes nor touches the stream, which the caller owns.
/// An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class CountingOutput : IBufferWriter<byte>, IDisposable
{
    /// <summary>The size of the buffer when the caller does not choose one: 16 KiB.</summary>
    public const int DefaultBufferSize = 16 * 1024;

    private readonly Stream _stream;
    private byte[]? _buffer;
    private int _pending;
    private long _flushed;

    /// <summary>Creates an output over a stream.</summary>
    /// <param name="stream">The destination; it must be writable. The writer does not seek, flush on dispose or close it.</param>
    /// <param name="bufferSize">The size of the buffer in bytes, 1 or more; larger writes bypass it.</param>
    /// <param name="start">The length of the file that the stream is at the end of.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is not writable.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bufferSize"/> is below 1.</exception>
    public CountingOutput(Stream stream, int bufferSize = DefaultBufferSize, long start = 0)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfLessThan(bufferSize, 1);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("The output stream must be writable.", nameof(stream));
        }

        _stream = stream;
        _buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
        _flushed = start;
    }

    /// <summary>Gets the number of bytes written so far, that is, the offset at which the next byte lands in the file.</summary>
    public long Position => _flushed + _pending;

    /// <summary>Appends bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <exception cref="ObjectDisposedException">The output is disposed.</exception>
    public void Write(ReadOnlySpan<byte> data)
    {
        byte[] buffer = GetBuffer();
        if (data.Length <= buffer.Length - _pending)
        {
            data.CopyTo(buffer.AsSpan(_pending));
            _pending += data.Length;
            return;
        }

        FlushBuffer();
        if (data.Length >= buffer.Length)
        {
            // Too big for the buffer: straight to the stream, so a large stream body is not copied twice.
            _stream.Write(data);
            _flushed += data.Length;
            return;
        }

        data.CopyTo(buffer);
        _pending = data.Length;
    }

    /// <summary>Appends one byte.</summary>
    /// <param name="value">The byte.</param>
    /// <exception cref="ObjectDisposedException">The output is disposed.</exception>
    public void WriteByte(byte value)
    {
        byte[] buffer = GetBuffer();
        if (_pending == buffer.Length)
        {
            FlushBuffer();
        }

        buffer[_pending++] = value;
    }

    /// <summary>Writes the pending bytes to the stream and flushes the stream.</summary>
    /// <exception cref="ObjectDisposedException">The output is disposed.</exception>
    public void Flush()
    {
        FlushBuffer();
        _stream.Flush();
    }

    /// <summary>Writes the pending bytes to the stream and flushes the stream, asynchronously.</summary>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>A task that completes when the stream is flushed.</returns>
    /// <exception cref="ObjectDisposedException">The output is disposed.</exception>
    public async ValueTask FlushAsync(CancellationToken cancellationToken = default)
    {
        byte[] buffer = GetBuffer();
        if (_pending > 0)
        {
            await _stream.WriteAsync(buffer.AsMemory(0, _pending), cancellationToken).ConfigureAwait(false);
            _flushed += _pending;
            _pending = 0;
        }

        await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Advance(int count)
    {
        byte[] buffer = GetBuffer();
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count > buffer.Length - _pending)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "The count is beyond the buffer that was handed out.");
        }

        _pending += count;
    }

    /// <inheritdoc />
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        return Ensure(sizeHint).AsMemory(_pending);
    }

    /// <inheritdoc />
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        return Ensure(sizeHint).AsSpan(_pending);
    }

    /// <summary>Returns the buffer to the pool, cleared, without writing the pending bytes; disposing twice is allowed.</summary>
    public void Dispose()
    {
        byte[]? buffer = _buffer;
        if (buffer is null)
        {
            return;
        }

        _buffer = null;
        _pending = 0;
        ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
    }

    private byte[] GetBuffer()
    {
        return _buffer ?? throw new ObjectDisposedException(nameof(CountingOutput));
    }

    private void FlushBuffer()
    {
        byte[] buffer = GetBuffer();
        if (_pending == 0)
        {
            return;
        }

        _stream.Write(buffer, 0, _pending);
        _flushed += _pending;
        _pending = 0;
    }

    private byte[] Ensure(int sizeHint)
    {
        byte[] buffer = GetBuffer();
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        int needed = Math.Max(sizeHint, 1);
        if (buffer.Length - _pending >= needed)
        {
            return buffer;
        }

        FlushBuffer();
        if (buffer.Length >= needed)
        {
            return buffer;
        }

        // A single write that asks for more room than the whole buffer has: swap in a bigger one (nothing is pending after the flush).
        byte[] larger = ArrayPool<byte>.Shared.Rent(needed);
        ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        _buffer = larger;
        return larger;
    }
}
