// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// A structure-aware mutator for compound files ([MS-CFB], the container of PPT and of OLE objects; FR-TST-212): header fields, sector
/// shifts, FAT, DIFAT and mini FAT entries and chains (cycles, cuts, cross-links, unused and out-of-range sectors), directory links, sizes
/// and fields, and whole sectors. It parses the file as far as it is parseable, so a mutation lands on a FAT sector, a directory entry or
/// a DIFAT link and not at a random offset, and it applies to every file with the compound file signature, however damaged.
/// </summary>
/// <remarks>The mutator is a deterministic function of the input and of the generator of the <see cref="MutationContext"/>.</remarks>
public sealed class CfbMutator : IMutator
{
    private static readonly byte[] s_signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    private static readonly StructureOperation<CfbModel>[] s_operations =
    [
        HeaderField,
        SectorShift,
        FatEntry,
        ChainCycle,
        ChainCut,
        ChainCross,
        DifatSlot,
        DifatChain,
        MiniFatEntry,
        DirectoryLink,
        DirectorySize,
        DirectoryField,
        DirectoryReorder,
        SectorLayout,
    ];

    private static readonly (int Offset, int Size)[] s_headerFields =
    [
        (0x18, 2), (0x1A, 2), (0x1C, 2), (0x1E, 2), (0x20, 2), (0x28, 4), (0x2C, 4), (0x30, 4), (0x34, 4), (0x38, 4), (0x3C, 4),
        (0x40, 4), (0x44, 4), (0x48, 4),
    ];

    /// <inheritdoc/>
    public string Name => "cfb";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.Cfb;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var model = CfbModel.TryCreate(input.ToArray());
        if (model is null || !StructureBytes.Apply(model, s_operations, context))
        {
            return StructureBytes.Fallback(input, context, s_signature);
        }

        return StructureBytes.Cap(model.Data, context.MaxLength);
    }

    /// <summary>A header field: versions, byte order, shifts, counts, start sectors and the mini stream cutoff.</summary>
    private static bool HeaderField(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        (int offset, int size) = StructureBytes.Pick(r, s_headerFields);
        uint count = (uint)m.SectorCount;
        uint value = StructureBytes.Boundary(
            r,
            size * 8,
            [CfbModel.EndOfChain, CfbModel.Free, CfbModel.FatSector, CfbModel.DifatSector, CfbModel.MaxRegular, CfbModel.MaxRegular + 1, count, count + 1, unchecked(count - 1), 109, 110]);
        StructureBytes.Put(m.Data, offset, size, value, bigEndian: false);
        return true;
    }

    /// <summary>The sector shift and the mini sector shift, with the major version matching the sector size now and then.</summary>
    private static bool SectorShift(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        ushort[] shifts = [0, 1, 7, 8, 9, 10, 11, 12, 13, 15, 16, 17, 31, 32, 255, 0xFFFF];
        ushort shift = StructureBytes.Pick(r, shifts);
        StructureBytes.Put(m.Data, 0x1E, 2, shift, bigEndian: false);
        if (r.OneIn(2))
        {
            ushort[] miniShifts = [0, 1, 5, 6, 7, 8, 9, 10, 16, 63];
            StructureBytes.Put(m.Data, 0x20, 2, StructureBytes.Pick(r, miniShifts), bigEndian: false);
        }

        if (r.OneIn(2) && shift is 9 or 12)
        {
            StructureBytes.Put(m.Data, 0x1A, 2, shift == 9 ? 3u : 4u, bigEndian: false);
        }

        return true;
    }

    /// <summary>One FAT entry: an end of chain, a free or special marker, a self link, a neighbour or a sector beyond the file.</summary>
    private static bool FatEntry(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<uint> fat = m.FatSectors();
        if (fat.Count == 0)
        {
            return false;
        }

        uint entries = (uint)(fat.Count * (m.SectorSize / 4));
        uint index = r.OneIn(2) && RandomChain(m, fat, r) is { Count: > 0 } chain
            ? chain[r.Next(chain.Count)]
            : (uint)r.Next(Math.Max(1, Math.Min((int)Math.Min(entries, int.MaxValue), m.SectorCount + 2)));
        uint value = StructureBytes.Boundary(
            r,
            32,
            [CfbModel.EndOfChain, CfbModel.Free, CfbModel.FatSector, CfbModel.DifatSector, 0xFFFFFFFB, CfbModel.MaxRegular, index, index + 1, unchecked(index - 1), (uint)m.SectorCount, entries, (uint)r.Next(Math.Max(1, m.SectorCount))]);
        return m.TrySetFat(fat, index, value);
    }

    /// <summary>Links the end of a chain back to one of its sectors: a cycle in the directory, the mini FAT or a stream.</summary>
    private static bool ChainCycle(CfbModel m, MutationContext c)
    {
        List<uint> fat = m.FatSectors();
        List<uint> chain = RandomChain(m, fat, c.Random);
        return chain.Count > 0 && m.TrySetFat(fat, chain[^1], chain[c.Random.Next(chain.Count)]);
    }

    /// <summary>Ends a chain early, frees one of its sectors or marks it as a FAT sector.</summary>
    private static bool ChainCut(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<uint> fat = m.FatSectors();
        List<uint> chain = RandomChain(m, fat, r);
        if (chain.Count == 0)
        {
            return false;
        }

        uint[] markers = [CfbModel.EndOfChain, CfbModel.Free, CfbModel.FatSector, CfbModel.DifatSector];
        return m.TrySetFat(fat, chain[r.Next(chain.Count)], StructureBytes.Pick(r, markers));
    }

    /// <summary>Links the end of one chain into another: two streams that share sectors, or a stream that runs into the directory.</summary>
    private static bool ChainCross(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<uint> fat = m.FatSectors();
        List<uint> from = RandomChain(m, fat, r);
        List<uint> to = RandomChain(m, fat, r);
        return from.Count > 0 && to.Count > 0 && m.TrySetFat(fat, from[^1], to[r.Next(to.Count)]);
    }

    /// <summary>One of the 109 DIFAT entries of the header.</summary>
    private static bool DifatSlot(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int slot = r.OneIn(4) ? r.Next(109) : r.Next(Math.Min(109, (int)Math.Min(m.U32(0x2C), 108u) + 2));
        uint value = StructureBytes.Boundary(
            r,
            32,
            [CfbModel.Free, CfbModel.EndOfChain, CfbModel.FatSector, CfbModel.DifatSector, 0, m.U32(0x30), m.U32(0x4C), (uint)m.SectorCount, CfbModel.MaxRegular]);
        StructureBytes.Put(m.Data, 0x4C + (4 * slot), 4, value, bigEndian: false);
        return true;
    }

    /// <summary>
    /// The chain of DIFAT sectors: an entry or the next link of the first DIFAT sector, which the mutator appends when the file has none
    /// (a file with 109 FAT sectors or fewer does not need one, and a reader still has to cope with it).
    /// </summary>
    private static bool DifatChain(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int size = m.SectorSize;
        uint first = m.U32(0x44);
        if (!m.SectorFits(first))
        {
            int padded = (int)Math.Min(int.MaxValue / 2, ((long)m.Data.Length + size - 1) / size * size);
            if (padded < size || padded + size > c.MaxLength)
            {
                return false;
            }

            byte[] data = new byte[padded + size];
            m.Data.CopyTo(data, 0);
            Array.Fill(data, (byte)0xFF, m.Data.Length, data.Length - m.Data.Length);
            m.Data = data;
            first = (uint)((padded / size) - 1);
            m.Put32(0x44, first);
            m.Put32(0x48, 1);
            List<uint> fat = m.FatSectors();
            if (fat.Count > 0)
            {
                StructureBytes.Put(m.Data, padded, 4, fat[0], bigEndian: false);
            }
        }

        int sectorOffset = (int)m.SectorOffset(first);
        int perSector = (size / 4) - 1;
        uint[] extras = [CfbModel.EndOfChain, CfbModel.Free, first, 0, m.U32(0x30), (uint)m.SectorCount, CfbModel.MaxRegular];
        if (r.OneIn(2))
        {
            StructureBytes.Put(m.Data, sectorOffset + (4 * perSector), 4, StructureBytes.Boundary(r, 32, extras), bigEndian: false);
        }
        else
        {
            StructureBytes.Put(m.Data, sectorOffset + (4 * r.Next(perSector)), 4, StructureBytes.Boundary(r, 32, extras), bigEndian: false);
        }

        return true;
    }

    /// <summary>One mini FAT entry.</summary>
    private static bool MiniFatEntry(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<uint> fat = m.FatSectors();
        List<uint> sectors = m.Chain(fat, m.U32(0x3C));
        if (sectors.Count == 0 || !m.SectorFits(sectors[0]))
        {
            return false;
        }

        int perSector = m.SectorSize / 4;
        int entries = sectors.Count * perSector;
        int index = r.Next(Math.Min(entries, 128));
        long offset = m.SectorOffset(sectors[index / perSector]) + (4L * (index % perSector));
        if (!m.SectorFits(sectors[index / perSector]))
        {
            return false;
        }

        uint value = StructureBytes.Boundary(r, 32, [CfbModel.EndOfChain, CfbModel.Free, CfbModel.FatSector, (uint)index, (uint)index + 1, unchecked((uint)index - 1), (uint)entries, CfbModel.MaxRegular]);
        StructureBytes.Put(m.Data, (int)offset, 4, value, bigEndian: false);
        return true;
    }

    /// <summary>A sibling or child link of a directory entry: no stream, itself, the root, a neighbour, an entry beyond the directory.</summary>
    private static bool DirectoryLink(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> entries = m.DirectoryEntries(m.FatSectors());
        if (entries.Count == 0)
        {
            return false;
        }

        int index = m.PickAllocatedEntry(entries, r);
        uint count = (uint)entries.Count;
        uint value = StructureBytes.Boundary(
            r,
            32,
            [CfbModel.NoStream, (uint)index, 0, count, count + 1, CfbModel.MaxRegular, (uint)r.Next(entries.Count), (uint)r.Next(entries.Count), unchecked((uint)index - 1), (uint)index + 1]);
        m.Put32(entries[index] + 0x44 + (4 * r.Next(3)), value);
        return true;
    }

    /// <summary>The stream size and the start sector of a directory entry, around the mini stream cutoff and the file length.</summary>
    private static bool DirectorySize(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> entries = m.DirectoryEntries(m.FatSectors());
        if (entries.Count == 0)
        {
            return false;
        }

        int entry = entries[m.PickAllocatedEntry(entries, r)];
        if (r.OneIn(3))
        {
            uint start = StructureBytes.Boundary(r, 32, [CfbModel.EndOfChain, CfbModel.Free, 0, (uint)m.SectorCount, (uint)r.Next(Math.Max(1, m.SectorCount)), m.U32(0x30), m.U32(0x3C)]);
            m.Put32(entry + 0x74, start);
            return true;
        }

        uint length = (uint)m.Data.Length;
        uint[] sizes = [0, 1, 63, 64, 65, 511, 512, 513, 4095, 4096, 4097, m.U32(0x38), length, length + 1, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF];
        uint low = StructureBytes.Boundary(r, 32, sizes);
        m.Put32(entry + 0x78, low);
        if (r.OneIn(4))
        {
            m.Put32(entry + 0x7C, StructureBytes.Boundary(r, 32, [0, 1, 0x80000000, 0xFFFFFFFF]));
        }

        return true;
    }

    /// <summary>Another field of a directory entry: object type, color, name length, name, class id, state bits or time stamps.</summary>
    private static bool DirectoryField(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> entries = m.DirectoryEntries(m.FatSectors());
        if (entries.Count == 0)
        {
            return false;
        }

        int entry = entries[m.PickAllocatedEntry(entries, r)];
        switch (r.Next(7))
        {
            case 0:
                m.Data[entry + 0x42] = (byte)StructureBytes.Boundary(r, 8, [0, 1, 2, 3, 4, 5, 6]);
                break;
            case 1:
                m.Data[entry + 0x43] = (byte)StructureBytes.Boundary(r, 8, [0, 1, 2]);
                break;
            case 2:
                StructureBytes.Put(m.Data, entry + 0x40, 2, StructureBytes.Boundary(r, 16, [0, 1, 2, 3, 62, 64, 65, 66, 0xFFFF]), bigEndian: false);
                break;
            case 3:
                MutateName(m.Data, entry, r);
                break;
            case 4:
                m.Data[entry + 0x50 + r.Next(16)] ^= (byte)(1 << r.Next(8));
                break;
            case 5:
                m.Put32(entry + 0x60, StructureBytes.Boundary(r, 32));
                break;
            default:
                m.Data[entry + 0x64 + r.Next(16)] = (byte)StructureBytes.Boundary(r, 8);
                break;
        }

        return true;
    }

    private static void MutateName(byte[] data, int entry, FuzzRandom r)
    {
        switch (r.Next(4))
        {
            case 0:
                // No terminator: the 64 bytes are all used.
                for (int i = 0; i < 64; i += 2)
                {
                    if (data[entry + i] == 0 && data[entry + i + 1] == 0)
                    {
                        data[entry + i] = (byte)'x';
                    }
                }

                break;
            case 1:
                // A NUL in the middle of the name.
                data[entry + (2 * r.Next(31))] = 0;
                data[entry + (2 * r.Next(31)) + 1] = 0;
                break;
            case 2:
                // A lone surrogate.
                int unit = 2 * r.Next(31);
                data[entry + unit] = 0x00;
                data[entry + unit + 1] = (byte)(r.OneIn(2) ? 0xD8 : 0xDC);
                break;
            default:
                // A character that storage names forbid.
                char[] forbidden = ['/', '\\', ':', '!', '\u0001', '\u0005'];
                data[entry + (2 * r.Next(31))] = (byte)StructureBytes.Pick(r, forbidden);
                break;
        }
    }

    /// <summary>Swaps two directory entries, copies one over another (two entries with one name), frees one or makes a second root.</summary>
    private static bool DirectoryReorder(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> entries = m.DirectoryEntries(m.FatSectors());
        if (entries.Count < 2)
        {
            return false;
        }

        int a = entries[r.Next(entries.Count)];
        int b = entries[r.Next(entries.Count)];
        switch (r.Next(4))
        {
            case 0:
                byte[] first = m.Data.AsSpan(a, 128).ToArray();
                m.Data.AsSpan(b, 128).CopyTo(m.Data.AsSpan(a, 128));
                first.CopyTo(m.Data.AsSpan(b, 128));
                break;
            case 1:
                m.Data.AsSpan(a, 128).CopyTo(m.Data.AsSpan(b, 128));
                break;
            case 2:
                m.Data[a + 0x42] = 0;
                break;
            default:
                m.Data[a + 0x42] = 5;
                break;
        }

        return true;
    }

    /// <summary>The sector layout of the file: swapped, duplicated, zeroed, truncated or extended sectors.</summary>
    private static bool SectorLayout(CfbModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int count = m.SectorCount;
        int size = m.SectorSize;
        if (count == 0)
        {
            return false;
        }

        uint a = (uint)r.Next(count);
        uint b = (uint)r.Next(count);
        switch (r.Next(5))
        {
            case 0 when m.SectorFits(a) && m.SectorFits(b) && a != b:
                byte[] copy = m.Data.AsSpan((int)m.SectorOffset(a), size).ToArray();
                m.Data.AsSpan((int)m.SectorOffset(b), size).CopyTo(m.Data.AsSpan((int)m.SectorOffset(a), size));
                copy.CopyTo(m.Data.AsSpan((int)m.SectorOffset(b), size));
                return true;
            case 1 when m.SectorFits(a):
                m.Data = StructureBytes.Splice(m.Data, m.Data.Length, 0, m.Data.AsSpan((int)m.SectorOffset(a), size));
                return true;
            case 2 when m.SectorFits(a):
                m.Data.AsSpan((int)m.SectorOffset(a), size).Clear();
                return true;
            case 3:
                m.Data = m.Data[..(int)Math.Min(m.Data.Length - 1, size * (1L + a) - (r.OneIn(2) ? 0 : 1 + r.Next(size - 1)))];
                return true;
            case 4:
                m.Data = StructureBytes.Splice(m.Data, m.Data.Length, 0, StructureBytes.RandomBytes(r, 1 + r.Next(size - 1)));
                return true;
            default:
                return false;
        }
    }

    /// <summary>A random chain: the directory, the mini FAT, or the sectors of a stream.</summary>
    private static List<uint> RandomChain(CfbModel m, List<uint> fat, FuzzRandom r)
    {
        switch (r.Next(4))
        {
            case 0:
                return m.Chain(fat, m.U32(0x30));
            case 1:
                return m.Chain(fat, m.U32(0x3C));
            default:
                List<int> entries = m.DirectoryEntries(fat);
                return entries.Count == 0 ? m.Chain(fat, m.U32(0x30)) : m.Chain(fat, m.U32(entries[r.Next(entries.Count)] + 0x74));
        }
    }
}

/// <summary>The part of a compound file that the mutator navigates: header fields, FAT, DIFAT and directory, read as far as the bytes allow.</summary>
internal sealed class CfbModel : IStructureModel
{
    public const uint EndOfChain = 0xFFFFFFFE;
    public const uint Free = 0xFFFFFFFF;
    public const uint FatSector = 0xFFFFFFFD;
    public const uint DifatSector = 0xFFFFFFFC;
    public const uint MaxRegular = 0xFFFFFFFA;
    public const uint NoStream = 0xFFFFFFFF;

    private const int HeaderSize = 512;
    private const int DirectoryEntrySize = 128;
    private const int MaxChain = 1 << 16;
    private const int MaxFatSectors = 1 << 12;
    private const int MaxDirectoryEntries = 1 << 14;

    private static readonly byte[] s_signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    private CfbModel(byte[] data)
    {
        Data = data;
    }

    public byte[] Data { get; set; }

    /// <summary>Gets the sector shift of the header when it is plausible (7 to 16), else 9: a mutated shift must not stop the model from reading the file.</summary>
    public int SectorShift
    {
        get
        {
            int shift = U16(0x1E);
            return shift is >= 7 and <= 16 ? shift : 9;
        }
    }

    public int SectorSize => 1 << SectorShift;

    /// <summary>Gets the number of sectors after the header, a partial one included.</summary>
    public int SectorCount => (int)Math.Max(0, (((long)Data.Length + SectorSize - 1) / SectorSize) - 1);

    public static CfbModel? TryCreate(byte[] data)
    {
        return data.Length >= HeaderSize && data.AsSpan(0, 8).SequenceEqual(s_signature) ? new CfbModel(data) : null;
    }

    public uint U32(int offset)
    {
        return StructureBytes.U32(Data, offset, bigEndian: false);
    }

    public ushort U16(int offset)
    {
        return StructureBytes.U16(Data, offset, bigEndian: false);
    }

    public void Put32(int offset, uint value)
    {
        StructureBytes.Put(Data, offset, 4, value, bigEndian: false);
    }

    public long SectorOffset(uint id)
    {
        return ((long)id + 1) << SectorShift;
    }

    public bool SectorFits(uint id)
    {
        return id <= MaxRegular && SectorOffset(id) + SectorSize <= Data.Length;
    }

    /// <summary>The sectors that hold the FAT: the header's DIFAT entries, then those of the DIFAT chain; entries that name no sector inside the file are left out.</summary>
    public List<uint> FatSectors()
    {
        List<uint> result = [];
        for (int i = 0; i < 109; i++)
        {
            uint id = U32(0x4C + (4 * i));
            if (SectorFits(id))
            {
                result.Add(id);
            }
        }

        HashSet<uint> seen = [];
        int perSector = (SectorSize / 4) - 1;
        uint next = U32(0x44);
        while (SectorFits(next) && seen.Add(next) && seen.Count <= 256 && result.Count < MaxFatSectors)
        {
            int offset = (int)SectorOffset(next);
            for (int i = 0; i < perSector && result.Count < MaxFatSectors; i++)
            {
                uint id = StructureBytes.U32(Data, offset + (4 * i), bigEndian: false);
                if (SectorFits(id))
                {
                    result.Add(id);
                }
            }

            next = StructureBytes.U32(Data, offset + (4 * perSector), bigEndian: false);
        }

        return result;
    }

    public bool TryGetFat(List<uint> fat, uint index, out uint value)
    {
        int offset = FatEntryOffset(fat, index);
        value = offset < 0 ? 0 : StructureBytes.U32(Data, offset, bigEndian: false);
        return offset >= 0;
    }

    public bool TrySetFat(List<uint> fat, uint index, uint value)
    {
        int offset = FatEntryOffset(fat, index);
        if (offset < 0)
        {
            return false;
        }

        Put32(offset, value);
        return true;
    }

    /// <summary>The sectors of a chain, starting at a sector and following the FAT until a special value, a sector twice or a missing FAT entry.</summary>
    public List<uint> Chain(List<uint> fat, uint start)
    {
        List<uint> chain = [];
        HashSet<uint> seen = [];
        uint id = start;
        while (id <= MaxRegular && chain.Count < MaxChain && seen.Add(id))
        {
            chain.Add(id);
            if (!TryGetFat(fat, id, out uint next))
            {
                break;
            }

            id = next;
        }

        return chain;
    }

    /// <summary>The file offsets of the directory entries, in the order of their ids, as far as the directory sectors lie inside the file.</summary>
    public List<int> DirectoryEntries(List<uint> fat)
    {
        List<int> offsets = [];
        foreach (uint sector in Chain(fat, U32(0x30)))
        {
            if (!SectorFits(sector))
            {
                break;
            }

            int offset = (int)SectorOffset(sector);
            for (int i = 0; i < SectorSize / DirectoryEntrySize && offsets.Count < MaxDirectoryEntries; i++)
            {
                offsets.Add(offset + (i * DirectoryEntrySize));
            }
        }

        return offsets;
    }

    /// <summary>Picks the index of a directory entry, preferring an allocated one.</summary>
    public int PickAllocatedEntry(List<int> entries, FuzzRandom random)
    {
        int index = random.Next(entries.Count);
        for (int attempt = 0; attempt < 4 && Data[entries[index] + 0x42] == 0; attempt++)
        {
            index = random.Next(entries.Count);
        }

        return index;
    }

    private int FatEntryOffset(List<uint> fat, uint index)
    {
        int perSector = SectorSize / 4;
        long sector = index / perSector;
        return sector >= fat.Count ? -1 : (int)(SectorOffset(fat[(int)sector]) + (4L * (index % perSector)));
    }
}
