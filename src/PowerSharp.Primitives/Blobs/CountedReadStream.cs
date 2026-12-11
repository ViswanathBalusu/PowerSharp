// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// A read-only stream that passes every read to the stream it wraps and counts the bytes that were delivered in the
/// <see cref="BlobStoreMetrics"/> of the store (NFR-ARC-002). Disposing it disposes the wrapped stream.
/// </summary>
internal sealed class CountedReadStream : Stream
{
    private readonly BlobStoreMetrics _metrics;
    private readonly BlobBackingKind _kind;
    private Stream? _inner;

    public CountedReadStream(Stream inner, BlobStoreMetrics metrics, BlobBackingKind kind)
    {
        _inner = inner;
        _metrics = metrics;
        _kind = kind;
    }

    public override bool CanRead => _inner is { CanRead: true };

    public override bool CanSeek => _inner is { CanSeek: true };

    public override bool CanWrite => false;

    public override long Length => Inner.Length;

    public override long Position
    {
        get => Inner.Position;
        set => Inner.Position = value;
    }

    private Stream Inner => _inner ?? throw new ObjectDisposedException(nameof(CountedReadStream));

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        int read = Inner.Read(buffer, offset, count);
        _metrics.RecordRead(_kind, read);
        return read;
    }

    public override int Read(Span<byte> buffer)
    {
        int read = Inner.Read(buffer);
        _metrics.RecordRead(_kind, read);
        return read;
    }

    public override int ReadByte()
    {
        int value = Inner.ReadByte();
        if (value >= 0)
        {
            _metrics.RecordRead(_kind, 1);
        }

        return value;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        int read = await Inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        _metrics.RecordRead(_kind, read);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        return Inner.Seek(offset, origin);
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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stream? inner = Interlocked.Exchange(ref _inner, null);
            inner?.Dispose();
        }

        base.Dispose(disposing);
    }
}
