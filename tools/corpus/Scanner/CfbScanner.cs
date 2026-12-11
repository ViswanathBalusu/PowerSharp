using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.CorpusTool;

/// <summary>The compound file is not valid enough to be read ([MS-CFB]).</summary>
internal sealed class CfbFormatException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">What is wrong.</param>
    public CfbFormatException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// A minimal, read-only reader of Compound File Binary files ([MS-CFB] 2.2 to 2.6): header, DIFAT, FAT, mini FAT,
/// directory tree and stream contents. Every sector number, chain, count and size is checked against the file
/// length, chains are walked with a step bound so that cycles end, and nothing is allocated beyond a limit, because
/// corpus files can be hostile.
/// </summary>
internal sealed class CfbFile
{
    private const uint MaxRegularSector = 0xFFFFFFFA;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint NoStream = 0xFFFFFFFF;
    private const int HeaderSize = 512;
    private const int DirectoryEntrySize = 128;
    private const int HeaderDifatEntries = 109;
    private const int MiniSectorSize = 64;
    private const int MiniStreamCutoff = 4096;

    private static readonly byte[] s_signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    private readonly Stream _stream;
    private readonly ScanLimits _limits;
    private readonly long _length;
    private readonly int _sectorSize;
    private readonly long _sectorCount;
    private uint[] _fat = [];
    private uint[]? _miniFat;
    private uint _firstMiniFatSector;
    private uint _miniFatSectorCount;
    private byte[]? _miniStream;

    private CfbFile(Stream stream, ScanLimits limits, long length, int sectorSize)
    {
        _stream = stream;
        _limits = limits;
        _length = length;
        _sectorSize = sectorSize;
        _sectorCount = (length - 1) / sectorSize;
    }

    /// <summary>Gets the storages and streams below the root, in traversal order.</summary>
    public IReadOnlyList<CfbEntry> Entries { get; private set; } = [];

    private CfbEntry? Root { get; set; }

    /// <summary>Opens a compound file.</summary>
    /// <param name="stream">A seekable stream.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The file.</returns>
    /// <exception cref="CfbFormatException">The structure is invalid.</exception>
    /// <exception cref="ScanLimitException">A limit was hit.</exception>
    public static CfbFile Open(Stream stream, ScanLimits limits)
    {
        long length = stream.Length;
        if (length > limits.MaxCfbBytes)
        {
            throw new ScanLimitException("file-bytes");
        }

        if (length < HeaderSize)
        {
            throw new CfbFormatException("the file is shorter than the header");
        }

        byte[] header = new byte[HeaderSize];
        ReadAt(stream, 0, header);
        if (!header.AsSpan(0, 8).SequenceEqual(s_signature))
        {
            throw new CfbFormatException("bad signature");
        }

        ushort major = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(26));
        ushort byteOrder = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28));
        ushort sectorShift = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(30));
        ushort miniShift = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32));
        uint cutoff = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(56));
        bool versionOk = (major == 3 && sectorShift == 9) || (major == 4 && sectorShift == 12);
        if (!versionOk || byteOrder != 0xFFFE || miniShift != 6 || cutoff != MiniStreamCutoff)
        {
            throw new CfbFormatException("unsupported header values");
        }

        int sectorSize = 1 << sectorShift;
        if (length < sectorSize)
        {
            throw new CfbFormatException("the file is shorter than the header sector");
        }

        CfbFile file = new(stream, limits, length, sectorSize);
        file.ReadFat(header);
        file._firstMiniFatSector = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(60));
        file._miniFatSectorCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(64));
        file.ReadDirectory(BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(48)));
        return file;
    }

    /// <summary>Finds a stream or storage directly below the root by name (ordinal, case-insensitive as in [MS-CFB] 2.6.4).</summary>
    /// <param name="name">The name.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public CfbEntry? FindInRoot(string name)
    {
        return Entries.FirstOrDefault(e => e.Depth == 1 && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Reads a stream into memory.</summary>
    /// <param name="entry">A stream entry.</param>
    /// <param name="maxBytes">The most bytes accepted.</param>
    /// <returns>The content.</returns>
    /// <exception cref="CfbFormatException">The chain or size is invalid.</exception>
    /// <exception cref="ScanLimitException">The stream is larger than allowed.</exception>
    public byte[] ReadStream(CfbEntry entry, long maxBytes)
    {
        if (entry.Type != CfbEntryType.Stream)
        {
            throw new CfbFormatException("not a stream");
        }

        long limit = Math.Min(maxBytes, _limits.MaxStreamBytes);
        if (entry.Size > (ulong)limit)
        {
            throw new ScanLimitException("stream-bytes");
        }

        long size = (long)entry.Size;
        if (size == 0)
        {
            return [];
        }

        if (size < MiniStreamCutoff)
        {
            return ReadMini(entry.StartSector, size);
        }

        return ReadRegular(entry.StartSector, size);
    }

    private static void ReadAt(Stream stream, long offset, Span<byte> buffer)
    {
        stream.Position = offset;
        stream.ReadExactly(buffer);
    }

    private static string DecodeName(ReadOnlySpan<byte> entry)
    {
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(entry[64..]);
        if (nameLength < 2 || nameLength > 64 || (nameLength & 1) != 0)
        {
            return string.Empty;
        }

        return Encoding.Unicode.GetString(entry[..(nameLength - 2)]);
    }

    private long SectorOffset(uint sector)
    {
        if (sector > MaxRegularSector || sector >= _sectorCount)
        {
            throw new CfbFormatException("sector number outside the file");
        }

        return (sector + 1L) * _sectorSize;
    }

    private void ReadSector(uint sector, Span<byte> buffer)
    {
        long offset = SectorOffset(sector);
        int available = (int)Math.Min(buffer.Length, _length - offset);
        buffer.Clear();
        ReadAt(_stream, offset, buffer[..available]);
    }

    private void ReadFat(byte[] header)
    {
        uint fatCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(44));
        uint firstDifat = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(68));
        uint difatCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(72));
        if (fatCount > _sectorCount || difatCount > _sectorCount)
        {
            throw new CfbFormatException("more FAT or DIFAT sectors than the file has sectors");
        }

        List<uint> fatSectors = [];
        for (int i = 0; i < HeaderDifatEntries && fatSectors.Count < fatCount; i++)
        {
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(76 + (i * 4)));
            if (value == NoStream)
            {
                break;
            }

            fatSectors.Add(value);
        }

        int perSector = _sectorSize / 4;
        byte[] buffer = new byte[_sectorSize];
        uint next = firstDifat;
        for (uint n = 0; n < difatCount && fatSectors.Count < fatCount; n++)
        {
            ReadSector(next, buffer);
            for (int i = 0; i < perSector - 1 && fatSectors.Count < fatCount; i++)
            {
                uint value = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(i * 4));
                if (value == NoStream)
                {
                    break;
                }

                fatSectors.Add(value);
            }

            next = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan((perSector - 1) * 4));
            if (next == EndOfChain || next == NoStream)
            {
                break;
            }
        }

        if (fatSectors.Count == 0)
        {
            throw new CfbFormatException("no FAT sectors");
        }

        _fat = new uint[fatSectors.Count * perSector];
        for (int i = 0; i < fatSectors.Count; i++)
        {
            ReadSector(fatSectors[i], buffer);
            for (int k = 0; k < perSector; k++)
            {
                _fat[(i * perSector) + k] = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(k * 4));
            }
        }
    }

    /// <summary>Follows a FAT chain for at most <paramref name="maxSectors"/> sectors; a longer chain ends the walk or is an error.</summary>
    private List<uint> Chain(uint start, long maxSectors, bool truncate)
    {
        List<uint> chain = [];
        HashSet<uint> seen = [];
        uint sector = start;
        while (sector != EndOfChain)
        {
            if (!seen.Add(sector))
            {
                throw new CfbFormatException("the sector chain loops");
            }

            if (chain.Count >= maxSectors)
            {
                if (truncate)
                {
                    break;
                }

                throw new CfbFormatException("the sector chain is too long or loops");
            }

            if (sector > MaxRegularSector || sector >= _sectorCount || sector >= _fat.Length)
            {
                throw new CfbFormatException("the sector chain leaves the file");
            }

            chain.Add(sector);
            sector = _fat[sector];
        }

        return chain;
    }

    private byte[] ReadRegular(uint start, long size)
    {
        long needed = (size + _sectorSize - 1) / _sectorSize;
        List<uint> chain = Chain(start, needed, truncate: true);
        if (chain.Count < needed)
        {
            throw new CfbFormatException("the stream chain is shorter than the stream size");
        }

        byte[] result = new byte[size];
        byte[] buffer = new byte[_sectorSize];
        for (int i = 0; i < needed; i++)
        {
            ReadSector(chain[i], buffer);
            int count = (int)Math.Min(_sectorSize, size - ((long)i * _sectorSize));
            buffer.AsSpan(0, count).CopyTo(result.AsSpan(i * _sectorSize));
        }

        return result;
    }

    private byte[] ReadMini(uint start, long size)
    {
        if (_miniStream is null)
        {
            CfbEntry root = Root ?? throw new CfbFormatException("no root entry");
            if (root.Size > (ulong)_limits.MaxStreamBytes)
            {
                throw new ScanLimitException("stream-bytes");
            }

            _miniStream = root.Size == 0 ? [] : ReadRegular(root.StartSector, (long)root.Size);
            ReadMiniFat();
        }

        uint[] miniFat = _miniFat ?? throw new CfbFormatException("no mini FAT");
        long needed = (size + MiniSectorSize - 1) / MiniSectorSize;
        byte[] result = new byte[size];
        uint sector = start;
        for (long i = 0; i < needed; i++)
        {
            long offset = sector * (long)MiniSectorSize;
            if (sector > MaxRegularSector || sector >= miniFat.Length || offset + MiniSectorSize > _miniStream.Length)
            {
                throw new CfbFormatException("the mini stream chain leaves the mini stream");
            }

            int count = (int)Math.Min(MiniSectorSize, size - (i * MiniSectorSize));
            _miniStream.AsSpan((int)offset, count).CopyTo(result.AsSpan((int)(i * MiniSectorSize)));
            sector = miniFat[sector];
            if (i < needed - 1 && sector == EndOfChain)
            {
                throw new CfbFormatException("the mini stream chain is shorter than the stream size");
            }
        }

        return result;
    }

    private void ReadMiniFat()
    {
        if (_miniFatSectorCount == 0 || _firstMiniFatSector == EndOfChain)
        {
            _miniFat = [];
            return;
        }

        List<uint> chain = Chain(_firstMiniFatSector, Math.Min(_miniFatSectorCount, _sectorCount), truncate: false);
        int perSector = _sectorSize / 4;
        uint[] miniFat = new uint[chain.Count * perSector];
        byte[] buffer = new byte[_sectorSize];
        for (int i = 0; i < chain.Count; i++)
        {
            ReadSector(chain[i], buffer);
            for (int k = 0; k < perSector; k++)
            {
                miniFat[(i * perSector) + k] = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(k * 4));
            }
        }

        _miniFat = miniFat;
    }

    private void ReadDirectory(uint firstSector)
    {
        int perSector = _sectorSize / DirectoryEntrySize;
        long maxSectors = ((long)_limits.MaxCfbEntries + perSector - 1) / perSector;
        List<uint> chain = Chain(firstSector, maxSectors, truncate: false);
        if (chain.Count == 0)
        {
            throw new CfbFormatException("no directory");
        }

        int count = chain.Count * perSector;
        byte[] directory = new byte[count * DirectoryEntrySize];
        byte[] buffer = new byte[_sectorSize];
        for (int i = 0; i < chain.Count; i++)
        {
            ReadSector(chain[i], buffer);
            buffer.CopyTo(directory, i * _sectorSize);
        }

        ReadOnlySpan<byte> bytes = directory;
        CfbEntry root = ParseEntry(bytes, 0, string.Empty, 0) ?? throw new CfbFormatException("no root entry");
        if (root.Type != CfbEntryType.Root)
        {
            throw new CfbFormatException("the first directory entry is not the root");
        }

        Root = root;
        List<CfbEntry> entries = [];
        bool[] visited = new bool[count];
        visited[0] = true;
        Stack<(uint Id, string Parent, int Depth)> pending = new();
        PushTree(pending, root.Child, string.Empty, 1);
        while (pending.Count > 0)
        {
            (uint id, string parent, int depth) = pending.Pop();
            if (id >= count || visited[id])
            {
                continue;
            }

            visited[id] = true;
            CfbEntry? entry = ParseEntry(bytes, (int)id, parent, depth);
            if (entry is null)
            {
                continue;
            }

            if (entries.Count >= _limits.MaxCfbEntries)
            {
                throw new ScanLimitException("cfb-entries");
            }

            entries.Add(entry);
            PushTree(pending, entry.Left, parent, depth);
            PushTree(pending, entry.Right, parent, depth);
            if (entry.Type == CfbEntryType.Storage)
            {
                if (depth >= _limits.MaxCfbDepth)
                {
                    throw new ScanLimitException("cfb-depth");
                }

                PushTree(pending, entry.Child, entry.Path, depth + 1);
            }
        }

        Entries = entries;
    }

    private static void PushTree(Stack<(uint Id, string Parent, int Depth)> pending, uint id, string parent, int depth)
    {
        if (id != NoStream)
        {
            pending.Push((id, parent, depth));
        }
    }

    private static CfbEntry? ParseEntry(ReadOnlySpan<byte> directory, int id, string parentPath, int depth)
    {
        ReadOnlySpan<byte> raw = directory.Slice(id * DirectoryEntrySize, DirectoryEntrySize);
        byte type = raw[66];
        if (type is not (1 or 2 or 5))
        {
            return null;
        }

        string name = DecodeName(raw);
        if (name.Length == 0 && type != 5)
        {
            return null;
        }

        string path = type == 5 ? string.Empty : parentPath + "/" + name;
        return new CfbEntry(
            name,
            (CfbEntryType)type,
            path,
            depth,
            BinaryPrimitives.ReadUInt32LittleEndian(raw[68..]),
            BinaryPrimitives.ReadUInt32LittleEndian(raw[72..]),
            BinaryPrimitives.ReadUInt32LittleEndian(raw[76..]),
            BinaryPrimitives.ReadUInt32LittleEndian(raw[116..]),
            BinaryPrimitives.ReadUInt64LittleEndian(raw[120..]));
    }
}

/// <summary>The kind of a compound file directory entry ([MS-CFB] 2.6.1).</summary>
internal enum CfbEntryType
{
    /// <summary>A storage.</summary>
    Storage = 1,

    /// <summary>A stream.</summary>
    Stream = 2,

    /// <summary>The root storage.</summary>
    Root = 5,
}

/// <summary>One directory entry of a compound file.</summary>
/// <param name="Name">The name (UTF-16, up to 31 characters).</param>
/// <param name="Type">The kind.</param>
/// <param name="Path">The raw path below the root, names joined with <c>/</c>.</param>
/// <param name="Depth">1 for entries directly in the root.</param>
/// <param name="Left">The left sibling.</param>
/// <param name="Right">The right sibling.</param>
/// <param name="Child">The first child of a storage.</param>
/// <param name="StartSector">The first sector (or mini sector).</param>
/// <param name="Size">The stream size in bytes.</param>
internal sealed record CfbEntry(string Name, CfbEntryType Type, string Path, int Depth, uint Left, uint Right, uint Child, uint StartSector, ulong Size);

/// <summary>
/// Scans a compound file (FR-TST-044): PowerPoint 97-2003 presentations, encrypted OOXML packages, and other binary
/// containers. The tag scheme is documented on <see cref="Scanner"/>.
/// </summary>
internal static class CfbScanner
{
    private const ushort RecordCurrentUser = 0x0FF6;
    private const uint EncryptedHeaderToken = 0xF3D1C4DF;
    private const ushort RecordDocument = 0x03E8;
    private const ushort RecordVbaInfoAtom = 0x0400;
    private const ushort RecordExOleEmbed = 0x0FCC;
    private const ushort RecordExOleLink = 0x0FCE;
    private const ushort RecordExControl = 0x0FEE;
    private const ushort RecordCryptSession = 0x2F14;
    private const int MaxContainerDepth = 12;
    private const int MaxSmallStream = 1024 * 1024;

    /// <summary>Scans a compound file.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="context">The scan.</param>
    /// <returns>The format: <c>ppt</c>, <c>ooxml</c> (an encrypted package) or <c>unknown</c>.</returns>
    public static string Scan(Stream stream, ScanContext context)
    {
        TagSet tags = context.Tags;
        tags.Add("container:cfb");
        CfbFile? opened = null;
        context.Guard(() => opened = CfbFile.Open(stream, context.Limits));
        if (opened is null)
        {
            return "unknown";
        }

        CfbFile file = opened;
        foreach (CfbEntry entry in file.Entries)
        {
            tags.Add("cfb:" + EncodePath(entry.Path));
            if ((entry.Type == CfbEntryType.Storage && string.Equals(entry.Name, "VBA", StringComparison.OrdinalIgnoreCase))
                || (entry.Type == CfbEntryType.Stream && string.Equals(entry.Name, "_VBA_PROJECT", StringComparison.OrdinalIgnoreCase)))
            {
                tags.Add("macro:vba");
            }
        }

        CfbEntry? encryptedPackage = file.FindInRoot("EncryptedPackage");
        CfbEntry? encryptionInfo = file.FindInRoot("EncryptionInfo");
        if (encryptedPackage is { Type: CfbEntryType.Stream } && encryptionInfo is { Type: CfbEntryType.Stream })
        {
            tags.Add("encrypted:ooxml");
            context.Guard(() => tags.Add("encryption:ooxml-" + EncryptionKind(file.ReadStream(encryptionInfo, MaxSmallStream))));
            return "ooxml";
        }

        CfbEntry? document = file.FindInRoot("PowerPoint Document");
        if (document is not { Type: CfbEntryType.Stream })
        {
            return "unknown";
        }

        CfbEntry? currentUser = file.FindInRoot("Current User");
        if (currentUser is { Type: CfbEntryType.Stream })
        {
            context.Guard(() =>
            {
                byte[] data = file.ReadStream(currentUser, MaxSmallStream);
                if (data.Length >= 16
                    && BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2)) == RecordCurrentUser
                    && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12)) == EncryptedHeaderToken)
                {
                    tags.Add("encrypted:ppt");
                }
            });
        }

        context.Guard(() =>
        {
            byte[] data = file.ReadStream(document, context.Limits.MaxStreamBytes);
            new PptWalker(data, context).Run();
        });
        return "ppt";
    }

    private static string EncodePath(string path)
    {
        // Names may hold anything, including '/' and control characters; the separators of the path stay readable.
        return string.Join('/', path.Split('/').Select(TagSet.Encode));
    }

    private static string EncryptionKind(byte[] info)
    {
        if (info.Length < 4)
        {
            return "unknown";
        }

        ushort major = BinaryPrimitives.ReadUInt16LittleEndian(info.AsSpan(0));
        ushort minor = BinaryPrimitives.ReadUInt16LittleEndian(info.AsSpan(2));
        return (major, minor) switch
        {
            (4, 4) => "agile",
            (2 or 3 or 4, 2) => "standard",
            (3 or 4, 3) => "extensible",
            _ => "unknown",
        };
    }

    /// <summary>Walks the record tree of a PowerPoint document stream ([MS-PPT] 2.3.1) for macros, OLE objects and controls.</summary>
    private sealed class PptWalker
    {
        private readonly byte[] _data;
        private readonly ScanContext _context;
        private int _budget;

        public PptWalker(byte[] data, ScanContext context)
        {
            _data = data;
            _context = context;
            _budget = context.Limits.MaxRecords;
        }

        public void Run()
        {
            // Only the document container is entered; the slides and notes are siblings of it in the stream.
            Walk(0, _data.Length, 0, enterOnlyDocument: true);
        }

        private void Walk(int start, int end, int depth, bool enterOnlyDocument)
        {
            int position = start;
            while (position + 8 <= end)
            {
                if (--_budget < 0)
                {
                    throw new ScanLimitException("records");
                }

                ushort versionInstance = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(position));
                ushort type = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(position + 2));
                uint length = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(position + 4));
                int body = position + 8;
                if (length > (uint)(end - body))
                {
                    _context.Tags.Add("scan:ppt-truncated");
                    return;
                }

                int next = body + (int)length;
                bool container = (versionInstance & 0xF) == 0xF;
                if (!enterOnlyDocument)
                {
                    Visit(type, body, (int)length);
                }

                if (container && depth < MaxContainerDepth && (!enterOnlyDocument || type == RecordDocument))
                {
                    Walk(body, next, depth + 1, enterOnlyDocument: false);
                }

                position = next;
            }
        }

        private void Visit(ushort type, int body, int length)
        {
            TagSet tags = _context.Tags;
            switch (type)
            {
                case RecordVbaInfoAtom when length >= 8 && BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(body + 4)) != 0:
                    tags.Add("macro:vba");
                    break;
                case RecordExOleEmbed:
                    tags.Add("embedded:ole");
                    break;
                case RecordExOleLink:
                    tags.Add("embedded:ole-link");
                    break;
                case RecordExControl:
                    tags.Add("embedded:activex");
                    break;
                case RecordCryptSession:
                    tags.Add("encrypted:ppt");
                    break;
                default:
                    break;
            }
        }
    }
}
