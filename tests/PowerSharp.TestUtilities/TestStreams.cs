// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// Stream doubles for the reader and writer tests (FR-TST-024): wrappers around any <see cref="Stream"/> that
/// behave like the awkward streams of the real world. Each wrapper routes the synchronous, the
/// <see cref="Span{T}"/> and the asynchronous (<see cref="Memory{T}"/> and array) read and write members through
/// the same logic, so a test that runs a parser against it sees the same behavior whichever overload the parser
/// uses. Disposing a wrapper disposes the stream it wraps.
/// </summary>
public static class TestStreams
{
    /// <summary>
    /// Wraps a stream so that it cannot seek, like a network or pipe stream: <see cref="Stream.CanSeek"/> is
    /// false and <see cref="Stream.Length"/>, <see cref="Stream.Position"/>, <see cref="Stream.Seek"/> and
    /// <see cref="Stream.SetLength"/> throw <see cref="NotSupportedException"/>. Reads and writes pass through.
    /// </summary>
    /// <param name="inner">The stream to wrap.</param>
    /// <returns>The non-seekable stream.</returns>
    public static Stream NonSeekable(Stream inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        return new NonSeekableStream(inner);
    }

    /// <summary>
    /// Wraps a stream so that every read returns at most <paramref name="bytesPerRead"/> bytes, however large
    /// the buffer is, like a slow network stream. Code that assumes <c>Read</c> fills the buffer fails against
    /// it. A read that is allowed no bytes (an empty buffer) still returns 0 and the end of the stream still
    /// returns 0.
    /// </summary>
    /// <param name="inner">The stream to wrap.</param>
    /// <param name="bytesPerRead">The most bytes any single read returns; at least 1.</param>
    /// <returns>The slow stream.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bytesPerRead"/> is less than 1.</exception>
    public static Stream Slow(Stream inner, int bytesPerRead)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfLessThan(bytesPerRead, 1);
        return new SlowStream(inner, bytesPerRead);
    }

    /// <summary>
    /// Wraps a stream so that it fails after <paramref name="byteCount"/> bytes: reads deliver the first
    /// <paramref name="byteCount"/> bytes (a read that crosses the limit returns the bytes up to it) and the
    /// next read throws; writes accept the first <paramref name="byteCount"/> bytes in the same way and the next
    /// write throws. Reads and writes are counted separately. The asynchronous members return a faulted task
    /// instead of throwing synchronously.
    /// </summary>
    /// <param name="inner">The stream to wrap.</param>
    /// <param name="byteCount">The number of bytes that succeed in each direction; zero fails the first call.</param>
    /// <param name="exception">The exception to throw; an <see cref="IOException"/> naming the limit when omitted.</param>
    /// <returns>The failing stream.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="byteCount"/> is negative.</exception>
    public static Stream FailAfter(Stream inner, long byteCount, Exception? exception = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegative(byteCount);
        return new FailAfterStream(inner, byteCount, exception);
    }

    /// <summary>
    /// Wraps a stream so that <see cref="Stream.Length"/> changes while it is being read, like a file that is
    /// truncated or appended to by another process. The data and the position come from the wrapped stream
    /// unchanged; only the reported length differs. <paramref name="lengthAfterReads"/> receives the number of
    /// read calls that have completed so far (any overload, including <c>ReadByte</c> and the calls made by
    /// <see cref="Stream.CopyTo(Stream)"/>) and returns the length to report.
    /// </summary>
    /// <param name="inner">The stream to wrap.</param>
    /// <param name="lengthAfterReads">Maps the number of completed read calls to the reported length.</param>
    /// <returns>The length-changing stream; it is seekable when <paramref name="inner"/> is.</returns>
    public static Stream LengthChanging(Stream inner, Func<int, long> lengthAfterReads)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(lengthAfterReads);
        return new LengthChangingStream(inner, lengthAfterReads);
    }

    /// <summary>
    /// Wraps a stream so that <see cref="Stream.Length"/> reports <paramref name="initialLength"/> until
    /// <paramref name="changeAfterReads"/> read calls have completed and <paramref name="changedLength"/> from
    /// then on.
    /// </summary>
    /// <param name="inner">The stream to wrap.</param>
    /// <param name="initialLength">The length reported before the change.</param>
    /// <param name="changedLength">The length reported after the change.</param>
    /// <param name="changeAfterReads">The number of completed read calls after which the length changes; zero changes it at once.</param>
    /// <returns>The length-changing stream; it is seekable when <paramref name="inner"/> is.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="changeAfterReads"/> is negative.</exception>
    public static Stream LengthChanging(Stream inner, long initialLength, long changedLength, int changeAfterReads = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(changeAfterReads);
        return LengthChanging(inner, reads => reads >= changeAfterReads ? changedLength : initialLength);
    }

    /// <summary>Forwards every member to the wrapped stream; the doubles override what they change.</summary>
    private abstract class DelegatingStream : Stream
    {
        protected DelegatingStream(Stream inner)
        {
            Inner = inner;
        }

        protected Stream Inner { get; }

        public override bool CanRead => Inner.CanRead;

        public override bool CanSeek => Inner.CanSeek;

        public override bool CanWrite => Inner.CanWrite;

        public override bool CanTimeout => Inner.CanTimeout;

        public override long Length => Inner.Length;

        public override long Position
        {
            get => Inner.Position;
            set => Inner.Position = value;
        }

        public override void Flush()
        {
            Inner.Flush();
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            return Inner.FlushAsync(cancellationToken);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return Inner.Seek(offset, origin);
        }

        public override void SetLength(long value)
        {
            Inner.SetLength(value);
        }

        public sealed override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBuffer(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            return Inner.Read(buffer);
        }

        public sealed override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            ValidateBuffer(buffer, offset, count);
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return Inner.ReadAsync(buffer, cancellationToken);
        }

        public sealed override void Write(byte[] buffer, int offset, int count)
        {
            ValidateBuffer(buffer, offset, count);
            Write(new ReadOnlySpan<byte>(buffer, offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Inner.Write(buffer);
        }

        public sealed override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            ValidateBuffer(buffer, offset, count);
            return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return Inner.WriteAsync(buffer, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await Inner.DisposeAsync().ConfigureAwait(false);
            await base.DisposeAsync().ConfigureAwait(false);
        }

        private static void ValidateBuffer(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
        }
    }

    private sealed class NonSeekableStream : DelegatingStream
    {
        public NonSeekableStream(Stream inner)
            : base(inner)
        {
        }

        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException("This test stream is not seekable.");

        public override long Position
        {
            get => throw new NotSupportedException("This test stream is not seekable.");
            set => throw new NotSupportedException("This test stream is not seekable.");
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException("This test stream is not seekable.");
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException("This test stream is not seekable.");
        }
    }

    private sealed class SlowStream : DelegatingStream
    {
        private readonly int _bytesPerRead;

        public SlowStream(Stream inner, int bytesPerRead)
            : base(inner)
        {
            _bytesPerRead = bytesPerRead;
        }

        public override int Read(Span<byte> buffer)
        {
            return Inner.Read(buffer[..Math.Min(buffer.Length, _bytesPerRead)]);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return Inner.ReadAsync(buffer[..Math.Min(buffer.Length, _bytesPerRead)], cancellationToken);
        }
    }

    private sealed class FailAfterStream : DelegatingStream
    {
        private readonly long _limit;
        private readonly Exception? _exception;
        private long _read;
        private long _written;

        public FailAfterStream(Stream inner, long limit, Exception? exception)
            : base(inner)
        {
            _limit = limit;
            _exception = exception;
        }

        public override int Read(Span<byte> buffer)
        {
            int allowed = Allowed(_read, buffer.Length);
            int count = Inner.Read(buffer[..allowed]);
            _read += count;
            return count;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int allowed = Allowed(_read, buffer.Length);
            int count = await Inner.ReadAsync(buffer[..allowed], cancellationToken).ConfigureAwait(false);
            _read += count;
            return count;
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            int allowed = Allowed(_written, buffer.Length);
            Inner.Write(buffer[..allowed]);
            _written += allowed;
            if (allowed < buffer.Length)
            {
                throw CreateException();
            }
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int allowed = Allowed(_written, buffer.Length);
            await Inner.WriteAsync(buffer[..allowed], cancellationToken).ConfigureAwait(false);
            _written += allowed;
            if (allowed < buffer.Length)
            {
                throw CreateException();
            }
        }

        /// <summary>The bytes of a request that may still succeed; throws when the limit is reached and bytes are requested.</summary>
        private int Allowed(long done, int requested)
        {
            if (requested == 0)
            {
                return 0;
            }

            long remaining = _limit - done;
            if (remaining <= 0)
            {
                throw CreateException();
            }

            return (int)Math.Min(requested, remaining);
        }

        private Exception CreateException()
        {
            return _exception ?? new IOException($"The test stream was set to fail after {_limit} bytes.");
        }
    }

    private sealed class LengthChangingStream : DelegatingStream
    {
        private readonly Func<int, long> _length;
        private int _reads;

        public LengthChangingStream(Stream inner, Func<int, long> length)
            : base(inner)
        {
            _length = length;
        }

        public override long Length
        {
            get
            {
                if (!Inner.CanSeek)
                {
                    throw new NotSupportedException("The wrapped stream is not seekable.");
                }

                return _length(Volatile.Read(ref _reads));
            }
        }

        public override int Read(Span<byte> buffer)
        {
            int count = Inner.Read(buffer);
            Interlocked.Increment(ref _reads);
            return count;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int count = await Inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            Interlocked.Increment(ref _reads);
            return count;
        }
    }
}
