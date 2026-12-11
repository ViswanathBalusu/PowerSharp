// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The central directory of a ZIP archive, parsed by the pre-scan: one <see cref="ZipEntryInfo"/> per central directory file header, in
/// directory order (FR-PKG-003, FR-PKG-004, FR-PKG-016, FR-PKG-017, FR-PKG-031; spec 06 section 6.1 step 3; PKWARE APPNOTE 4.3.12 and 4.5.3).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Read(Stream, OperationScope, ZipEndRecords)"/> checks <c>MaxPackageEntries</c> against the entry count of the end records before
/// it allocates anything per entry, and then reads the directory once, forward, through one pooled buffer of about 128 KiB: the work is
/// proportional to the directory size, and no value that a header claims decides how much memory is used (FR-PKG-031, FR-PKG-038). The entry count
/// has already been checked against the directory size by <see cref="ZipEndRecords"/>, so the table of entries cannot be larger than the
/// directory that was read from.
/// </para>
/// <para>
/// A header is rejected as corrupt (PS0610) when its signature is wrong, when it does not fit in the directory, or when a 32-bit field holds the
/// Zip64 marker and the Zip64 extra field that is present is too short for the fields the markers announce. A marker without any Zip64 field is a
/// genuine value of 0xFFFFFFFF. Only the fields whose 32-bit field holds the marker are read from the Zip64 field, in the order of APPNOTE 4.5.3
/// (uncompressed size, compressed size, offset, disk number), so a field with a subset of the values is read correctly. An entry that starts on a
/// disk other than 0 is a split archive (PS0605, FR-PKG-008). Directory bytes after the last announced header (a digital signature record, an
/// archive extra data record or padding) are not looked at.
/// </para>
/// <para>
/// What the directory claims about the local data (offsets and sizes against the source, overlap, encryption, the method) is judged by the
/// next stage (T06.01.03); this stage keeps the values as they are written, after the Zip64 values are applied.
/// </para>
/// </remarks>
internal sealed class ZipDirectory
{
    // A header's name and extra field are read together; each is at most 65,535 bytes.
    private const int ReadBufferLength = (2 * ushort.MaxValue) + 2;
    private const int NeedsEightBytes = 8;
    private const int DiskStartBytes = 4;

    private ZipDirectory(ZipEndRecords endRecords, ImmutableArray<ZipEntryInfo> entries)
    {
        EndRecords = endRecords;
        Entries = entries;
    }

    /// <summary>Gets the end records that located the directory.</summary>
    public ZipEndRecords EndRecords { get; }

    /// <summary>Gets the entries, in central directory order; <see cref="ZipEntryInfo.Index"/> is the position in this list.</summary>
    public ImmutableArray<ZipEntryInfo> Entries { get; }

    /// <summary>
    /// Finds the end records of an archive and parses its central directory.
    /// </summary>
    /// <param name="source">The seekable source. Its position is changed.</param>
    /// <param name="scope">The operation scope: diagnostics, limits, cancellation and the buffer pool.</param>
    /// <returns>The directory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not seekable.</exception>
    /// <exception cref="ResourceLimitExceededException">The source is larger than <c>MaxInputBytes</c> or the archive has more entries than <c>MaxPackageEntries</c>.</exception>
    /// <exception cref="UnsupportedFormatException">The archive or one of its entries is on a disk other than 0 (PS0605).</exception>
    /// <exception cref="CorruptDocumentException">An end record or a central directory header is inconsistent (PS0610).</exception>
    public static ZipDirectory Read(Stream source, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        var endRecords = ZipEndRecords.Read(source, scope);
        return Read(source, scope, endRecords);
    }

    /// <summary>
    /// Parses the central directory that already located end records describe.
    /// </summary>
    /// <param name="source">The seekable source that <paramref name="endRecords"/> were read from. Its position is changed.</param>
    /// <param name="scope">The operation scope: diagnostics, limits, cancellation and the buffer pool.</param>
    /// <param name="endRecords">The validated end records of <paramref name="source"/>.</param>
    /// <returns>The directory.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The archive has more entries than <c>MaxPackageEntries</c>, after PS0511 was reported.</exception>
    /// <exception cref="UnsupportedFormatException">An entry is on a disk other than 0 (PS0605).</exception>
    /// <exception cref="CorruptDocumentException">A central directory header is inconsistent (PS0610).</exception>
    public static ZipDirectory Read(Stream source, OperationScope scope, ZipEndRecords endRecords)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(endRecords);

        // FR-PKG-031: the entry limit is checked before any per-entry structure exists.
        long count = endRecords.EntryCount;
        var countLocation = new DiagnosticLocation(ByteOffset: endRecords.CentralDirectoryOffset);
        if (scope.Budget.Check(LimitIds.MaxPackageEntries, count, countLocation) == LimitDecision.Clamp)
        {
            count = scope.Limits.MaxPackageEntries;
        }

        long directoryEnd = endRecords.CentralDirectoryOffset + endRecords.CentralDirectorySize;
        var entries = new ZipEntryInfo[count];
        using RentedBuffer<byte> rented = scope.Budget.Buffers.Rent<byte>(ReadBufferLength);
        var reader = new DirectoryReader(source, rented.Array, rented.Length, endRecords.CentralDirectoryOffset, directoryEnd);
        CancellationCheckpoint checkpoint = scope.Budget.CreateCheckpoint();

        for (int i = 0; i < entries.Length; i++)
        {
            checkpoint.Tick();
            entries[i] = ReadEntry(scope, reader, i, directoryEnd);
        }

        return new ZipDirectory(endRecords, ImmutableCollectionsMarshal.AsImmutableArray(entries));
    }

    private static ZipEntryInfo ReadEntry(OperationScope scope, DirectoryReader reader, int index, long directoryEnd)
    {
        long headerOffset = reader.Position;
        if (directoryEnd - headerOffset < ZipSignatures.CentralDirectoryHeaderLength)
        {
            ThrowCorrupt(scope, "The central directory ends inside a file header.", headerOffset);
        }

        ReadOnlySpan<byte> fixedPart = reader.Take(ZipSignatures.CentralDirectoryHeaderLength);
        if (fixedPart.IsEmpty)
        {
            ThrowCorrupt(scope, "The source ends inside the central directory.", headerOffset);
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(fixedPart) != ZipSignatures.CentralDirectoryHeader)
        {
            ThrowCorrupt(scope, "A central directory file header has a wrong signature.", headerOffset);
        }

        ushort versionMadeBy = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[4..]);
        ushort versionNeeded = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[6..]);
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[8..]);
        ushort method = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[10..]);
        ushort dosTime = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[12..]);
        ushort dosDate = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[14..]);
        uint crc32 = BinaryPrimitives.ReadUInt32LittleEndian(fixedPart[16..]);
        uint compressed32 = BinaryPrimitives.ReadUInt32LittleEndian(fixedPart[20..]);
        uint uncompressed32 = BinaryPrimitives.ReadUInt32LittleEndian(fixedPart[24..]);
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[28..]);
        int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[30..]);
        int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[32..]);
        ushort disk16 = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[34..]);
        ushort internalAttributes = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[36..]);
        uint externalAttributes = BinaryPrimitives.ReadUInt32LittleEndian(fixedPart[38..]);
        uint offset32 = BinaryPrimitives.ReadUInt32LittleEndian(fixedPart[42..]);

        long variableLength = (long)nameLength + extraLength + commentLength;
        if (directoryEnd - reader.Position < variableLength)
        {
            ThrowCorrupt(scope, "A central directory file header does not fit in the central directory.", headerOffset);
        }

        ReadOnlySpan<byte> nameAndExtra = reader.Take(nameLength + extraLength);
        if (nameAndExtra.IsEmpty && nameLength + extraLength != 0)
        {
            ThrowCorrupt(scope, "The source ends inside the central directory.", headerOffset);
        }

        ReadOnlySpan<byte> nameBytes = nameAndExtra[..nameLength];
        ReadOnlySpan<byte> extra = nameAndExtra[nameLength..];

        // The values that the markers announce come from the Zip64 field, in this order: uncompressed size, compressed size, offset, disk.
        long uncompressedSize = uncompressed32;
        long compressedSize = compressed32;
        long localOffset = offset32;
        uint disk = disk16;
        bool usesZip64 = false;
        bool needUncompressed = uncompressed32 == ZipSignatures.Marker32;
        bool needCompressed = compressed32 == ZipSignatures.Marker32;
        bool needOffset = offset32 == ZipSignatures.Marker32;
        bool needDisk = disk16 == ZipSignatures.Marker16;
        if ((needUncompressed || needCompressed || needOffset || needDisk)
            && ZipExtraFields.TryFind(extra, ZipSignatures.Zip64ExtraFieldId, out ReadOnlySpan<byte> zip64))
        {
            usesZip64 = true;
            int required = ((needUncompressed ? 1 : 0) + (needCompressed ? 1 : 0) + (needOffset ? 1 : 0)) * NeedsEightBytes
                + (needDisk ? DiskStartBytes : 0);
            if (zip64.Length < required)
            {
                ThrowCorrupt(scope, "The Zip64 extra field of a central directory file header is shorter than its markers announce.", headerOffset);
            }

            int position = 0;
            if (needUncompressed)
            {
                uncompressedSize = ReadZip64Value(scope, zip64, ref position, headerOffset);
            }

            if (needCompressed)
            {
                compressedSize = ReadZip64Value(scope, zip64, ref position, headerOffset);
            }

            if (needOffset)
            {
                localOffset = ReadZip64Value(scope, zip64, ref position, headerOffset);
            }

            if (needDisk)
            {
                disk = BinaryPrimitives.ReadUInt32LittleEndian(zip64[position..]);
            }
        }

        if (disk != 0)
        {
            ThrowMultiDisk(scope, headerOffset);
        }

        string name = ZipNameDecoder.Decode(nameBytes, flags, extra, out ZipNameSource nameSource);
        if (nameSource == ZipNameSource.Cp437)
        {
            // PS0602 names the item; the name is document text, so it is sanitized and bounded for the diagnostic.
            scope.Diagnostics.Report(
                DiagnosticDescriptors.NonUtf8EntryName,
                new DiagnosticLocation(PartName: MessageText.Sanitize(name), ByteOffset: headerOffset));
        }

        // The comment is not read (FR-PKG-016); the next header starts after it.
        reader.Skip(commentLength);
        return new ZipEntryInfo(
            index,
            name,
            nameSource,
            headerOffset,
            versionMadeBy,
            versionNeeded,
            flags,
            method,
            dosTime,
            dosDate,
            crc32,
            compressedSize,
            uncompressedSize,
            localOffset,
            internalAttributes,
            externalAttributes,
            usesZip64);
    }

    private static long ReadZip64Value(OperationScope scope, ReadOnlySpan<byte> field, ref int position, long headerOffset)
    {
        ulong value = BinaryPrimitives.ReadUInt64LittleEndian(field[position..]);
        position += NeedsEightBytes;
        if (value > long.MaxValue)
        {
            ThrowCorrupt(scope, "The Zip64 extra field of a central directory file header holds a size or offset that no source can contain.", headerOffset);
        }

        return (long)value;
    }

    [DoesNotReturn]
    private static void ThrowCorrupt(OperationScope scope, string reason, long offset)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.CorruptZipStructure;
        var location = new DiagnosticLocation(ByteOffset: offset);
        scope.Diagnostics.ReportAndThrow(descriptor, new CorruptDocumentException(descriptor.Code, reason, location), location);
    }

    [DoesNotReturn]
    private static void ThrowMultiDisk(OperationScope scope, long offset)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.MultiDiskArchive;
        var location = new DiagnosticLocation(ByteOffset: offset);
        scope.Diagnostics.ReportAndThrow(
            descriptor,
            new UnsupportedFormatException(descriptor.Code, "An entry starts on another disk (a split or spanned archive); only single-file archives are supported.", location),
            location);
    }

    /// <summary>
    /// A forward reader over the central directory with one buffer: it hands out the next bytes as a span that stays valid until the next
    /// call, and skips bytes without reading them when they lie beyond the buffer.
    /// </summary>
    private sealed class DirectoryReader
    {
        private readonly Stream _source;
        private readonly byte[] _buffer;
        private readonly int _capacity;
        private readonly long _limit;
        private int _start;
        private int _end;

        public DirectoryReader(Stream source, byte[] buffer, int capacity, long position, long limit)
        {
            _source = source;
            _buffer = buffer;
            _capacity = capacity;
            Position = position;
            _limit = limit;
        }

        /// <summary>Gets the absolute offset of the next byte.</summary>
        public long Position { get; private set; }

        /// <summary>
        /// Takes the next bytes. The caller has checked that they lie inside the directory.
        /// </summary>
        /// <param name="count">The number of bytes; at most the capacity.</param>
        /// <returns>The bytes, or an empty span (with <paramref name="count"/> above 0) when the source ended early.</returns>
        public ReadOnlySpan<byte> Take(int count)
        {
            if (_end - _start < count && !Fill(count))
            {
                return default;
            }

            var bytes = new ReadOnlySpan<byte>(_buffer, _start, count);
            _start += count;
            Position += count;
            return bytes;
        }

        /// <summary>Skips bytes that the caller has checked lie inside the directory.</summary>
        /// <param name="count">The number of bytes.</param>
        public void Skip(int count)
        {
            int buffered = _end - _start;
            if (count <= buffered)
            {
                _start += count;
            }
            else
            {
                _start = 0;
                _end = 0;
            }

            Position += count;
        }

        private bool Fill(int count)
        {
            int remaining = _end - _start;
            if (remaining > 0 && _start > 0)
            {
                Buffer.BlockCopy(_buffer, _start, _buffer, 0, remaining);
            }

            _start = 0;
            _end = remaining;
            _source.Seek(Position + remaining, SeekOrigin.Begin);
            while (_end < count)
            {
                long available = _limit - (Position + _end);
                int want = (int)Math.Min(_capacity - _end, available);
                if (want <= 0)
                {
                    return false;
                }

                int read = _source.Read(_buffer, _end, want);
                if (read == 0)
                {
                    return false;
                }

                _end += read;
            }

            return true;
        }
    }
}
