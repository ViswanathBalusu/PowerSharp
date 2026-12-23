// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Content in memory, in pieces that stay below the large object heap, so that a file never needs one array of its size (IR-AGT-005).</summary>
internal sealed class ChunkedContent
{
    private const int ChunkSize = 64 * 1024;

    private readonly List<byte[]> _chunks = [];

    internal long Length { get; private set; }

    /// <summary>Runs a function that writes the content and gives back what it wrote. Nobody can change it afterwards.</summary>
    internal static async ValueTask<ChunkedContent> CreateAsync(Func<Stream, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        var content = new ChunkedContent();
        var stream = new Writer(content);
        await using (stream.ConfigureAwait(false))
        {
            await write(stream, cancellationToken).ConfigureAwait(false);
        }

        return content;
    }

    internal Stream OpenRead()
    {
        return new Reader(this);
    }

    private void Append(ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            int used = (int)(Length % ChunkSize);
            if (used == 0)
            {
                _chunks.Add(new byte[ChunkSize]);
            }

            int count = Math.Min(bytes.Length, ChunkSize - used);
            bytes[..count].CopyTo(_chunks[^1].AsSpan(used));
            Length += count;
            bytes = bytes[count..];
        }
    }

    private int Copy(long position, Span<byte> target)
    {
        int total = 0;
        while (total < target.Length && position < Length)
        {
            int offset = (int)(position % ChunkSize);
            int count = (int)Math.Min(Math.Min(target.Length - total, ChunkSize - offset), Length - position);
            _chunks[(int)(position / ChunkSize)].AsSpan(offset, count).CopyTo(target[total..]);
            total += count;
            position += count;
        }

        return total;
    }

    private sealed class Writer(ChunkedContent content) : ForwardWriteStream
    {
        private bool _closed;

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            content.Append(buffer);
        }

        protected override void Dispose(bool disposing)
        {
            _closed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class Reader(ChunkedContent content) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => content.Length;

        public override long Position
        {
            get => _position;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int count = content.Copy(_position, buffer);
            _position += count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            ValidateBufferArguments(buffer, offset, count);
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return cancellationToken.IsCancellationRequested ? ValueTask.FromCanceled<int>(cancellationToken) : ValueTask.FromResult(Read(buffer.Span));
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long start = origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => _position,
                SeekOrigin.End => Length,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            if (start + offset < 0)
            {
                throw new IOException("The position lies before the start of the stream.");
            }

            _position = start + offset;
            return _position;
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
}
