// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// The file allocation table of a compound file, assembled from the header DIFAT and the DIFAT sector chain ([MS-CFB] sections 2.3 and
/// 2.5, spec 06 section 6.10 step 2, FR-PKG-331, FR-PKG-332 and FR-PKG-525).
/// </summary>
/// <remarks>
/// <para>
/// The FAT sectors are listed by the first 109 DIFAT entries of the header and then by the entries of the DIFAT sectors, which form
/// a chain that starts at the first DIFAT sector of the header and ends with ENDOFCHAIN; the last four bytes of each DIFAT sector
/// are the number of the next one. FREESECT entries are skipped, the others keep their order, which is the order of the FAT:
/// entry <c>n</c> of the FAT is entry <c>n % (SectorSize / 4)</c> of FAT sector <c>n / (SectorSize / 4)</c>.
/// </para>
/// <para>
/// The DIFAT is read with a set of the sectors seen, so a DIFAT chain that returns to a sector fails in linear time. Everything that
/// cannot be a FAT or DIFAT sector fails with <see cref="CorruptDocumentException"/> and PS0671: a number that is not a regular
/// sector, a sector that the file does not contain, a sector that is listed twice or both as FAT and as DIFAT sector, and a file
/// without any FAT sector. The counts of the header (FAT sectors, DIFAT sectors) are not used to size anything; a count that
/// differs from what the DIFAT lists is reported with PS0670 and the DIFAT is read as stored. A FREESECT where the first DIFAT
/// sector or the next DIFAT sector is expected is read as the end of the chain, with PS0670.
/// </para>
/// <para>
/// A FAT sector that lies beyond the entries needed for the sectors of the file describes sectors that do not exist; such trailing
/// sectors are validated as part of the DIFAT but not read, so that the table never grows beyond what the file has sectors for.
/// The table is read once, when the FAT is opened; chain walks are served from memory (<see cref="Chains"/>).
/// </para>
/// </remarks>
internal sealed class CfbFat
{
    private readonly uint[] _entries;
    private readonly uint[] _fatSectors;
    private readonly uint[] _difatSectors;

    private CfbFat(uint[] entries, uint[] fatSectors, uint[] difatSectors, CfbChainWalker chains)
    {
        _entries = entries;
        _fatSectors = fatSectors;
        _difatSectors = difatSectors;
        Chains = chains;
    }

    /// <summary>Gets the number of entries that the FAT holds; sectors from this number on are not described by it.</summary>
    public int EntryCount => _entries.Length;

    /// <summary>Gets the entries of the FAT: the successor, or a special number, of each sector.</summary>
    public ReadOnlyMemory<uint> Entries => _entries;

    /// <summary>Gets the FAT sectors in FAT order, as the DIFAT lists them.</summary>
    public ReadOnlySpan<uint> FatSectors => _fatSectors;

    /// <summary>Gets the DIFAT sectors in chain order; empty when the 109 entries of the header suffice.</summary>
    public ReadOnlySpan<uint> DifatSectors => _difatSectors;

    /// <summary>Gets the walker over the FAT, bounded by the sector count of the file (FR-PKG-332, FR-PKG-525).</summary>
    public CfbChainWalker Chains { get; }

    /// <summary>Reads the DIFAT and the FAT.</summary>
    /// <param name="reader">The sector reader of the opened file.</param>
    /// <param name="diagnostics">The reporter for PS0670 deviations and the PS0671 failure that is thrown.</param>
    /// <returns>The FAT.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The DIFAT is not valid (PS0671).</exception>
    public static CfbFat Read(CfbSectorReader reader, DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var difat = new DifatReader(reader, diagnostics);
        difat.Read();

        int perSector = reader.SectorSize / sizeof(uint);
        List<uint> listed = difat.FatSectors;

        // Entries beyond the sectors of the file are never looked at, so FAT sectors beyond them are not read: the table is at most
        // as long as the sector count of the file, rounded up to a whole FAT sector.
        long needed = (reader.SectorCount + perSector - 1) / perSector;
        int count = (int)Math.Min(listed.Count, needed);
        if ((long)count * perSector > Array.MaxLength)
        {
            CfbHeader.ThrowCorrupt(diagnostics, "Fat", null, "The file is larger than the FAT that this reader can hold.");
        }

        uint[] entries = new uint[count * perSector];
        for (int index = 0; index < count; index++)
        {
            Span<uint> part = entries.AsSpan(index * perSector, perSector);
            reader.ReadSector(listed[index], MemoryMarshal.AsBytes(part));
        }

        if (!BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(entries, entries);
        }

        var chains = new CfbChainWalker(entries, reader.SectorCount, diagnostics, "FAT");
        return new CfbFat(entries, [.. listed], [.. difat.DifatSectors], chains);
    }

    /// <summary>Gets the FAT entry of a sector.</summary>
    /// <param name="sector">The sector number; below <see cref="EntryCount"/>.</param>
    /// <returns>The next sector of the chain, or ENDOFCHAIN, FREESECT, FATSECT or DIFSECT.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sector"/> is not described by the FAT.</exception>
    public uint GetEntry(uint sector)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sector, (uint)_entries.Length);
        return _entries[sector];
    }

    // The DIFAT walk keeps its sets and lists together, so that the failures can name what was seen so far.
    private sealed class DifatReader
    {
        private readonly CfbSectorReader _reader;
        private readonly DiagnosticsReporter _diagnostics;
        private readonly HashSet<uint> _fatSet = [];
        private readonly HashSet<uint> _difatSet = [];

        public DifatReader(CfbSectorReader reader, DiagnosticsReporter diagnostics)
        {
            _reader = reader;
            _diagnostics = diagnostics;
        }

        public List<uint> FatSectors { get; } = [];

        public List<uint> DifatSectors { get; } = [];

        public void Read()
        {
            CfbHeader header = _reader.Header;
            ReadOnlySpan<uint> headerEntries = header.DifatEntries;
            for (int index = 0; index < headerEntries.Length; index++)
            {
                uint entry = headerEntries[index];
                if (entry != CfbConstants.FreeSector)
                {
                    AddFatSector(
                        entry,
                        string.Create(CultureInfo.InvariantCulture, $"Header.Difat[{index}]"),
                        CfbConstants.DifatOffset + ((long)index * sizeof(uint)));
                }
            }

            uint next = header.FirstDifatSector;
            if (next == CfbConstants.FreeSector)
            {
                CfbHeader.ReportDeviation(_diagnostics, "Header.FirstDifatSector", CfbConstants.FirstDifatSectorOffset);
                next = CfbConstants.EndOfChain;
            }

            int perSector = _reader.SectorSize / sizeof(uint);
            byte[] buffer = new byte[_reader.SectorSize];
            while (next != CfbConstants.EndOfChain)
            {
                AddDifatSector(next);
                _reader.ReadSector(next, buffer);

                long sectorOffset = _reader.GetSectorOffset(next);
                string path = string.Create(CultureInfo.InvariantCulture, $"Difat[{next}]");
                for (int slot = 0; slot < perSector - 1; slot++)
                {
                    uint entry = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(slot * sizeof(uint)));
                    if (entry != CfbConstants.FreeSector)
                    {
                        AddFatSector(entry, path, sectorOffset + ((long)slot * sizeof(uint)));
                    }
                }

                long nextOffset = sectorOffset + ((long)(perSector - 1) * sizeof(uint));
                next = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan((perSector - 1) * sizeof(uint)));
                if (next == CfbConstants.FreeSector)
                {
                    CfbHeader.ReportDeviation(_diagnostics, "Difat.Next", nextOffset);
                    next = CfbConstants.EndOfChain;
                }
            }

            if (FatSectors.Count == 0)
            {
                CfbHeader.ThrowCorrupt(_diagnostics, "Header.Difat", CfbConstants.DifatOffset, "The DIFAT lists no FAT sector.");
            }

            if (header.FatSectorCount != (uint)FatSectors.Count)
            {
                CfbHeader.ReportDeviation(_diagnostics, "Header.FatSectorCount", CfbConstants.FatSectorCountOffset);
            }

            if (header.DifatSectorCount != (uint)DifatSectors.Count)
            {
                CfbHeader.ReportDeviation(_diagnostics, "Header.DifatSectorCount", CfbConstants.DifatSectorCountOffset);
            }
        }

        private void AddFatSector(uint sector, string path, long offset)
        {
            if (!CfbSectorReader.IsRegularSector(sector))
            {
                CfbHeader.ThrowCorrupt(
                    _diagnostics,
                    path,
                    offset,
                    string.Create(CultureInfo.InvariantCulture, $"The DIFAT lists the special sector number 0x{sector:X8} as a FAT sector."));
            }

            if (!_reader.Contains(sector))
            {
                CfbHeader.ThrowCorrupt(
                    _diagnostics,
                    path,
                    offset,
                    string.Create(CultureInfo.InvariantCulture, $"The DIFAT lists FAT sector {sector}, but the file has only {_reader.SectorCount} sectors."));
            }

            if (_difatSet.Contains(sector) || !_fatSet.Add(sector))
            {
                CfbHeader.ThrowCorrupt(
                    _diagnostics,
                    path,
                    offset,
                    string.Create(CultureInfo.InvariantCulture, $"The DIFAT lists sector {sector} as a FAT sector although it is already a FAT or DIFAT sector."));
            }

            FatSectors.Add(sector);
        }

        private void AddDifatSector(uint sector)
        {
            string path = string.Create(CultureInfo.InvariantCulture, $"Difat[{sector}]");
            if (!CfbSectorReader.IsRegularSector(sector))
            {
                CfbHeader.ThrowCorrupt(
                    _diagnostics,
                    path,
                    null,
                    string.Create(CultureInfo.InvariantCulture, $"The DIFAT chain leads to the special sector number 0x{sector:X8}."));
            }

            if (!_reader.Contains(sector))
            {
                CfbHeader.ThrowCorrupt(
                    _diagnostics,
                    path,
                    null,
                    string.Create(CultureInfo.InvariantCulture, $"The DIFAT chain leads to sector {sector}, but the file has only {_reader.SectorCount} sectors."));
            }

            if (_fatSet.Contains(sector) || !_difatSet.Add(sector))
            {
                CfbHeader.ThrowCorrupt(
                    _diagnostics,
                    path,
                    _reader.GetSectorOffset(sector),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The DIFAT chain returns to sector {sector} after {DifatSectors.Count} sectors (a loop), or the sector is also a FAT sector."));
            }

            DifatSectors.Add(sector);
        }
    }
}
