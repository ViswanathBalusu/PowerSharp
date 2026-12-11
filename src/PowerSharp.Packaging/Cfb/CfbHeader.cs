// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// The compound file header ([MS-CFB] section 2.2), parsed and validated (FR-PKG-330, spec 06 section 6.10 step 1).
/// </summary>
/// <remarks>
/// <para>
/// Fields that make a file unreadable fail with <see cref="CorruptDocumentException"/> and PS0671: a source shorter than the
/// header, a wrong signature, a major version other than 3 or 4, a byte order other than <c>0xFFFE</c>, a sector shift that does not
/// belong to the major version (9 for version 3, 12 for version 4) and a mini sector shift other than 6. Fields that deviate from
/// the standard without preventing reading are reported with PS0670 and read as stored: the minor version, a non-zero header
/// CLSID, non-zero reserved bytes, a non-zero directory sector count in a version 3 file and a mini stream cutoff other than 4,096.
/// The transaction signature, the sector counts and the sector numbers are taken as stored; whether they are consistent with the
/// file is decided when the FAT and the chains are read.
/// </para>
/// <para>
/// <see cref="MiniStreamCutoff"/> keeps the stored value because a stream is placed by the writer that made the file; the stream
/// reader decides which cutoff it applies.
/// </para>
/// </remarks>
internal sealed class CfbHeader
{
    private readonly uint[] _difat;

    private CfbHeader(uint[] difat)
    {
        _difat = difat;
    }

    /// <summary>Gets the CLSID of the header; zero in valid files.</summary>
    public Guid Clsid { get; private init; }

    /// <summary>Gets the minor version as stored (<c>0x003E</c> in files that writers produce).</summary>
    public ushort MinorVersion { get; private init; }

    /// <summary>Gets the major version: 3 (512-byte sectors) or 4 (4,096-byte sectors).</summary>
    public ushort MajorVersion { get; private init; }

    /// <summary>Gets the sector shift: 9 for version 3, 12 for version 4.</summary>
    public ushort SectorShift { get; private init; }

    /// <summary>Gets the mini sector shift; always 6.</summary>
    public ushort MiniSectorShift { get; private init; }

    /// <summary>Gets the size of a regular sector in bytes: 512 or 4,096.</summary>
    public int SectorSize => 1 << SectorShift;

    /// <summary>Gets the size of a mini sector in bytes; always 64.</summary>
    public int MiniSectorSize => 1 << MiniSectorShift;

    /// <summary>Gets a value that tells whether the file is a version 4 file.</summary>
    public bool IsVersion4 => MajorVersion == CfbConstants.MajorVersion4;

    /// <summary>Gets the six reserved bytes as a number, as stored; zero in valid files.</summary>
    public ulong Reserved { get; private init; }

    /// <summary>Gets the stored number of directory sectors; zero in version 3 files.</summary>
    public uint DirectorySectorCount { get; private init; }

    /// <summary>Gets the stored number of FAT sectors.</summary>
    public uint FatSectorCount { get; private init; }

    /// <summary>Gets the sector number of the first directory sector.</summary>
    public uint FirstDirectorySector { get; private init; }

    /// <summary>Gets the transaction signature number as stored.</summary>
    public uint TransactionSignature { get; private init; }

    /// <summary>Gets the mini stream cutoff size as stored (4,096 in standard files).</summary>
    public uint MiniStreamCutoff { get; private init; }

    /// <summary>Gets the sector number of the first mini FAT sector, or <see cref="CfbConstants.EndOfChain"/>.</summary>
    public uint FirstMiniFatSector { get; private init; }

    /// <summary>Gets the stored number of mini FAT sectors.</summary>
    public uint MiniFatSectorCount { get; private init; }

    /// <summary>Gets the sector number of the first DIFAT sector, or <see cref="CfbConstants.EndOfChain"/>.</summary>
    public uint FirstDifatSector { get; private init; }

    /// <summary>Gets the stored number of DIFAT sectors.</summary>
    public uint DifatSectorCount { get; private init; }

    /// <summary>Gets the 109 DIFAT entries of the header: FAT sector numbers, with <see cref="CfbConstants.FreeSector"/> for unused entries.</summary>
    public ReadOnlySpan<uint> DifatEntries => _difat;

    /// <summary>Parses and validates the header structure.</summary>
    /// <param name="header">The first bytes of the file; at least <see cref="CfbConstants.HeaderSize"/>, of which the first 512 are read.</param>
    /// <param name="diagnostics">The reporter that receives PS0670 deviations and the failure that is thrown.</param>
    /// <returns>The header.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The file is not a readable compound file (PS0671).</exception>
    public static CfbHeader Read(ReadOnlySpan<byte> header, DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (header.Length < CfbConstants.HeaderSize)
        {
            ThrowCorrupt(diagnostics, "Header", header.Length, "The source is shorter than the 512-byte compound file header.");
        }

        if (!header[..CfbConstants.Signature.Length].SequenceEqual(CfbConstants.Signature))
        {
            ThrowCorrupt(diagnostics, "Header.Signature", CfbConstants.SignatureOffset, "The source does not start with the compound file signature.");
        }

        ushort majorVersion = BinaryPrimitives.ReadUInt16LittleEndian(header[CfbConstants.MajorVersionOffset..]);
        if (majorVersion is not (CfbConstants.MajorVersion3 or CfbConstants.MajorVersion4))
        {
            ThrowCorrupt(
                diagnostics,
                "Header.MajorVersion",
                CfbConstants.MajorVersionOffset,
                string.Create(CultureInfo.InvariantCulture, $"The major version {majorVersion} is neither 3 nor 4."));
        }

        ushort byteOrder = BinaryPrimitives.ReadUInt16LittleEndian(header[CfbConstants.ByteOrderOffset..]);
        if (byteOrder != CfbConstants.ByteOrderLittleEndian)
        {
            ThrowCorrupt(
                diagnostics,
                "Header.ByteOrder",
                CfbConstants.ByteOrderOffset,
                string.Create(CultureInfo.InvariantCulture, $"The byte order mark is 0x{byteOrder:X4}, not 0xFFFE."));
        }

        ushort sectorShift = BinaryPrimitives.ReadUInt16LittleEndian(header[CfbConstants.SectorShiftOffset..]);
        ushort expectedShift = majorVersion == CfbConstants.MajorVersion3 ? CfbConstants.SectorShiftV3 : CfbConstants.SectorShiftV4;
        if (sectorShift != expectedShift)
        {
            ThrowCorrupt(
                diagnostics,
                "Header.SectorShift",
                CfbConstants.SectorShiftOffset,
                string.Create(CultureInfo.InvariantCulture, $"The sector shift {sectorShift} does not match major version {majorVersion}, which uses {expectedShift}."));
        }

        ushort miniSectorShift = BinaryPrimitives.ReadUInt16LittleEndian(header[CfbConstants.MiniSectorShiftOffset..]);
        if (miniSectorShift != CfbConstants.MiniSectorShift)
        {
            ThrowCorrupt(
                diagnostics,
                "Header.MiniSectorShift",
                CfbConstants.MiniSectorShiftOffset,
                string.Create(CultureInfo.InvariantCulture, $"The mini sector shift is {miniSectorShift}, not {CfbConstants.MiniSectorShift}."));
        }

        uint[] difat = new uint[CfbConstants.HeaderDifatEntryCount];
        for (int index = 0; index < difat.Length; index++)
        {
            difat[index] = BinaryPrimitives.ReadUInt32LittleEndian(header[(CfbConstants.DifatOffset + (index * sizeof(uint)))..]);
        }

        var result = new CfbHeader(difat)
        {
            Clsid = new Guid(header.Slice(CfbConstants.ClsidOffset, 16)),
            MinorVersion = BinaryPrimitives.ReadUInt16LittleEndian(header[CfbConstants.MinorVersionOffset..]),
            MajorVersion = majorVersion,
            SectorShift = sectorShift,
            MiniSectorShift = miniSectorShift,
            Reserved = ReadReserved(header.Slice(CfbConstants.ReservedOffset, 6)),
            DirectorySectorCount = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.DirectorySectorCountOffset..]),
            FatSectorCount = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.FatSectorCountOffset..]),
            FirstDirectorySector = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.FirstDirectorySectorOffset..]),
            TransactionSignature = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.TransactionSignatureOffset..]),
            MiniStreamCutoff = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.MiniStreamCutoffOffset..]),
            FirstMiniFatSector = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.FirstMiniFatSectorOffset..]),
            MiniFatSectorCount = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.MiniFatSectorCountOffset..]),
            FirstDifatSector = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.FirstDifatSectorOffset..]),
            DifatSectorCount = BinaryPrimitives.ReadUInt32LittleEndian(header[CfbConstants.DifatSectorCountOffset..]),
        };

        result.ReportDeviations(diagnostics);
        return result;
    }

    /// <summary>Reports a header deviation that does not prevent reading (PS0670), once per field.</summary>
    /// <param name="diagnostics">The reporter.</param>
    /// <param name="field">The name of the deviating field, as <c>Header.Field</c>; it is the de-duplication key and the record path.</param>
    /// <param name="offset">The byte offset of the field.</param>
    internal static void ReportDeviation(DiagnosticsReporter diagnostics, string field, long offset)
    {
        diagnostics.Report(
            DiagnosticDescriptors.CfbHeaderDeviation,
            new DiagnosticLocation(ByteOffset: offset, RecordPath: field),
            deduplicationKey: field);
    }

    private static ulong ReadReserved(ReadOnlySpan<byte> bytes)
    {
        ulong value = 0;
        for (int index = bytes.Length - 1; index >= 0; index--)
        {
            value = (value << 8) | bytes[index];
        }

        return value;
    }

    // The failure is created and reported in one place (FR-DIA-112), with the offset of the field that makes the file unreadable.
    // The FAT and chain readers of the same format use it for their PS0671 failures.
    [DoesNotReturn]
    internal static void ThrowCorrupt(DiagnosticsReporter diagnostics, string field, long? offset, string reason)
    {
        var location = new DiagnosticLocation(ByteOffset: offset, RecordPath: field);
        var exception = new CorruptDocumentException(DiagnosticDescriptors.CfbChainCorrupt.Code, reason, location);
        diagnostics.ReportAndThrow(DiagnosticDescriptors.CfbChainCorrupt, exception, location);
    }

    private void ReportDeviations(DiagnosticsReporter diagnostics)
    {
        if (MinorVersion != CfbConstants.StandardMinorVersion)
        {
            ReportDeviation(diagnostics, "Header.MinorVersion", CfbConstants.MinorVersionOffset);
        }

        if (Clsid != Guid.Empty)
        {
            ReportDeviation(diagnostics, "Header.Clsid", CfbConstants.ClsidOffset);
        }

        if (Reserved != 0)
        {
            ReportDeviation(diagnostics, "Header.Reserved", CfbConstants.ReservedOffset);
        }

        if (!IsVersion4 && DirectorySectorCount != 0)
        {
            ReportDeviation(diagnostics, "Header.DirectorySectorCount", CfbConstants.DirectorySectorCountOffset);
        }

        if (MiniStreamCutoff != CfbConstants.StandardMiniStreamCutoff)
        {
            ReportDeviation(diagnostics, "Header.MiniStreamCutoff", CfbConstants.MiniStreamCutoffOffset);
        }
    }
}
