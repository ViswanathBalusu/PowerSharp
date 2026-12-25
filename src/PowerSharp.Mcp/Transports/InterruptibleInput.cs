// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Mcp.Transports;

/// <summary>
/// Standard input with reads that can be cancelled. A read of the console ends only when the client writes or goes, whatever its token says, and a server that is asked to stop
/// must not wait for that. The read goes on in a thread of the pool, which does not keep the process, and what it gets is there for the next one.
/// </summary>
/// <param name="input">Standard input, which stays open: it belongs to the process.</param>
internal sealed class InterruptibleInput(Stream input) : Stream
{
    private readonly byte[] _buffer = new byte[16 * 1024];
    private Task<int>? _reading;
    private int _start;
    private int _end;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_start == _end && !buffer.IsEmpty)
        {
            _reading ??= Task.Run(() => input.Read(_buffer, 0, _buffer.Length), CancellationToken.None);
            Task<int> reading = _reading;
            _ = await Task.WhenAny(reading).WaitAsync(cancellationToken).ConfigureAwait(false);
            _reading = null;
            _start = 0;
            _end = 0;
            _end = await reading.ConfigureAwait(false);
        }

        int count = Math.Min(buffer.Length, _end - _start);
        _buffer.AsMemory(_start, count).CopyTo(buffer);
        _start += count;
        return count;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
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
