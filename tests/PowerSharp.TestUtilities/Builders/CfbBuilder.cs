// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Testing.Builders;

/// <summary>The compound file version ([MS-CFB] 2.2): 3 uses 512-byte sectors, 4 uses 4096-byte sectors.</summary>
public enum CfbVersion
{
    /// <summary>Major version 3, 512-byte sectors.</summary>
    V3 = 3,

    /// <summary>Major version 4, 4096-byte sectors.</summary>
    V4 = 4,
}

/// <summary>
/// Builds compound files ([MS-CFB]) byte by byte from storages and streams, independently of any PowerSharp reader or
/// writer (FR-TST-320, FR-TST-322). Without overrides the output is a valid version 3 or 4 file: header, DIFAT,
/// FAT, mini FAT, a directory whose sibling trees are valid red-black trees, regular streams and a mini stream.
/// Overrides for header fields, FAT, DIFAT and mini FAT entries, and directory entry fields (links, colors,
/// sizes, start sectors, names) are written exactly, so a test can build the malformed file it needs.
/// </summary>
/// <remarks>
/// Sector layout (file order after the header): FAT sectors, DIFAT sectors, directory, mini FAT, mini stream, then the
/// regular streams in directory order. The layout always uses the standard sizes (cutoff 4096, mini sector 64
/// bytes); header overrides change only what is written to the header.
/// </remarks>
public sealed class CfbBuilder
{
    /// <summary>The highest sector number that names a real sector.</summary>
    public const uint MaxRegularSector = 0xFFFFFFFA;

    /// <summary>The FAT value of a sector that holds DIFAT entries.</summary>
    public const uint DifatSector = 0xFFFFFFFC;

    /// <summary>The FAT value of a sector that holds FAT entries.</summary>
    public const uint FatSector = 0xFFFFFFFD;

    /// <summary>The value that ends a sector chain.</summary>
    public const uint EndOfChain = 0xFFFFFFFE;

    /// <summary>The value of an unused sector or entry.</summary>
    public const uint FreeSector = 0xFFFFFFFF;

    /// <summary>The directory ID that means "none" (a missing sibling or child).</summary>
    public const uint NoStream = 0xFFFFFFFF;

    private const int HeaderSize = 512;
    private const int HeaderDifatEntries = 109;
    private const int DirectoryEntrySize = 128;
    private const int MiniSectorSize = 64;
    private const int MiniStreamCutoffSize = 4096;

    private static readonly byte[] s_signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Initializes a builder with an empty root storage.</summary>
    /// <param name="version">The file version.</param>
    public CfbBuilder(CfbVersion version = CfbVersion.V3)
    {
        Version = version;
        Root = new CfbEntrySpec("Root Entry", CfbEntryKind.Root, []);
    }

    /// <summary>Gets the file version that decides the sector size and the layout.</summary>
    public CfbVersion Version { get; }

    /// <summary>Gets the root storage; add storages and streams to it.</summary>
    public CfbEntrySpec Root { get; }

    /// <summary>Gets or sets bytes appended after the last sector.</summary>
    public byte[] Suffix { get; set; } = [];

    /// <summary>Gets or sets the 8-byte header signature.</summary>
    public byte[]? Signature { get; set; }

    /// <summary>Gets or sets the 16-byte header CLSID.</summary>
    public byte[]? HeaderClsid { get; set; }

    /// <summary>Gets or sets the minor version (default 0x003E).</summary>
    public ushort? MinorVersion { get; set; }

    /// <summary>Gets or sets the major version written to the header (the layout still follows <see cref="Version"/>).</summary>
    public ushort? MajorVersion { get; set; }

    /// <summary>Gets or sets the byte order mark (default 0xFFFE).</summary>
    public ushort? ByteOrder { get; set; }

    /// <summary>Gets or sets the sector shift (default 9 or 12).</summary>
    public ushort? SectorShift { get; set; }

    /// <summary>Gets or sets the mini sector shift (default 6).</summary>
    public ushort? MiniSectorShift { get; set; }

    /// <summary>Gets or sets the 6 reserved header bytes.</summary>
    public byte[]? HeaderReserved { get; set; }

    /// <summary>Gets or sets the "number of directory sectors" (default 0 for version 3, the real count for version 4).</summary>
    public uint? DirectorySectorCount { get; set; }

    /// <summary>Gets or sets the "number of FAT sectors".</summary>
    public uint? FatSectorCount { get; set; }

    /// <summary>Gets or sets the "first directory sector location".</summary>
    public uint? FirstDirectorySector { get; set; }

    /// <summary>Gets or sets the transaction signature number.</summary>
    public uint? TransactionSignature { get; set; }

    /// <summary>Gets or sets the "mini stream cutoff size" written to the header (default 4096).</summary>
    public uint? MiniStreamCutoff { get; set; }

    /// <summary>Gets or sets the "first mini FAT sector location".</summary>
    public uint? FirstMiniFatSector { get; set; }

    /// <summary>Gets or sets the "number of mini FAT sectors".</summary>
    public uint? MiniFatSectorCount { get; set; }

    /// <summary>Gets or sets the "first DIFAT sector location".</summary>
    public uint? FirstDifatSector { get; set; }

    /// <summary>Gets or sets the "number of DIFAT sectors".</summary>
    public uint? DifatSectorCount { get; set; }

    /// <summary>
    /// Gets the DIFAT overrides, by index into the whole DIFAT array: indexes 0 to 108 are the header entries, the next
    /// indexes are the entries of the DIFAT sectors, 127 (version 3) or 1023 (version 4) per sector. The value replaces a FAT sector number or a free marker.
    /// </summary>
    public IDictionary<int, uint> DifatOverrides { get; } = new Dictionary<int, uint>();

    /// <summary>Gets the overrides of the "next DIFAT sector" pointer at the end of each DIFAT sector, by the ordinal of the DIFAT sector.</summary>
    public IDictionary<int, uint> DifatNextOverrides { get; } = new Dictionary<int, uint>();

    /// <summary>Gets the FAT overrides, by sector number; the number must lie inside the FAT sectors the builder allocated.</summary>
    public IDictionary<uint, uint> FatOverrides { get; } = new Dictionary<uint, uint>();

    /// <summary>Gets the mini FAT overrides, by mini sector number; the number must lie inside the mini FAT sectors the builder allocated.</summary>
    public IDictionary<uint, uint> MiniFatOverrides { get; } = new Dictionary<uint, uint>();

    /// <summary>Builds the file.</summary>
    /// <returns>The bytes.</returns>
    public byte[] Build()
    {
        return BuildLayout().ToArray();
    }

    /// <summary>Returns the directory ID the builder assigns to an entry: pre-order of insertion, the root being 0.</summary>
    /// <param name="entry">An entry below <see cref="Root"/>.</param>
    /// <returns>The index of its directory entry.</returns>
    public int GetDirectoryId(CfbEntrySpec entry)
    {
        var ids = new Dictionary<CfbEntrySpec, int>();
        Flatten(Root, [], ids);
        return ids[entry ?? throw new ArgumentNullException(nameof(entry))];
    }

    /// <summary>Builds the file and reports where each structure is.</summary>
    /// <returns>The bytes and the layout.</returns>
    public CfbLayout BuildLayout()
    {
        int sectorSize = Version == CfbVersion.V4 ? 4096 : 512;
        int perSector = sectorSize / 4;

        var entries = new List<CfbEntrySpec>();
        var ids = new Dictionary<CfbEntrySpec, int>();
        Flatten(Root, entries, ids);

        // Place stream data in the mini stream or in regular sectors.
        using var miniData = new MemoryStream();
        var miniFat = new List<uint>();
        var miniStart = new Dictionary<CfbEntrySpec, uint>();
        var regular = new List<CfbEntrySpec>();
        foreach (CfbEntrySpec entry in entries.Where(static e => e.Kind == CfbEntryKind.Stream && e.Data.Length > 0))
        {
            bool mini = entry.Placement switch
            {
                CfbStreamPlacement.MiniStream => true,
                CfbStreamPlacement.RegularSectors => false,
                _ => entry.Data.Length < MiniStreamCutoffSize,
            };

            if (!mini)
            {
                regular.Add(entry);
                continue;
            }

            int count = CeilDiv(entry.Data.Length, MiniSectorSize);
            uint first = (uint)miniFat.Count;
            for (int k = 0; k < count; k++)
            {
                miniFat.Add(k == count - 1 ? EndOfChain : first + (uint)k + 1);
            }

            miniData.Write(entry.Data);
            miniData.Write(new byte[(count * MiniSectorSize) - entry.Data.Length]);
            miniStart[entry] = first;
        }

        int directorySectors = CeilDiv(entries.Count * DirectoryEntrySize, sectorSize);
        int miniFatSectors = CeilDiv(miniFat.Count * 4, sectorSize);
        int miniStreamSectors = CeilDiv((int)miniData.Length, sectorSize);
        int regularSectors = regular.Sum(e => CeilDiv(e.Data.Length, sectorSize));
        int dataSectors = directorySectors + miniFatSectors + miniStreamSectors + regularSectors;

        int fatSectors = 0;
        int difatSectors = 0;
        while (true)
        {
            int neededFat = CeilDiv(dataSectors + fatSectors + difatSectors, perSector);
            int neededDifat = neededFat > HeaderDifatEntries ? CeilDiv(neededFat - HeaderDifatEntries, perSector - 1) : 0;
            if (neededFat == fatSectors && neededDifat == difatSectors)
            {
                break;
            }

            fatSectors = neededFat;
            difatSectors = neededDifat;
        }

        // Sector numbers.
        uint fatFirst = 0;
        uint difatFirst = fatFirst + (uint)fatSectors;
        uint directoryFirst = difatFirst + (uint)difatSectors;
        uint miniFatFirst = directoryFirst + (uint)directorySectors;
        uint miniStreamFirst = miniFatFirst + (uint)miniFatSectors;
        uint regularFirst = miniStreamFirst + (uint)miniStreamSectors;
        int totalSectors = fatSectors + difatSectors + dataSectors;

        var regularStart = new Dictionary<CfbEntrySpec, uint>();
        uint cursor = regularFirst;
        foreach (CfbEntrySpec entry in regular)
        {
            regularStart[entry] = cursor;
            cursor += (uint)CeilDiv(entry.Data.Length, sectorSize);
        }

        // FAT.
        uint[] fat = new uint[fatSectors * perSector];
        Array.Fill(fat, FreeSector);
        for (uint i = 0; i < fatSectors; i++)
        {
            fat[fatFirst + i] = FatSector;
        }

        for (uint i = 0; i < difatSectors; i++)
        {
            fat[difatFirst + i] = DifatSector;
        }

        Chain(fat, directoryFirst, directorySectors);
        Chain(fat, miniFatFirst, miniFatSectors);
        Chain(fat, miniStreamFirst, miniStreamSectors);
        foreach (CfbEntrySpec entry in regular)
        {
            Chain(fat, regularStart[entry], CeilDiv(entry.Data.Length, sectorSize));
        }

        ApplyOverrides(fat, FatOverrides, "FAT");

        // Mini FAT.
        uint[] miniFatArray = new uint[miniFatSectors * perSector];
        Array.Fill(miniFatArray, FreeSector);
        miniFat.CopyTo(miniFatArray);
        ApplyOverrides(miniFatArray, MiniFatOverrides, "mini FAT");

        // DIFAT: the header entries, then the entries of the DIFAT sectors (the last slot of each is the next pointer).
        int difatPerSector = perSector - 1;
        uint[] difat = new uint[HeaderDifatEntries + (difatSectors * difatPerSector)];
        Array.Fill(difat, FreeSector);
        for (int i = 0; i < fatSectors; i++)
        {
            difat[i] = fatFirst + (uint)i;
        }

        foreach (KeyValuePair<int, uint> pair in DifatOverrides)
        {
            if (pair.Key < 0 || pair.Key >= difat.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(DifatOverrides), pair.Key, "The DIFAT index is outside the allocated DIFAT.");
            }

            difat[pair.Key] = pair.Value;
        }

        // Directory.
        uint[] left = new uint[entries.Count];
        uint[] right = new uint[entries.Count];
        uint[] child = new uint[entries.Count];
        byte[] color = new byte[entries.Count];
        Array.Fill(left, NoStream);
        Array.Fill(right, NoStream);
        Array.Fill(child, NoStream);
        Array.Fill(color, (byte)CfbColor.Black);
        foreach (CfbEntrySpec storage in entries.Where(static e => e.Kind != CfbEntryKind.Stream))
        {
            LinkChildren(storage, ids, left, right, child, color);
        }

        var startSectors = new Dictionary<CfbEntrySpec, uint>();
        foreach (CfbEntrySpec entry in entries)
        {
            startSectors[entry] = entry.Kind switch
            {
                CfbEntryKind.Stream => miniStart.TryGetValue(entry, out uint m) ? m
                    : regularStart.TryGetValue(entry, out uint r) ? r : EndOfChain,
                CfbEntryKind.Root => miniStreamSectors > 0 ? miniStreamFirst : EndOfChain,
                _ => 0,
            };
        }

        // Assemble.
        byte[] file = new byte[checked((1 + totalSectors) * sectorSize)];
        Span<byte> header = file.AsSpan(0, HeaderSize);
        WriteHeader(header, directorySectors, fatSectors, directoryFirst, miniFatFirst, miniFatSectors, difatFirst, difatSectors, difat);

        for (int k = 0; k < difatSectors; k++)
        {
            Span<byte> sector = file.AsSpan((int)(((difatFirst + (uint)k + 1L) * sectorSize)), sectorSize);
            for (int slot = 0; slot < difatPerSector; slot++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(sector[(slot * 4)..], difat[HeaderDifatEntries + (k * difatPerSector) + slot]);
            }

            uint next = k == difatSectors - 1 ? EndOfChain : difatFirst + (uint)k + 1;
            if (DifatNextOverrides.TryGetValue(k, out uint overridden))
            {
                next = overridden;
            }

            BinaryPrimitives.WriteUInt32LittleEndian(sector[(difatPerSector * 4)..], next);
        }

        WriteUInt32s(file, fatFirst, sectorSize, fat);
        WriteUInt32s(file, miniFatFirst, sectorSize, miniFatArray);

        for (int i = 0; i < entries.Count; i++)
        {
            long offset = ((directoryFirst + 1L) * sectorSize) + ((long)i * DirectoryEntrySize);
            WriteDirectoryEntry(file.AsSpan((int)offset, DirectoryEntrySize), entries[i], i, left, right, child, color, startSectors[entries[i]], miniData.Length);
        }

        for (int i = entries.Count; i < directorySectors * sectorSize / DirectoryEntrySize; i++)
        {
            Span<byte> free = file.AsSpan((int)(((directoryFirst + 1L) * sectorSize) + ((long)i * DirectoryEntrySize)), DirectoryEntrySize);
            BinaryPrimitives.WriteUInt32LittleEndian(free[68..], NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(free[72..], NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(free[76..], NoStream);
        }

        miniData.ToArray().CopyTo(file, (int)((miniStreamFirst + 1L) * sectorSize));
        foreach (CfbEntrySpec entry in regular)
        {
            entry.Data.CopyTo(file, (int)((regularStart[entry] + 1L) * sectorSize));
        }

        return new CfbLayout(
            [.. file, .. Suffix],
            sectorSize,
            ids,
            startSectors,
            [.. Enumerable.Range(0, fatSectors).Select(i => fatFirst + (uint)i)],
            [.. Enumerable.Range(0, difatSectors).Select(i => difatFirst + (uint)i)],
            [.. Enumerable.Range(0, directorySectors).Select(i => directoryFirst + (uint)i)],
            [.. Enumerable.Range(0, miniFatSectors).Select(i => miniFatFirst + (uint)i)],
            [.. Enumerable.Range(0, miniStreamSectors).Select(i => miniStreamFirst + (uint)i)]);
    }

    private static int CeilDiv(int value, int divisor)
    {
        return (value + divisor - 1) / divisor;
    }

    private static void Flatten(CfbEntrySpec entry, List<CfbEntrySpec> entries, Dictionary<CfbEntrySpec, int> ids)
    {
        ids[entry] = entries.Count;
        entries.Add(entry);
        foreach (CfbEntrySpec child in entry.Children)
        {
            Flatten(child, entries, ids);
        }
    }

    private static void Chain(uint[] fat, uint first, int count)
    {
        for (int i = 0; i < count; i++)
        {
            fat[first + i] = i == count - 1 ? EndOfChain : first + (uint)i + 1;
        }
    }

    private static void ApplyOverrides(uint[] table, IDictionary<uint, uint> overrides, string what)
    {
        foreach (KeyValuePair<uint, uint> pair in overrides)
        {
            if (pair.Key >= table.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(overrides), pair.Key, $"The {what} index is outside the allocated {what} sectors ({table.Length} entries).");
            }

            table[pair.Key] = pair.Value;
        }
    }

    private static void WriteUInt32s(byte[] file, uint firstSector, int sectorSize, uint[] values)
    {
        long offset = (firstSector + 1L) * sectorSize;
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan((int)(offset + (i * 4L)), 4), values[i]);
        }
    }

    private static int CompareNames(CfbEntrySpec a, CfbEntrySpec b)
    {
        int byLength = a.Name.Length.CompareTo(b.Name.Length);
        return byLength != 0
            ? byLength
            : string.CompareOrdinal(a.Name.ToUpperInvariant(), b.Name.ToUpperInvariant());
    }

    /// <summary>Builds the sibling tree of a storage: a balanced binary tree whose deepest level is red when it is not full.</summary>
    private static void LinkChildren(
        CfbEntrySpec storage,
        Dictionary<CfbEntrySpec, int> ids,
        uint[] left,
        uint[] right,
        uint[] child,
        byte[] color)
    {
        List<CfbEntrySpec> kids = [.. storage.Children.Where(static c => !c.Unlinked)];
        if (kids.Count == 0)
        {
            return;
        }

        kids.Sort(CompareNames);
        int deepest = (int)Math.Log2(kids.Count);
        bool full = kids.Count == (1 << (deepest + 1)) - 1;
        child[ids[storage]] = Subtree(0, kids.Count - 1, 0);

        uint Subtree(int low, int high, int depth)
        {
            if (low > high)
            {
                return NoStream;
            }

            int middle = low + ((high - low + 1) / 2);
            int id = ids[kids[middle]];
            color[id] = (byte)(depth == deepest && !full ? CfbColor.Red : CfbColor.Black);
            left[id] = Subtree(low, middle - 1, depth + 1);
            right[id] = Subtree(middle + 1, high, depth + 1);
            return (uint)id;
        }
    }

    private void WriteHeader(
        Span<byte> header,
        int directorySectors,
        int fatSectors,
        uint directoryFirst,
        uint miniFatFirst,
        int miniFatSectors,
        uint difatFirst,
        int difatSectors,
        uint[] difat)
    {
        bool v4 = Version == CfbVersion.V4;
        (Signature ?? s_signature).AsSpan().CopyTo(header);
        HeaderClsid?.AsSpan().CopyTo(header[8..24]);
        BinaryPrimitives.WriteUInt16LittleEndian(header[24..], MinorVersion ?? 0x003E);
        BinaryPrimitives.WriteUInt16LittleEndian(header[26..], MajorVersion ?? (v4 ? (ushort)4 : (ushort)3));
        BinaryPrimitives.WriteUInt16LittleEndian(header[28..], ByteOrder ?? 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(header[30..], SectorShift ?? (v4 ? (ushort)12 : (ushort)9));
        BinaryPrimitives.WriteUInt16LittleEndian(header[32..], MiniSectorShift ?? 6);
        HeaderReserved?.AsSpan().CopyTo(header[34..40]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[40..], DirectorySectorCount ?? (v4 ? (uint)directorySectors : 0));
        BinaryPrimitives.WriteUInt32LittleEndian(header[44..], FatSectorCount ?? (uint)fatSectors);
        BinaryPrimitives.WriteUInt32LittleEndian(header[48..], FirstDirectorySector ?? directoryFirst);
        BinaryPrimitives.WriteUInt32LittleEndian(header[52..], TransactionSignature ?? 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header[56..], MiniStreamCutoff ?? MiniStreamCutoffSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header[60..], FirstMiniFatSector ?? (miniFatSectors > 0 ? miniFatFirst : EndOfChain));
        BinaryPrimitives.WriteUInt32LittleEndian(header[64..], MiniFatSectorCount ?? (uint)miniFatSectors);
        BinaryPrimitives.WriteUInt32LittleEndian(header[68..], FirstDifatSector ?? (difatSectors > 0 ? difatFirst : EndOfChain));
        BinaryPrimitives.WriteUInt32LittleEndian(header[72..], DifatSectorCount ?? (uint)difatSectors);
        for (int i = 0; i < HeaderDifatEntries; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header[(76 + (i * 4))..], difat[i]);
        }
    }

    private static void WriteDirectoryEntry(
        Span<byte> destination,
        CfbEntrySpec entry,
        int id,
        uint[] left,
        uint[] right,
        uint[] child,
        byte[] color,
        uint computedStart,
        long miniStreamLength)
    {
        byte[] name;
        if (entry.NameBytes is { } raw)
        {
            name = raw;
        }
        else
        {
            if (entry.Name.Length > 31)
            {
                throw new ArgumentException($"The name '{entry.Name}' is longer than 31 UTF-16 code units; set NameBytes to write it anyway.");
            }

            name = Encoding.Unicode.GetBytes(entry.Name);
        }

        name.AsSpan(0, Math.Min(name.Length, 64)).CopyTo(destination);
        ushort nameLength = entry.NameLength ?? (entry.NameBytes is null ? checked((ushort)((entry.Name.Length + 1) * 2)) : checked((ushort)Math.Min(name.Length, 64)));
        BinaryPrimitives.WriteUInt16LittleEndian(destination[64..], nameLength);
        destination[66] = entry.ObjectType ?? (byte)entry.Kind;
        destination[67] = entry.Color ?? color[id];
        BinaryPrimitives.WriteUInt32LittleEndian(destination[68..], entry.LeftSibling ?? left[id]);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[72..], entry.RightSibling ?? right[id]);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[76..], entry.ChildId ?? child[id]);
        entry.Clsid?.AsSpan(0, Math.Min(entry.Clsid.Length, 16)).CopyTo(destination[80..96]);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[96..], entry.StateBits ?? 0);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[100..], entry.CreationTime ?? 0);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[108..], entry.ModifiedTime ?? 0);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[116..], entry.StartSector ?? computedStart);
        ulong size = entry.Kind switch
        {
            CfbEntryKind.Stream => (ulong)entry.Data.Length,
            CfbEntryKind.Root => (ulong)miniStreamLength,
            _ => 0,
        };
        BinaryPrimitives.WriteUInt64LittleEndian(destination[120..], entry.Size ?? size);
    }
}
