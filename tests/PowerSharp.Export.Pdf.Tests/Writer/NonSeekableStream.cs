// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>A write-only stream that, like a pipe or a network stream, refuses every query of the position and every seek, and counts its calls.</summary>
internal sealed class NonSeekableStream(Stream inner) : Stream
{
    public int WriteCalls { get; private set; }

    public int FlushCalls { get; private set; }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException("The stream is not seekable.");

    public override long Position
    {
        get => throw new NotSupportedException("The stream is not seekable.");
        set => throw new NotSupportedException("The stream is not seekable.");
    }

    public override void Flush()
    {
        FlushCalls++;
        inner.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException("The stream is not seekable.");
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream is not seekable.");
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        WriteCalls++;
        inner.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        WriteCalls++;
        inner.Write(buffer);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        WriteCalls++;
        return inner.WriteAsync(buffer, cancellationToken);
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        FlushCalls++;
        return inner.FlushAsync(cancellationToken);
    }
}
