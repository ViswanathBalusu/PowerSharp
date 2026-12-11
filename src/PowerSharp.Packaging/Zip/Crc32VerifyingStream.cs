// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// What the reader does with the CRC-32 of an entry that was read to its end (FR-PKG-010).
/// </summary>
internal enum CrcVerification
{
    /// <summary>The CRC-32 is not computed.</summary>
    Off,

    /// <summary>A mismatch is reported as PS0606 and the data is delivered as it is (the default).</summary>
    Report,

    /// <summary>A mismatch is reported as PS0606 and fails the read with <see cref="CorruptDocumentException"/>.</summary>
    Strict,
}

/// <summary>
/// The outermost stream of an entry: passes the decompressed bytes through, computes their CRC-32 and counts them, and at the end of the
/// stream compares both with the central directory (FR-PKG-010, FR-PKG-011).
/// </summary>
/// <remarks>
/// <para>
/// At the end of the stream, that is at the read that returns 0, two checks run:
/// </para>
/// <list type="number">
/// <item><description>
/// The length of the data against the declared uncompressed size. A difference is reported once as PS0607 (<c>SizeMismatch</c>) and the
/// data is delivered as it is: a declared size that is too small is noticed at the first byte past it and the stream goes on to the
/// actual end, which the limits of the monitor underneath bound (<c>MaxEntryUncompressedBytes</c>, the ratio and the total); a declared
/// size that is too large is noticed at the end. The declared size is never used to allocate or to size a buffer.
/// </description></item>
/// <item><description>
/// The CRC-32 against the central directory. A mismatch is reported as PS0606 (<c>CrcMismatch</c>); with
/// <see cref="CrcVerification.Strict"/> the read then fails with <see cref="CorruptDocumentException"/> carrying PS0606, and every later
/// read throws the same exception without reporting again. With <see cref="CrcVerification.Off"/> nothing is computed. A match calls
/// the <c>onVerified</c> callback, which is how the reader learns that the raw bytes of the entry are sound.
/// </description></item>
/// </list>
/// <para>
/// The checks run only when the consumer reads to the end; a consumer that stops early verifies nothing. Every read first looks at the
/// cancellation, time and abort signals of the operation. The stream is not seekable and not writable; the work is the CRC of the bytes
/// and no allocation. Entry streams are used by one thread at a time, like any stream.
/// </para>
/// </remarks>
internal sealed class Crc32VerifyingStream : Stream
{
    private readonly Stream _inner;
    private readonly uint _expectedCrc;
    private readonly long _declaredSize;
    private readonly CrcVerification _mode;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly DiagnosticLocation _location;
    private readonly Action? _onVerified;
    private readonly Action<Stream>? _onDisposed;
    private CancellationCheckpoint _checkpoint;
    private uint _register = ZipChecksum.Start;
    private long _produced;
    private bool _sizeReported;
    private bool _completed;
    private bool _closed;
    private CorruptDocumentException? _failure;

    /// <summary>Initializes the stream.</summary>
    /// <param name="inner">The monitored decompressed bytes of the entry; disposed with this stream.</param>
    /// <param name="expectedCrc">The CRC-32 that the central directory declares.</param>
    /// <param name="declaredSize">The uncompressed size that the central directory declares.</param>
    /// <param name="mode">What to do with the CRC-32.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="location">The entry, for the diagnostics.</param>
    /// <param name="checkpoint">The checkpoint that every read looks at; create it with an interval of 1.</param>
    /// <param name="onVerified">Called once when the CRC-32 was computed and matched, or <see langword="null"/>.</param>
    /// <param name="onDisposed">Called once, with this stream, when the stream is disposed, or <see langword="null"/>.</param>
    public Crc32VerifyingStream(
        Stream inner,
        uint expectedCrc,
        long declaredSize,
        CrcVerification mode,
        DiagnosticsReporter diagnostics,
        DiagnosticLocation location,
        CancellationCheckpoint checkpoint,
        Action? onVerified = null,
        Action<Stream>? onDisposed = null)
    {
        _inner = inner;
        _expectedCrc = expectedCrc;
        _declaredSize = declaredSize;
        _mode = mode;
        _diagnostics = diagnostics;
        _location = location;
        _checkpoint = checkpoint;
        _onVerified = onVerified;
        _onDisposed = onDisposed;
    }

    /// <summary>Gets the number of decompressed bytes that reads returned so far.</summary>
    public long BytesProduced => Volatile.Read(ref _produced);

    /// <inheritdoc />
    public override bool CanRead => !_closed;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override bool CanTimeout => _inner.CanTimeout;

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always; the length of an entry is only known at its end, use <see cref="BytesProduced"/>.</exception>
    public override long Length => throw new NotSupportedException("The stream has no length.");

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always; use <see cref="BytesProduced"/>.</exception>
    public override long Position
    {
        get => throw new NotSupportedException("The stream is not seekable.");
        set => throw new NotSupportedException("The stream is not seekable.");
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
        ThrowIfFaulted();
        if (buffer.IsEmpty || _completed)
        {
            return 0;
        }

        int read = _inner.Read(buffer);
        return Observe(buffer, read);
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
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        cancellationToken.ThrowIfCancellationRequested();
        _checkpoint.Check();
        ThrowIfFaulted();
        if (buffer.IsEmpty || _completed)
        {
            return 0;
        }

        int read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        return Observe(buffer.Span, read);
    }
#pragma warning restore RS0027

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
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
        if (disposing && !_closed)
        {
            _closed = true;
            try
            {
                _inner.Dispose();
            }
            finally
            {
                _onDisposed?.Invoke(this);
            }
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        if (!_closed)
        {
            _closed = true;
            try
            {
                await _inner.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                _onDisposed?.Invoke(this);
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    private int Observe(ReadOnlySpan<byte> buffer, int read)
    {
        if (read <= 0)
        {
            Complete();
            return 0;
        }

        if (_mode != CrcVerification.Off)
        {
            _register = ZipChecksum.Update(_register, buffer[..read]);
        }

        long produced = _produced + read;
        Volatile.Write(ref _produced, produced);
        if (produced > _declaredSize)
        {
            ReportSizeMismatch();
        }

        return read;
    }

    /// <summary>The end of the stream: the size and the CRC-32 are judged.</summary>
    private void Complete()
    {
        _completed = true;
        if (_produced != _declaredSize)
        {
            ReportSizeMismatch();
        }

        if (_mode == CrcVerification.Off)
        {
            return;
        }

        if (ZipChecksum.Finish(_register) == _expectedCrc)
        {
            _onVerified?.Invoke();
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.CrcMismatch;
        if (_mode == CrcVerification.Report)
        {
            _diagnostics.Report(descriptor, _location);
            return;
        }

        var exception = new CorruptDocumentException(descriptor.Code, "The CRC-32 of a ZIP entry differs from the central directory.", _location);
        _failure = exception;
        _diagnostics.ReportAndThrow(descriptor, exception, _location);
    }

    private void ReportSizeMismatch()
    {
        if (_sizeReported)
        {
            return;
        }

        _sizeReported = true;
        _diagnostics.Report(DiagnosticDescriptors.SizeMismatch, _location);
    }

    private void ThrowIfFaulted()
    {
        if (_failure is not null)
        {
            ExceptionDispatchInfo.Throw(_failure);
        }
    }
}
