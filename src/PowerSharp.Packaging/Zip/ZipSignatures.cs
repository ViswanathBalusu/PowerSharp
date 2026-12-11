// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The record signatures, fixed record lengths and marker values of the ZIP container format, as the PKWARE APPNOTE defines them
/// (section 4.3 for the records, section 4.4.1.4 for the markers, section 4.5.3 for the Zip64 extra field). Every multi-byte value of
/// a ZIP archive is little-endian, so a signature read as a little-endian <see cref="uint"/> shows the four bytes in reverse: the
/// bytes of <see cref="EndOfCentralDirectory"/> on disk are <c>50 4B 05 06</c> ("PK" and the record numbers 5 and 6).
/// </summary>
/// <remarks>The constants are the shared vocabulary of the pre-scan, the reader and the writer (FR-PKG-001 to FR-PKG-008, SR-PKG-012).</remarks>
internal static class ZipSignatures
{
    /// <summary>The signature of a local file header (APPNOTE 4.3.7): bytes <c>50 4B 03 04</c>.</summary>
    public const uint LocalFileHeader = 0x04034B50;

    /// <summary>The signature of a central directory file header (APPNOTE 4.3.12): bytes <c>50 4B 01 02</c>.</summary>
    public const uint CentralDirectoryHeader = 0x02014B50;

    /// <summary>The signature of the end of central directory record (APPNOTE 4.3.16): bytes <c>50 4B 05 06</c>.</summary>
    public const uint EndOfCentralDirectory = 0x06054B50;

    /// <summary>The signature of the Zip64 end of central directory record (APPNOTE 4.3.14): bytes <c>50 4B 06 06</c>.</summary>
    public const uint Zip64EndOfCentralDirectory = 0x06064B50;

    /// <summary>The signature of the Zip64 end of central directory locator (APPNOTE 4.3.15): bytes <c>50 4B 06 07</c>.</summary>
    public const uint Zip64EndOfCentralDirectoryLocator = 0x07064B50;

    /// <summary>The optional signature of a data descriptor (APPNOTE 4.3.9): bytes <c>50 4B 07 08</c>.</summary>
    public const uint DataDescriptor = 0x08074B50;

    /// <summary>The length of a local file header without its name and extra field.</summary>
    public const int LocalFileHeaderLength = 30;

    /// <summary>The length of a central directory file header without its name, extra field and comment.</summary>
    public const int CentralDirectoryHeaderLength = 46;

    /// <summary>The length of the end of central directory record without its comment.</summary>
    public const int EndOfCentralDirectoryLength = 22;

    /// <summary>The length of the Zip64 end of central directory locator.</summary>
    public const int Zip64LocatorLength = 20;

    /// <summary>The length of the fixed part of the Zip64 end of central directory record, without its extensible data sector.</summary>
    public const int Zip64EndOfCentralDirectoryFixedLength = 56;

    /// <summary>The value of the "size of zip64 end of central directory record" field when there is no extensible data (the record length after its first 12 bytes).</summary>
    public const int Zip64EndOfCentralDirectoryFixedSize = 44;

    /// <summary>The longest archive comment: the comment length of the end record is 16 bits.</summary>
    public const int MaxCommentLength = 0xFFFF;

    /// <summary>The most bytes that the backward search for the end record covers: the record itself and the longest comment (FR-PKG-001).</summary>
    public const int EndRecordSearchLength = EndOfCentralDirectoryLength + MaxCommentLength;

    /// <summary>The marker of a 16-bit field whose value is stored in the Zip64 end record (APPNOTE 4.4.1.4).</summary>
    public const ushort Marker16 = 0xFFFF;

    /// <summary>The marker of a 32-bit field whose value is stored in the Zip64 end record or the Zip64 extra field (APPNOTE 4.4.1.4).</summary>
    public const uint Marker32 = 0xFFFFFFFF;

    /// <summary>The header id of the Zip64 extended information extra field (APPNOTE 4.5.3).</summary>
    public const ushort Zip64ExtraFieldId = 0x0001;

    /// <summary>The header id of the Info-ZIP Unicode Path extra field (FR-PKG-004).</summary>
    public const ushort UnicodePathExtraFieldId = 0x7075;
}
