// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Ppt;

/// <summary>How <see cref="BoundedZlib.TryInflate"/> ended when it did not throw.</summary>
internal enum ZlibInflateStatus
{
    /// <summary>The ZLIB stream was inflated, within the limits, to the size that the file declared (or to any size when none was declared).</summary>
    Ok = 0,

    /// <summary>The ZLIB stream is not valid; PS2210 was reported and nothing was returned.</summary>
    Corrupt,

    /// <summary>The ZLIB stream inflates to another size than the file declared; PS2210 was reported and nothing was returned.</summary>
    SizeMismatch,
}

/// <summary>
/// The one way that the PPT reader inflates ZLIB data: compressed metafile blips, compressed OLE object storages and the compressed VBA
/// storage (spec 22 FR-PPT-432, FR-PPT-431, FR-PPT-434). It stops at the limits of <see cref="PptLimits"/> and raises
/// <see cref="ResourceLimitExceededException"/> naming the limit that was hit.
/// </summary>
/// <remarks>
/// <para>
/// Two limits apply to what a ZLIB stream may inflate to. <see cref="PptLimits.MaxDecompressedBlobBytes"/> bounds the output outright (1 GiB
/// by default). <see cref="PptLimits.MaxZlibExpansionRatio"/> bounds the output to a multiple of the compressed size (1000 to 1 by
/// default), where the first <see cref="RatioGraceBytes"/> are exempt, as in the decompression monitor of the operation budget (spec 05
/// section 6.3): a small payload of repeated bytes compresses far better than the ratio and is harmless. The output allowed is the smaller of
/// the two. Both are checked on what the decompressor actually produces, never on a size that the file declares: a declared size is only
/// checked against the limits before its buffer is allocated (FR-PPT-431), so that a buffer is never larger than a limit allows.
/// </para>
/// <para>
/// <see cref="TryInflate"/> is the call for a payload that lies in memory and whose size the record declares (the <c>cbSize</c> of a
/// metafile header, the size of a compressed storage): a damaged payload or a size that differs from the declared one is PS2210, a warning
/// that the caller answers by dropping the payload. <see cref="OpenRead"/> is the stream underneath, for a caller that streams. Neither
/// reads or allocates more than the limits allow; the stream reads one byte past the limit at most. Cancellation is checked once per read.
/// </para>
/// </remarks>
internal static class BoundedZlib
{
    /// <summary>The number of inflated bytes up to which the expansion ratio is not enforced: 1 MiB, like the budget of the operation.</summary>
    internal const long RatioGraceBytes = 1024 * 1024;

    private const int ChunkBytes = 16 * 1024;

    /// <summary>Gets the most bytes that a ZLIB stream of a size may inflate to under the limits (the smaller of the size and the ratio limit).</summary>
    /// <param name="limits">The limits.</param>
    /// <param name="compressedLength">The size of the compressed data in bytes.</param>
    /// <returns>The output limit in bytes.</returns>
    internal static long OutputLimit(PptLimits limits, long compressedLength)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return Math.Min(limits.MaxDecompressedBlobBytes, RatioLimit(limits, compressedLength));
    }

    /// <summary>Opens a read-only stream of the inflated bytes of a ZLIB stream, which stops at the limits (FR-PPT-432).</summary>
    /// <param name="compressed">The ZLIB data. It is disposed with the result unless <paramref name="leaveOpen"/> is set.</param>
    /// <param name="compressedLength">The size of the compressed data in bytes; the ratio limit is relative to it.</param>
    /// <param name="limits">The limits of the load.</param>
    /// <param name="reporter">The reporter of the load operation, for PS0511.</param>
    /// <param name="location">Where the payload is, or <see langword="null"/>.</param>
    /// <param name="budget">The budget of the operation, to which the inflated bytes are charged as <c>MaxTotalUncompressedBytes</c>, or <see langword="null"/>.</param>
    /// <param name="leaveOpen"><see langword="true"/> to leave <paramref name="compressed"/> open when the result is disposed.</param>
    /// <param name="cancellationToken">The token of the load operation, checked on every read.</param>
    /// <returns>
    /// The stream. A read of data that is not valid ZLIB raises <see cref="InvalidDataException"/>, which the callers of this stream turn
    /// into PS2210 (<see cref="TryInflate"/> does); a read past a limit raises <see cref="ResourceLimitExceededException"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="compressed"/>, <paramref name="limits"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="compressedLength"/> is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    internal static BoundedZlibStream OpenRead(
        Stream compressed,
        long compressedLength,
        PptLimits limits,
        DiagnosticsReporter reporter,
        DiagnosticLocation? location = null,
        ResourceBudget? budget = null,
        bool leaveOpen = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentOutOfRangeException.ThrowIfNegative(compressedLength);
        limits.Validate();
        return new BoundedZlibStream(compressed, compressedLength, limits, reporter, location, budget, leaveOpen, cancellationToken);
    }

    /// <summary>
    /// Inflates a ZLIB payload that lies in memory (FR-PPT-432). The declared size is checked against the limits before the output is
    /// allocated, and the output is exactly that size; without a declared size the output grows with what the stream produces, up to the limit.
    /// </summary>
    /// <param name="compressed">The ZLIB data.</param>
    /// <param name="declaredSize">The uncompressed size that the file declares, or a negative value when it declares none.</param>
    /// <param name="limits">The limits of the load.</param>
    /// <param name="reporter">The reporter of the load operation, for PS0511 and PS2210.</param>
    /// <param name="location">Where the payload is, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token of the load operation.</param>
    /// <param name="output">The inflated bytes when the result is <see cref="ZlibInflateStatus.Ok"/>; empty otherwise.</param>
    /// <param name="budget">The budget of the operation, to which the inflated bytes are charged as <c>MaxTotalUncompressedBytes</c>, or <see langword="null"/>.</param>
    /// <returns>How the inflation ended; PS2210 was reported for a status other than <see cref="ZlibInflateStatus.Ok"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The declared size or the output is above <see cref="PptLimits.MaxDecompressedBlobBytes"/>, or above what <see cref="PptLimits.MaxZlibExpansionRatio"/> allows for the compressed size (PS0511).
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static ZlibInflateStatus TryInflate(
        ReadOnlySequence<byte> compressed,
        long declaredSize,
        PptLimits limits,
        DiagnosticsReporter reporter,
        DiagnosticLocation? location,
        CancellationToken cancellationToken,
        out byte[] output,
        ResourceBudget? budget = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(reporter);
        limits.Validate();
        output = [];
        long length = compressed.Length;
        if (length == 0)
        {
            ReportFailure(reporter, location, "empty");
            return ZlibInflateStatus.Corrupt;
        }

        if (declaredSize >= 0)
        {
            RequireDeclaredSize(limits, reporter, declaredSize, length, location);
        }

        using Stream source = OpenSource(compressed);
        using BoundedZlibStream inflated = OpenRead(source, length, limits, reporter, location, budget, leaveOpen: true, cancellationToken);
        try
        {
            return declaredSize >= 0
                ? InflateDeclared(inflated, declaredSize, EndsWithFlush(compressed), reporter, location, out output)
                : InflateUnknown(inflated, out output);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            output = [];
            ReportFailure(reporter, location, "invalid");
            return ZlibInflateStatus.Corrupt;
        }
    }

    private static ZlibInflateStatus InflateDeclared(BoundedZlibStream inflated, long declaredSize, bool isFlushed, DiagnosticsReporter reporter, DiagnosticLocation? location, out byte[] output)
    {
        byte[] buffer = new byte[declaredSize];
        int filled = 0;
        while (filled < buffer.Length)
        {
            int read = inflated.Read(buffer, filled, buffer.Length - filled);
            if (read <= 0)
            {
                break;
            }

            filled += read;
        }

        // One more byte tells an output that is longer than declared from one that ends exactly there; the probe is bounded by the limits too.
        if (filled < buffer.Length || HasMore(inflated, isFlushed))
        {
            output = [];
            ReportFailure(reporter, location, "size");
            return ZlibInflateStatus.SizeMismatch;
        }

        output = buffer;
        return ZlibInflateStatus.Ok;
    }

    // PowerPoint ends the ZLIB stream of a storage with a flush: the empty stored block 00 00 FF FF, and no last block or checksum behind it.
    private static bool EndsWithFlush(in ReadOnlySequence<byte> compressed)
    {
        ReadOnlySpan<byte> marker = [0x00, 0x00, 0xFF, 0xFF];
        if (compressed.Length < marker.Length)
        {
            return false;
        }

        Span<byte> tail = stackalloc byte[4];
        compressed.Slice(compressed.Length - marker.Length).CopyTo(tail);
        return tail.SequenceEqual(marker);
    }

    private static bool HasMore(BoundedZlibStream inflated, bool isFlushed)
    {
        try
        {
            return inflated.ReadByte() >= 0;
        }
        catch (InvalidDataException) when (isFlushed)
        {
            return false;
        }
    }

    private static ZlibInflateStatus InflateUnknown(BoundedZlibStream inflated, out byte[] output)
    {
        byte[] chunk = ArrayPool<byte>.Shared.Rent(ChunkBytes);
        try
        {
            using var collected = new MemoryStream();
            while (true)
            {
                int read = inflated.Read(chunk, 0, chunk.Length);
                if (read <= 0)
                {
                    break;
                }

                collected.Write(chunk, 0, read);
            }

            output = collected.ToArray();
            return ZlibInflateStatus.Ok;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    // FR-PPT-431: the size that the file declares is checked before a buffer of that size exists. An output that cannot be an array is the
    // size limit too, whatever the configuration says.
    private static void RequireDeclaredSize(PptLimits limits, DiagnosticsReporter reporter, long declaredSize, long compressedLength, DiagnosticLocation? location)
    {
        PptLimits.Require(reporter, PptLimits.DecompressedBlobBytesId, limits.MaxDecompressedBlobBytes, declaredSize, location);
        long ratioLimit = RatioLimit(limits, compressedLength);
        if (declaredSize > ratioLimit)
        {
            ThrowRatio(limits, reporter, declaredSize, compressedLength, location);
        }

        if (declaredSize > Array.MaxLength)
        {
            PptLimits.Require(reporter, PptLimits.DecompressedBlobBytesId, Array.MaxLength, declaredSize, location);
        }
    }

    internal static long RatioLimit(PptLimits limits, long compressedLength)
    {
        long scaled = compressedLength > long.MaxValue / limits.MaxZlibExpansionRatio ? long.MaxValue : compressedLength * limits.MaxZlibExpansionRatio;
        return Math.Max(RatioGraceBytes, scaled);
    }

    [DoesNotReturn]
    internal static void ThrowRatio(PptLimits limits, DiagnosticsReporter reporter, long produced, long compressedLength, DiagnosticLocation? location)
    {
        long observed = (produced / Math.Max(compressedLength, 1)) + (produced % Math.Max(compressedLength, 1) == 0 ? 0 : 1);
        reporter.ThrowLimitExceeded(PptLimits.ZlibExpansionRatioId, limits.MaxZlibExpansionRatio, observed, location);
    }

    // The bytes of a sequence as a stream: a single array-backed segment is read in place, anything else is copied (the payload is a
    // compressed range of a stream that was read as a whole already, so the copy is bounded by that stream).
    private static MemoryStream OpenSource(ReadOnlySequence<byte> compressed)
    {
        if (compressed.IsSingleSegment && MemoryMarshal.TryGetArray(compressed.First, out ArraySegment<byte> segment) && segment.Array is not null)
        {
            return new MemoryStream(segment.Array, segment.Offset, segment.Count, writable: false);
        }

        return new MemoryStream(compressed.ToArray(), writable: false);
    }

    private static void ReportFailure(DiagnosticsReporter reporter, DiagnosticLocation? location, string key)
    {
        if (reporter.IsEnabled(DiagnosticDescriptors.BlipOrStorageDecompressionFailed))
        {
            reporter.Report(DiagnosticDescriptors.BlipOrStorageDecompressionFailed, location, default, key + "@" + (location?.ByteOffset?.ToString(CultureInfo.InvariantCulture) ?? "-"));
        }
    }
}

/// <summary>
/// The read-only stream of the inflated bytes of a ZLIB stream that enforces the size and ratio limits of <see cref="PptLimits"/> on what is
/// actually produced (<see cref="BoundedZlib.OpenRead"/>, FR-PPT-432). It never returns a byte beyond the limit; the read that would is the
/// one that raises <see cref="ResourceLimitExceededException"/>, after which the stream is faulted and every later read raises the same exception.
/// </summary>
internal sealed class BoundedZlibStream : Stream
{
    private readonly ZLibStream _zlib;
    private readonly Stream _compressed;
    private readonly bool _leaveOpen;
    private readonly long _compressedLength;
    private readonly long _limit;
    private readonly bool _limitIsRatio;
    private readonly PptLimits _limits;
    private readonly DiagnosticsReporter _reporter;
    private readonly DiagnosticLocation? _location;
    private readonly ResourceBudget? _budget;
    private readonly CancellationToken _cancellationToken;
    private long _produced;
    private bool _closed;
    private ResourceLimitExceededException? _failure;

    internal BoundedZlibStream(
        Stream compressed,
        long compressedLength,
        PptLimits limits,
        DiagnosticsReporter reporter,
        DiagnosticLocation? location,
        ResourceBudget? budget,
        bool leaveOpen,
        CancellationToken cancellationToken)
    {
        _compressed = compressed;
        _zlib = new ZLibStream(compressed, CompressionMode.Decompress, leaveOpen: true);
        _leaveOpen = leaveOpen;
        _compressedLength = compressedLength;
        _limits = limits;
        _reporter = reporter;
        _location = location;
        _budget = budget;
        _cancellationToken = cancellationToken;
        long ratioLimit = BoundedZlib.RatioLimit(limits, compressedLength);
        _limitIsRatio = ratioLimit < limits.MaxDecompressedBlobBytes;
        _limit = Math.Min(limits.MaxDecompressedBlobBytes, ratioLimit);
    }

    /// <summary>Gets the number of inflated bytes that reads returned so far.</summary>
    internal long BytesProduced => Volatile.Read(ref _produced);

    /// <summary>Gets the most bytes the stream may produce: the smaller of the size limit and the ratio limit for the compressed size.</summary>
    internal long Limit => _limit;

    /// <inheritdoc />
    public override bool CanRead => !_closed;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException("The stream has no length.");

    /// <inheritdoc />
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
        if (_failure is not null)
        {
            throw _failure;
        }

        _cancellationToken.ThrowIfCancellationRequested();
        if (buffer.IsEmpty)
        {
            return 0;
        }

        // Ask for one byte more than the limit has left: that byte is what tells an excess from an end, and it is never handed on.
        long allowed = _limit - _produced;
        int want = (int)Math.Min(buffer.Length, allowed + 1);
        int read = _zlib.Read(buffer[..want]);
        if (read <= 0)
        {
            return 0;
        }

        long produced = _produced + read;
        if (produced > _limit)
        {
            Fail(produced);
        }

        if (_budget is not null)
        {
            Charge(read);
        }

        Volatile.Write(ref _produced, produced);
        return read;
    }

    /// <inheritdoc />
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Read(buffer.Span));
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException("The stream is not seekable.");
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream cannot be written.");
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The stream cannot be written.");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            _zlib.Dispose();
            if (!_leaveOpen)
            {
                _compressed.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    // Naming the limit that is the smaller one: that is the one the output ran into first.
    private void Fail(long produced)
    {
        try
        {
            if (_limitIsRatio)
            {
                BoundedZlib.ThrowRatio(_limits, _reporter, produced, _compressedLength, _location);
            }

            _reporter.ThrowLimitExceeded(PptLimits.DecompressedBlobBytesId, _limits.MaxDecompressedBlobBytes, produced, _location);
        }
        catch (ResourceLimitExceededException exception)
        {
            _failure = exception;
            throw;
        }
    }

    private void Charge(int read)
    {
        try
        {
            _budget!.Charge(LimitIds.MaxTotalUncompressedBytes, read, _location);
        }
        catch (ResourceLimitExceededException exception)
        {
            _failure = exception;
            throw;
        }
    }
}
