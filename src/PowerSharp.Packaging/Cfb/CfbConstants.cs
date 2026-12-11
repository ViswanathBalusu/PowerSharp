// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// The fixed numbers of the Compound File Binary format ([MS-CFB] sections 2.1, 2.2 and 2.6): header layout, sector numbers with a
/// special meaning, and the standard sizes. Offsets are byte offsets inside the 512-byte header structure.
/// </summary>
internal static class CfbConstants
{
    /// <summary>The size of the header structure in bytes; for version 4 the header sector is padded to the sector size.</summary>
    public const int HeaderSize = 512;

    /// <summary>The number of DIFAT entries that the header holds (the first 109 FAT sector numbers).</summary>
    public const int HeaderDifatEntryCount = 109;

    /// <summary>The size of a directory entry in bytes.</summary>
    public const int DirectoryEntrySize = 128;

    /// <summary>The major version of files with 512-byte sectors.</summary>
    public const ushort MajorVersion3 = 3;

    /// <summary>The major version of files with 4,096-byte sectors.</summary>
    public const ushort MajorVersion4 = 4;

    /// <summary>The minor version that writers store.</summary>
    public const ushort StandardMinorVersion = 0x003E;

    /// <summary>The byte order mark of little-endian files; the only value that [MS-CFB] allows.</summary>
    public const ushort ByteOrderLittleEndian = 0xFFFE;

    /// <summary>The sector shift of version 3 files (512-byte sectors).</summary>
    public const ushort SectorShiftV3 = 9;

    /// <summary>The sector shift of version 4 files (4,096-byte sectors).</summary>
    public const ushort SectorShiftV4 = 12;

    /// <summary>The mini sector shift (64-byte mini sectors) of both versions.</summary>
    public const ushort MiniSectorShift = 6;

    /// <summary>The standard mini stream cutoff: streams shorter than this live in the mini stream.</summary>
    public const uint StandardMiniStreamCutoff = 4096;

    /// <summary>The largest sector number of a regular sector (<c>MAXREGSECT</c>).</summary>
    public const uint MaxRegularSector = 0xFFFFFFFA;

    /// <summary>A reserved sector number (<c>0xFFFFFFFB</c>).</summary>
    public const uint ReservedSector = 0xFFFFFFFB;

    /// <summary>The marker of a DIFAT sector inside the FAT (<c>DIFSECT</c>).</summary>
    public const uint DifatSector = 0xFFFFFFFC;

    /// <summary>The marker of a FAT sector inside the FAT (<c>FATSECT</c>).</summary>
    public const uint FatSector = 0xFFFFFFFD;

    /// <summary>The end of a sector chain (<c>ENDOFCHAIN</c>).</summary>
    public const uint EndOfChain = 0xFFFFFFFE;

    /// <summary>An unallocated sector (<c>FREESECT</c>).</summary>
    public const uint FreeSector = 0xFFFFFFFF;

    /// <summary>The value of an unused directory entry link (<c>NOSTREAM</c>).</summary>
    public const uint NoStream = 0xFFFFFFFF;

    /// <summary>The offset of the signature (8 bytes).</summary>
    public const int SignatureOffset = 0;

    /// <summary>The offset of the header CLSID (16 bytes, zero in valid files).</summary>
    public const int ClsidOffset = 8;

    /// <summary>The offset of the minor version (2 bytes).</summary>
    public const int MinorVersionOffset = 24;

    /// <summary>The offset of the major version (2 bytes).</summary>
    public const int MajorVersionOffset = 26;

    /// <summary>The offset of the byte order mark (2 bytes).</summary>
    public const int ByteOrderOffset = 28;

    /// <summary>The offset of the sector shift (2 bytes).</summary>
    public const int SectorShiftOffset = 30;

    /// <summary>The offset of the mini sector shift (2 bytes).</summary>
    public const int MiniSectorShiftOffset = 32;

    /// <summary>The offset of the reserved field (6 bytes, zero in valid files).</summary>
    public const int ReservedOffset = 34;

    /// <summary>The offset of the number of directory sectors (4 bytes, zero for version 3).</summary>
    public const int DirectorySectorCountOffset = 40;

    /// <summary>The offset of the number of FAT sectors (4 bytes).</summary>
    public const int FatSectorCountOffset = 44;

    /// <summary>The offset of the first directory sector (4 bytes).</summary>
    public const int FirstDirectorySectorOffset = 48;

    /// <summary>The offset of the transaction signature number (4 bytes).</summary>
    public const int TransactionSignatureOffset = 52;

    /// <summary>The offset of the mini stream cutoff size (4 bytes).</summary>
    public const int MiniStreamCutoffOffset = 56;

    /// <summary>The offset of the first mini FAT sector (4 bytes).</summary>
    public const int FirstMiniFatSectorOffset = 60;

    /// <summary>The offset of the number of mini FAT sectors (4 bytes).</summary>
    public const int MiniFatSectorCountOffset = 64;

    /// <summary>The offset of the first DIFAT sector (4 bytes).</summary>
    public const int FirstDifatSectorOffset = 68;

    /// <summary>The offset of the number of DIFAT sectors (4 bytes).</summary>
    public const int DifatSectorCountOffset = 72;

    /// <summary>The offset of the first DIFAT entry; the 109 entries of 4 bytes end the header.</summary>
    public const int DifatOffset = 76;

    /// <summary>Gets the signature that starts every compound file: <c>D0 CF 11 E0 A1 B1 1A E1</c>.</summary>
    public static ReadOnlySpan<byte> Signature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
}
