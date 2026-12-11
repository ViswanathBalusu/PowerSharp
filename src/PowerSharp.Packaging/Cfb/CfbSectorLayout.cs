// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// The sector layout of a compound file that the writer produces ([MS-CFB] sections 2.2 to 2.9, spec 06 FR-PKG-360 and FR-PKG-361):
/// how many sectors each structure takes and where it starts, computed from the number of directory entries and the lengths of the
/// streams alone.
/// </summary>
/// <remarks>
/// <para>
/// After the header the sectors follow in one fixed order: the FAT, the DIFAT sectors when the header's 109 DIFAT entries do not
/// suffice, the directory, the mini FAT, the mini stream, and then the streams of 4,096 bytes or more in directory order. Each
/// structure takes consecutive sectors, so every chain runs from its first sector to its last one, and no sector is free: the only
/// unused bytes are the padding at the end of the last sector of a structure and the FAT entries past the end of the file.
/// </para>
/// <para>
/// The positions are first counted as <em>logical</em> sector numbers, without gaps. The only gap a file can have is the range lock
/// sector of [MS-CFB] section 2.8, the sector that covers the file offsets 0x7FFFFF00 to 0x7FFFFFFF: a version 4 file that reaches
/// that far has it, marked ENDOFCHAIN in the FAT and part of no chain, and every logical sector from that number on moves one sector
/// further (<see cref="ToPhysical"/>). A version 3 file never reaches it: [MS-CFB] section 2.9 limits version 3 files to 2 GB, and the
/// writer keeps them before the range lock sector (<see cref="Version3SectorLimit"/>), switching to version 4 otherwise.
/// </para>
/// <para>
/// Streams shorter than the cutoff of 4,096 bytes live in the mini stream, one 64-byte mini sector chain each, in directory order;
/// the mini stream is the stream of the root entry and takes as many regular sectors as its mini sectors fill. Empty streams take no
/// sector at all. The numbers of FAT and DIFAT sectors depend on each other and on the size of the file, so they are found by
/// iterating to the fixed point, which the growth of both from zero reaches in a few steps.
/// </para>
/// </remarks>
internal sealed class CfbSectorLayout
{
    /// <summary>The size of a mini sector in bytes (mini sector shift 6).</summary>
    public const int MiniSectorSize = 64;

    /// <summary>
    /// The most sectors that a version 3 file has after its header: the sectors before the range lock sector, which starts at file
    /// offset 0x7FFFFE00 with 512-byte sectors, so that the file stays below 2 GB ([MS-CFB] sections 2.8 and 2.9).
    /// </summary>
    public const long Version3SectorLimit = 0x3FFFFE;

    /// <summary>The number of the range lock sector of a version 4 file: the sector at file offset 0x7FFFF000, which covers 0x7FFFFF00.</summary>
    public const long Version4RangeLockSector = 0x7FFFE;

    /// <summary>The most sectors that a file can have after its header: the regular sector numbers 0 to <c>MAXREGSECT</c>.</summary>
    public const long MaxSectorCount = (long)CfbConstants.MaxRegularSector + 1;

    private readonly long[] _streamStarts;

    private CfbSectorLayout(CfbVersion version, int sectorSize, long[] streamStarts)
    {
        Version = version;
        SectorSize = sectorSize;
        _streamStarts = streamStarts;
    }

    /// <summary>Gets the version that the layout is for.</summary>
    public CfbVersion Version { get; }

    /// <summary>Gets the size of a sector in bytes: 512 for version 3, 4,096 for version 4.</summary>
    public int SectorSize { get; }

    /// <summary>Gets the number of 32-bit entries in one FAT, DIFAT or mini FAT sector.</summary>
    public int EntriesPerSector => SectorSize / 4;

    /// <summary>Gets the number of FAT sectors.</summary>
    public long FatSectorCount { get; private set; }

    /// <summary>Gets the number of DIFAT sectors; 0 when the 109 entries of the header list every FAT sector.</summary>
    public long DifatSectorCount { get; private set; }

    /// <summary>Gets the number of directory sectors; at least 1, for the root entry.</summary>
    public long DirectorySectorCount { get; private set; }

    /// <summary>Gets the number of mini FAT sectors; 0 when no stream lives in the mini stream.</summary>
    public long MiniFatSectorCount { get; private set; }

    /// <summary>Gets the number of regular sectors of the mini stream.</summary>
    public long MiniStreamSectorCount { get; private set; }

    /// <summary>Gets the number of mini sectors that the small streams fill; the size of the mini stream is this times 64.</summary>
    public long MiniSectorCount { get; private set; }

    /// <summary>Gets the logical number of the first DIFAT sector (the FAT starts at 0).</summary>
    public long DifatStart => FatSectorCount;

    /// <summary>Gets the logical number of the first directory sector.</summary>
    public long DirectoryStart => DifatStart + DifatSectorCount;

    /// <summary>Gets the logical number of the first mini FAT sector.</summary>
    public long MiniFatStart => DirectoryStart + DirectorySectorCount;

    /// <summary>Gets the logical number of the first sector of the mini stream.</summary>
    public long MiniStreamStart => MiniFatStart + MiniFatSectorCount;

    /// <summary>Gets the logical number of the first sector of the streams of regular sectors.</summary>
    public long StreamsStart => MiniStreamStart + MiniStreamSectorCount;

    /// <summary>Gets the number of sectors in logical numbering: every sector of the file except the range lock sector.</summary>
    public long LogicalSectorCount { get; private set; }

    /// <summary>Gets the number of sectors after the header, including the range lock sector when there is one.</summary>
    public long PhysicalSectorCount { get; private set; }

    /// <summary>Gets the number of the range lock sector when the file reaches it (version 4 only); -1 otherwise.</summary>
    public long RangeLockSector { get; private set; } = -1;

    /// <summary>Gets the length of the file in bytes: the header sector and every other sector.</summary>
    public long FileLength => (PhysicalSectorCount + 1) * SectorSize;

    /// <summary>Gets the number of streams that the layout places.</summary>
    public int StreamCount => _streamStarts.Length;

    /// <summary>Tells whether a stream of a length lives in the mini stream: it is not empty and shorter than the cutoff of 4,096 bytes.</summary>
    /// <param name="length">The length of the stream in bytes.</param>
    /// <returns><see langword="true"/> for a stream of the mini stream.</returns>
    public static bool IsMini(long length)
    {
        return length > 0 && length < CfbConstants.StandardMiniStreamCutoff;
    }

    /// <summary>Computes the layout of a file.</summary>
    /// <param name="version">The version to lay the file out for.</param>
    /// <param name="entryCount">The number of directory entries, the root included; at least 1.</param>
    /// <param name="streamLengths">The lengths of the streams in directory order.</param>
    /// <param name="version4RangeLockSector">The number of the range lock sector of version 4; the format's number except in tests.</param>
    /// <returns>The layout. Its <see cref="PhysicalSectorCount"/> may exceed the limits of the version; the caller checks them.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The version is not defined, the entry count is below 1, or a length is negative.</exception>
    /// <exception cref="OverflowException">The lengths add up to more sectors than a 64-bit number holds.</exception>
    public static CfbSectorLayout Compute(
        CfbVersion version,
        int entryCount,
        ReadOnlySpan<long> streamLengths,
        long version4RangeLockSector = Version4RangeLockSector)
    {
        if (version is not (CfbVersion.V3 or CfbVersion.V4))
        {
            throw new ArgumentOutOfRangeException(nameof(version), version, "The version of a compound file is 3 or 4.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(entryCount, 1);
        int sectorSize = version == CfbVersion.V4 ? 1 << CfbConstants.SectorShiftV4 : 1 << CfbConstants.SectorShiftV3;
        long[] starts = new long[streamLengths.Length];
        var layout = new CfbSectorLayout(version, sectorSize, starts);

        // The mini sectors and the regular data sectors, counted from 0 within their own areas.
        long miniSectors = 0;
        long dataSectors = 0;
        for (int index = 0; index < streamLengths.Length; index++)
        {
            long length = streamLengths[index];
            ArgumentOutOfRangeException.ThrowIfNegative(length, nameof(streamLengths));
            if (length == 0)
            {
                starts[index] = -1;
            }
            else if (IsMini(length))
            {
                starts[index] = miniSectors;
                miniSectors = checked(miniSectors + Units(length, MiniSectorSize));
            }
            else
            {
                starts[index] = dataSectors;
                dataSectors = checked(dataSectors + Units(length, sectorSize));
            }
        }

        int perSector = sectorSize / 4;
        layout.MiniSectorCount = miniSectors;
        layout.DirectorySectorCount = Units(entryCount, sectorSize / CfbConstants.DirectoryEntrySize);
        layout.MiniFatSectorCount = Units(miniSectors, perSector);
        layout.MiniStreamSectorCount = Units(checked(miniSectors * MiniSectorSize), sectorSize);
        long fixedSectors = checked(layout.DirectorySectorCount + layout.MiniFatSectorCount + layout.MiniStreamSectorCount + dataSectors);

        // The FAT covers every sector, its own and those of the DIFAT included; the DIFAT lists the FAT sectors beyond the 109 of the
        // header. Both only grow with each other, so the loop reaches the smallest consistent pair. A version 4 file whose sectors go
        // past the one before the range lock sector reaches it, because the range lock sector then holds file offset 0x7FFFFF00.
        long fat = 0;
        long difat = 0;
        long logical;
        long physical;
        while (true)
        {
            logical = checked(fat + difat + fixedSectors);
            physical = version == CfbVersion.V4 && logical > version4RangeLockSector ? logical + 1 : logical;
            long nextFat = Units(physical, perSector);
            long nextDifat = nextFat > CfbConstants.HeaderDifatEntryCount
                ? Units(nextFat - CfbConstants.HeaderDifatEntryCount, perSector - 1)
                : 0;
            if (nextFat == fat && nextDifat == difat)
            {
                break;
            }

            fat = nextFat;
            difat = nextDifat;
        }

        layout.FatSectorCount = fat;
        layout.DifatSectorCount = difat;
        layout.LogicalSectorCount = logical;
        layout.PhysicalSectorCount = physical;
        layout.RangeLockSector = physical != logical ? version4RangeLockSector : -1;

        // The regular streams follow the mini stream.
        long streamsStart = layout.StreamsStart;
        for (int index = 0; index < starts.Length; index++)
        {
            long length = streamLengths[index];
            if (length > 0 && !IsMini(length))
            {
                starts[index] += streamsStart;
            }
        }

        return layout;
    }

    /// <summary>Gets the number of units that a length needs, rounded up.</summary>
    /// <param name="length">The length; zero or more.</param>
    /// <param name="unit">The size of a unit; more than zero.</param>
    /// <returns>The number of units.</returns>
    public static long Units(long length, long unit)
    {
        return (length / unit) + (length % unit == 0 ? 0 : 1);
    }

    /// <summary>Gets the first sector of a stream: a logical sector number for a stream of regular sectors, a mini sector number for a stream of the mini stream, -1 for an empty stream.</summary>
    /// <param name="index">The position of the stream in directory order.</param>
    /// <returns>The first sector.</returns>
    public long GetStreamStart(int index)
    {
        return _streamStarts[index];
    }

    /// <summary>Gets the sector number in the file of a logical sector number: the same, or one more from the range lock sector on.</summary>
    /// <param name="logical">The logical sector number.</param>
    /// <returns>The sector number that the FAT, the header and the directory store.</returns>
    public long ToPhysical(long logical)
    {
        return RangeLockSector >= 0 && logical >= RangeLockSector ? logical + 1 : logical;
    }
}
