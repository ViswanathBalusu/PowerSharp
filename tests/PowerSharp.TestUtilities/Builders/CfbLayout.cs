// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Builders;

/// <summary>The bytes of a built compound file together with where its structures are, for assertions and byte patches.</summary>
public sealed class CfbLayout
{
    private const int DirectoryEntrySize = 128;

    private readonly byte[] _bytes;
    private readonly IReadOnlyDictionary<CfbEntrySpec, int> _ids;
    private readonly IReadOnlyDictionary<CfbEntrySpec, uint> _startSectors;

    internal CfbLayout(
        byte[] bytes,
        int sectorSize,
        IReadOnlyDictionary<CfbEntrySpec, int> ids,
        IReadOnlyDictionary<CfbEntrySpec, uint> startSectors,
        IReadOnlyList<uint> fatSectors,
        IReadOnlyList<uint> difatSectors,
        IReadOnlyList<uint> directorySectors,
        IReadOnlyList<uint> miniFatSectors,
        IReadOnlyList<uint> miniStreamSectors)
    {
        _bytes = bytes;
        SectorSize = sectorSize;
        _ids = ids;
        _startSectors = startSectors;
        FatSectors = fatSectors;
        DifatSectors = difatSectors;
        DirectorySectors = directorySectors;
        MiniFatSectors = miniFatSectors;
        MiniStreamSectors = miniStreamSectors;
    }

    /// <summary>Gets the sector size, 512 for version 3 and 4096 for version 4.</summary>
    public int SectorSize { get; }

    /// <summary>Gets the sectors that hold the FAT, in FAT order.</summary>
    public IReadOnlyList<uint> FatSectors { get; }

    /// <summary>Gets the DIFAT sectors (those beyond the 109 entries of the header), in chain order.</summary>
    public IReadOnlyList<uint> DifatSectors { get; }

    /// <summary>Gets the sectors of the directory, in chain order.</summary>
    public IReadOnlyList<uint> DirectorySectors { get; }

    /// <summary>Gets the sectors of the mini FAT, in chain order.</summary>
    public IReadOnlyList<uint> MiniFatSectors { get; }

    /// <summary>Gets the sectors of the mini stream (the data of the root entry), in chain order.</summary>
    public IReadOnlyList<uint> MiniStreamSectors { get; }

    /// <summary>Returns the file offset of a sector: the header occupies the first sector, so sector 0 starts at one sector size.</summary>
    /// <param name="sector">The sector number.</param>
    /// <returns>The offset.</returns>
    public long SectorOffset(uint sector)
    {
        return (sector + 1L) * SectorSize;
    }

    /// <summary>Returns the directory ID of an entry.</summary>
    /// <param name="entry">An entry of the builder.</param>
    /// <returns>The index of its directory entry.</returns>
    public int GetDirectoryId(CfbEntrySpec entry)
    {
        return _ids[entry];
    }

    /// <summary>Returns the file offset of the 128-byte directory entry of an entry (the directory sectors are contiguous).</summary>
    /// <param name="entry">An entry of the builder.</param>
    /// <returns>The offset.</returns>
    public long DirectoryEntryOffset(CfbEntrySpec entry)
    {
        return SectorOffset(DirectorySectors[0]) + (long)_ids[entry] * DirectoryEntrySize;
    }

    /// <summary>Returns the start sector the builder computed for an entry (ignoring overrides): a sector, or a mini sector for mini stream data.</summary>
    /// <param name="entry">An entry of the builder.</param>
    /// <returns>The start sector, or 0xFFFFFFFE for an empty stream.</returns>
    public uint GetStartSector(CfbEntrySpec entry)
    {
        return _startSectors[entry];
    }

    /// <summary>Returns a copy of the file bytes.</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToArray()
    {
        return (byte[])_bytes.Clone();
    }
}
