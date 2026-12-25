// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The end records of a ZIP archive, found and validated by the pre-scan: where the central directory is, how large it is and how
/// many entries it holds, taken from the end of central directory record or, when the archive is Zip64, from the Zip64 end of central
/// directory record that the Zip64 locator points to (FR-PKG-001, FR-PKG-002, FR-PKG-008, FR-PKG-030, FR-PKG-039; spec 06 section 6.1
/// steps 1 and 2; PKWARE APPNOTE 4.3.14 to 4.3.16).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Read"/> does the work that precedes every allocation that depends on the file: it searches the last 65,557 bytes of the
/// source for the end record, reads the Zip64 locator and record when the locator is there, rejects archives that span disks, and
/// checks the directory offset, the directory size and the entry count against the source length. A value that a hostile archive
/// claims is therefore never used to size a buffer before it was checked. The per-entry work (<c>MaxPackageEntries</c>, the central
/// directory headers) follows in <c>ZipDirectory</c> and starts from <see cref="CentralDirectoryOffset"/>, <see cref="CentralDirectorySize"/>
/// and <see cref="EntryCount"/>.
/// </para>
/// <para>
/// Offsets are absolute offsets in the source: an archive with a prefix (a self-extracting stub) whose offsets were not adjusted does not
/// pass the checks and is left to recovery (spec 06 section 4.4). A trailing comment is allowed up to 65,535 bytes; bytes after the comment
/// are not (the comment length must match the bytes that follow the end record exactly, FR-PKG-001).
/// </para>
/// </remarks>
/// <param name="EndRecordOffset">The offset of the end of central directory record.</param>
/// <param name="Zip64EndRecordOffset">The offset of the Zip64 end of central directory record, or <see langword="null"/> when the archive has none.</param>
/// <param name="CentralDirectoryOffset">The offset of the first central directory header.</param>
/// <param name="CentralDirectorySize">The size of the central directory in bytes.</param>
/// <param name="EntryCount">The number of central directory headers that the end records claim; it fits in the directory size.</param>
/// <param name="CommentLength">The length of the archive comment in bytes.</param>
internal sealed record ZipEndRecords(
    long EndRecordOffset,
    long? Zip64EndRecordOffset,
    long CentralDirectoryOffset,
    long CentralDirectorySize,
    long EntryCount,
    int CommentLength)
{
    /// <summary>Gets a value indicating whether the Zip64 locator and end record were read and their 64-bit values used.</summary>
    public bool UsesZip64 => Zip64EndRecordOffset.HasValue;

    /// <summary>Gets the offset where the central directory must end at the latest: the Zip64 end record when there is one, otherwise the end record.</summary>
    public long CentralDirectoryLimit => Zip64EndRecordOffset ?? EndRecordOffset;

    /// <summary>
    /// Finds the end records of an archive and validates them against the length of the source.
    /// </summary>
    /// <param name="source">The seekable source. Its position is changed.</param>
    /// <param name="scope">The operation scope: diagnostics, limits and the buffer pool.</param>
    /// <returns>The end records.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not seekable.</exception>
    /// <exception cref="ResourceLimitExceededException">The source is larger than <c>MaxInputBytes</c>, after PS0511 was reported.</exception>
    /// <exception cref="UnsupportedFormatException">The archive spans several disks (PS0605, FR-PKG-008).</exception>
    /// <exception cref="CorruptDocumentException">
    /// There is no end record, or a record is cut off, or the end record and the Zip64 record hold different values, or the Zip64 locator or record, the directory offset, the directory size or the
    /// entry count is inconsistent with the source (PS0610, FR-PKG-030, FR-PKG-039). The caller decides whether recovery applies.
    /// </exception>
    public static ZipEndRecords Read(Stream source, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        if (!source.CanSeek)
        {
            throw new ArgumentException("The source of a ZIP archive must be seekable.", nameof(source));
        }

        long length = source.Length;
        ZipLimitChecks.CheckInputLength(scope, length);

        long endOffset = FindEndRecord(source, length, scope);
        Span<byte> record = stackalloc byte[ZipSignatures.EndOfCentralDirectoryLength];
        ReadAt(source, endOffset, record);

        ushort diskNumber = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        ushort directoryDisk = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        ushort entriesOnDisk = BinaryPrimitives.ReadUInt16LittleEndian(record[8..]);
        ushort totalEntries = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
        uint directorySize = BinaryPrimitives.ReadUInt32LittleEndian(record[12..]);
        uint directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(record[20..]);

        // A locator right before the end record means a Zip64 archive (FR-PKG-002). A marker value without a locator is a genuine value:
        // an archive with exactly 65,535 entries needs no Zip64 records, so the 32-bit and 16-bit values are used as they are.
        long locatorOffset = endOffset - ZipSignatures.Zip64LocatorLength;
        bool hasLocator = locatorOffset >= 0 && IsZip64Locator(source, locatorOffset);

        if (!hasLocator)
        {
            if (diskNumber != 0 || directoryDisk != 0 || entriesOnDisk != totalEntries)
            {
                ThrowMultiDisk(scope, endOffset);
            }

            Validate(scope, endOffset, directoryOffset, directorySize, totalEntries, endOffset);
            return new ZipEndRecords(endOffset, null, directoryOffset, directorySize, totalEntries, commentLength);
        }

        // A disk number other than 0 is a split archive, and the markers 0xFFFF only say that the Zip64 record has the value.
        if ((diskNumber != 0 && diskNumber != ZipSignatures.Marker16) || (directoryDisk != 0 && directoryDisk != ZipSignatures.Marker16))
        {
            ThrowMultiDisk(scope, endOffset);
        }

        (long zip64Offset, ulong zip64Entries, ulong zip64Size, ulong zip64DirectoryOffset) = ReadZip64(source, scope, locatorOffset);

        // Two end records that say different things make two archives of one file: a program that ignores the Zip64 record because no field sends it there would list other entries.
        if (!Agrees(entriesOnDisk, ZipSignatures.Marker16, zip64Entries)
            || !Agrees(totalEntries, ZipSignatures.Marker16, zip64Entries)
            || !Agrees(directorySize, ZipSignatures.Marker32, zip64Size)
            || !Agrees(directoryOffset, ZipSignatures.Marker32, zip64DirectoryOffset))
        {
            ThrowCorrupt(scope, "The end record and the Zip64 end record hold different values.", zip64Offset);
        }

        return Complete(scope, endOffset, zip64Offset, zip64Entries, zip64Size, zip64DirectoryOffset, commentLength);
    }

    // A field of the end record either sends the reader to the Zip64 record or has the same value.
    private static bool Agrees(uint field, uint marker, ulong zip64Value)
    {
        return field == marker || field == zip64Value;
    }

    private static ZipEndRecords Complete(
        OperationScope scope,
        long endOffset,
        long zip64Offset,
        ulong entries,
        ulong size,
        ulong directoryOffset,
        int commentLength)
    {
        // The 64-bit values can exceed what an offset or a count of this library can hold; such an archive cannot be consistent with any source.
        if (entries > long.MaxValue || size > long.MaxValue || directoryOffset > long.MaxValue)
        {
            ThrowCorrupt(scope, "The Zip64 end record holds a count, size or offset that no source can contain.", zip64Offset);
        }

        Validate(scope, zip64Offset, (long)directoryOffset, (long)size, (long)entries, zip64Offset);
        return new ZipEndRecords(endOffset, zip64Offset, (long)directoryOffset, (long)size, (long)entries, commentLength);
    }

    // The locator and the Zip64 record: APPNOTE 4.3.14 and 4.3.15. The record is read for its fixed 56 bytes only; its extensible data sector is
    // skipped, so a claimed record size never decides how much is read.
    private static (long RecordOffset, ulong Entries, ulong Size, ulong DirectoryOffset) ReadZip64(
        Stream source,
        OperationScope scope,
        long locatorOffset)
    {
        Span<byte> locator = stackalloc byte[ZipSignatures.Zip64LocatorLength];
        ReadAt(source, locatorOffset, locator);
        uint recordDisk = BinaryPrimitives.ReadUInt32LittleEndian(locator[4..]);
        ulong recordOffsetValue = BinaryPrimitives.ReadUInt64LittleEndian(locator[8..]);
        uint totalDisks = BinaryPrimitives.ReadUInt32LittleEndian(locator[16..]);

        // Some writers store 0 for the number of disks of a single-disk archive, so only more than one disk is a split archive.
        if (recordDisk != 0 || totalDisks > 1)
        {
            ThrowMultiDisk(scope, locatorOffset);
        }

        if (locatorOffset < ZipSignatures.Zip64EndOfCentralDirectoryFixedLength
            || recordOffsetValue > (ulong)(locatorOffset - ZipSignatures.Zip64EndOfCentralDirectoryFixedLength))
        {
            ThrowCorrupt(scope, "The Zip64 locator points to a Zip64 end record that does not fit before it.", locatorOffset);
        }

        long recordOffset = (long)recordOffsetValue;
        Span<byte> record = stackalloc byte[ZipSignatures.Zip64EndOfCentralDirectoryFixedLength];
        ReadAt(source, recordOffset, record);
        if (BinaryPrimitives.ReadUInt32LittleEndian(record) != ZipSignatures.Zip64EndOfCentralDirectory)
        {
            ThrowCorrupt(scope, "The Zip64 locator does not point to a Zip64 end record.", recordOffset);
        }

        // The size field counts the bytes after itself (the first 12 bytes are the signature and the field); the record, with its extensible
        // data, has to end at or before the locator.
        ulong recordSize = BinaryPrimitives.ReadUInt64LittleEndian(record[4..]);
        if (recordSize < ZipSignatures.Zip64EndOfCentralDirectoryFixedSize || recordSize > (ulong)(locatorOffset - recordOffset - 12))
        {
            ThrowCorrupt(scope, "The size of the Zip64 end record is not consistent with its position.", recordOffset);
        }

        uint disk = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        uint directoryDisk = BinaryPrimitives.ReadUInt32LittleEndian(record[20..]);
        ulong entriesOnDisk = BinaryPrimitives.ReadUInt64LittleEndian(record[24..]);
        ulong totalEntries = BinaryPrimitives.ReadUInt64LittleEndian(record[32..]);
        if (disk != 0 || directoryDisk != 0 || entriesOnDisk != totalEntries)
        {
            ThrowMultiDisk(scope, recordOffset);
        }

        ulong directorySize = BinaryPrimitives.ReadUInt64LittleEndian(record[40..]);
        ulong directoryOffset = BinaryPrimitives.ReadUInt64LittleEndian(record[48..]);
        return (recordOffset, totalEntries, directorySize, directoryOffset);
    }

    // FR-PKG-030 and FR-PKG-039: the directory lies inside the source and before the end records, and the entries fit in it (a header is at
    // least 46 bytes). Nothing is allocated before these hold.
    private static void Validate(
        OperationScope scope,
        long reportOffset,
        long directoryOffset,
        long directorySize,
        long entryCount,
        long limit)
    {
        if (directoryOffset > limit || directorySize > limit - directoryOffset)
        {
            ThrowCorrupt(scope, "The central directory does not lie inside the source before the end records.", reportOffset);
        }

        if (entryCount > directorySize / ZipSignatures.CentralDirectoryHeaderLength)
        {
            ThrowCorrupt(scope, "The entry count is larger than the central directory can hold.", reportOffset);
        }
    }

    // FR-PKG-001: the last signature in the final 65,557 bytes whose comment length equals the number of bytes that follow the record.
    private static long FindEndRecord(Stream source, long length, OperationScope scope)
    {
        if (length < ZipSignatures.EndOfCentralDirectoryLength)
        {
            ThrowCorrupt(scope, "The source is too short to hold an end of central directory record.", 0);
        }

        int window = (int)Math.Min(length, ZipSignatures.EndRecordSearchLength);
        long windowStart = length - window;
        using RentedBuffer<byte> rented = scope.Budget.Buffers.Rent<byte>(window);
        Span<byte> tail = rented.Span;
        ReadAt(source, windowStart, tail);

        for (int i = window - ZipSignatures.EndOfCentralDirectoryLength; i >= 0; i--)
        {
            if (tail[i] == 0x50
                && BinaryPrimitives.ReadUInt32LittleEndian(tail[i..]) == ZipSignatures.EndOfCentralDirectory
                && i + ZipSignatures.EndOfCentralDirectoryLength + BinaryPrimitives.ReadUInt16LittleEndian(tail[(i + 20)..]) == window)
            {
                return windowStart + i;
            }
        }

        ThrowCorrupt(scope, "No end of central directory record was found at the end of the source.", length);
        return -1;
    }

    private static bool IsZip64Locator(Stream source, long offset)
    {
        Span<byte> signature = stackalloc byte[4];
        ReadAt(source, offset, signature);
        return BinaryPrimitives.ReadUInt32LittleEndian(signature) == ZipSignatures.Zip64EndOfCentralDirectoryLocator;
    }

    private static void ReadAt(Stream source, long offset, Span<byte> destination)
    {
        source.Seek(offset, SeekOrigin.Begin);
        source.ReadExactly(destination);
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
            new UnsupportedFormatException(descriptor.Code, "The archive spans several disks (a split or spanned archive); only single-file archives are supported.", location),
            location);
    }
}
