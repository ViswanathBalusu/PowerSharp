// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Testing.Tests.Builders;

/// <summary>One directory entry as read by <see cref="MinimalCfbReader"/> ([MS-CFB] 2.6.1).</summary>
internal sealed record CfbDirectoryRecord(
    int Id,
    string Name,
    int NameLength,
    byte ObjectType,
    byte Color,
    uint Left,
    uint Right,
    uint Child,
    uint StartSector,
    ulong Size);

/// <summary>
/// A small, strict compound file reader used only by tests (TR-TST-010). It shares no code with
/// <c>CfbBuilder</c>: it parses the header, DIFAT, FAT, mini FAT and directory, follows chains, reads streams and
/// checks the red-black rules of the sibling trees. It throws <see cref="InvalidDataException"/> on any structural error.
/// </summary>
internal sealed class MinimalCfbReader
{
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint FreeSector = 0xFFFFFFFF;
    private const uint NoStream = 0xFFFFFFFF;

    private readonly byte[] _file;
    private readonly uint[] _fat;
    private readonly uint[] _miniFat;
    private readonly uint _miniCutoff;

    private MinimalCfbReader(byte[] file)
    {
        _file = file;
        if (file.Length < 512 || !file.AsSpan(0, 8).SequenceEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }))
        {
            throw new InvalidDataException("Not a compound file: bad signature.");
        }

        MinorVersion = U16(24);
        MajorVersion = U16(26);
        if (MajorVersion is not (3 or 4))
        {
            throw new InvalidDataException($"Unsupported major version {MajorVersion}.");
        }

        int sectorShift = U16(30);
        SectorSize = 1 << sectorShift;
        if (SectorSize != (MajorVersion == 3 ? 512 : 4096) || U16(28) != 0xFFFE || U16(32) != 6)
        {
            throw new InvalidDataException("Inconsistent sector shift, byte order or mini sector shift.");
        }

        FatSectorCount = U32(44);
        FirstDirectorySector = U32(48);
        _miniCutoff = U32(56);
        FirstMiniFatSector = U32(60);
        MiniFatSectorCount = U32(64);
        FirstDifatSector = U32(68);
        DifatSectorCount = U32(72);

        List<uint> fatSectors = [];
        for (int i = 0; i < 109 && fatSectors.Count < FatSectorCount; i++)
        {
            fatSectors.Add(U32(76 + (i * 4)));
        }

        uint difat = FirstDifatSector;
        for (uint d = 0; d < DifatSectorCount; d++)
        {
            long offset = SectorOffset(difat);
            for (int i = 0; i < (SectorSize / 4) - 1 && fatSectors.Count < FatSectorCount; i++)
            {
                fatSectors.Add(U32(offset + (i * 4)));
            }

            difat = U32(offset + SectorSize - 4);
        }

        if (difat != EndOfChain)
        {
            throw new InvalidDataException("The DIFAT chain does not end with ENDOFCHAIN.");
        }

        if (fatSectors.Count != FatSectorCount)
        {
            throw new InvalidDataException("The DIFAT lists fewer FAT sectors than the header says.");
        }

        _fat = ReadTable(fatSectors);
        _miniFat = ReadTable(Chain(FirstMiniFatSector));
        FatSectors = fatSectors;

        Directory = ReadDirectory();
    }

    public int MajorVersion { get; }

    public int MinorVersion { get; }

    public int SectorSize { get; }

    public uint FatSectorCount { get; }

    public uint FirstDirectorySector { get; }

    public uint FirstMiniFatSector { get; }

    public uint MiniFatSectorCount { get; }

    public uint FirstDifatSector { get; }

    public uint DifatSectorCount { get; }

    public IReadOnlyList<uint> FatSectors { get; }

    public IReadOnlyList<uint> Fat => _fat;

    public IReadOnlyList<uint> MiniFat => _miniFat;

    public IReadOnlyList<CfbDirectoryRecord> Directory { get; }

    public static MinimalCfbReader Parse(byte[] file)
    {
        return new(file);
    }
    /// <summary>Follows a FAT chain, failing on loops, free sectors and sectors outside the file.</summary>
    public List<uint> Chain(uint start)
    {
        List<uint> sectors = [];
        HashSet<uint> seen = [];
        uint current = start;
        while (current != EndOfChain)
        {
            if (current > 0xFFFFFFFA || current >= _fat.Length || !seen.Add(current))
            {
                throw new InvalidDataException($"Bad sector {current:X8} in a chain.");
            }

            sectors.Add(current);
            current = _fat[current];
            if (current == FreeSector)
            {
                throw new InvalidDataException("A chain runs into a free sector.");
            }
        }

        return sectors;
    }

    /// <summary>Reads a stream (or the mini stream for the root entry) by directory ID.</summary>
    public byte[] ReadStream(int id)
    {
        CfbDirectoryRecord entry = Directory[id];
        if (entry.ObjectType == 5)
        {
            return ReadRegular(entry.StartSector, entry.Size);
        }

        if (entry.ObjectType != 2)
        {
            throw new InvalidDataException($"Entry {id} is not a stream.");
        }

        if (entry.Size < _miniCutoff)
        {
            return ReadMini(entry.StartSector, entry.Size);
        }

        return ReadRegular(entry.StartSector, entry.Size);
    }

    /// <summary>Finds an entry by path such as <c>Storage/Stream</c> below the root, comparing names the way [MS-CFB] orders them.</summary>
    public CfbDirectoryRecord? Find(string path)
    {
        CfbDirectoryRecord current = Directory[0];
        foreach (string part in path.Split('/'))
        {
            CfbDirectoryRecord? next = Siblings(current.Child).FirstOrDefault(e => e.Name == part);
            if (next is null)
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    /// <summary>The in-order list of the sibling tree starting at <paramref name="root"/>.</summary>
    public List<CfbDirectoryRecord> Siblings(uint root)
    {
        List<CfbDirectoryRecord> result = [];
        HashSet<uint> seen = [];
        void Walk(uint id)
        {
            if (id == NoStream)
            {
                return;
            }

            if (id >= Directory.Count || !seen.Add(id))
            {
                throw new InvalidDataException($"Bad or repeated directory ID {id} in a sibling tree.");
            }

            Walk(Directory[(int)id].Left);
            result.Add(Directory[(int)id]);
            Walk(Directory[(int)id].Right);
        }

        Walk(root);
        return result;
    }

    /// <summary>Checks the red-black rules and the name order of the sibling tree of every storage; returns nothing or throws.</summary>
    public void ValidateTrees()
    {
        if (Directory[0].ObjectType != 5 || Directory[0].Color != 1)
        {
            throw new InvalidDataException("The root entry must be of type 5 and black.");
        }

        foreach (CfbDirectoryRecord storage in Directory.Where(static e => e.ObjectType is 1 or 5))
        {
            if (storage.Child == NoStream)
            {
                continue;
            }

            CfbDirectoryRecord root = Directory[(int)storage.Child];
            if (root.Color != 1)
            {
                throw new InvalidDataException($"The root of the tree below entry {storage.Id} is not black.");
            }

            List<CfbDirectoryRecord> ordered = Siblings(storage.Child);
            BlackHeight(storage.Child);
            for (int i = 1; i < ordered.Count; i++)
            {
                if (CompareNames(ordered[i - 1].Name, ordered[i].Name) >= 0)
                {
                    throw new InvalidDataException($"Siblings '{ordered[i - 1].Name}' and '{ordered[i].Name}' are out of order.");
                }
            }
        }
    }

    private static int CompareNames(string a, string b)
    {
        return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a.ToUpperInvariant(), b.ToUpperInvariant());
    }

    private int BlackHeight(uint id)
    {
        if (id == NoStream)
        {
            return 1;
        }

        CfbDirectoryRecord node = Directory[(int)id];
        if (node.Color > 1)
        {
            throw new InvalidDataException($"Entry {id} has color {node.Color}.");
        }

        if (node.Color == 0)
        {
            foreach (uint sibling in new[] { node.Left, node.Right })
            {
                if (sibling != NoStream && Directory[(int)sibling].Color == 0)
                {
                    throw new InvalidDataException($"Red entry {id} has a red child.");
                }
            }
        }

        int left = BlackHeight(node.Left);
        int right = BlackHeight(node.Right);
        if (left != right)
        {
            throw new InvalidDataException($"Entry {id} has unequal black heights ({left} and {right}).");
        }

        return left + (node.Color == 1 ? 1 : 0);
    }

    private long SectorOffset(uint sector)
    {
        return (sector + 1L) * SectorSize;
    }

    private ushort U16(long offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(_file.AsSpan((int)offset));
    }

    private uint U32(long offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(_file.AsSpan((int)offset));
    }

    private uint[] ReadTable(List<uint> sectors)
    {
        int perSector = SectorSize / 4;
        uint[] table = new uint[sectors.Count * perSector];
        for (int s = 0; s < sectors.Count; s++)
        {
            for (int i = 0; i < perSector; i++)
            {
                table[(s * perSector) + i] = U32(SectorOffset(sectors[s]) + (i * 4));
            }
        }

        return table;
    }

    private byte[] ReadRegular(uint start, ulong size)
    {
        if (size == 0)
        {
            return [];
        }

        List<uint> chain = Chain(start);
        if ((ulong)chain.Count * (ulong)SectorSize < size)
        {
            throw new InvalidDataException("The chain is shorter than the stream size.");
        }

        byte[] data = new byte[size];
        for (int i = 0; i * SectorSize < (long)size; i++)
        {
            int count = (int)Math.Min(SectorSize, (long)size - ((long)i * SectorSize));
            _file.AsSpan((int)SectorOffset(chain[i]), count).CopyTo(data.AsSpan(i * SectorSize));
        }

        return data;
    }

    private byte[] ReadMini(uint start, ulong size)
    {
        if (size == 0)
        {
            return [];
        }

        byte[] miniStream = ReadStream(0);
        List<uint> chain = [];
        HashSet<uint> seen = [];
        uint current = start;
        while (current != EndOfChain)
        {
            if (current >= _miniFat.Length || !seen.Add(current))
            {
                throw new InvalidDataException($"Bad mini sector {current:X8}.");
            }

            chain.Add(current);
            current = _miniFat[current];
        }

        if ((ulong)chain.Count * 64 < size)
        {
            throw new InvalidDataException("The mini chain is shorter than the stream size.");
        }

        byte[] data = new byte[size];
        for (int i = 0; i * 64 < (long)size; i++)
        {
            int count = (int)Math.Min(64, (long)size - (i * 64L));
            miniStream.AsSpan((int)(chain[i] * 64L), count).CopyTo(data.AsSpan(i * 64));
        }

        return data;
    }

    private List<CfbDirectoryRecord> ReadDirectory()
    {
        byte[] raw = ReadRegular(FirstDirectorySector, (ulong)Chain(FirstDirectorySector).Count * (ulong)SectorSize);
        List<CfbDirectoryRecord> entries = [];
        for (int i = 0; i * 128 < raw.Length; i++)
        {
            ReadOnlySpan<byte> e = raw.AsSpan(i * 128, 128);
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(e[64..]);
            if (nameLength > 64 || (nameLength % 2) != 0)
            {
                throw new InvalidDataException($"Entry {i} has the bad name length {nameLength}.");
            }

            string name = nameLength == 0 ? string.Empty : Encoding.Unicode.GetString(e[..(nameLength - 2)]);
            entries.Add(new CfbDirectoryRecord(
                i,
                name,
                nameLength,
                e[66],
                e[67],
                BinaryPrimitives.ReadUInt32LittleEndian(e[68..]),
                BinaryPrimitives.ReadUInt32LittleEndian(e[72..]),
                BinaryPrimitives.ReadUInt32LittleEndian(e[76..]),
                BinaryPrimitives.ReadUInt32LittleEndian(e[116..]),
                BinaryPrimitives.ReadUInt64LittleEndian(e[120..])));
        }

        return entries;
    }
}
