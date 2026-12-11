// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.IO;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>A non-seekable stream that delivers a fixed number of bytes of the pattern <c>i % 251</c> without any buffering.</summary>
internal sealed class PatternStream(long length) : Stream
{
    private long _remaining = length;

    public long Delivered { get; private set; }

    public int ReadCalls { get; private set; }

    public bool Disposed { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        ReadCalls++;
        int count = (int)Math.Min(buffer.Length, _remaining);
        for (int i = 0; i < count; i++)
        {
            buffer[i] = (byte)((Delivered + i) % 251);
        }

        _remaining -= count;
        Delivered += count;
        return count;
    }

    public override int ReadByte()
    {
        Span<byte> one = stackalloc byte[1];
        return Read(one) == 0 ? -1 : one[0];
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return new ValueTask<int>(Read(buffer.Span));
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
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
        Disposed = true;
        base.Dispose(disposing);
    }

    /// <summary>Checks that bytes that were delivered starting at <paramref name="start"/> follow the pattern.</summary>
    public static bool Matches(ReadOnlySpan<byte> bytes, long start)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] != (byte)((start + i) % 251))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// A stand-in for a decompressor: it consumes its whole compressed input on the first read, as a Deflate stream that reads a buffer
/// does, and then delivers zeros up to a total size, which can be a gigabyte without any memory being used.
/// </summary>
internal sealed class FakeDecompressor(CountingStream input, long outputLength) : Stream
{
    private long _remaining = outputLength;
    private bool _consumed;

    public long Delivered { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        if (!_consumed)
        {
            _consumed = true;
            Span<byte> scratch = stackalloc byte[256];
            while (input.Read(scratch) > 0)
            {
            }
        }

        int count = (int)Math.Min(buffer.Length, _remaining);
        buffer[..count].Clear();
        _remaining -= count;
        Delivered += count;
        return count;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return new ValueTask<int>(Read(buffer.Span));
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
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

/// <summary>A stream whose asynchronous reads wait until the test completes them, and that honours the cancellation token.</summary>
internal sealed class GatedStream : Stream
{
    private TaskCompletionSource<int> _pending = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int ReadCalls { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Completes the read that waits: the first <paramref name="count"/> bytes of the buffer are set to 7.</summary>
    public void Release(int count)
    {
        _pending.SetResult(count);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ReadCalls++;
        TaskCompletionSource<int> pending = _pending;
        int count = await pending.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        count = Math.Min(count, buffer.Length);
        buffer.Span[..count].Fill(7);
        _pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        return count;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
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
