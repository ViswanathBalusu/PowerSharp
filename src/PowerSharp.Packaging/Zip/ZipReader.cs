// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Threading;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// Opens the entries of a pre-scanned ZIP archive: the decompressed bytes, monitored and CRC-checked, and the raw compressed bytes
/// (FR-PKG-009 to FR-PKG-015, FR-PKG-061, FR-PKG-522, FR-PKG-527; spec 06 section 6.1 step 7).
/// </summary>
/// <remarks>
/// <para>
/// An entry stream is the stack
/// <c>Crc32VerifyingStream</c> over <see cref="DecompressionMonitorStream"/> over the decompressor over a <see cref="CountingStream"/> over a
/// bounded range of the source:
/// </para>
/// <list type="bullet">
/// <item><description>
/// The range is the data of the entry, from the data offset that the pre-scan computed from the local header, as long as the compressed size.
/// Nothing is sized by a value that the archive claims: sizes only bound reads, the decompressors read through fixed buffers, and the sizes
/// are never used to allocate.
/// </description></item>
/// <item><description>
/// Stored entries (method 0) are the range itself; Deflate entries (method 8) go through <see cref="DeflateStream"/> over the range, which is
/// the direct decoding that FR-PKG-012 keeps for archives that <see cref="ZipArchive"/> rejects, and which this reader uses for every
/// archive, because <see cref="ZipArchive"/> cannot read two entries of one source at the same time (FR-PKG-015, NFR-PKG-010) and would parse
/// the whole central directory again for each entry that it opens. Deflate64 entries (method 9), which <see cref="DeflateStream"/> cannot
/// decode, go through <see cref="ZipArchive"/> over a one-entry archive built around the range (<see cref="ZipSingleEntryArchiveStream"/>).
/// </description></item>
/// <item><description>
/// The monitor enforces <c>MaxEntryUncompressedBytes</c>, <c>MaxCompressionRatio</c> and <c>MaxTotalUncompressedBytes</c> on what is
/// produced (PS0511, with the entry named in the location). It is given no declared size: a declared size that lies is not a limit but a
/// mismatch, which the CRC stream above reports as PS0607 while the monitor still bounds what an entry may expand to.
/// </description></item>
/// <item><description>
/// The CRC stream computes the CRC-32 and counts the bytes, and at the end of the stream reports PS0606 and PS0607 (<see cref="CrcVerification"/>).
/// </description></item>
/// </list>
/// <para>
/// Every entry stream has a view of the source of its own with its own position, so entries can be read from several threads at once. Over a
/// single stream (the constructors that take a <see cref="Stream"/>) the views take turns reading it, one read at a time; over a factory
/// (the constructor that takes a <see cref="Func{TResult}"/>) every view is a stream of its own that the factory opens and the entry
/// stream disposes, so reads run in parallel; the factory is called from the thread that opens the entry and must be thread-safe. A source
/// stream must not be used by anything else while entry streams read from it. Streams are registered with the operation scope, so ending
/// the operation disposes the ones that are still open, and they stop at the cancellation, time and abort signals of the scope.
/// </para>
/// <para>
/// Only readable entries (<see cref="ZipEntryState.IsReadable"/>) can be opened; the diagnostics for the others were reported by
/// <see cref="ZipEntryValidity"/> when the verdicts were made. A failure of the compressed data is PS0610 (<see cref="CorruptDocumentException"/>).
/// </para>
/// </remarks>
internal sealed class ZipReader : IDisposable
{
    private const int VerifyBufferLength = 64 * 1024;

    private readonly Stream? _source;
    private readonly Lock? _gate;
    private readonly Func<Stream>? _openView;
    private readonly ZipDirectory _directory;
    private readonly ZipEntryValidity _validity;
    private readonly OperationScope _scope;
    private readonly CrcVerification _verification;
    private readonly int[] _verified;
    private int _disposed;

    /// <summary>
    /// Initializes a reader over a seekable source and makes the verdicts of <see cref="ZipEntryValidity"/> for the entries, which reports the
    /// entries that cannot be read.
    /// </summary>
    /// <param name="seekableSource">The seekable source that <paramref name="directory"/> was read from; it stays open when the reader is disposed.</param>
    /// <param name="directory">The central directory of the source.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation, registration of the entry streams.</param>
    /// <param name="verification">What to do with the CRC-32 of an entry that is read to its end.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought.</exception>
    public ZipReader(Stream seekableSource, ZipDirectory directory, OperationScope scope, CrcVerification verification = CrcVerification.Report)
        : this(seekableSource, directory, Evaluate(seekableSource, directory, scope), scope, verification)
    {
    }

    /// <summary>Initializes a reader over a seekable source with verdicts that were made already.</summary>
    /// <param name="seekableSource">The seekable source that <paramref name="directory"/> was read from; it stays open when the reader is disposed.</param>
    /// <param name="directory">The central directory of the source.</param>
    /// <param name="validity">The verdicts of <see cref="ZipEntryValidity.Evaluate"/> for <paramref name="directory"/>.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation, registration of the entry streams.</param>
    /// <param name="verification">What to do with the CRC-32 of an entry that is read to its end.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought, or <paramref name="validity"/> does not belong to <paramref name="directory"/>.</exception>
    public ZipReader(
        Stream seekableSource,
        ZipDirectory directory,
        ZipEntryValidity validity,
        OperationScope scope,
        CrcVerification verification = CrcVerification.Report)
        : this(directory, validity, scope, verification)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        if (!seekableSource.CanRead || !seekableSource.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(seekableSource));
        }

        _source = seekableSource;
        _gate = new Lock();
    }

    /// <summary>
    /// Initializes a reader whose entry streams read from sources of their own: <paramref name="openSource"/> is called for every entry
    /// stream and returns a new, readable and seekable stream over the whole archive (for example <c>PackageSource.OpenRead</c>), which the
    /// entry stream disposes.
    /// </summary>
    /// <param name="openSource">The factory of the views; called from any thread that opens an entry, so it must be thread-safe.</param>
    /// <param name="directory">The central directory of the archive.</param>
    /// <param name="validity">The verdicts of <see cref="ZipEntryValidity.Evaluate"/> for <paramref name="directory"/>.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation, registration of the entry streams.</param>
    /// <param name="verification">What to do with the CRC-32 of an entry that is read to its end.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="validity"/> does not belong to <paramref name="directory"/>.</exception>
    public ZipReader(
        Func<Stream> openSource,
        ZipDirectory directory,
        ZipEntryValidity validity,
        OperationScope scope,
        CrcVerification verification = CrcVerification.Report)
        : this(directory, validity, scope, verification)
    {
        ArgumentNullException.ThrowIfNull(openSource);
        _openView = openSource;
    }

    private ZipReader(ZipDirectory directory, ZipEntryValidity validity, OperationScope scope, CrcVerification verification)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(validity);
        ArgumentNullException.ThrowIfNull(scope);
        if (validity.Entries.Length != directory.Entries.Length)
        {
            throw new ArgumentException("The verdicts do not belong to the directory.", nameof(validity));
        }

        if (!Enum.IsDefined(verification))
        {
            throw new ArgumentOutOfRangeException(nameof(verification), verification, "The value is not a CRC verification mode.");
        }

        _directory = directory;
        _validity = validity;
        _scope = scope;
        _verification = verification;
        _verified = new int[directory.Entries.Length];
    }

    /// <summary>Gets the central directory of the archive.</summary>
    public ZipDirectory Directory => _directory;

    /// <summary>Gets the verdicts for the entries, in directory order.</summary>
    public ZipEntryValidity Validity => _validity;

    /// <summary>Gets what the reader does with the CRC-32 of an entry that is read to its end.</summary>
    public CrcVerification Verification => _verification;

    /// <summary>Gets whether a stream is the seekable source that this reader reads from (the constructors that take a stream).</summary>
    /// <param name="stream">The stream.</param>
    /// <returns><see langword="true"/> when the entries are read from <paramref name="stream"/> itself.</returns>
    public bool ReadsFrom(Stream stream)
    {
        return ReferenceEquals(_source, stream);
    }

    /// <summary>
    /// Opens the decompressed bytes of an entry (FR-PKG-009 to FR-PKG-013). The stream is lazy: nothing is read until the first read, it never
    /// holds more than the buffers of the decompressor, it is bounded by the limits of the operation, and it checks the CRC-32 and the size at its
    /// end. Dispose it when done.
    /// </summary>
    /// <param name="entry">An entry of the directory of this reader whose verdict is readable.</param>
    /// <returns>A forward-only stream of the uncompressed bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not an entry of the directory, or its verdict is not readable.</exception>
    /// <exception cref="ObjectDisposedException">The reader or the operation scope was disposed or has ended.</exception>
    /// <exception cref="CorruptDocumentException">The entry cannot be decompressed (PS0610) on opening; later failures surface on reads, and a CRC-32 mismatch (PS0606) with <see cref="CrcVerification.Strict"/> on the read that ends the stream.</exception>
    /// <exception cref="ResourceLimitExceededException">On a read: the entry expands beyond a limit (PS0511).</exception>
    /// <exception cref="OperationCanceledException">On a read: the operation was cancelled.</exception>
    public Stream OpenEntry(ZipEntryInfo entry)
    {
        return OpenEntry(entry, _verification, _scope);
    }

    /// <summary>
    /// Opens the decompressed bytes of an entry in an operation of their own: the limits, the diagnostics, the totals and the cancellation of the stream are those of <paramref name="scope"/>. A worker that reads ahead
    /// (<see cref="Xml.XmlPartReadAhead"/>) reads so, because nothing that it finds may be seen before the operation comes to the entry.
    /// </summary>
    /// <param name="entry">An entry of the directory of this reader whose verdict is readable.</param>
    /// <param name="scope">The operation of the stream.</param>
    /// <returns>A forward-only stream of the uncompressed bytes.</returns>
    /// <inheritdoc cref="OpenEntry(ZipEntryInfo)" path="/exception"/>
    public Stream OpenEntry(ZipEntryInfo entry, OperationScope scope)
    {
        return OpenEntry(entry, _verification, scope);
    }

    private Crc32VerifyingStream OpenEntry(ZipEntryInfo entry, CrcVerification verification, OperationScope scope)
    {
        ZipEntryState state = Require(entry);
        var location = new DiagnosticLocation(PartName: MessageText.Sanitize(entry.Name), ByteOffset: state.DataOffset);
        ZipRangeStream range = OpenRange(state.DataOffset, entry.CompressedSize, scope);
        CountingStream counting;
        Stream decompressed;
        try
        {
            counting = new CountingStream(range);
            decompressed = CreateDecompressor(entry, counting, location, scope);
        }
        catch
        {
            range.Dispose();
            throw;
        }

        int index = entry.Index;
        var monitor = new DecompressionMonitorStream(decompressed, counting, scope.Budget, declaredSize: null, location);
        var stream = new Crc32VerifyingStream(
            monitor,
            entry.Crc32,
            entry.UncompressedSize,
            verification,
            scope.Diagnostics,
            location,
            scope.CreateCheckpoint(1),
            onVerified: () => Volatile.Write(ref _verified[index], 1),
            onDisposed: finished => scope.Unregister(finished));
        return scope.Register(stream);
    }

    /// <summary>
    /// Opens the compressed bytes of an entry with the method, the CRC-32 and the sizes, for a verbatim copy into another archive (FR-PKG-014).
    /// Nothing is decompressed or checked.
    /// </summary>
    /// <param name="entry">An entry of the directory of this reader whose verdict is readable.</param>
    /// <returns>The raw entry; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not an entry of the directory, or its verdict is not readable.</exception>
    /// <exception cref="ObjectDisposedException">The reader or the operation scope was disposed or has ended.</exception>
    public RawZipEntry OpenRawEntry(ZipEntryInfo entry)
    {
        ZipEntryState state = Require(entry);
        ZipRangeStream range = OpenRange(state.DataOffset, entry.CompressedSize, _scope);
        bool verified = Volatile.Read(ref _verified[entry.Index]) != 0;
        var raw = new RawZipEntry(
            entry.Name,
            entry.Method,
            entry.Crc32,
            entry.CompressedSize,
            entry.UncompressedSize,
            verified,
            range,
            verifyCrc: () => VerifyCrc(entry),
            onDisposed: finished => _scope.Unregister(finished));
        return _scope.Register(raw);
    }

    /// <summary>
    /// Reads an entry to its end with a strict CRC-32 check, which is the verification that a raw copy needs once (FR-PKG-061). The read goes
    /// through the whole stack of <see cref="OpenEntry(ZipEntryInfo)"/>, so the limits apply to it, and a success marks the entry as verified
    /// for later raw entries.
    /// </summary>
    private void VerifyCrc(ZipEntryInfo entry)
    {
        using Crc32VerifyingStream stream = OpenEntry(entry, CrcVerification.Strict, _scope);
        using RentedBuffer<byte> buffer = _scope.Buffers.Rent<byte>(VerifyBufferLength);
        while (stream.Read(buffer.Span) > 0)
        {
        }
    }

    /// <summary>Ends the reader: later opens fail. Entry streams that are open stay valid; the source stays open.</summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _disposed, 1);
    }

    private static ZipEntryValidity Evaluate(Stream source, ZipDirectory directory, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ZipEntryValidity.Evaluate(source, scope, directory);
    }

    private ZipEntryState Require(ZipEntryInfo entry)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ObjectDisposedException.ThrowIf(_scope.IsClosed, _scope);
        ArgumentNullException.ThrowIfNull(entry);
        ImmutableArray<ZipEntryInfo> entries = _directory.Entries;
        if ((uint)entry.Index >= (uint)entries.Length || (!ReferenceEquals(entries[entry.Index], entry) && entries[entry.Index] != entry))
        {
            throw new ArgumentException("The entry does not belong to the directory of this reader.", nameof(entry));
        }

        ZipEntryState state = _validity.Entries[entry.Index];
        if (!state.IsReadable)
        {
            throw new ArgumentException("The entry cannot be read (" + state.Disposition + ").", nameof(entry));
        }

        return state;
    }

    private ZipRangeStream OpenRange(long start, long length, OperationScope scope)
    {
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        if (_openView is null)
        {
            return new ZipRangeStream(_source!, _gate, ownsSource: false, start, length, scope.Diagnostics, checkpoint);
        }

        Stream view = _openView() ?? throw new InvalidOperationException("The source factory returned no stream.");
        if (!view.CanRead || !view.CanSeek)
        {
            view.Dispose();
            throw new InvalidOperationException("The source factory must return readable and seekable streams.");
        }

        return new ZipRangeStream(view, gate: null, ownsSource: true, start, length, scope.Diagnostics, checkpoint);
    }

    /// <summary>Makes the decompressor of an entry over its counted compressed bytes; the result owns <paramref name="compressed"/>.</summary>
    private static Stream CreateDecompressor(ZipEntryInfo entry, CountingStream compressed, DiagnosticLocation location, OperationScope scope)
    {
        // An entry without compressed bytes has no data to decompress, whatever its method says: its end is the end of the range.
        if (entry.Method == 0 || entry.CompressedSize == 0)
        {
            return compressed;
        }

        if (entry.Method == 8)
        {
            return RawDeflateEntryStream.OverDeflate(compressed, scope.Diagnostics, location);
        }

        return OpenDeflate64(entry, compressed, location, scope);
    }

    // Deflate64 is decoded by ZipArchive only. The archive is made around this one entry, so its index is 0.
    private static RawDeflateEntryStream OpenDeflate64(ZipEntryInfo entry, CountingStream compressed, DiagnosticLocation location, OperationScope scope)
    {
        var archiveStream = ZipSingleEntryArchiveStream.Create(entry, compressed);
        ZipArchive? archive = null;
        try
        {
            archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: false);
            archiveStream.Arm();
            if (archive.Entries.Count != 1)
            {
                throw new InvalidDataException("The single-entry archive has no entry.");
            }

            Stream data = archive.Entries[0].Open();
            return new RawDeflateEntryStream(data, archive, scope.Diagnostics, location);
        }
        catch (InvalidDataException exception)
        {
            archive?.Dispose();
            archiveStream.Dispose();
            ThrowCorrupt(exception, location, scope);
            throw;
        }
        catch
        {
            archive?.Dispose();
            archiveStream.Dispose();
            throw;
        }
    }

    [DoesNotReturn]
    private static void ThrowCorrupt(InvalidDataException inner, DiagnosticLocation location, OperationScope scope)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.CorruptZipStructure;
        var exception = new CorruptDocumentException(descriptor.Code, "The compressed data of a ZIP entry cannot be opened.", location, inner);
        scope.Diagnostics.ReportAndThrow(descriptor, exception, location);
    }
}
