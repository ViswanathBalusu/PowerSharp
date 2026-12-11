// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// A read-only stream over the output of a decompressor that enforces the limits that guard against decompression bombs on what is
/// actually produced, not on what an archive declares (spec 05 section 6.3, FR-DIA-165): the size of the entry, the ratio of output
/// to input, and the total of all entries of the operation.
/// </summary>
/// <remarks>
/// <para>
/// The stream wraps the decompressor and a <see cref="CountingStream"/> that the decompressor reads its compressed input from. After
/// every read it adds the bytes returned to the produced total, reads the compressed bytes consumed from the counter, and then checks,
/// in this order (a failure is reported as PS0511 through the diagnostics of the operation and thrown as
/// <see cref="ResourceLimitExceededException"/>):
/// </para>
/// <list type="number">
/// <item><description>
/// The produced bytes must not exceed the entry limit, which is <see cref="ResourceLimits.MaxEntryUncompressedBytes"/> or the declared
/// size of the entry when that is known and smaller; the failure names <see cref="LimitIds.MaxEntryUncompressedBytes"/>. Reads are
/// shortened to the bytes left, so the stream never returns a byte beyond the limit: an entry of exactly the limit succeeds and ends
/// with a read that returns 0, and at the limit one byte of the decompressor is looked at to tell the end from an excess.
/// </description></item>
/// <item><description>
/// Once more than <see cref="RatioGraceBytes"/> (1 MiB) were produced, the produced bytes divided by the larger of the consumed bytes
/// and 1 must not exceed <see cref="ResourceLimits.MaxCompressionRatio"/>; the failure names <see cref="LimitIds.MaxCompressionRatio"/>
/// and its observed value is the ratio rounded up to a whole number. The first MiB is exempt because small, legitimate entries (a
/// slide of repeated XML) compress far better than the limit.
/// </description></item>
/// <item><description>
/// The bytes of the read are charged to <see cref="LimitIds.MaxTotalUncompressedBytes"/> of the budget (<see cref="ResourceBudget.Charge"/>),
/// so all entries that share the budget share the total. The charge is cumulative and is never released: it counts what was unpacked.
/// </description></item>
/// </list>
/// <para>
/// A mismatch between the declared size and the actual size is a chapter 6 concern (PS0607) and is handled by the wrapper that
/// chapter specifies; pass <see langword="null"/> as the declared size to leave the entry limit at <see cref="ResourceLimits.MaxEntryUncompressedBytes"/>.
/// After a failure the stream is faulted: every later read throws the same exception without reporting again.
/// </para>
/// <para>
/// The stream is not seekable and cannot be written; use <see cref="BytesProduced"/> and <see cref="BytesConsumed"/>. Reads allocate
/// nothing except a one-byte buffer that the asynchronous end-of-limit probe allocates once for the lifetime of the stream.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class DecompressionMonitorStream : Stream
{
    /// <summary>The number of produced bytes up to which the compression ratio is not checked: 1 MiB (spec 05 section 6.3).</summary>
    public const long RatioGraceBytes = 1024 * 1024;

    private readonly Stream _decompressed;
    private readonly CountingStream _compressedInput;
    private readonly ResourceBudget _budget;
    private readonly DiagnosticLocation? _location;
    private readonly bool _leaveOpen;
    private readonly long _entryLimit;
    private readonly double _maxRatio;
    private long _produced;
    private bool _closed;
    private byte[]? _probe;
    private ResourceLimitExceededException? _failure;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="decompressed">The decompressor output, for example a <see cref="System.IO.Compression.DeflateStream"/>.</param>
    /// <param name="compressedInput">The counting wrapper of the stream that <paramref name="decompressed"/> reads its input from. It is not disposed.</param>
    /// <param name="budget">The budget of the operation; its limits and its reporter are used, and the produced bytes are charged to it.</param>
    /// <param name="declaredSize">The uncompressed size that the archive declares for the entry, or <see langword="null"/> when it is not known or not to be enforced.</param>
    /// <param name="location">The entry that is read, for the diagnostics, or <see langword="null"/>.</param>
    /// <param name="leaveOpen"><see langword="true"/> to leave <paramref name="decompressed"/> open when this stream is disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="decompressed"/>, <paramref name="compressedInput"/> or <paramref name="budget"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="decompressed"/> cannot be read.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="declaredSize"/> is negative.</exception>
    public DecompressionMonitorStream(
        Stream decompressed,
        CountingStream compressedInput,
        ResourceBudget budget,
        long? declaredSize = null,
        DiagnosticLocation? location = null,
        bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(decompressed);
        ArgumentNullException.ThrowIfNull(compressedInput);
        ArgumentNullException.ThrowIfNull(budget);
        if (declaredSize is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(declaredSize), declaredSize, "The declared size must not be negative.");
        }

        if (!decompressed.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(decompressed));
        }

        _decompressed = decompressed;
        _compressedInput = compressedInput;
        _budget = budget;
        _location = location;
        _leaveOpen = leaveOpen;
        long maxEntry = budget.Limits.MaxEntryUncompressedBytes;
        _entryLimit = declaredSize is { } declared && declared < maxEntry ? declared : maxEntry;
        _maxRatio = budget.Limits.MaxCompressionRatio;
    }

    /// <summary>Gets the number of decompressed bytes that reads returned so far.</summary>
    public long BytesProduced => Volatile.Read(ref _produced);

    /// <summary>Gets the number of compressed bytes that the decompressor read from its input so far.</summary>
    public long BytesConsumed => _compressedInput.BytesRead;

    /// <summary>Gets the most bytes the entry may produce: the entry limit, or the declared size when that is smaller.</summary>
    public long EntryLimit => _entryLimit;

    /// <inheritdoc />
    public override bool CanRead => !_closed;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override bool CanTimeout => _decompressed.CanTimeout;

    /// <inheritdoc />
    public override int ReadTimeout
    {
        get => _decompressed.ReadTimeout;
        set => _decompressed.ReadTimeout = value;
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always; use <see cref="BytesProduced"/> and <see cref="EntryLimit"/>.</exception>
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
        ThrowIfFaulted();
        if (buffer.IsEmpty)
        {
            return 0;
        }

        long remaining = _entryLimit - _produced;
        if (remaining <= 0)
        {
            return ProbePastLimit();
        }

        if (buffer.Length > remaining)
        {
            buffer = buffer[..(int)remaining];
        }

        int read = _decompressed.Read(buffer);
        Observe(read);
        return read;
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
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfFaulted();
        if (buffer.IsEmpty)
        {
            return 0;
        }

        long remaining = _entryLimit - _produced;
        if (remaining <= 0)
        {
            return await ProbePastLimitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (buffer.Length > remaining)
        {
            buffer = buffer[..(int)remaining];
        }

        int read = await _decompressed.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        Observe(read);
        return read;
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
            if (!_leaveOpen)
            {
                _decompressed.Dispose();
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
            if (!_leaveOpen)
            {
                await _decompressed.DisposeAsync().ConfigureAwait(false);
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>The checks of spec 05 section 6.3 for the bytes of one read; a failure faulted the stream before it is thrown.</summary>
    private void Observe(int read)
    {
        if (read <= 0)
        {
            return;
        }

        long produced = _produced + read;
        try
        {
            if (produced > _entryLimit)
            {
                _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, _entryLimit, produced, _location);
            }

            if (produced > RatioGraceBytes)
            {
                double ratio = (double)produced / Math.Max(_compressedInput.BytesRead, 1);
                if (ratio > _maxRatio)
                {
                    _budget.Diagnostics.ThrowLimitExceeded(
                        LimitIds.MaxCompressionRatio,
                        _budget.Limits.Get(LimitIds.MaxCompressionRatio),
                        RatioToLong(ratio),
                        _location);
                }
            }

            _budget.Charge(LimitIds.MaxTotalUncompressedBytes, read, _location);
        }
        catch (ResourceLimitExceededException exception)
        {
            _failure = exception;
            throw;
        }

        Volatile.Write(ref _produced, produced);
    }

    private int ProbePastLimit()
    {
        Span<byte> one = stackalloc byte[1];
        int read = _decompressed.Read(one);
        if (read == 0)
        {
            return 0;
        }

        Fail();
        return 0;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private async ValueTask<int> ProbePastLimitAsync(CancellationToken cancellationToken)
    {
        _probe ??= new byte[1];
        int read = await _decompressed.ReadAsync(_probe.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return 0;
        }

        Fail();
        return 0;
    }

    /// <summary>Reports PS0511 for the first byte past the entry limit and throws; later reads throw the same exception.</summary>
    [DoesNotReturn]
    private void Fail()
    {
        try
        {
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, _entryLimit, _entryLimit + 1, _location);
        }
        catch (ResourceLimitExceededException exception)
        {
            _failure = exception;
            throw;
        }
    }

    private void ThrowIfFaulted()
    {
        if (_failure is not null)
        {
            ExceptionDispatchInfo.Throw(_failure);
        }
    }

    private static long RatioToLong(double ratio)
    {
        double rounded = Math.Ceiling(ratio);
        return rounded >= long.MaxValue ? long.MaxValue : (long)rounded;
    }
}
