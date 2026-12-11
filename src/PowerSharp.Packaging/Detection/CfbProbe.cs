// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// Reads just enough of a compound file to tell what it holds: the entries below the root storage and the first bytes of a stream
/// (spec 06 section 6.12, FR-PKG-401). It is the bounded reader of <see cref="CfbClassifier"/>.
/// </summary>
/// <remarks>
/// <para>
/// Detection may read the compound-file directory but at most 1 MiB beyond the sniffed prefix (FR-PKG-401), and the full reader
/// (<see cref="CompoundFile"/>) loads the whole FAT, which for a large file alone is more than that. The probe therefore reads sectors
/// one at a time, and only those that it needs: the FAT sectors that cover the chain of the directory (found through the header and
/// the DIFAT chain), the sectors of the directory, and one sector of a stream. Sectors inside the prefix are free; every sector that
/// has to come from the stream counts against <see cref="MaxExtraBytes"/>, and a read that would pass the budget fails the probe, as
/// does every inconsistency (a chain through a special sector, a sector outside the file, a directory that is too long, a tree with
/// a cycle). A failure is an <see cref="InvalidDataException"/>, an <see cref="IOException"/> or (for the header) a 
/// <see cref="CorruptDocumentException"/> that the classifier turns into "no opinion"; the probe never reports to the caller's diagnostics, because the real reader will report what it finds when the file is
/// opened.
/// </para>
/// <para>
/// Without a stream (a span, or an input that cannot seek) the probe works on the prefix alone, which is enough for a small file; it
/// fails as soon as it needs a byte that the prefix does not hold.
/// </para>
/// </remarks>
internal sealed class CfbProbe
{
    /// <summary>The most bytes of the stream that the probe reads beyond the prefix (1 MiB, FR-PKG-401).</summary>
    internal const int MaxExtraBytes = 1024 * 1024;

    private const int MaxCachedSectors = 64;
    private const int MaxChainHops = 1 << 20;

    private readonly ReadOnlyMemory<byte> _prefix;
    private readonly bool _prefixIsWholeInput;
    private readonly Stream? _source;
    private readonly long _origin;
    private readonly long _length;
    private readonly CancellationToken _cancellation;
    private readonly CfbHeader _header;
    private readonly int _sectorSize;
    private readonly Dictionary<uint, byte[]> _sectors = [];
    private readonly List<uint> _difatChain = [];
    private List<uint>? _miniStreamChain;
    private CfbDirectoryEntry? _root;

    private CfbProbe(DetectionContext context, CfbHeader header, long length)
    {
        _prefix = context.PrefixMemory;
        _prefixIsWholeInput = context.Source is null && _prefix.Length < FormatDetector.MaxPrefixBytes;
        _source = context.Source;
        _origin = context.Origin;
        _length = length;
        _cancellation = context.Scope?.Cancellation ?? CancellationToken.None;
        _header = header;
        _sectorSize = header.SectorSize;
    }

    /// <summary>Gets the number of bytes that were read from the stream beyond the prefix.</summary>
    internal int ExtraBytesRead { get; private set; }

    /// <summary>Starts a probe on the input of a detection.</summary>
    /// <param name="context">The facts about the input: the prefix and, for a seekable input, the stream.</param>
    /// <returns>The probe.</returns>
    /// <exception cref="CorruptDocumentException">The header is not a valid compound file header.</exception>
    /// <exception cref="InvalidDataException">The prefix is too short to hold the header.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    internal static CfbProbe Open(DetectionContext context)
    {
        ReadOnlyMemory<byte> prefix = context.PrefixMemory;
        if (prefix.Length < CfbConstants.HeaderSize)
        {
            throw new InvalidDataException("The input is shorter than a compound file header.");
        }

        // The header is validated by the real header reader; its reports (PS0670) go nowhere because detection is not the reader.
        var diagnostics = new DiagnosticsReporter(DiagnosticsSinks.Null);
        var header = CfbHeader.Read(prefix.Span[..CfbConstants.HeaderSize], diagnostics);

        long length;
        if (context.Source is { } source)
        {
            length = source.Length - context.Origin;
        }
        else
        {
            length = prefix.Length < FormatDetector.MaxPrefixBytes ? prefix.Length : long.MaxValue;
        }

        return new CfbProbe(context, header, length);
    }

    /// <summary>Reads the directory and returns the entries that are directly below the root storage, by name.</summary>
    /// <returns>The entries, keyed by name under the comparison of the format (spec 06 section 6.11); of two entries with one name the first met wins.</returns>
    /// <exception cref="InvalidDataException">The directory is not valid or does not fit the budget.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    internal Dictionary<string, CfbDirectoryEntry> ReadRootEntries()
    {
        uint[] chain = ReadDirectoryChain();
        int entriesPerSector = _sectorSize / CfbConstants.DirectoryEntrySize;
        var entries = new CfbDirectoryEntry?[chain.Length * entriesPerSector];
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        bool isVersion3 = !_header.IsVersion4;
        for (int sectorIndex = 0; sectorIndex < chain.Length; sectorIndex++)
        {
            byte[] sector = ReadSector(chain[sectorIndex]);
            for (int slot = 0; slot < entriesPerSector; slot++)
            {
                ReadOnlySpan<byte> bytes = sector.AsSpan(slot * CfbConstants.DirectoryEntrySize, CfbConstants.DirectoryEntrySize);
                var type = (CfbObjectType)bytes[66];
                if (type is CfbObjectType.Storage or CfbObjectType.Stream or CfbObjectType.Root)
                {
                    int id = (sectorIndex * entriesPerSector) + slot;
                    entries[id] = CfbDirectoryEntry.Parse(bytes, id, isVersion3, 0, reporter);
                }
            }
        }

        CfbDirectoryEntry root = entries[0] is { IsRoot: true } first
            ? first
            : throw new InvalidDataException("The first directory entry is not the root storage.");
        _root = root;
        return CollectChildren(root, entries);
    }

    /// <summary>Reads the first bytes of a stream.</summary>
    /// <param name="entry">A stream entry that <see cref="ReadRootEntries"/> returned.</param>
    /// <param name="destination">The buffer, at most 64 bytes long.</param>
    /// <returns>The number of bytes that were read: the length of the buffer, or the size of the stream when that is smaller.</returns>
    /// <exception cref="InvalidDataException">The stream's chain is not valid or does not fit the budget.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    internal int ReadStreamStart(CfbDirectoryEntry entry, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(destination.Length, CfbStreamReader.MiniSectorSize);
        int count = (int)Math.Min((ulong)destination.Length, entry.StreamSize);
        if (count == 0)
        {
            return 0;
        }

        uint sector;
        int offset;
        if (entry.StreamSize >= CfbConstants.StandardMiniStreamCutoff)
        {
            sector = entry.StartSector;
            offset = 0;
        }
        else
        {
            // A mini sector lies inside one sector of the mini stream, which is the stream of the root entry.
            CfbDirectoryEntry root = _root ?? throw new InvalidOperationException("The directory is read before a stream is.");
            ulong miniOffset = (ulong)entry.StartSector * CfbStreamReader.MiniSectorSize;
            if (miniOffset + CfbStreamReader.MiniSectorSize > root.StreamSize)
            {
                throw new InvalidDataException("A mini sector lies beyond the mini stream.");
            }

            long index = (long)(miniOffset / (ulong)_sectorSize);
            sector = GetMiniStreamSector(root, index);
            offset = (int)(miniOffset % (ulong)_sectorSize);
        }

        byte[] data = ReadSector(sector);
        data.AsSpan(offset, count).CopyTo(destination);
        return count;
    }

    // The sector of the root's chain that holds a position of the mini stream; the chain is walked as far as needed, once.
    private uint GetMiniStreamSector(CfbDirectoryEntry root, long index)
    {
        List<uint> chain = _miniStreamChain ??= [];
        if (index >= MaxChainHops)
        {
            throw new InvalidDataException("The mini stream is too long to follow.");
        }

        while (chain.Count <= index)
        {
            uint next = chain.Count == 0 ? root.StartSector : ReadFat(chain[^1]);
            if (next > CfbConstants.MaxRegularSector)
            {
                throw new InvalidDataException("The chain of the mini stream ends before the stream does.");
            }

            chain.Add(next);
        }

        return chain[(int)index];
    }

    // The sectors of the directory, in order. The chain is capped at the number of sectors that the budget allows, which also ends loops.
    private uint[] ReadDirectoryChain()
    {
        int maxSectors = MaxExtraBytes / _sectorSize;
        var chain = new List<uint>();
        uint sector = _header.FirstDirectorySector;
        while (sector != CfbConstants.EndOfChain)
        {
            if (sector > CfbConstants.MaxRegularSector)
            {
                throw new InvalidDataException("The directory chain passes through a special sector.");
            }

            if (chain.Count >= maxSectors)
            {
                throw new InvalidDataException("The directory is longer than the detection budget.");
            }

            chain.Add(sector);
            sector = ReadFat(sector);
        }

        if (chain.Count == 0)
        {
            throw new InvalidDataException("The file has no directory.");
        }

        return [.. chain];
    }

    // The direct children of the root: the sibling tree below the root's child number, walked once per entry (a cycle ends the probe).
    private static Dictionary<string, CfbDirectoryEntry> CollectChildren(CfbDirectoryEntry root, CfbDirectoryEntry?[] entries)
    {
        var children = new Dictionary<string, CfbDirectoryEntry>(CfbNameComparer.Instance);
        bool[] visited = new bool[entries.Length];
        var pending = new Stack<uint>();
        if (root.ChildId != CfbConstants.NoStream)
        {
            pending.Push(root.ChildId);
        }

        while (pending.Count > 0)
        {
            uint id = pending.Pop();
            if (id >= entries.Length || entries[id] is not { } entry || entry.IsRoot)
            {
                throw new InvalidDataException("A directory link leads to no entry.");
            }

            if (visited[id])
            {
                throw new InvalidDataException("The directory tree has a cycle.");
            }

            visited[id] = true;
            children.TryAdd(entry.Name, entry);
            if (entry.RightSiblingId != CfbConstants.NoStream)
            {
                pending.Push(entry.RightSiblingId);
            }

            if (entry.LeftSiblingId != CfbConstants.NoStream)
            {
                pending.Push(entry.LeftSiblingId);
            }
        }

        return children;
    }

    // The next sector of a chain, from the FAT sector that holds the entry; the FAT sectors come from the header and the DIFAT chain.
    private uint ReadFat(uint sector)
    {
        int entriesPerSector = _sectorSize / sizeof(uint);
        long fatIndex = sector / entriesPerSector;
        uint fatSector = GetFatSector(fatIndex);
        byte[] data = ReadSector(fatSector);
        return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)(sector % entriesPerSector) * sizeof(uint)));
    }

    private uint GetFatSector(long fatIndex)
    {
        ReadOnlySpan<uint> inHeader = _header.DifatEntries;
        if (fatIndex < inHeader.Length)
        {
            return CheckFatSector(inHeader[(int)fatIndex]);
        }

        // Each DIFAT sector holds the numbers of (sector size / 4 - 1) FAT sectors and the number of the next DIFAT sector.
        int perDifatSector = (_sectorSize / sizeof(uint)) - 1;
        long beyond = fatIndex - inHeader.Length;
        long difatIndex = beyond / perDifatSector;
        if (difatIndex >= MaxChainHops)
        {
            throw new InvalidDataException("The DIFAT chain is too long to follow.");
        }

        while (_difatChain.Count <= difatIndex)
        {
            uint next = _difatChain.Count == 0
                ? _header.FirstDifatSector
                : BinaryPrimitives.ReadUInt32LittleEndian(ReadSector(_difatChain[^1]).AsSpan(perDifatSector * sizeof(uint)));
            if (next > CfbConstants.MaxRegularSector)
            {
                throw new InvalidDataException("The DIFAT chain ends before the FAT is described.");
            }

            _difatChain.Add(next);
        }

        byte[] difat = ReadSector(_difatChain[(int)difatIndex]);
        return CheckFatSector(BinaryPrimitives.ReadUInt32LittleEndian(difat.AsSpan((int)(beyond % perDifatSector) * sizeof(uint))));
    }

    private static uint CheckFatSector(uint sector)
    {
        if (sector > CfbConstants.MaxRegularSector)
        {
            throw new InvalidDataException("The FAT does not cover the sector that the chain needs.");
        }

        return sector;
    }

    // One sector, from the cache, the prefix or the stream; a sector that the file ends inside reads as if padded with zero bytes.
    private byte[] ReadSector(uint sector)
    {
        if (sector > CfbConstants.MaxRegularSector)
        {
            throw new InvalidDataException("A chain passes through a special sector.");
        }

        if (_sectors.TryGetValue(sector, out byte[]? cached))
        {
            return cached;
        }

        long offset = (sector + 1L) * _sectorSize;
        if (offset >= _length)
        {
            throw new InvalidDataException("A sector lies outside the file.");
        }

        byte[] buffer = new byte[_sectorSize];
        FillFromInput(offset, buffer);
        if (_sectors.Count >= MaxCachedSectors)
        {
            _sectors.Clear();
        }

        _sectors[sector] = buffer;
        return buffer;
    }

    private void FillFromInput(long offset, byte[] buffer)
    {
        ReadOnlySpan<byte> prefix = _prefix.Span;
        if (offset + buffer.Length <= prefix.Length)
        {
            prefix.Slice((int)offset, buffer.Length).CopyTo(buffer);
            return;
        }

        if (_source is null)
        {
            if (_prefixIsWholeInput && offset < prefix.Length)
            {
                // The file ends inside this sector: the rest is zero (PS0675 for the reader).
                prefix[(int)offset..].CopyTo(buffer);
                return;
            }

            throw new InvalidDataException("The structure continues beyond the sniffed prefix.");
        }

        if (ExtraBytesRead + buffer.Length > MaxExtraBytes)
        {
            throw new InvalidDataException("The detection budget for the compound file structure (1 MiB) is used up.");
        }

        _cancellation.ThrowIfCancellationRequested();
        ExtraBytesRead += buffer.Length;
        _source.Position = _origin + offset;
        int read = _source.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (read == 0)
        {
            throw new InvalidDataException("A sector lies outside the file.");
        }
    }

    /// <summary>Describes a stream name for the evidence, without control characters.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The name in single quotes, with each control character as <c>\uXXXX</c>.</returns>
    internal static string Quote(string name)
    {
        var builder = new StringBuilder();
        builder.Append('\'');
        foreach (char unit in name)
        {
            if (char.IsControl(unit))
            {
                builder.Append(string.Create(CultureInfo.InvariantCulture, $"\\u{(int)unit:X4}"));
            }
            else
            {
                builder.Append(unit);
            }
        }

        return builder.Append('\'').ToString();
    }
}
