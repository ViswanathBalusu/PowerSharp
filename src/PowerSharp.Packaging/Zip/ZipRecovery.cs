// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// Why a recovery scan stopped (spec 06 section 6.4 step 5): the scan ends at the first place where it cannot go on, and says which place that is.
/// </summary>
internal enum ZipRecoveryStop
{
    /// <summary>The last entry ended exactly at the end of the source: an archive that was written without its central directory.</summary>
    EndOfSource,

    /// <summary>The next record is a central directory header, an end record, a Zip64 record or another record that follows the entries: every entry was seen.</summary>
    CentralDirectory,

    /// <summary>The bytes where a local header should start are not a local header, or are fewer than a signature: damage, padding or a foreign structure.</summary>
    UnrecognizedData,

    /// <summary>The source ends inside an entry (its local header, its data or its Deflate stream): the entry is not part of the result (PS0616, reported by the recovery policy).</summary>
    Truncated,

    /// <summary>The data of an entry cannot be delimited (FR-PKG-081): stored or Deflate64 data with a data descriptor, an encrypted entry with a descriptor, or a Deflate stream that is corrupt.</summary>
    Undelimitable,

    /// <summary>The next entry would exceed <c>MaxPackageEntries</c> and the action of the limit is to clamp (PS0510): the scan keeps the entries it has.</summary>
    EntryLimit,
}

/// <summary>
/// The outcome of <see cref="ZipRecovery.Scan"/>.
/// </summary>
/// <param name="Directory">The directory rebuilt from the local headers: one entry per accepted local header, in the order of the archive.</param>
/// <param name="Stop">Why the scan stopped.</param>
/// <param name="StopOffset">
/// The absolute offset where the scan stopped: the end of the last accepted entry, which is where the next local header, the central directory or
/// the damage starts. For <see cref="ZipRecoveryStop.Truncated"/> and <see cref="ZipRecoveryStop.Undelimitable"/> it is the offset of the local
/// header of the entry that was not accepted.
/// </param>
internal sealed record ZipRecoveryResult(ZipDirectory Directory, ZipRecoveryStop Stop, long StopOffset);

/// <summary>
/// Rebuilds the entry list of a ZIP archive from its local file headers when the central directory is missing, cut off or inconsistent
/// (FR-PKG-080, FR-PKG-081; spec 06 section 6.4; PKWARE APPNOTE 4.3.6 and 4.3.7).
/// </summary>
/// <remarks>
/// <para>
/// The scan starts at the first local header (offset 0, or, when the source starts with other bytes such as a stub, the first place that holds a
/// local header signature followed by a header that fits in the source) and then walks entry by entry: the next header is expected exactly where
/// the previous entry's data and descriptor end. The data of an entry is delimited in one of three ways:
/// </para>
/// <list type="number">
/// <item><description>by the compressed size of the local header when general-purpose bit 3 is clear and the data fits in the source;</description></item>
/// <item><description>by decompressing a Deflate stream (method 8) to its end, when bit 3 is set or the size does not fit; the end is exact, because the stream is decoded a second time with the input handed over one byte at a time from the last place where the decoder had to ask for more, so that the decoder cannot read ahead of the end (<see cref="DeflateStream"/> reports no consumed count);</description></item>
/// <item><description>not at all: stored data and Deflate64 data with bit 3 cannot be delimited, and the scan stops there (FR-PKG-081). Deflate64 is delimited by size only, because the runtime decodes it through <c>ZipArchive</c> and a stream without a known size cannot be given to it.</description></item>
/// </list>
/// <para>
/// A data descriptor after an entry that was delimited by decompression is recognized by <see cref="ZipLocalHeaders.MeasureDescriptor"/> against the
/// CRC-32 and the sizes that the decompression produced, which the recovered entry carries (the values of a descriptor that disagree with the data
/// are not used: the entry describes the data that is there). The entries that are delimited by size carry the CRC-32 and the uncompressed size of
/// their local header, so that the reader compares them with the data as it does for any archive.
/// </para>
/// <para>
/// Names that cannot map to a part, duplicate names, encrypted entries and unsupported methods do not end the scan: they are delimitable, so they
/// are kept in the directory and judged by <see cref="ZipEntryValidity"/> with the diagnostics that it reports for any archive (PS0613, PS0612,
/// PS0604, PS0603). The synthesized end records place the central directory where the scan stopped, so that the validity stage treats everything the
/// scan accepted as lying before it.
/// </para>
/// <para>
/// Every limit that applies to reading applies here (FR-PKG-081): <c>MaxInputBytes</c> before the first read, <c>MaxPackageEntries</c> before an
/// entry is added, <c>MaxEntryUncompressedBytes</c>, <c>MaxCompressionRatio</c> and <c>MaxTotalUncompressedBytes</c> on what the decompression
/// produces (through <see cref="DecompressionMonitorStream"/>, PS0511), and cancellation, time and abort at every entry and at every block of
/// decompressed bytes. The bytes that the scan unpacks are charged to <c>MaxTotalUncompressedBytes</c> while it runs and released when it ends, so that
/// reading the recovered entries afterwards, which charges the same bytes again, is not counted twice. Memory is bounded by three pooled buffers
/// (about 205 KiB) and the list of entries; no length of a header decides an allocation.
/// </para>
/// <para>
/// The scan reports PS0615 once, when it has rebuilt the list. It does not report a truncated final entry (PS0616) and does not compare headers
/// with a central directory (PS0617); those belong to the recovery policy that uses <see cref="ZipRecoveryResult.Stop"/>.
/// </para>
/// </remarks>
internal static partial class ZipRecovery
{
    // The fixed part of a local header and its longest name and extra field (each is 16 bits).
    private const int HeaderBufferLength = ZipSignatures.LocalFileHeaderLength + (2 * ushort.MaxValue);
    private const int ScratchLength = 64 * 1024;
    private const int BlockLength = 8 * 1024;
    private const int SignatureLength = 4;
    private const int NeedsEightBytes = 8;

    // Records that follow the last entry of an archive and are not local headers (APPNOTE 4.3.11 and 4.3.13).
    private const uint ArchiveExtraData = 0x08064B50;
    private const uint DigitalSignature = 0x05054B50;

    private static ReadOnlySpan<byte> LocalHeaderSignatureBytes => [0x50, 0x4B, 0x03, 0x04];

    /// <summary>
    /// Scans the local headers of an archive and rebuilds its directory.
    /// </summary>
    /// <param name="source">The seekable source. Its position is changed.</param>
    /// <param name="scope">The operation scope: diagnostics, limits, cancellation and the buffer pool.</param>
    /// <returns>The rebuilt directory and the reason why the scan stopped. The directory has no entries when the source has no usable local header.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not seekable.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511): the source is larger than <c>MaxInputBytes</c>, the archive has more entries than <c>MaxPackageEntries</c> (fail action), or an entry unpacks beyond a limit of decompression.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static ZipRecoveryResult Scan(Stream source, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        if (!source.CanSeek || !source.CanRead)
        {
            throw new ArgumentException("The source of a ZIP archive must be readable and seekable.", nameof(source));
        }

        long length = source.Length;
        ZipLimitChecks.CheckInputLength(scope, length);

        using RentedBuffer<byte> header = scope.Budget.Buffers.Rent<byte>(HeaderBufferLength);
        using RentedBuffer<byte> scratch = scope.Budget.Buffers.Rent<byte>(ScratchLength);
        using RentedBuffer<byte> block = scope.Budget.Buffers.Rent<byte>(BlockLength);
        var scanner = new Scanner(source, scope, length, header, scratch, block);
        try
        {
            return scanner.Run();
        }
        finally
        {
            scanner.ReleaseCharges();
        }
    }

    private enum Boundary
    {
        EndOfSource,
        LocalHeader,
        AfterEntries,
        Other,
    }

    private enum Delimiting
    {
        Delimited,
        Truncated,
        Undelimitable,
    }

    /// <summary>The state of one scan.</summary>
    private sealed class Scanner
    {
        private readonly Stream _source;
        private readonly OperationScope _scope;
        private readonly long _length;
        private readonly RentedBuffer<byte> _header;
        private readonly RentedBuffer<byte> _scratch;
        private readonly RentedBuffer<byte> _block;
        private readonly List<ZipEntryInfo> _entries = [];
        private CancellationCheckpoint _checkpoint;
        private long _charged;

        public Scanner(
            Stream source,
            OperationScope scope,
            long length,
            RentedBuffer<byte> header,
            RentedBuffer<byte> scratch,
            RentedBuffer<byte> block)
        {
            _source = source;
            _scope = scope;
            _length = length;
            _header = header;
            _scratch = scratch;
            _block = block;
            _checkpoint = scope.Budget.CreateCheckpoint();
        }

        /// <summary>Gives back the bytes that the scan charged to <c>MaxTotalUncompressedBytes</c>.</summary>
        public void ReleaseCharges()
        {
            if (_charged > 0)
            {
                _scope.Budget.Release(LimitIds.MaxTotalUncompressedBytes, _charged);
                _charged = 0;
            }
        }

        public ZipRecoveryResult Run()
        {
            long position = 0;
            ZipRecoveryStop stop;
            Boundary first = Classify(0);
            if (first == Boundary.LocalHeader)
            {
                stop = Walk(ref position);
            }
            else if (first == Boundary.Other && FindFirstHeader() is { } found)
            {
                position = found;
                stop = Walk(ref position);
            }
            else
            {
                stop = first switch
                {
                    Boundary.EndOfSource => ZipRecoveryStop.EndOfSource,
                    Boundary.AfterEntries => ZipRecoveryStop.CentralDirectory,
                    _ => ZipRecoveryStop.UnrecognizedData,
                };
            }

            return Finish(stop, position);
        }

        // The entries are accepted one by one; the stop reason and the place where the walk ended come out.
        private ZipRecoveryStop Walk(ref long position)
        {
            while (true)
            {
                _checkpoint.Tick();
                switch (Classify(position))
                {
                    case Boundary.EndOfSource:
                        return ZipRecoveryStop.EndOfSource;
                    case Boundary.AfterEntries:
                        return ZipRecoveryStop.CentralDirectory;
                    case Boundary.Other:
                        return ZipRecoveryStop.UnrecognizedData;
                }

                ZipRecoveryStop? stop = TryAccept(position, out long next);
                if (stop is { } reason)
                {
                    return reason;
                }

                position = next;
            }
        }

        private ZipRecoveryResult Finish(ZipRecoveryStop stop, long position)
        {
            // The synthesized end records say that the central directory starts where the scan stopped: everything accepted lies before it.
            var endRecords = new ZipEndRecords(position, null, position, 0, _entries.Count, 0);
            var directory = new ZipDirectory(endRecords, ImmutableCollectionsMarshal.AsImmutableArray(_entries.ToArray()));
            _scope.Diagnostics.Report(DiagnosticDescriptors.ZipRecovered, new DiagnosticLocation(ByteOffset: position));
            return new ZipRecoveryResult(directory, stop, position);
        }

        private Boundary Classify(long position)
        {
            if (position >= _length)
            {
                return Boundary.EndOfSource;
            }

            Span<byte> bytes = stackalloc byte[SignatureLength];
            if (ZipLocalHeaders.ReadAt(_source, position, bytes) < SignatureLength)
            {
                return Boundary.Other;
            }

            uint signature = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            return signature switch
            {
                ZipSignatures.LocalFileHeader => Boundary.LocalHeader,
                ZipSignatures.CentralDirectoryHeader
                    or ZipSignatures.EndOfCentralDirectory
                    or ZipSignatures.Zip64EndOfCentralDirectory
                    or ZipSignatures.Zip64EndOfCentralDirectoryLocator
                    or ArchiveExtraData
                    or DigitalSignature => Boundary.AfterEntries,
                _ => Boundary.Other,
            };
        }

        // The source does not start with a header: look for the first local header signature whose header fits in the source.
        private long? FindFirstHeader()
        {
            long start = 1;
            Span<byte> blockBytes = _scratch.Span;
            while (start < _length)
            {
                _checkpoint.Tick();
                int read = ZipLocalHeaders.ReadAt(_source, start, blockBytes);
                if (read < SignatureLength)
                {
                    return null;
                }

                int index = blockBytes[..read].IndexOf(LocalHeaderSignatureBytes);
                if (index >= 0)
                {
                    long candidate = start + index;
                    if (ZipLocalHeaders.Read(_source, candidate, out ZipLocalHeader header) == ZipLocalHeaderStatus.Valid
                        && candidate + header.Length <= _length)
                    {
                        return candidate;
                    }

                    start = candidate + 1;
                    continue;
                }

                // A signature that straddles two blocks starts in the last three bytes of this one.
                start += read - (SignatureLength - 1);
            }

            return null;
        }

        // Reads the local header at a position, delimits the data and adds the entry. Returns null when the entry was accepted and
        // the position of the next boundary, or the reason why the scan stops here.
        private ZipRecoveryStop? TryAccept(long position, out long next)
        {
            next = position;
            if (ZipLocalHeaders.Read(_source, position, out ZipLocalHeader header) != ZipLocalHeaderStatus.Valid)
            {
                return ZipRecoveryStop.Truncated;
            }

            long dataOffset = position + header.Length;
            if (dataOffset > _length)
            {
                return ZipRecoveryStop.Truncated;
            }

            // FR-PKG-081: the entry limit is judged before the entry exists.
            long allowed = ZipLimitChecks.CheckEntryCount(_scope, _entries.Count + 1L, position);
            if (allowed <= _entries.Count)
            {
                return ZipRecoveryStop.EntryLimit;
            }

            Span<byte> bytes = _header.Span[..header.Length];
            _ = ZipLocalHeaders.ReadAt(_source, position, bytes);
            ushort dosTime = BinaryPrimitives.ReadUInt16LittleEndian(bytes[10..]);
            ushort dosDate = BinaryPrimitives.ReadUInt16LittleEndian(bytes[12..]);
            uint crc32 = BinaryPrimitives.ReadUInt32LittleEndian(bytes[14..]);
            uint compressed32 = BinaryPrimitives.ReadUInt32LittleEndian(bytes[18..]);
            uint uncompressed32 = BinaryPrimitives.ReadUInt32LittleEndian(bytes[22..]);
            ReadOnlySpan<byte> nameBytes = bytes.Slice(ZipSignatures.LocalFileHeaderLength, header.NameLength);
            ReadOnlySpan<byte> extra = bytes[(ZipSignatures.LocalFileHeaderLength + header.NameLength)..];

            long compressedSize = compressed32;
            long uncompressedSize = uncompressed32;
            bool usesZip64 = ReadZip64Sizes(extra, compressed32, uncompressed32, ref compressedSize, ref uncompressedSize);

            string name = ZipNameDecoder.Decode(nameBytes, header.Flags, extra, out ZipNameSource nameSource);
            if (nameSource == ZipNameSource.Cp437)
            {
                // PS0602 names the item; the name is document text, so it is sanitized and bounded for the diagnostic.
                _scope.Diagnostics.Report(
                    DiagnosticDescriptors.NonUtf8EntryName,
                    new DiagnosticLocation(PartName: MessageText.Sanitize(name), ByteOffset: position));
            }

            bool hasDescriptor = header.HasDataDescriptor;
            long available = _length - dataOffset;
            long dataEnd;
            Delimiting delimiting;
            if (!hasDescriptor && compressedSize <= available)
            {
                // By size: the header's own CRC-32 and sizes stay what the reader compares the data with.
                dataEnd = dataOffset + compressedSize;
                delimiting = Delimiting.Delimited;
            }
            else if (header.Method == 8 && !header.IsEncrypted)
            {
                delimiting = Inflate(name, dataOffset, out dataEnd, out uint computedCrc, out long produced);
                if (delimiting == Delimiting.Delimited)
                {
                    compressedSize = dataEnd - dataOffset;
                    if (hasDescriptor)
                    {
                        crc32 = computedCrc;
                        uncompressedSize = produced;
                    }
                }
            }
            else
            {
                // Stored or Deflate64 data with a descriptor cannot be told from what follows; a size beyond the source is a cut-off entry.
                dataEnd = dataOffset;
                delimiting = hasDescriptor ? Delimiting.Undelimitable : Delimiting.Truncated;
            }

            if (delimiting != Delimiting.Delimited)
            {
                return delimiting == Delimiting.Truncated ? ZipRecoveryStop.Truncated : ZipRecoveryStop.Undelimitable;
            }

            var entry = new ZipEntryInfo(
                _entries.Count,
                name,
                nameSource,
                position,
                0,
                header.VersionNeeded,
                header.Flags,
                header.Method,
                dosTime,
                dosDate,
                crc32,
                compressedSize,
                uncompressedSize,
                position,
                0,
                0,
                usesZip64);
            int descriptorLength = hasDescriptor ? ZipLocalHeaders.MeasureDescriptor(_source, dataEnd, _length, entry) : 0;
            _entries.Add(entry);
            next = dataEnd + descriptorLength;
            return null;
        }

        // The local Zip64 field holds the sizes whose 32-bit field is the marker, uncompressed first (APPNOTE 4.5.3). A marker without a usable
        // field is a genuine value, as in the central directory.
        private static bool ReadZip64Sizes(ReadOnlySpan<byte> extra, uint compressed32, uint uncompressed32, ref long compressed, ref long uncompressed)
        {
            bool needUncompressed = uncompressed32 == ZipSignatures.Marker32;
            bool needCompressed = compressed32 == ZipSignatures.Marker32;
            if (!(needUncompressed || needCompressed)
                || !ZipExtraFields.TryFind(extra, ZipSignatures.Zip64ExtraFieldId, out ReadOnlySpan<byte> zip64)
                || zip64.Length < ((needUncompressed ? 1 : 0) + (needCompressed ? 1 : 0)) * NeedsEightBytes)
            {
                return false;
            }

            int position = 0;
            if (needUncompressed)
            {
                uncompressed = ClampToLong(BinaryPrimitives.ReadUInt64LittleEndian(zip64[position..]));
                position += NeedsEightBytes;
            }

            if (needCompressed)
            {
                compressed = ClampToLong(BinaryPrimitives.ReadUInt64LittleEndian(zip64[position..]));
            }

            return true;
        }

        // A size that no source can hold is kept as the largest size, which does not fit any source and is judged like one that is too large.
        private static long ClampToLong(ulong value)
        {
            return value > long.MaxValue ? long.MaxValue : (long)value;
        }

        // Decompresses the Deflate stream at an offset to its end under the limits of the operation (the CRC-32 and the size of what it
        // produced come out), then finds where it ends exactly.
        private Delimiting Inflate(string name, long dataOffset, out long dataEnd, out uint crc32, out long produced)
        {
            dataEnd = dataOffset;
            crc32 = 0;
            produced = 0;
            var location = new DiagnosticLocation(PartName: MessageText.Sanitize(name), ByteOffset: dataOffset);
            CancellationCheckpoint reads = _scope.CreateCheckpoint(1);
            Span<byte> output = _scratch.Span;

            // First pass: large reads, monitored. The decoder reads ahead of the end of its stream, so this pass gives the correct output, CRC-32
            // and size, and the place where the last read of input started: the stream ends after that place.
            using var first = new Feeder(_source, dataOffset, _length, long.MaxValue, _block.Array, _block.Length);
            long lastReadStart;
            uint register = ZipChecksum.Start;
            using (var counting = new CountingStream(first, leaveOpen: true))
            using (var deflate = new DeflateStream(counting, CompressionMode.Decompress, leaveOpen: true))
            using (var monitor = new DecompressionMonitorStream(deflate, counting, _scope.Budget, declaredSize: null, location, leaveOpen: true))
            {
                try
                {
                    int read;
                    while ((read = monitor.Read(output)) > 0)
                    {
                        register = ZipChecksum.Update(register, output[..read]);
                        reads.Tick();
                    }
                }
                catch (InvalidDataException)
                {
                    return first.HitEnd ? Delimiting.Truncated : Delimiting.Undelimitable;
                }
                finally
                {
                    // What the monitor charged to the total is released when the scan ends.
                    _charged += monitor.BytesProduced;
                }

                produced = monitor.BytesProduced;
            }

            if (first.HitEnd)
            {
                // The decoder asked for input past the end of the source before its stream ended.
                return Delimiting.Truncated;
            }

            lastReadStart = first.LastReadStart;

            // Second pass: the same bytes are handed over in large reads up to the place where the decoder needed more input, and then one byte
            // at a time, so that the decoder consumes exactly the bytes of its stream and the feeder's offset is the end of the data.
            using var second = new Feeder(_source, dataOffset, _length, lastReadStart, _block.Array, _block.Length);
            using var again = new DeflateStream(second, CompressionMode.Decompress, leaveOpen: true);
            long repeated = 0;
            try
            {
                int read;
                while ((read = again.Read(output)) > 0)
                {
                    repeated += read;
                    if (repeated > produced)
                    {
                        return Delimiting.Undelimitable;
                    }

                    reads.Tick();
                }
            }
            catch (InvalidDataException)
            {
                return Delimiting.Undelimitable;
            }

            if (second.HitEnd || repeated != produced)
            {
                return Delimiting.Undelimitable;
            }

            dataEnd = second.Offset;
            crc32 = ZipChecksum.Finish(register);
            return Delimiting.Delimited;
        }
    }

    /// <summary>
    /// The compressed input of the decoder: reads of any size up to a place, and single bytes from there on. It remembers where the last read
    /// started and whether a read found the source at its end.
    /// </summary>
    private sealed class Feeder : Stream
    {
        private readonly Stream _source;
        private readonly long _length;
        private readonly long _bulkLimit;
        private readonly byte[] _block;
        private readonly int _blockCapacity;
        private long _blockStart = -1;
        private int _blockCount;

        public Feeder(Stream source, long start, long length, long bulkLimit, byte[] block, int blockCapacity)
        {
            _source = source;
            Offset = start;
            LastReadStart = start;
            _length = length;
            _bulkLimit = bulkLimit;
            _block = block;
            _blockCapacity = blockCapacity;
        }

        /// <summary>Gets the offset of the next byte that is handed over: the end of the bytes that were consumed.</summary>
        public long Offset { get; private set; }

        /// <summary>Gets the offset where the last read that returned bytes started.</summary>
        public long LastReadStart { get; private set; }

        /// <summary>Gets a value indicating whether a read found no more bytes in the source.</summary>
        public bool HitEnd { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException("The stream has no length.");

        public override long Position
        {
            get => throw new NotSupportedException("The stream is not seekable.");
            set => throw new NotSupportedException("The stream is not seekable.");
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            long available = _length - Offset;
            if (available <= 0)
            {
                HitEnd = true;
                return 0;
            }

            if (Offset >= _bulkLimit)
            {
                return ReadOne(buffer, available);
            }

            int count = (int)Math.Min(Math.Min(buffer.Length, available), _bulkLimit - Offset);
            _source.Seek(Offset, SeekOrigin.Begin);
            int read = _source.Read(buffer[..count]);
            if (read <= 0)
            {
                HitEnd = true;
                return 0;
            }

            LastReadStart = Offset;
            Offset += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException("The stream is not seekable.");
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException("The stream is read-only.");
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException("The stream is read-only.");
        }

        private int ReadOne(Span<byte> buffer, long available)
        {
            if (Offset < _blockStart || Offset >= _blockStart + _blockCount)
            {
                _source.Seek(Offset, SeekOrigin.Begin);
                int read = _source.Read(_block, 0, (int)Math.Min(_blockCapacity, available));
                if (read <= 0)
                {
                    HitEnd = true;
                    return 0;
                }

                _blockStart = Offset;
                _blockCount = read;
            }

            buffer[0] = _block[(int)(Offset - _blockStart)];
            LastReadStart = Offset;
            Offset++;
            return 1;
        }
    }
}
