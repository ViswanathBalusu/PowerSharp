// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Runtime.ExceptionServices;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// The bytes of a part that were read ahead to scan them (<see cref="PlainXmlDocument"/>). When the framework reader has to read the part after all, this is its input: the same bytes, then what the stream has beyond them or the
/// exception that the stream ended with, so that the reader meets it where it would have without the buffer.
/// </summary>
internal sealed class BufferedPart : Stream
{
    private readonly Stream _inner;
    private byte[] _bytes;
    private int _length;
    private int _position;
    private bool _isAtEnd;
    private ExceptionDispatchInfo? _failure;

    /// <summary>Reads a stream up to its end or one byte more than the length that is expected.</summary>
    /// <param name="inner">The stream, which stays open.</param>
    /// <param name="length">The expected length.</param>
    public BufferedPart(Stream inner, int length)
    {
        _inner = inner;
        _bytes = ArrayPool<byte>.Shared.Rent(length + 1);
        try
        {
            while (_length <= length)
            {
                int read = inner.Read(_bytes, _length, length + 1 - _length);
                if (read == 0)
                {
                    _isAtEnd = true;
                    break;
                }

                _length += read;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _failure = ExceptionDispatchInfo.Capture(exception);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException("The stream has no length.");

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException("The stream is not seekable.");
        set => throw new NotSupportedException("The stream is not seekable.");
    }

    /// <summary>Scans the part. The buffer goes to the document that this gives.</summary>
    /// <param name="names">The names.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The document, or <see langword="null"/> when the framework reader has to read the part.</returns>
    public PlainXmlDocument? TryScan(PlainXmlNames names, Primitives.Limits.ResourceLimits limits)
    {
        if (!_isAtEnd || PlainXmlDocument.TryScan(_bytes, _length, isPooled: true, names, limits) is not { } document)
        {
            return null;
        }

        _bytes = [];
        _length = 0;
        return document;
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
        if (_position < _length)
        {
            int count = Math.Min(buffer.Length, _length - _position);
            _bytes.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        if (buffer.IsEmpty || _isAtEnd)
        {
            return 0;
        }

        _failure?.Throw();
        return _inner.Read(buffer);
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException("The stream is not seekable.");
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
        if (disposing && _bytes.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_bytes);
            _bytes = [];
            _length = 0;
        }

        base.Dispose(disposing);
    }
}
