// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// How an entry name was turned into text: which rule of FR-PKG-004 decided the encoding.
/// </summary>
internal enum ZipNameSource
{
    /// <summary>The name has only bytes up to 0x7F and no UTF-8 flag, so every encoding agrees.</summary>
    Ascii,

    /// <summary>General-purpose bit 11 is set and the name bytes are valid UTF-8.</summary>
    Utf8Flag,

    /// <summary>A valid Info-ZIP Unicode Path extra field (0x7075) whose CRC matches the name bytes supplied the name.</summary>
    UnicodePathField,

    /// <summary>The name was decoded as IBM code page 437 and has bytes above 0x7F (PS0602).</summary>
    Cp437,
}

/// <summary>
/// One parsed central directory file header (APPNOTE 4.3.12): the values that the reader, the validity checks and the OPC layer need
/// about an entry, with the 64-bit sizes and the offset taken from the Zip64 extended information extra field when the 32-bit fields
/// hold the marker (FR-PKG-003). Comments and the unknown extra fields are not kept (FR-PKG-016); the timestamp, the attributes and
/// "version made by" are kept only for inspection and have no effect on any behaviour (FR-PKG-017).
/// </summary>
/// <param name="Index">The zero-based position of the header in the central directory; <c>ZipArchive</c> entries are mapped by it (FR-PKG-012).</param>
/// <param name="Name">The decoded item name, exactly as the archive spells it (no validation and no normalization; FR-PKG-035 is applied by the mapping to part names).</param>
/// <param name="NameSource">The rule that decided how <paramref name="Name"/> was decoded.</param>
/// <param name="CentralHeaderOffset">The absolute offset of this central directory header.</param>
/// <param name="VersionMadeBy">The "version made by" field, for inspection only.</param>
/// <param name="VersionNeeded">The "version needed to extract" field.</param>
/// <param name="Flags">The general-purpose bit flag: bit 0 encryption, bit 3 data descriptor, bit 6 strong encryption, bit 11 UTF-8 names.</param>
/// <param name="Method">The compression method: 0 stored, 8 Deflate, 9 Deflate64; other values are kept and made unreadable later (PS0603).</param>
/// <param name="DosTime">The MS-DOS modification time (APPNOTE 4.4.6), for inspection only.</param>
/// <param name="DosDate">The MS-DOS modification date, for inspection only.</param>
/// <param name="Crc32">The CRC-32 of the uncompressed data that the central directory declares.</param>
/// <param name="CompressedSize">The declared compressed size, from the Zip64 field when the 32-bit field holds the marker.</param>
/// <param name="UncompressedSize">The declared uncompressed size, from the Zip64 field when the 32-bit field holds the marker.</param>
/// <param name="LocalHeaderOffset">The absolute offset of the local file header, from the Zip64 field when the 32-bit field holds the marker.</param>
/// <param name="InternalAttributes">The internal file attributes, for inspection only.</param>
/// <param name="ExternalAttributes">The external file attributes, for inspection only.</param>
/// <param name="UsesZip64">Whether at least one value came from a Zip64 extended information extra field.</param>
internal sealed record ZipEntryInfo(
    int Index,
    string Name,
    ZipNameSource NameSource,
    long CentralHeaderOffset,
    ushort VersionMadeBy,
    ushort VersionNeeded,
    ushort Flags,
    ushort Method,
    ushort DosTime,
    ushort DosDate,
    uint Crc32,
    long CompressedSize,
    long UncompressedSize,
    long LocalHeaderOffset,
    ushort InternalAttributes,
    uint ExternalAttributes,
    bool UsesZip64)
{
    /// <summary>The flag bit that says the entry is encrypted (APPNOTE 4.4.4, bit 0).</summary>
    public const ushort EncryptedFlag = 0x0001;

    /// <summary>The flag bit that says the sizes and the CRC follow the data in a data descriptor (APPNOTE 4.4.4, bit 3).</summary>
    public const ushort DataDescriptorFlag = 0x0008;

    /// <summary>The flag bit of strong encryption (APPNOTE 4.4.4, bit 6).</summary>
    public const ushort StrongEncryptionFlag = 0x0040;

    /// <summary>The flag bit that says name and comment are UTF-8 (APPNOTE 4.4.4, bit 11).</summary>
    public const ushort Utf8Flag = 0x0800;

    /// <summary>Gets a value indicating whether the entry has the encryption flag or the strong-encryption flag (FR-PKG-007).</summary>
    public bool IsEncrypted => (Flags & (EncryptedFlag | StrongEncryptionFlag)) != 0;

    /// <summary>Gets a value indicating whether a data descriptor follows the data (bit 3; FR-PKG-013).</summary>
    public bool HasDataDescriptor => (Flags & DataDescriptorFlag) != 0;

    /// <summary>Gets a value indicating whether the name marks a folder item: it ends with a forward slash.</summary>
    public bool IsDirectory => Name.Length > 0 && Name[^1] == '/';

    /// <summary>
    /// Gets the modification time that the DOS date and time fields encode, with an unspecified kind (the format has no zone), or
    /// <see langword="null"/> when the fields do not form a date (month 0, day 0, hour 24 and above, and so on). For inspection only.
    /// </summary>
    public DateTime? LastModified
    {
        get
        {
            int year = 1980 + (DosDate >> 9);
            int month = (DosDate >> 5) & 0x0F;
            int day = DosDate & 0x1F;
            int hour = DosTime >> 11;
            int minute = (DosTime >> 5) & 0x3F;
            int second = (DosTime & 0x1F) * 2;
            if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59 || second > 59)
            {
                return null;
            }

            return new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
        }
    }
}
