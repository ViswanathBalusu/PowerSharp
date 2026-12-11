// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// What the writer knows about one written entry, enough to write its local header and, at the end, its central directory header
/// (SR-PKG-012; PKWARE APPNOTE 4.3.7 and 4.3.12).
/// </summary>
/// <param name="NameBytes">The item name, encoded as UTF-8.</param>
/// <param name="Flags">The general-purpose bit flag: 0, or bit 11 for a name with non-ASCII characters (FR-PKG-054).</param>
/// <param name="Method">The compression method: 0 stored, 8 Deflate, or 9 Deflate64 for a raw copy.</param>
/// <param name="Crc32">The CRC-32 of the uncompressed data; 0 for an empty entry.</param>
/// <param name="CompressedSize">The size of the data as written.</param>
/// <param name="UncompressedSize">The size of the uncompressed data.</param>
/// <param name="LocalHeaderOffset">The offset of the local header from the start of the archive.</param>
/// <param name="SizesInZip64">Whether both sizes are written in the Zip64 extended information field, with the 32-bit fields set to the marker.</param>
/// <param name="OffsetInZip64">Whether the local header offset is written in the central header's Zip64 field, with the 32-bit field set to the marker.</param>
internal readonly record struct ZipWrittenEntry(
    byte[] NameBytes,
    ushort Flags,
    ushort Method,
    uint Crc32,
    long CompressedSize,
    long UncompressedSize,
    long LocalHeaderOffset,
    bool SizesInZip64,
    bool OffsetInZip64)
{
    /// <summary>Gets a value indicating whether the entry carries any Zip64 field, which raises both version fields to 4.5 (FR-PKG-053).</summary>
    public bool UsesZip64 => SizesInZip64 || OffsetInZip64;
}

/// <summary>
/// Writes the records of a ZIP archive into spans, field by field, little-endian (SR-PKG-012, SR-PKG-013, FR-PKG-052 to FR-PKG-054,
/// FR-PKG-066; PKWARE APPNOTE 4.3.7, 4.3.12, 4.3.14 to 4.3.16 and 4.5.3).
/// </summary>
/// <remarks>
/// <para>
/// Every record is written with fixed values for what the archive does not need: no comment, disk number 0, internal and external
/// attributes 0, "version made by" for host 0 (MS-DOS) and specification 2.0, or 4.5 when the entry has Zip64 fields, and no extra field other
/// than the Zip64 extended information field. The callers decide which values go to Zip64 fields; this class only lays them out.
/// </para>
/// <para>
/// The Zip64 field of a local header holds both sizes, as APPNOTE 4.5.3 requires for a local header, and never the offset. The Zip64 field of a
/// central header holds, in this order, the sizes (when <see cref="ZipWrittenEntry.SizesInZip64"/>) and the offset (when
/// <see cref="ZipWrittenEntry.OffsetInZip64"/>), each only with its 32-bit field set to the marker, which is how readers find them.
/// </para>
/// </remarks>
internal static class ZipRecordWriter
{
    /// <summary>"Version made by" and "version needed" 2.0: Deflate (APPNOTE 4.4.3.2).</summary>
    public const ushort Version20 = 20;

    /// <summary>"Version needed" 1.0: a stored entry.</summary>
    public const ushort Version10 = 10;

    /// <summary>"Version needed" 2.1: Deflate64, which only a raw copy of such an entry writes (APPNOTE 4.4.3.2).</summary>
    public const ushort Version21 = 21;

    /// <summary>"Version made by" and "version needed" 4.5: Zip64 (APPNOTE 4.4.3.2).</summary>
    public const ushort Version45 = 45;

    /// <summary>General-purpose bit 11: the name is UTF-8 (APPNOTE 4.4.4 and appendix D; FR-PKG-054).</summary>
    public const ushort Utf8NameFlag = 0x0800;

    /// <summary>General-purpose bit 3: the CRC and the sizes follow the data in a data descriptor (APPNOTE 4.4.4; FR-PKG-054, FR-PKG-060).</summary>
    public const ushort DataDescriptorFlag = 0x0008;

    /// <summary>The length of a signed data descriptor with 32-bit sizes (APPNOTE 4.3.9).</summary>
    public const int DataDescriptorLength32 = 16;

    /// <summary>The length of a signed data descriptor with 64-bit sizes (APPNOTE 4.3.9.2).</summary>
    public const int DataDescriptorLengthZip64 = 24;

    /// <summary>The method of a stored entry (APPNOTE 4.4.5).</summary>
    public const ushort MethodStored = 0;

    /// <summary>The method of a deflated entry (APPNOTE 4.4.5).</summary>
    public const ushort MethodDeflate = 8;

    /// <summary>The method of a Deflate64 entry (APPNOTE 4.4.5); only a raw copy writes it.</summary>
    public const ushort MethodDeflate64 = 9;

    /// <summary>The length of the Zip64 field of a local header: its 4-byte header and both 8-byte sizes.</summary>
    public const int LocalZip64FieldLength = 4 + 16;

    /// <summary>The most bytes of a central directory header: the fixed part, the longest name and a Zip64 field with sizes and offset.</summary>
    public const int MaxCentralHeaderLength = ZipSignatures.CentralDirectoryHeaderLength + ushort.MaxValue + 4 + 24;

    /// <summary>The length of the Zip64 end records: the fixed Zip64 end of central directory record and the locator.</summary>
    public const int Zip64EndRecordsLength = ZipSignatures.Zip64EndOfCentralDirectoryFixedLength + ZipSignatures.Zip64LocatorLength;

    /// <summary>Gets the "version needed to extract" of an entry (FR-PKG-053): 4.5 with Zip64 fields, 2.1 for Deflate64, 2.0 for Deflate, 1.0 stored.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The version.</returns>
    public static ushort VersionNeeded(in ZipWrittenEntry entry)
    {
        if (entry.UsesZip64)
        {
            return Version45;
        }

        return entry.Method switch
        {
            MethodDeflate => Version20,
            MethodDeflate64 => Version21,
            _ => Version10,
        };
    }

    /// <summary>Gets the "version made by" of an entry (FR-PKG-053): host 0 (MS-DOS) in the high byte, 4.5 with Zip64 fields and 2.0 otherwise.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The version.</returns>
    public static ushort VersionMadeBy(in ZipWrittenEntry entry)
    {
        return entry.UsesZip64 ? Version45 : Version20;
    }

    /// <summary>Gets the length of the local header of an entry, with its name and Zip64 field.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The length in bytes.</returns>
    public static int LocalHeaderLength(in ZipWrittenEntry entry)
    {
        return ZipSignatures.LocalFileHeaderLength + entry.NameBytes.Length + (entry.SizesInZip64 ? LocalZip64FieldLength : 0);
    }

    /// <summary>Gets the length of the central directory header of an entry, with its name and Zip64 field.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The length in bytes.</returns>
    public static int CentralHeaderLength(in ZipWrittenEntry entry)
    {
        int zip64 = CentralZip64DataLength(entry);
        return ZipSignatures.CentralDirectoryHeaderLength + entry.NameBytes.Length + (zip64 == 0 ? 0 : 4 + zip64);
    }

    /// <summary>Writes the local file header of an entry (APPNOTE 4.3.7).</summary>
    /// <param name="destination">At least <see cref="LocalHeaderLength"/> bytes.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="dosTime">The MS-DOS time.</param>
    /// <param name="dosDate">The MS-DOS date.</param>
    /// <returns>The number of bytes written.</returns>
    public static int WriteLocalHeader(Span<byte> destination, in ZipWrittenEntry entry, ushort dosTime, ushort dosDate)
    {
        return WriteLocalHeader(destination, entry, dosTime, dosDate, deferred: false);
    }

    /// <summary>
    /// Writes the local file header of an entry whose CRC and sizes follow the data in a data descriptor (APPNOTE 4.3.7, 4.4.4 bit 3): the CRC
    /// and both 32-bit sizes are 0, and the Zip64 field, which <see cref="ZipWrittenEntry.SizesInZip64"/> asks for, holds zero sizes.
    /// </summary>
    /// <param name="destination">At least <see cref="LocalHeaderLength"/> bytes.</param>
    /// <param name="entry">The entry; its <see cref="ZipWrittenEntry.Flags"/> carry <see cref="DataDescriptorFlag"/>.</param>
    /// <param name="dosTime">The MS-DOS time.</param>
    /// <param name="dosDate">The MS-DOS date.</param>
    /// <returns>The number of bytes written.</returns>
    public static int WriteDeferredLocalHeader(Span<byte> destination, in ZipWrittenEntry entry, ushort dosTime, ushort dosDate)
    {
        return WriteLocalHeader(destination, entry, dosTime, dosDate, deferred: true);
    }

    /// <summary>Gets the length of the data descriptor of an entry: signature, CRC and two sizes of 4 bytes, or of 8 bytes with Zip64 sizes.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>16 or 24.</returns>
    public static int DataDescriptorLength(in ZipWrittenEntry entry)
    {
        return entry.SizesInZip64 ? DataDescriptorLengthZip64 : DataDescriptorLength32;
    }

    /// <summary>Writes the signed data descriptor that follows the data of an entry written with <see cref="DataDescriptorFlag"/> (APPNOTE 4.3.9).</summary>
    /// <param name="destination">At least <see cref="DataDescriptorLength"/> bytes.</param>
    /// <param name="entry">The entry with its final CRC and sizes; 64-bit sizes are written when <see cref="ZipWrittenEntry.SizesInZip64"/> is set.</param>
    /// <returns>The number of bytes written.</returns>
    public static int WriteDataDescriptor(Span<byte> destination, in ZipWrittenEntry entry)
    {
        int length = DataDescriptorLength(entry);
        Span<byte> descriptor = destination[..length];
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor, ZipSignatures.DataDescriptor);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[4..], entry.Crc32);
        if (entry.SizesInZip64)
        {
            BinaryPrimitives.WriteInt64LittleEndian(descriptor[8..], entry.CompressedSize);
            BinaryPrimitives.WriteInt64LittleEndian(descriptor[16..], entry.UncompressedSize);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[8..], (uint)entry.CompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[12..], (uint)entry.UncompressedSize);
        }

        return length;
    }

    private static int WriteLocalHeader(Span<byte> destination, in ZipWrittenEntry entry, ushort dosTime, ushort dosDate, bool deferred)
    {
        int length = LocalHeaderLength(entry);
        Span<byte> header = destination[..length];
        BinaryPrimitives.WriteUInt32LittleEndian(header, ZipSignatures.LocalFileHeader);
        BinaryPrimitives.WriteUInt16LittleEndian(header[4..], VersionNeeded(entry));
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], entry.Flags);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], entry.Method);
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], dosTime);
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], dosDate);
        if (deferred)
        {
            // Bit 3: the CRC and the sizes are 0 here and follow the data (APPNOTE 4.4.4); the Zip64 field, when present, holds zero sizes.
            header.Slice(14, 12).Clear();
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header[14..], entry.Crc32);
            BinaryPrimitives.WriteUInt32LittleEndian(header[18..], entry.SizesInZip64 ? ZipSignatures.Marker32 : (uint)entry.CompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(header[22..], entry.SizesInZip64 ? ZipSignatures.Marker32 : (uint)entry.UncompressedSize);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(header[26..], (ushort)entry.NameBytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(header[28..], (ushort)(entry.SizesInZip64 ? LocalZip64FieldLength : 0));
        entry.NameBytes.CopyTo(header[ZipSignatures.LocalFileHeaderLength..]);
        if (entry.SizesInZip64)
        {
            Span<byte> field = header[(ZipSignatures.LocalFileHeaderLength + entry.NameBytes.Length)..];
            BinaryPrimitives.WriteUInt16LittleEndian(field, ZipSignatures.Zip64ExtraFieldId);
            BinaryPrimitives.WriteUInt16LittleEndian(field[2..], LocalZip64FieldLength - 4);
            BinaryPrimitives.WriteInt64LittleEndian(field[4..], deferred ? 0 : entry.UncompressedSize);
            BinaryPrimitives.WriteInt64LittleEndian(field[12..], deferred ? 0 : entry.CompressedSize);
        }

        return length;
    }

    /// <summary>Writes the central directory header of an entry (APPNOTE 4.3.12).</summary>
    /// <param name="destination">At least <see cref="CentralHeaderLength"/> bytes.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="dosTime">The MS-DOS time.</param>
    /// <param name="dosDate">The MS-DOS date.</param>
    /// <returns>The number of bytes written.</returns>
    public static int WriteCentralHeader(Span<byte> destination, in ZipWrittenEntry entry, ushort dosTime, ushort dosDate)
    {
        int length = CentralHeaderLength(entry);
        int zip64 = CentralZip64DataLength(entry);
        Span<byte> header = destination[..length];
        BinaryPrimitives.WriteUInt32LittleEndian(header, ZipSignatures.CentralDirectoryHeader);
        BinaryPrimitives.WriteUInt16LittleEndian(header[4..], VersionMadeBy(entry));
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], VersionNeeded(entry));
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], entry.Flags);
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], entry.Method);
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], dosTime);
        BinaryPrimitives.WriteUInt16LittleEndian(header[14..], dosDate);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], entry.Crc32);
        BinaryPrimitives.WriteUInt32LittleEndian(header[20..], entry.SizesInZip64 ? ZipSignatures.Marker32 : (uint)entry.CompressedSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..], entry.SizesInZip64 ? ZipSignatures.Marker32 : (uint)entry.UncompressedSize);
        BinaryPrimitives.WriteUInt16LittleEndian(header[28..], (ushort)entry.NameBytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(header[30..], (ushort)(zip64 == 0 ? 0 : 4 + zip64));
        BinaryPrimitives.WriteUInt16LittleEndian(header[32..], 0); // comment length (FR-PKG-052)
        BinaryPrimitives.WriteUInt16LittleEndian(header[34..], 0); // disk number start
        BinaryPrimitives.WriteUInt16LittleEndian(header[36..], 0); // internal attributes
        BinaryPrimitives.WriteUInt32LittleEndian(header[38..], 0); // external attributes
        BinaryPrimitives.WriteUInt32LittleEndian(header[42..], entry.OffsetInZip64 ? ZipSignatures.Marker32 : (uint)entry.LocalHeaderOffset);
        entry.NameBytes.CopyTo(header[ZipSignatures.CentralDirectoryHeaderLength..]);
        if (zip64 != 0)
        {
            Span<byte> field = header[(ZipSignatures.CentralDirectoryHeaderLength + entry.NameBytes.Length)..];
            BinaryPrimitives.WriteUInt16LittleEndian(field, ZipSignatures.Zip64ExtraFieldId);
            BinaryPrimitives.WriteUInt16LittleEndian(field[2..], (ushort)zip64);
            int position = 4;
            if (entry.SizesInZip64)
            {
                BinaryPrimitives.WriteInt64LittleEndian(field[position..], entry.UncompressedSize);
                BinaryPrimitives.WriteInt64LittleEndian(field[(position + 8)..], entry.CompressedSize);
                position += 16;
            }

            if (entry.OffsetInZip64)
            {
                BinaryPrimitives.WriteInt64LittleEndian(field[position..], entry.LocalHeaderOffset);
            }
        }

        return length;
    }

    /// <summary>Writes the Zip64 end of central directory record without extensible data, then the Zip64 locator (APPNOTE 4.3.14, 4.3.15).</summary>
    /// <param name="destination">At least <see cref="Zip64EndRecordsLength"/> bytes.</param>
    /// <param name="recordOffset">The offset of the Zip64 end record, which is where these bytes go.</param>
    /// <param name="entryCount">The number of entries.</param>
    /// <param name="directorySize">The size of the central directory.</param>
    /// <param name="directoryOffset">The offset of the central directory.</param>
    /// <returns>The number of bytes written.</returns>
    public static int WriteZip64EndRecords(Span<byte> destination, long recordOffset, long entryCount, long directorySize, long directoryOffset)
    {
        Span<byte> record = destination[..ZipSignatures.Zip64EndOfCentralDirectoryFixedLength];
        BinaryPrimitives.WriteUInt32LittleEndian(record, ZipSignatures.Zip64EndOfCentralDirectory);
        BinaryPrimitives.WriteUInt64LittleEndian(record[4..], ZipSignatures.Zip64EndOfCentralDirectoryFixedSize);
        BinaryPrimitives.WriteUInt16LittleEndian(record[12..], Version45);
        BinaryPrimitives.WriteUInt16LittleEndian(record[14..], Version45);
        BinaryPrimitives.WriteUInt32LittleEndian(record[16..], 0); // number of this disk
        BinaryPrimitives.WriteUInt32LittleEndian(record[20..], 0); // disk with the start of the central directory
        BinaryPrimitives.WriteInt64LittleEndian(record[24..], entryCount);
        BinaryPrimitives.WriteInt64LittleEndian(record[32..], entryCount);
        BinaryPrimitives.WriteInt64LittleEndian(record[40..], directorySize);
        BinaryPrimitives.WriteInt64LittleEndian(record[48..], directoryOffset);

        Span<byte> locator = destination.Slice(ZipSignatures.Zip64EndOfCentralDirectoryFixedLength, ZipSignatures.Zip64LocatorLength);
        BinaryPrimitives.WriteUInt32LittleEndian(locator, ZipSignatures.Zip64EndOfCentralDirectoryLocator);
        BinaryPrimitives.WriteUInt32LittleEndian(locator[4..], 0); // disk with the Zip64 end record
        BinaryPrimitives.WriteInt64LittleEndian(locator[8..], recordOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(locator[16..], 1); // total number of disks
        return Zip64EndRecordsLength;
    }

    /// <summary>Writes the end of central directory record, with disk numbers 0 and no comment (APPNOTE 4.3.16, FR-PKG-066).</summary>
    /// <param name="destination">At least 22 bytes.</param>
    /// <param name="entryCount">The entry count, or the marker 0xFFFF.</param>
    /// <param name="directorySize">The directory size, or the marker 0xFFFFFFFF.</param>
    /// <param name="directoryOffset">The directory offset, or the marker 0xFFFFFFFF.</param>
    /// <returns>The number of bytes written.</returns>
    public static int WriteEndRecord(Span<byte> destination, ushort entryCount, uint directorySize, uint directoryOffset)
    {
        Span<byte> record = destination[..ZipSignatures.EndOfCentralDirectoryLength];
        BinaryPrimitives.WriteUInt32LittleEndian(record, ZipSignatures.EndOfCentralDirectory);
        BinaryPrimitives.WriteUInt16LittleEndian(record[4..], 0); // number of this disk
        BinaryPrimitives.WriteUInt16LittleEndian(record[6..], 0); // disk with the start of the central directory
        BinaryPrimitives.WriteUInt16LittleEndian(record[8..], entryCount);
        BinaryPrimitives.WriteUInt16LittleEndian(record[10..], entryCount);
        BinaryPrimitives.WriteUInt32LittleEndian(record[12..], directorySize);
        BinaryPrimitives.WriteUInt32LittleEndian(record[16..], directoryOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(record[20..], 0); // comment length
        return ZipSignatures.EndOfCentralDirectoryLength;
    }

    /// <summary>
    /// Encodes a timestamp as MS-DOS date and time (APPNOTE 4.4.6, SR-PKG-013): the date holds the year since 1980, the month and the day; the
    /// time holds the hour, the minute and the seconds halved. The caller has checked the range.
    /// </summary>
    /// <param name="timestamp">The timestamp; its kind is ignored.</param>
    /// <returns>The time and date fields.</returns>
    public static (ushort Time, ushort Date) ToDosDateTime(DateTime timestamp)
    {
        int date = ((timestamp.Year - 1980) << 9) | (timestamp.Month << 5) | timestamp.Day;
        int time = (timestamp.Hour << 11) | (timestamp.Minute << 5) | (timestamp.Second / 2);
        return ((ushort)time, (ushort)date);
    }

    private static int CentralZip64DataLength(in ZipWrittenEntry entry)
    {
        return (entry.SizesInZip64 ? 16 : 0) + (entry.OffsetInZip64 ? 8 : 0);
    }
}
