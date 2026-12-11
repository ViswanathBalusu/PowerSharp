// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// A read-only, bounded and seekable view of a byte range of the archive source, with a position of its own (FR-PKG-015): the compressed
/// bytes of one entry, or the raw bytes that <c>OpenRawEntry</c> hands out.
/// </summary>
/// <remarks>
/// <para>
/// The view works in one of two modes. Over a <em>shared</em> source (one stream that several views read from) every read takes the lock of
/// the reader, sets the position of the source, reads and releases the lock, so views never see each other's positions and readers on
/// different threads cannot interleave a seek and a read. Over an <em>owned</em> source (a stream that the reader's factory opened for this
/// view alone) no lock is needed and disposing the view disposes the source.
/// </para>
/// <para>
/// A read never returns a byte outside the range and allocates nothing; the range comes from the pre-scan, which checked it against the source
/// length, and the length is never used to size a buffer. When the source ends before the range does, the source has shrunk since the
/// pre-scan, and the read fails with PS0553 after reporting it (<see cref="DiagnosticsReporter.ThrowSourceModified(string)"/>). Every read first
/// looks at the cancellation, time and abort signals of the operation.
/// </para>
/// <para>
/// Reads are synchronous: the source is positional and in memory or on a local file, so the asynchronous overloads complete at once after
/// looking at their token.
/// </para>
/// </remarks>
internal sealed class ZipRangeStream : Stream
{
    private const string SourceLabel = "ZIP archive";

    private readonly Stream _source;
    private readonly Lock? _gate;
    private readonly bool _ownsSource;
    private readonly long _start;
    private readonly long _length;
    private readonly DiagnosticsReporter _diagnostics;
    private CancellationCheckpoint _checkpoint;
    private long _position;
    private bool _closed;

    /// <summary>Initializes a view of a range of a source.</summary>
    /// <param name="source">The seekable source; at least <paramref name="start"/> plus <paramref name="length"/> bytes long.</param>
    /// <param name="gate">The lock that serializes the use of a shared <paramref name="source"/>, or <see langword="null"/> for a source that only this view uses.</param>
    /// <param name="ownsSource"><see langword="true"/> to dispose <paramref name="source"/> when the view is disposed.</param>
    /// <param name="start">The absolute offset of the first byte of the range.</param>
    /// <param name="length">The number of bytes in the range.</param>
    /// <param name="diagnostics">The reporter of the operation, for a source that ended early.</param>
    /// <param name="checkpoint">The checkpoint that every read looks at; create it with an interval of 1.</param>
    public ZipRangeStream(
        Stream source,
        Lock? gate,
        bool ownsSource,
        long start,
        long length,
        DiagnosticsReporter diagnostics,
        CancellationCheckpoint checkpoint)
    {
        _source = source;
        _gate = gate;
        _ownsSource = ownsSource;
        _start = start;
        _length = length;
        _diagnostics = diagnostics;
        _checkpoint = checkpoint;
    }

    /// <inheritdoc />
    public override bool CanRead => !_closed;

    /// <inheritdoc />
    public override bool CanSeek => !_closed;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length
    {
        get
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            return _length;
        }
    }

    /// <inheritdoc />
    public override long Position
    {
        get
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            return _position;
        }

        set
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        _checkpoint.Check();
        long remaining = _length - _position;
        if (remaining <= 0 || buffer.IsEmpty)
        {
            return 0;
        }

        if (buffer.Length > remaining)
        {
            buffer = buffer[..(int)remaining];
        }

        int read = ReadSource(buffer);
        if (read <= 0)
        {
            // The range lies inside the source that the pre-scan saw; the source ended early, so it changed since.
            _diagnostics.ThrowSourceModified(SourceLabel);
        }

        _position += read;
        return read;
    }

    /// <inheritdoc />
    public override int ReadByte()
    {
        Span<byte> one = stackalloc byte[1];
        return Read(one) == 0 ? -1 : one[0];
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

#pragma warning disable RS0027 // The override keeps the optional token of Stream; the overload with an array has more parameters.
    /// <inheritdoc />
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<int>(Read(buffer.Span));
    }
#pragma warning restore RS0027

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "The value is not a seek origin."),
        };
        if (target < 0)
        {
            throw new IOException("An attempt was made to move the position before the beginning of the stream.");
        }

        _position = target;
        return target;
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream is read-only.");
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The stream is read-only.");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            if (_ownsSource)
            {
                _source.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private int ReadSource(Span<byte> buffer)
    {
        if (_gate is null)
        {
            _source.Position = _start + _position;
            return _source.Read(buffer);
        }

        lock (_gate)
        {
            _source.Position = _start + _position;
            return _source.Read(buffer);
        }
    }
}
