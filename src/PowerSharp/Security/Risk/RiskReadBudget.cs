// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Security.Risk;

/// <summary>Reads of a payload that stop at a number of bytes (FR-SEC-212): the read that would pass it fails, so that no caller takes a part for the whole.</summary>
/// <param name="inner">The seekable payload. It is not closed.</param>
/// <param name="maxBytes">The most bytes that are read, however often.</param>
internal sealed class RiskReadBudget(Stream inner, int maxBytes) : Stream
{
    /// <summary>Gets the number of bytes that were read.</summary>
    internal int BytesRead { get; private set; }

    /// <summary>Gets the number of bytes that may still be read.</summary>
    internal int Remaining => maxBytes - BytesRead;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        long left = Math.Max(inner.Length - inner.Position, 0);
        if (Math.Min(buffer.Length, left) > Remaining)
        {
            throw new RiskReadBudgetException();
        }

        int read = inner.Read(buffer);
        BytesRead += read;
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        return inner.Seek(offset, origin);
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
}

/// <summary>The bytes that a classification may read are used up.</summary>
internal sealed class RiskReadBudgetException() : IOException("The classification may not read more of the payload.");
