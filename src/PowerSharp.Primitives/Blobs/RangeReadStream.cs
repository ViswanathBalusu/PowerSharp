// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// A read-only, seekable view of a byte range of a seekable stream; disposing it disposes the stream. Each view has its own position,
/// so several views over independent streams do not interfere.
/// </summary>
internal sealed class RangeReadStream : Stream
{
    private readonly long _start;
    private readonly long _length;
    private Stream? _inner;
    private long _position;

    private RangeReadStream(Stream inner, long start, long length)
    {
        _inner = inner;
        _start = start;
        _length = length;
    }

    public override bool CanRead => _inner is not null;

    public override bool CanSeek => _inner is not null;

    public override bool CanWrite => false;

    public override long Length
    {
        get
        {
            ThrowIfClosed();
            return _length;
        }
    }

    public override long Position
    {
        get
        {
            ThrowIfClosed();
            return _position;
        }

        set
        {
            ThrowIfClosed();
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <summary>Opens the source through the factory and returns a view of the range; the source is disposed when the view is.</summary>
    /// <exception cref="IOException">The factory returned a stream that is not readable and seekable, or that ends before the range does.</exception>
    public static RangeReadStream Open(Func<Stream> openSource, long start, long length)
    {
        Stream inner = openSource() ?? throw new IOException("The source factory returned no stream.");
        bool opened = false;
        try
        {
            if (!inner.CanRead || !inner.CanSeek)
            {
                throw new IOException("The source stream of a package range must be readable and seekable.");
            }

            if (inner.Length < start || inner.Length - start < length)
            {
                throw new IOException("The source stream is shorter than the package range it should contain.");
            }

            var view = new RangeReadStream(inner, start, length);
            opened = true;
            return view;
        }
        finally
        {
            if (!opened)
            {
                inner.Dispose();
            }
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        Stream inner = _inner ?? throw new ObjectDisposedException(nameof(RangeReadStream));
        long remaining = _length - _position;
        if (remaining <= 0 || buffer.IsEmpty)
        {
            return 0;
        }

        if (buffer.Length > remaining)
        {
            buffer = buffer[..(int)remaining];
        }

        inner.Position = _start + _position;
        int read = inner.Read(buffer);
        _position += read;
        return read;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<int>(Read(buffer.Span));
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ThrowIfClosed();
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };
        if (target < 0)
        {
            throw new IOException("An attempt was made to move the position before the beginning of the stream.");
        }

        _position = target;
        return target;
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

    private void ThrowIfClosed()
    {
        ObjectDisposedException.ThrowIf(_inner is null, this);
    }
}
