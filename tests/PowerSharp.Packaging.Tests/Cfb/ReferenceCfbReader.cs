// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>
/// An independent, minimal compound file reader for the tests of T06.04.08 (TR-PKG-011), written from [MS-CFB] alone: it shares no code
/// with <c>PowerSharp.Packaging.Cfb</c> and does not use its constants, name comparison or tree builder. It reads the header, the DIFAT,
/// the FAT, the directory, the mini FAT and the mini stream, and walks the sibling trees with explicit stacks.
/// </summary>
/// <remarks>
/// <para>
/// It has two modes. The lenient mode (<c>strict: false</c>) reads what [MS-CFB] allows a reader to read: free sectors inside the file,
/// chains that are not runs of consecutive sectors, trees that are not red-black trees, a file whose length is not a whole number of
/// sectors (read as if padded with zeros, FR-PKG-339), and in version 3 a size whose upper 32 bits are not zero (FR-PKG-334). A file
/// that cannot be read at all throws <see cref="InvalidDataException"/>. The strict mode, for the output of the PowerSharp writer, also
/// checks the layout of FR-PKG-361: every chain is a run of consecutive sectors (apart from a range lock sector), no sector inside the
/// file is free, the FAT entries past the end of the file are free, and the siblings of every storage are in ascending name order.
/// </para>
/// <para>
/// Damaged files are not its business: it does not repair, and it does not try to read an entry that is not reachable from the root.
/// </para>
/// </remarks>
internal sealed class ReferenceCfbReader
{
    private const uint FreeSect = 0xFFFFFFFF;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint MaxRegularSect = 0xFFFFFFFA;
    private const uint NoStream = 0xFFFFFFFF;

    private readonly byte[] _bytes;
    private readonly bool _strict;
    private readonly long _totalSectors;
    private readonly List<uint> _fatSectors = [];
    private readonly uint _lastDifatNext;
    private readonly Entry?[] _byId;
    private readonly byte[] _miniStream;
    private readonly uint _miniCutoff;

    public ReferenceCfbReader(byte[] bytes, long rangeLockSector = -1, bool strict = true)
    {
        _bytes = bytes;
        _strict = strict;
        if (bytes.Length < 512 || !bytes.AsSpan(0, 8).SequenceEqual((byte[])[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]))
        {
            throw new InvalidDataException("There is no compound file signature.");
        }

        MajorVersion = U16(26);
        int shift = U16(30);
        if (shift is not (9 or 12) || (MajorVersion == 3) != (shift == 9) || (MajorVersion == 4) != (shift == 12))
        {
            throw new InvalidDataException("The version and the sector shift do not agree.");
        }

        SectorSize = 1 << shift;
        if (bytes.Length < SectorSize)
        {
            throw new InvalidDataException("The header sector is cut short.");
        }

        _totalSectors = (bytes.LongLength - SectorSize + SectorSize - 1) / SectorSize;
        _miniCutoff = U32(56);
        int perSector = SectorSize / 4;

        // The DIFAT: 109 entries in the header, then the sectors of the DIFAT chain, each ending with the number of the next one.
        uint fatCount = U32(44);
        for (int i = 0; i < 109; i++)
        {
            uint entry = U32(76 + (i * 4));
            if (entry != FreeSect)
            {
                _fatSectors.Add(entry);
            }
        }

        uint difat = U32(68);
        var seen = new HashSet<uint>();
        for (uint d = 0; d < U32(72) && difat != EndOfChain && difat != FreeSect; d++)
        {
            if (!seen.Add(difat))
            {
                throw new InvalidDataException("The DIFAT chain loops.");
            }

            for (int i = 0; i < perSector - 1; i++)
            {
                uint entry = SectorU32(difat, i);
                if (entry != FreeSect)
                {
                    _fatSectors.Add(entry);
                }
            }

            difat = SectorU32(difat, perSector - 1);
        }

        _lastDifatNext = difat;
        var fat = new List<uint>();
        foreach (uint sector in _fatSectors)
        {
            for (int i = 0; i < perSector; i++)
            {
                fat.Add(SectorU32(sector, i));
            }
        }

        Fat = fat;

        // The directory: 128-byte entries in the chain that starts at the first directory sector.
        byte[] directory = ReadChain(U32(48), long.MaxValue);
        _byId = new Entry?[directory.Length / 128];
        for (int id = 0; id < _byId.Length; id++)
        {
            var entry = new Entry(id, directory.AsSpan(id * 128, 128), MajorVersion == 3);
            if (entry.Type != 0)
            {
                _byId[id] = entry;
                Entries.Add(entry);
            }
        }

        if (_byId.Length == 0 || _byId[0] is not { Type: 5 })
        {
            throw new InvalidDataException("The first directory entry is not the root.");
        }

        Entry root = _byId[0]!;
        _miniStream = root.Size == 0 ? [] : ReadChain(root.Start, (long)root.Size);
        uint miniFat = U32(60);
        byte[] miniFatBytes = miniFat is EndOfChain or FreeSect ? [] : ReadChain(miniFat, long.MaxValue);
        for (int i = 0; i + 4 <= miniFatBytes.Length; i += 4)
        {
            MiniFat.Add(BinaryPrimitives.ReadUInt32LittleEndian(miniFatBytes.AsSpan(i)));
        }

        if (strict)
        {
            VerifyWriterLayout(fatCount, rangeLockSector, miniFatBytes.Length);
        }
    }

    public int SectorSize { get; }

    public int MajorVersion { get; }

    public long Length => _bytes.Length;

    public List<uint> Fat { get; }

    public List<uint> MiniFat { get; } = [];

    /// <summary>Gets the entries that are in use (not of type 0), in directory order; the root is first.</summary>
    public List<Entry> Entries { get; } = [];

    public ushort U16(int offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(_bytes.AsSpan(offset));
    }

    public uint U32(int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan(offset));
    }

    public List<uint> ChainOf(uint start)
    {
        var chain = new List<uint>();
        var visited = new HashSet<uint>();
        for (uint sector = start; sector != EndOfChain; sector = Fat[(int)sector])
        {
            if (sector > MaxRegularSect || sector >= Fat.Count || sector >= _totalSectors)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"The chain leaves the file at sector {sector:X}."));
            }

            if (!visited.Add(sector))
            {
                throw new InvalidDataException("The chain loops.");
            }

            chain.Add(sector);
        }

        return chain;
    }

    public byte[] ReadStream(Entry entry)
    {
        if (entry.Size == 0)
        {
            return [];
        }

        if (entry.Size >= _miniCutoff)
        {
            return ReadChain(entry.Start, (long)entry.Size);
        }

        using var result = new MemoryStream();
        var visited = new HashSet<uint>();
        uint mini = entry.Start;
        uint previous = mini;
        while (result.Length < (long)entry.Size)
        {
            if (mini >= MiniFat.Count || !visited.Add(mini))
            {
                throw new InvalidDataException("The mini chain is damaged or too short.");
            }

            if (_strict)
            {
                Assert.IsTrue(mini == previous || mini == previous + 1, "Mini chains are consecutive.");
            }

            int take = (int)Math.Min(64, (long)entry.Size - result.Length);
            if (((long)mini * 64) + take > _miniStream.Length)
            {
                throw new InvalidDataException("The mini chain leaves the mini stream.");
            }

            result.Write(_miniStream, (int)(mini * 64), take);
            previous = mini;
            mini = MiniFat[(int)mini];
        }

        if (_strict)
        {
            Assert.AreEqual(EndOfChain, mini, "The mini chain ends with the stream.");
        }

        return result.ToArray();
    }

    /// <summary>
    /// Gets the entries below a storage by an in-order walk of its sibling tree. In the strict mode the names must be strictly ascending
    /// in the order of [MS-CFB] section 2.6.4.
    /// </summary>
    /// <param name="storageId">The directory id of the storage.</param>
    /// <returns>The entries.</returns>
    public List<Entry> Children(int storageId)
    {
        var result = new List<Entry>();
        var visited = new HashSet<uint>();
        var stack = new Stack<Entry>();
        uint next = _byId[storageId]!.Child;
        while (next != NoStream || stack.Count > 0)
        {
            while (next != NoStream)
            {
                if (next >= _byId.Length || _byId[next] is not { } node || !visited.Add(next))
                {
                    throw new InvalidDataException("The sibling tree leaves the directory or loops.");
                }

                stack.Push(node);
                next = node.Left;
            }

            Entry top = stack.Pop();
            result.Add(top);
            next = top.Right;
        }

        if (_strict)
        {
            for (int i = 1; i < result.Count; i++)
            {
                Assert.IsLessThan(0, CompareNames(result[i - 1].Name, result[i].Name), "Siblings are in CFB name order.");
            }
        }

        return result;
    }

    /// <summary>
    /// Describes every storage and stream reachable from the root, with its path, class identifier, state bits, times and content, in
    /// ordinal order of the path. Names are joined with NUL, which cannot be part of a name.
    /// </summary>
    /// <returns>One node per entry, the root first (with the empty path).</returns>
    public List<Node> Snapshot()
    {
        var nodes = new List<Node>();
        var pending = new Stack<(Entry Entry, string Path)>();
        pending.Push((_byId[0]!, string.Empty));
        while (pending.Count > 0)
        {
            (Entry entry, string path) = pending.Pop();
            bool isStream = entry.Type == 2;
            byte[] content = isStream ? ReadStream(entry) : [];
            nodes.Add(new Node(
                path,
                entry.Type,
                entry.Clsid,
                entry.StateBits,
                entry.Created,
                entry.Modified,
                content.Length,
                Convert.ToHexString(SHA256.HashData(content))));
            if (entry.Type is 1 or 5)
            {
                foreach (Entry child in Children(entry.Id))
                {
                    pending.Push((child, path.Length == 0 && entry.Type == 5 ? child.Name : path + '\0' + child.Name));
                }
            }
        }

        nodes.Sort(static (a, b) => string.CompareOrdinal(a.Path, b.Path));
        return nodes;
    }

    // [MS-CFB] section 2.6.4: a shorter name is smaller; names of the same length compare by code unit after the simple uppercase
    // mapping. The names of the strict files are ASCII apart from control characters, so uppercasing ASCII letters is enough.
    private static int CompareNames(string a, string b)
    {
        if (a.Length != b.Length)
        {
            return a.Length.CompareTo(b.Length);
        }

        for (int i = 0; i < a.Length; i++)
        {
            int x = a[i] is >= 'a' and <= 'z' ? a[i] - 32 : a[i];
            int y = b[i] is >= 'a' and <= 'z' ? b[i] - 32 : b[i];
            if (x != y)
            {
                return x.CompareTo(y);
            }
        }

        return 0;
    }

    // A sector that lies beyond the end of a file of a partial last sector reads as zeros.
    private uint SectorU32(uint sector, int index)
    {
        if (sector >= _totalSectors)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Sector {sector:X} is outside the file."));
        }

        long offset = ((sector + 1L) * SectorSize) + (index * 4L);
        Span<byte> four = stackalloc byte[4];
        for (int i = 0; i < 4; i++)
        {
            four[i] = offset + i < _bytes.Length ? _bytes[offset + i] : (byte)0;
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(four);
    }

    private byte[] ReadChain(uint start, long size)
    {
        List<uint> chain = ChainOf(start);
        using var result = new MemoryStream();
        foreach (uint sector in chain)
        {
            long offset = (sector + 1L) * SectorSize;
            int available = (int)Math.Max(0, Math.Min(SectorSize, _bytes.LongLength - offset));
            result.Write(_bytes, (int)offset, available);
            result.Write(new byte[SectorSize - available]);
        }

        if (size != long.MaxValue)
        {
            long needed = (size + SectorSize - 1) / SectorSize;
            if (_strict)
            {
                Assert.AreEqual(needed * SectorSize, result.Length, "The chain has as many sectors as the size needs.");
            }
            else if (chain.Count < needed)
            {
                throw new InvalidDataException("The chain is shorter than the size.");
            }

            result.SetLength(size);
        }

        return result.ToArray();
    }

    // The checks of FR-PKG-361 on the output of the writer.
    private void VerifyWriterLayout(uint fatCount, long rangeLockSector, int miniFatBytes)
    {
        Assert.AreEqual(0, _bytes.Length % SectorSize, "The file is whole sectors.");
        Assert.AreEqual((int)fatCount, _fatSectors.Count, "The header counts the FAT sectors it lists.");
        Assert.AreEqual(EndOfChain, _lastDifatNext, "The DIFAT chain ends.");
        long sectors = (_bytes.Length / SectorSize) - 1;
        for (int s = 0; s < sectors; s++)
        {
            Assert.AreNotEqual(FreeSect, Fat[s], "Sector " + s + " inside the file is free.");
            if (Fat[s] <= MaxRegularSect && Fat[s] != s + 1)
            {
                Assert.AreEqual(rangeLockSector, s + 1L, "Chains run through consecutive sectors.");
                Assert.AreEqual((uint)(s + 2), Fat[s]);
            }
        }

        for (long s = sectors; s < Fat.Count; s++)
        {
            Assert.AreEqual(FreeSect, Fat[(int)s], "FAT entries past the end of the file are free.");
        }

        Assert.AreEqual((long)U32(64) * SectorSize, miniFatBytes);
    }

    /// <summary>One entry of the snapshot: what a compound file says about a storage or stream, and a digest of the stream's content.</summary>
    /// <param name="Path">The names from the root down, joined with NUL; empty for the root.</param>
    /// <param name="Type">The object type: 1 storage, 2 stream, 5 root.</param>
    /// <param name="Clsid">The class identifier.</param>
    /// <param name="StateBits">The state bits.</param>
    /// <param name="Created">The creation FILETIME as stored.</param>
    /// <param name="Modified">The modification FILETIME as stored.</param>
    /// <param name="Length">The length of the content; zero for a storage.</param>
    /// <param name="Sha256">The SHA-256 of the content, in hexadecimal.</param>
    public sealed record Node(string Path, int Type, Guid Clsid, uint StateBits, ulong Created, ulong Modified, long Length, string Sha256);

    /// <summary>A directory entry ([MS-CFB] section 2.6.1), as stored.</summary>
    public sealed class Entry
    {
        public Entry(int id, ReadOnlySpan<byte> bytes, bool isVersion3)
        {
            Id = id;
            RawName = bytes[..64].ToArray();
            NameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[64..]);
            int nameBytes = Math.Clamp(NameLength - 2, 0, 62) & ~1;
            Name = Encoding.Unicode.GetString(bytes[..nameBytes]);
            Type = bytes[66];
            Color = bytes[67];
            Left = BinaryPrimitives.ReadUInt32LittleEndian(bytes[68..]);
            Right = BinaryPrimitives.ReadUInt32LittleEndian(bytes[72..]);
            Child = BinaryPrimitives.ReadUInt32LittleEndian(bytes[76..]);
            Clsid = new Guid(bytes.Slice(80, 16));
            StateBits = BinaryPrimitives.ReadUInt32LittleEndian(bytes[96..]);
            Created = BinaryPrimitives.ReadUInt64LittleEndian(bytes[100..]);
            Modified = BinaryPrimitives.ReadUInt64LittleEndian(bytes[108..]);
            Start = BinaryPrimitives.ReadUInt32LittleEndian(bytes[116..]);
            ulong size = BinaryPrimitives.ReadUInt64LittleEndian(bytes[120..]);
            Size = isVersion3 ? size & 0xFFFFFFFF : size;
        }

        public int Id { get; }

        public byte[] RawName { get; }

        public ushort NameLength { get; }

        public string Name { get; }

        public byte Type { get; }

        public byte Color { get; }

        public uint Left { get; }

        public uint Right { get; }

        public uint Child { get; }

        public Guid Clsid { get; }

        public uint StateBits { get; }

        public ulong Created { get; }

        public ulong Modified { get; }

        public uint Start { get; }

        public ulong Size { get; }
    }
}
