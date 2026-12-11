// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// The mini stream of a compound file and its mini FAT ([MS-CFB] sections 2.3 and 2.4, spec 06 section 6.10 steps 5 and 6,
/// FR-PKG-337 and FR-PKG-338): the place where the streams below the cutoff of 4,096 bytes live, in sectors of 64 bytes.
/// </summary>
/// <remarks>
/// <para>
/// The mini stream is the stream of the root entry: its regular sector chain starts at the start sector of the root entry and its
/// size is the size of the root entry. A mini sector <c>n</c> is the range of 64 bytes at offset <c>n * 64</c> of that stream, so it
/// lies in sector <c>n * 64 / SectorSize</c> of the chain, at an offset that is a multiple of 64 inside it. The mini FAT is a table
/// like the FAT, kept in the sectors of the chain that starts at the first mini FAT sector of the header; entry <c>n</c> is the
/// successor of mini sector <c>n</c>, and the chains of the mini streams are walked through it with the same checks as the chains of
/// the FAT (<see cref="CfbChainWalker"/>, PS0671).
/// </para>
/// <para>
/// Nothing is trusted to size anything. The mini stream is as long as its chain and its declared size allow (a chain that ends
/// before the declared size is reported with PS0674, and the stream is cut where the chain ends), the number of mini sectors is
/// derived from that, and only as many mini FAT sectors as these mini sectors need are read; a longer mini FAT chain is cut, a
/// shorter one leaves the mini sectors without an entry outside the table, which a chain walk reports as a chain that leaves the
/// mini FAT. The header counts of the mini FAT and the declared size of the root entry are checked against
/// <c>MaxCfbStreamBytes</c> before anything is read.
/// </para>
/// <para>
/// A mini stream is opened when the first stream below the cutoff is opened (<see cref="CfbStreamReader"/>); opening reads the sector
/// chain of the mini stream and the mini FAT, which together take about 1/64 and 1/128 of the mini stream size, and no stream data.
/// Reading a mini sector is a read of 64 bytes (or part of them) from the sector reader.
/// </para>
/// </remarks>
internal sealed class CfbMiniStream
{
    private readonly CfbSectorReader _sectors;
    private readonly uint[] _streamChain;

    private CfbMiniStream(CfbSectorReader sectors, uint[] streamChain, long length, CfbChainWalker chains)
    {
        _sectors = sectors;
        _streamChain = streamChain;
        Length = length;
        Chains = chains;
    }

    /// <summary>Gets the length of the mini stream in bytes: the declared size of the root entry, or the length of its chain when that is shorter.</summary>
    public long Length { get; }

    /// <summary>Gets the number of mini sectors that the mini stream holds; a last partial mini sector counts.</summary>
    public long SectorCount => (Length + CfbStreamReader.MiniSectorSize - 1) / CfbStreamReader.MiniSectorSize;

    /// <summary>Gets the walker over the mini FAT; its limit is the number of mini sectors of the mini stream.</summary>
    public CfbChainWalker Chains { get; }

    /// <summary>Opens the mini stream: follows the chain of the root entry and reads the mini FAT.</summary>
    /// <param name="sectors">The sector reader of the opened file.</param>
    /// <param name="fat">The FAT of the file.</param>
    /// <param name="root">The root entry, whose stream is the mini stream.</param>
    /// <param name="scope">The operation scope: diagnostics, limits (<c>MaxCfbStreamBytes</c>) and cancellation.</param>
    /// <returns>The mini stream; empty when the root entry has no stream.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">A chain of the mini stream or of the mini FAT is not valid (PS0671).</exception>
    /// <exception cref="ResourceLimitExceededException">The mini stream is larger than <c>MaxCfbStreamBytes</c>, after PS0511 was reported.</exception>
    public static CfbMiniStream Open(CfbSectorReader sectors, CfbFat fat, CfbDirectoryEntry root, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(sectors);
        ArgumentNullException.ThrowIfNull(fat);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(scope);

        DiagnosticsReporter diagnostics = scope.Diagnostics;
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(CfbStreamReader.CheckpointInterval);
        checkpoint.Check();

        long declared = CfbStreamReader.ToLength(root.StreamSize);
        var location = new DiagnosticLocation(RecordPath: CfbStreamReader.EntryPath(root.Id));
        _ = scope.Budget.Check(LimitIds.MaxCfbStreamBytes, declared, location);

        int sectorSize = sectors.SectorSize;
        long length = declared;
        uint[] streamChain = [];
        if (declared > 0)
        {
            long needed = (declared + sectorSize - 1) / sectorSize;
            streamChain = CfbStreamReader.ReadChain(fat.Chains, root.StartSector, needed, ref checkpoint);
            long available = streamChain.LongLength * sectorSize;
            if (available < declared)
            {
                length = available;
                CfbStreamReader.ReportShortChain(diagnostics, root.Id);
            }
        }

        long miniSectors = (length + CfbStreamReader.MiniSectorSize - 1) / CfbStreamReader.MiniSectorSize;
        uint[] table = miniSectors > 0 ? ReadMiniFat(sectors, fat, miniSectors, diagnostics, ref checkpoint) : [];
        var chains = new CfbChainWalker(table, miniSectors, diagnostics, "MiniFAT");
        return new CfbMiniStream(sectors, streamChain, length, chains);
    }

    /// <summary>Reads a range of one mini sector.</summary>
    /// <param name="miniSector">The mini sector number; below <see cref="SectorCount"/>.</param>
    /// <param name="offsetInSector">The byte offset inside the mini sector.</param>
    /// <param name="destination">The buffer; the range must lie inside the mini sector.</param>
    /// <exception cref="ArgumentOutOfRangeException">The mini sector is not part of the mini stream, or the range does not lie inside it.</exception>
    /// <exception cref="System.IO.IOException">The source fails.</exception>
    public void ReadSector(uint miniSector, int offsetInSector, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(miniSector, SectorCount);
        ArgumentOutOfRangeException.ThrowIfNegative(offsetInSector);
        if (offsetInSector > CfbStreamReader.MiniSectorSize || destination.Length > CfbStreamReader.MiniSectorSize - offsetInSector)
        {
            throw new ArgumentOutOfRangeException(nameof(destination), "The range does not lie inside one mini sector.");
        }

        long position = miniSector * (long)CfbStreamReader.MiniSectorSize;
        int sectorSize = _sectors.SectorSize;
        uint sector = _streamChain[(int)(position / sectorSize)];
        _sectors.Read(sector, (int)(position % sectorSize) + offsetInSector, destination);
    }

    // The mini FAT: as many sectors of its chain as the mini sectors need, 128 (or 1,024) entries each.
    private static uint[] ReadMiniFat(
        CfbSectorReader sectors,
        CfbFat fat,
        long miniSectors,
        DiagnosticsReporter diagnostics,
        ref CancellationCheckpoint checkpoint)
    {
        uint start = sectors.Header.FirstMiniFatSector;
        if (start == CfbConstants.FreeSector)
        {
            CfbHeader.ReportDeviation(diagnostics, "Header.FirstMiniFatSector", CfbConstants.FirstMiniFatSectorOffset);
            start = CfbConstants.EndOfChain;
        }

        int perSector = sectors.SectorSize / sizeof(uint);
        long needed = (miniSectors + perSector - 1) / perSector;
        uint[] chain = CfbStreamReader.ReadChain(fat.Chains, start, needed, ref checkpoint);
        long entries = chain.LongLength * perSector;
        if (entries > Array.MaxLength)
        {
            CfbHeader.ThrowCorrupt(diagnostics, "Header.FirstMiniFatSector", CfbConstants.FirstMiniFatSectorOffset, "The mini FAT is larger than this reader can hold.");
        }

        uint[] table = new uint[entries];
        for (int index = 0; index < chain.Length; index++)
        {
            checkpoint.Tick();
            sectors.ReadSector(chain[index], MemoryMarshal.AsBytes(table.AsSpan(index * perSector, perSector)));
        }

        if (!BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(table, table);
        }

        return table;
    }
}
