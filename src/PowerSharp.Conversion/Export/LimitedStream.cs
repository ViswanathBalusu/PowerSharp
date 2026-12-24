// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Conversion.Export;

/// <summary>Passes everything on to a stream that stays open, up to a size.</summary>
internal sealed class LimitedStream(Stream inner, long maxLength = long.MaxValue) : Stream
{
    // A stream that cannot tell its position is counted from here.
    private long _written;

    /// <summary>Gets a value indicating whether a write was refused because of the size.</summary>
    public bool IsExceeded { get; private set; }

    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override void Flush()
    {
        inner.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return inner.Read(buffer, offset, count);
    }

    public override int Read(Span<byte> buffer)
    {
        return inner.Read(buffer);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        return inner.Seek(offset, origin);
    }

    public override void SetLength(long value)
    {
        Require(value);
        inner.SetLength(value);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (maxLength != long.MaxValue)
        {
            Require((inner.CanSeek ? inner.Position : _written) + buffer.Length);
        }

        inner.Write(buffer);
        _written += buffer.Length;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Flush();
        }

        base.Dispose(disposing);
    }

    private void Require(long length)
    {
        if (length > maxLength)
        {
            IsExceeded = true;
            throw new IOException("The output is greater than it may be.");
        }
    }
}
