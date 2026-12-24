// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents.Tests.Uploads;

/// <summary>A stream as a request body is one: it can only be read, once and forward.</summary>
internal abstract class ForwardStream : Stream
{
    private long _position;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => _position;
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int count = await FillAsync(buffer);
        _position += count;
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("A request body is not read synchronously.");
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

    private protected abstract ValueTask<int> FillAsync(Memory<byte> buffer);
}

/// <summary>Gives a content in pieces of a few bytes at first, and larger ones later.</summary>
internal sealed class TrickleStream(byte[] content) : ForwardStream
{
    private protected override ValueTask<int> FillAsync(Memory<byte> buffer)
    {
        int count = (int)Math.Min(Math.Min(buffer.Length, content.Length - Position), Position < 32 ? 3 : 8_191);
        content.AsSpan((int)Position, count).CopyTo(buffer.Span);
        return ValueTask.FromResult(count);
    }
}

/// <summary>Never ends.</summary>
internal sealed class EndlessStream(byte value) : ForwardStream
{
    private protected override ValueTask<int> FillAsync(Memory<byte> buffer)
    {
        buffer.Span.Fill(value);
        return ValueTask.FromResult(buffer.Length);
    }
}

/// <summary>Gives its content when it is allowed to.</summary>
internal sealed class GatedStream(byte[] content) : ForwardStream
{
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task Reached => _reached.Task;

    internal void Open()
    {
        _open.SetResult();
    }

    private protected override async ValueTask<int> FillAsync(Memory<byte> buffer)
    {
        _ = _reached.TrySetResult();
        await _open.Task;
        int count = Position == 0 ? content.Length : 0;
        content.AsSpan(0, count).CopyTo(buffer.Span);
        return count;
    }
}
