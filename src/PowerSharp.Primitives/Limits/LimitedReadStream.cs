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

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// A read-only stream that counts the bytes it reads from a wrapped stream and fails with <see cref="ResourceLimitExceededException"/>
/// when the wrapped stream holds more than a byte limit (spec 05 section 4.9, FR-DIA-164). It never returns a byte beyond the limit:
/// the bytes up to the limit are returned normally, and the read that would go past it fails.
/// </summary>
/// <remarks>
/// <para>
/// A wrapped stream of exactly the limit succeeds and ends with a read that returns 0. A read that is asked for more than the bytes
/// left is shortened to the bytes left, so that a stream of limit plus one byte delivers the limit and then fails; at the limit the
/// next read looks at one byte of the wrapped stream to tell the end from an excess. A caller that stops reading at the limit and never
/// asks for another byte does not trigger the failure, as no excess was returned. Callers that read to the end (<c>CopyTo</c>,
/// <c>XmlReader</c>, <c>Deflate</c>) do.
/// </para>
/// <para>
/// A failure is reported through the diagnostics of the operation (PS0511) and then thrown, like every limit failure. The observed
/// value is the limit plus one: the stream does not read on to learn how large the excess is. After a failure the stream is faulted:
/// every later read throws the same exception without reporting again.
/// </para>
/// <para>
/// The stream is not seekable (a count of the bytes read has no meaning after a seek), cannot be written, and has no
/// <see cref="Length"/> or <see cref="Position"/>; use <see cref="BytesRead"/> instead. Reads allocate nothing except a one-byte buffer
/// that the asynchronous end-of-limit probe allocates once for the lifetime of the stream.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class LimitedReadStream : Stream
{
    private readonly Stream _inner;
    private readonly bool _leaveOpen;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly DiagnosticLocation? _location;
    private long _bytesRead;
    private bool _closed;
    private byte[]? _probe;
    private ResourceLimitExceededException? _failure;

#pragma warning disable RS0026 // RS0026 guards against adding optional parameters to an existing API; both overloads are new and differ in the type of the second argument.
    /// <summary>Initializes a new instance with an explicit byte limit, for example the byte limit of one resource request.</summary>
    /// <param name="inner">The stream to read from.</param>
    /// <param name="maxBytes">The most bytes the stream may deliver; zero or more.</param>
    /// <param name="limitId">The limit that a failure names, for example <see cref="LimitIds.MaxInputBytes"/>.</param>
    /// <param name="diagnostics">The reporter that receives PS0511 before the exception is thrown.</param>
    /// <param name="location">Where the bytes come from, for the diagnostic, or <see langword="null"/>.</param>
    /// <param name="leaveOpen"><see langword="true"/> to leave <paramref name="inner"/> open when this stream is disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="inner"/> cannot be read, or <paramref name="limitId"/> has no name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    public LimitedReadStream(
        Stream inner,
        long maxBytes,
        LimitId limitId,
        DiagnosticsReporter diagnostics,
        DiagnosticLocation? location = null,
        bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(limitId.Name, nameof(limitId));
        if (!inner.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(inner));
        }

        _inner = inner;
        MaxBytes = maxBytes;
        LimitId = limitId;
        _diagnostics = diagnostics;
        _location = location;
        _leaveOpen = leaveOpen;
    }

    /// <summary>Initializes a new instance whose byte limit is one of the limits of an operation.</summary>
    /// <param name="inner">The stream to read from.</param>
    /// <param name="budget">The budget of the operation; its limits give the byte limit and its reporter receives the diagnostic.</param>
    /// <param name="limitId">The limit that applies, for example <see cref="LimitIds.MaxInputBytes"/>.</param>
    /// <param name="location">Where the bytes come from, for the diagnostic, or <see langword="null"/>.</param>
    /// <param name="leaveOpen"><see langword="true"/> to leave <paramref name="inner"/> open when this stream is disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> or <paramref name="budget"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="inner"/> cannot be read, or <paramref name="limitId"/> is not the identifier of a limit.</exception>
    public LimitedReadStream(
        Stream inner,
        ResourceBudget budget,
        LimitId limitId,
        DiagnosticLocation? location = null,
        bool leaveOpen = false)
        : this(inner, ConfiguredValue(budget, limitId), limitId, budget.Diagnostics, location, leaveOpen)
    {
    }
#pragma warning restore RS0026

    /// <summary>Gets the most bytes the stream delivers.</summary>
    public long MaxBytes { get; }

    /// <summary>Gets the limit that a failure names.</summary>
    public LimitId LimitId { get; }

    /// <summary>Gets the number of bytes that reads returned so far, at most <see cref="MaxBytes"/>.</summary>
    public long BytesRead => Volatile.Read(ref _bytesRead);

    /// <inheritdoc />
    public override bool CanRead => !_closed;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override bool CanTimeout => _inner.CanTimeout;

    /// <inheritdoc />
    public override int ReadTimeout
    {
        get => _inner.ReadTimeout;
        set => _inner.ReadTimeout = value;
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always; use <see cref="BytesRead"/> and <see cref="MaxBytes"/>.</exception>
    public override long Length => throw new NotSupportedException("The stream has no length.");

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always; use <see cref="BytesRead"/>.</exception>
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

        long remaining = MaxBytes - _bytesRead;
        if (remaining <= 0)
        {
            return ProbePastLimit();
        }

        if (buffer.Length > remaining)
        {
            buffer = buffer[..(int)remaining];
        }

        int read = _inner.Read(buffer);
        Add(read);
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

        long remaining = MaxBytes - _bytesRead;
        if (remaining <= 0)
        {
            return await ProbePastLimitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (buffer.Length > remaining)
        {
            buffer = buffer[..(int)remaining];
        }

        int read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        Add(read);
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
                _inner.Dispose();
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
                await _inner.DisposeAsync().ConfigureAwait(false);
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    private static long ConfiguredValue(ResourceBudget budget, LimitId limitId)
    {
        ArgumentNullException.ThrowIfNull(budget);
        return budget.Limits.Get(limitId);
    }

    private void Add(int read)
    {
        if (read > 0)
        {
            Volatile.Write(ref _bytesRead, _bytesRead + read);
        }
    }

    private int ProbePastLimit()
    {
        Span<byte> one = stackalloc byte[1];
        if (_inner.Read(one) == 0)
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
        if (await _inner.ReadAsync(_probe.AsMemory(0, 1), cancellationToken).ConfigureAwait(false) == 0)
        {
            return 0;
        }

        Fail();
        return 0;
    }

    private void ThrowIfFaulted()
    {
        if (_failure is not null)
        {
            ExceptionDispatchInfo.Throw(_failure);
        }
    }

    /// <summary>Reports PS0511 for the first byte past the limit and throws; later reads throw the same exception.</summary>
    [DoesNotReturn]
    private void Fail()
    {
        try
        {
            _diagnostics.ThrowLimitExceeded(LimitId, MaxBytes, MaxBytes + 1, _location);
        }
        catch (ResourceLimitExceededException exception)
        {
            _failure = exception;
            throw;
        }
    }
}
