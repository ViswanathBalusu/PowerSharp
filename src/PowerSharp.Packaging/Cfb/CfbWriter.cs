// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// Writes a <see cref="CompoundFile"/> as a deterministic Compound File Binary file ([MS-CFB] sections 2.1 to 2.9, spec 06 FR-PKG-360,
/// FR-PKG-361, FR-PKG-362, FR-PKG-363, FR-PKG-364, FR-PKG-365, FR-PKG-366, SR-PKG-014 and SR-PKG-015).
/// </summary>
/// <remarks>
/// <para>
/// The directory is numbered breadth first: the root entry is 0, the entries of a storage take consecutive numbers in the name order
/// of spec 06 section 6.11, and the storages are expanded in the order of their numbers. The siblings of each storage are linked as
/// the balanced, validly colored tree of <see cref="CfbTreeBuilder"/>. The sectors follow the layout of <see cref="CfbSectorLayout"/>: header,
/// FAT, DIFAT, directory, mini FAT, mini stream, then the other streams in directory order. Streams shorter than 4,096 bytes live in
/// the mini stream. Every byte that carries no information is zero, every unused FAT, mini FAT and DIFAT entry FREESECT, and every
/// unused directory slot an empty entry with NOSTREAM links; the class identifiers, state bits and times are written as the entries
/// hold them, which is zero unless they were set or read from a file. Nothing comes from the clock, the culture or the platform, so
/// equal trees with equal content give equal bytes on every runtime (FR-PKG-365).
/// </para>
/// <para>
/// The output is written once, from the start to the end, and never sought, so it may be a network or hashing stream. The content
/// of each stream is copied from its blob source through one buffer of 64 KiB (FR-PKG-366); nothing holds a whole stream. Before the
/// first byte is written the writer checks every name (1 to 31 UTF-16 code units without '/', '\', ':', '!' and NUL, FR-PKG-364),
/// <c>MaxCfbDirectoryEntries</c> for the number of entries, and <c>MaxCfbStreamBytes</c> for every stream and for the mini stream, so
/// that the file it writes can be read back under the same limits. A writer cannot reduce content, so a limit whose action is to
/// clamp fails here as well. What can still fail later is the content itself: a source that yields fewer or more bytes than its
/// length said fails with PS0553, and an output that was partly written is then not a valid file.
/// </para>
/// <para>
/// Version 3 is written unless version 4 is asked for. When the file would not fit version 3, which [MS-CFB] section 2.9 limits to
/// 2 GB (the writer stops before the range lock sector, <see cref="CfbSectorLayout.Version3SectorLimit"/>), it is written as version 4 and
/// PS0676 is reported (FR-PKG-360).
/// </para>
/// </remarks>
internal static class CfbWriter
{
    private const int CopyBufferSize = 64 * 1024;

    /// <summary>Writes a compound file.</summary>
    /// <param name="file">The file; its tree and the content of its streams are written.</param>
    /// <param name="output">A writable stream; the file is written from its current position and the stream is not sought.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation scope: diagnostics (PS0676), limits and cancellation.</param>
    /// <param name="version3SectorLimit">The most sectors of a version 3 file; the format's limit except in tests of the switch.</param>
    /// <param name="version4RangeLockSector">The number of the range lock sector of version 4; the format's number except in tests.</param>
    /// <exception cref="InvalidOperationException">An entry has a name that cannot be written, or the file is too large for the format.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">A stream of an opened file cannot be read (PS0671), or a source changed its length (PS0553).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static void Write(
        CompoundFile file,
        Stream output,
        CfbWriteOptions options,
        OperationScope scope,
        long version3SectorLimit = CfbSectorLayout.Version3SectorLimit,
        long version4RangeLockSector = CfbSectorLayout.Version4RangeLockSector)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);

        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(CfbStreamReader.CheckpointInterval);
        checkpoint.Check();
        List<Node> nodes = Collect(file.Root, scope, ref checkpoint);
        List<Node> streams = [];
        foreach (Node node in nodes)
        {
            if (node.Type == CfbObjectType.Stream)
            {
                node.StreamIndex = streams.Count;
                streams.Add(node);
            }
        }

        long[] lengths = new long[streams.Count];
        for (int index = 0; index < lengths.Length; index++)
        {
            lengths[index] = streams[index].Length;
        }

        CfbVersion requested = options.Version ?? file.Version;
        var layout = CfbSectorLayout.Compute(requested, nodes.Count, lengths, version4RangeLockSector);
        if (requested == CfbVersion.V3 && layout.PhysicalSectorCount > version3SectorLimit)
        {
            layout = CfbSectorLayout.Compute(CfbVersion.V4, nodes.Count, lengths, version4RangeLockSector);
            scope.Diagnostics.Report(DiagnosticDescriptors.CfbVersion4Used);
        }

        if (layout.PhysicalSectorCount > CfbSectorLayout.MaxSectorCount)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The content needs {layout.PhysicalSectorCount} sectors, more than a compound file can number."));
        }

        long miniStreamBytes = layout.MiniSectorCount * CfbSectorLayout.MiniSectorSize;
        CheckStreamLimit(scope, 0, miniStreamBytes);

        var sink = new SectorSink(output, layout, checkpoint);
        WriteHeader(output, layout);
        WriteFat(sink, layout, streams);
        WriteDifat(sink, layout);
        WriteDirectory(sink, layout, nodes, file.Root.Name);
        WriteMiniFat(sink, layout, streams);
        byte[] buffer = new byte[streams.Count == 0 ? 0 : CopyBufferSize];
        WriteMiniStream(sink, layout, streams, buffer, scope.Diagnostics);
        WriteStreams(sink, streams, buffer, scope.Diagnostics);
        sink.Complete();
        output.Flush();
    }

    // The entries of the tree in directory order, breadth first, with their links, colors and content. The list is the queue of the
    // walk: the storage at position i is expanded when the walk reaches i, and its entries are appended with consecutive numbers.
    private static List<Node> Collect(CfbStorage root, OperationScope scope, ref CancellationCheckpoint checkpoint)
    {
        long limit = scope.Limits.MaxCfbDirectoryEntries;
        List<Node> nodes = [new Node(root, CfbObjectType.Root)];
        for (int current = 0; current < nodes.Count; current++)
        {
            if (nodes[current].Entry is not CfbStorage storage)
            {
                continue;
            }

            IReadOnlyList<CfbEntry> entries = storage.Entries;
            if (entries.Count == 0)
            {
                continue;
            }

            int first = nodes.Count;
            long total = (long)first + entries.Count;
            if (total > limit)
            {
                var location = new DiagnosticLocation(RecordPath: CfbStreamReader.EntryPath(current));
                scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxCfbDirectoryEntries, limit, total, location);
            }

            CfbSiblingTree tree = CfbTreeBuilder.Build(entries.Count);
            nodes[current].Child = first + tree.Root;
            for (int position = 0; position < entries.Count; position++)
            {
                checkpoint.Tick();
                CfbEntry entry = entries[position];
                int id = first + position;
                RequireWritableName(entry.Name, id);
                var node = new Node(entry, entry is CfbStorage ? CfbObjectType.Storage : CfbObjectType.Stream)
                {
                    Color = tree.GetColor(position),
                    Left = Link(first, tree.GetLeft(position)),
                    Right = Link(first, tree.GetRight(position)),
                };

                if (entry is CfbStreamEntry stream)
                {
                    IBlobSource content = stream.GetContent();
                    long length = content.Length;
                    CheckStreamLimit(scope, id, length);
                    node.Content = content;
                    node.Length = length;
                }

                nodes.Add(node);
            }
        }

        return nodes;
    }

    private static int Link(int first, int position)
    {
        return position == CfbSiblingTree.None ? Node.None : first + position;
    }

    // FR-PKG-364 on write. Names that were added were checked then; names read from a file were not, and one that the format does
    // not allow cannot be written. Uniqueness under the CFB comparison is an invariant of CfbStorage.
    private static void RequireWritableName(string name, int id)
    {
        if (name.Length is 0 or > CfbEntry.MaxNameLength || name.AsSpan().ContainsAny("/\\:!\0"))
        {
            throw new InvalidOperationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Directory entry {id} has a name that a compound file cannot hold: it needs 1 to {CfbEntry.MaxNameLength} UTF-16 code units without '/', '\\', ':', '!' and NUL, and has {name.Length} code units. Rename the entry (remove it and add it again) before saving."));
        }
    }

    // A writer cannot clamp a stream, so a limit whose action is Clamp fails here too.
    private static void CheckStreamLimit(OperationScope scope, int id, long length)
    {
        long limit = scope.Limits.MaxCfbStreamBytes;
        if (length > limit)
        {
            var location = new DiagnosticLocation(RecordPath: CfbStreamReader.EntryPath(id));
            scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxCfbStreamBytes, limit, length, location);
        }
    }

    // SR-PKG-014: the 512-byte header, padded with zeros to the sector size for version 4.
    private static void WriteHeader(Stream output, CfbSectorLayout layout)
    {
        Span<byte> header = stackalloc byte[CfbConstants.HeaderSize];
        header.Clear();
        bool isVersion4 = layout.Version == CfbVersion.V4;
        CfbConstants.Signature.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header[CfbConstants.MinorVersionOffset..], CfbConstants.StandardMinorVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(
            header[CfbConstants.MajorVersionOffset..],
            isVersion4 ? CfbConstants.MajorVersion4 : CfbConstants.MajorVersion3);
        BinaryPrimitives.WriteUInt16LittleEndian(header[CfbConstants.ByteOrderOffset..], CfbConstants.ByteOrderLittleEndian);
        BinaryPrimitives.WriteUInt16LittleEndian(
            header[CfbConstants.SectorShiftOffset..],
            isVersion4 ? CfbConstants.SectorShiftV4 : CfbConstants.SectorShiftV3);
        BinaryPrimitives.WriteUInt16LittleEndian(header[CfbConstants.MiniSectorShiftOffset..], CfbConstants.MiniSectorShift);
        BinaryPrimitives.WriteUInt32LittleEndian(
            header[CfbConstants.DirectorySectorCountOffset..],
            isVersion4 ? (uint)layout.DirectorySectorCount : 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header[CfbConstants.FatSectorCountOffset..], (uint)layout.FatSectorCount);
        BinaryPrimitives.WriteUInt32LittleEndian(header[CfbConstants.FirstDirectorySectorOffset..], Sector(layout, layout.DirectoryStart));
        BinaryPrimitives.WriteUInt32LittleEndian(header[CfbConstants.MiniStreamCutoffOffset..], CfbConstants.StandardMiniStreamCutoff);
        BinaryPrimitives.WriteUInt32LittleEndian(
            header[CfbConstants.FirstMiniFatSectorOffset..],
            layout.MiniFatSectorCount == 0 ? CfbConstants.EndOfChain : Sector(layout, layout.MiniFatStart));
        BinaryPrimitives.WriteUInt32LittleEndian(header[CfbConstants.MiniFatSectorCountOffset..], (uint)layout.MiniFatSectorCount);
        BinaryPrimitives.WriteUInt32LittleEndian(
            header[CfbConstants.FirstDifatSectorOffset..],
            layout.DifatSectorCount == 0 ? CfbConstants.EndOfChain : Sector(layout, layout.DifatStart));
        BinaryPrimitives.WriteUInt32LittleEndian(header[CfbConstants.DifatSectorCountOffset..], (uint)layout.DifatSectorCount);
        for (int index = 0; index < CfbConstants.HeaderDifatEntryCount; index++)
        {
            uint value = index < layout.FatSectorCount ? Sector(layout, index) : CfbConstants.FreeSector;
            BinaryPrimitives.WriteUInt32LittleEndian(header[(CfbConstants.DifatOffset + (index * 4))..], value);
        }

        output.Write(header);
        if (isVersion4)
        {
            Span<byte> padding = stackalloc byte[256];
            padding.Clear();
            for (int written = CfbConstants.HeaderSize; written < layout.SectorSize; written += padding.Length)
            {
                output.Write(padding);
            }
        }
    }

    // The FAT, in the order of the sectors it describes: FATSECT for its own sectors, DIFSECT for the DIFAT, one chain for each of
    // the directory, the mini FAT, the mini stream and every stream of regular sectors, ENDOFCHAIN for the range lock sector, and
    // FREESECT for the entries past the end of the file.
    private static void WriteFat(SectorSink sink, CfbSectorLayout layout, List<Node> streams)
    {
        var fat = new FatWriter(sink, layout);
        fat.Run(layout.FatSectorCount, CfbConstants.FatSector);
        fat.Run(layout.DifatSectorCount, CfbConstants.DifatSector);
        fat.Chain(layout.DirectoryStart, layout.DirectorySectorCount);
        fat.Chain(layout.MiniFatStart, layout.MiniFatSectorCount);
        fat.Chain(layout.MiniStreamStart, layout.MiniStreamSectorCount);
        foreach (Node stream in streams)
        {
            if (stream.Length > 0 && !CfbSectorLayout.IsMini(stream.Length))
            {
                fat.Chain(layout.GetStreamStart(stream.StreamIndex), CfbSectorLayout.Units(stream.Length, layout.SectorSize));
            }
        }

        fat.Finish(layout.FatSectorCount * layout.EntriesPerSector);
    }

    // The DIFAT sectors: the FAT sectors after the 109 of the header, then the next DIFAT sector or ENDOFCHAIN.
    private static void WriteDifat(SectorSink sink, CfbSectorLayout layout)
    {
        int perSector = layout.EntriesPerSector - 1;
        for (long sector = 0; sector < layout.DifatSectorCount; sector++)
        {
            for (int index = 0; index < perSector; index++)
            {
                long fatSector = CfbConstants.HeaderDifatEntryCount + (sector * perSector) + index;
                sink.WriteUInt32(fatSector < layout.FatSectorCount ? Sector(layout, fatSector) : CfbConstants.FreeSector);
            }

            bool last = sector == layout.DifatSectorCount - 1;
            sink.WriteUInt32(last ? CfbConstants.EndOfChain : Sector(layout, layout.DifatStart + sector + 1));
        }
    }

    // SR-PKG-015 and FR-PKG-363: the entries in directory order, then empty entries up to the end of the last directory sector.
    private static void WriteDirectory(SectorSink sink, CfbSectorLayout layout, List<Node> nodes, string rootName)
    {
        Span<byte> bytes = stackalloc byte[CfbConstants.DirectoryEntrySize];

        // The root keeps the name it was read with when the format can hold it; [MS-CFB] wants "Root Entry", which every new file has.
        string writtenRootName = rootName.Length is > 0 and <= CfbEntry.MaxNameLength && !rootName.Contains('\0', StringComparison.Ordinal)
            ? rootName
            : CompoundFile.RootName;
        uint miniStreamStart = layout.MiniSectorCount == 0 ? CfbConstants.EndOfChain : Sector(layout, layout.MiniStreamStart);
        ulong miniStreamSize = (ulong)(layout.MiniSectorCount * CfbSectorLayout.MiniSectorSize);
        for (int id = 0; id < nodes.Count; id++)
        {
            Node node = nodes[id];
            switch (node.Type)
            {
                case CfbObjectType.Root:
                    FormatEntry(bytes, writtenRootName, node, miniStreamStart, miniStreamSize);
                    break;
                case CfbObjectType.Storage:
                    FormatEntry(bytes, node.Entry.Name, node, 0, 0);
                    break;
                default:
                    FormatEntry(bytes, node.Entry.Name, node, StreamStart(layout, node), (ulong)node.Length);
                    break;
            }

            sink.Write(bytes);
        }

        bytes.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[68..], CfbConstants.NoStream);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[72..], CfbConstants.NoStream);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[76..], CfbConstants.NoStream);
        long slots = layout.DirectorySectorCount * (layout.SectorSize / CfbConstants.DirectoryEntrySize);
        for (long slot = nodes.Count; slot < slots; slot++)
        {
            sink.Write(bytes);
        }
    }

    private static uint StreamStart(CfbSectorLayout layout, Node stream)
    {
        if (stream.Length == 0)
        {
            return CfbConstants.EndOfChain;
        }

        long start = layout.GetStreamStart(stream.StreamIndex);
        return CfbSectorLayout.IsMini(stream.Length) ? (uint)start : Sector(layout, start);
    }

    private static void FormatEntry(Span<byte> bytes, string name, Node node, uint startSector, ulong size)
    {
        bytes.Clear();
        for (int index = 0; index < name.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[(index * 2)..], name[index]);
        }

        CfbEntry entry = node.Entry;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes[64..], (ushort)((name.Length + 1) * 2));
        bytes[66] = (byte)node.Type;
        bytes[67] = (byte)node.Color;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[68..], ToLink(node.Left));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[72..], ToLink(node.Right));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[76..], ToLink(node.Child));
        _ = entry.ClassId.TryWriteBytes(bytes.Slice(80, 16));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[96..], entry.StateBits);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes[100..], entry.CreationFileTime);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes[108..], entry.ModifiedFileTime);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[116..], startSector);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes[120..], size);
    }

    private static uint ToLink(int id)
    {
        return id == Node.None ? CfbConstants.NoStream : (uint)id;
    }

    // The mini FAT: one chain of mini sectors for each stream of the mini stream, in directory order, then FREESECT.
    private static void WriteMiniFat(SectorSink sink, CfbSectorLayout layout, List<Node> streams)
    {
        long written = 0;
        foreach (Node stream in streams)
        {
            if (!CfbSectorLayout.IsMini(stream.Length))
            {
                continue;
            }

            long start = layout.GetStreamStart(stream.StreamIndex);
            long count = CfbSectorLayout.Units(stream.Length, CfbSectorLayout.MiniSectorSize);
            for (long index = 1; index < count; index++)
            {
                sink.WriteUInt32((uint)(start + index));
            }

            sink.WriteUInt32(CfbConstants.EndOfChain);
            written += count;
        }

        long entries = layout.MiniFatSectorCount * layout.EntriesPerSector;
        for (; written < entries; written++)
        {
            sink.WriteUInt32(CfbConstants.FreeSector);
        }
    }

    // The mini stream: the small streams in directory order, each padded with zeros to a whole mini sector, and the last regular
    // sector padded with zeros.
    private static void WriteMiniStream(SectorSink sink, CfbSectorLayout layout, List<Node> streams, byte[] buffer, DiagnosticsReporter diagnostics)
    {
        foreach (Node stream in streams)
        {
            if (!CfbSectorLayout.IsMini(stream.Length))
            {
                continue;
            }

            CopyContent(sink, stream, buffer, diagnostics);
            int tail = (int)(stream.Length % CfbSectorLayout.MiniSectorSize);
            if (tail != 0)
            {
                sink.WriteZeros(CfbSectorLayout.MiniSectorSize - tail);
            }
        }

        if (layout.MiniSectorCount > 0)
        {
            sink.PadSector();
        }
    }

    // The streams of regular sectors in directory order, each padded with zeros to a whole sector.
    private static void WriteStreams(SectorSink sink, List<Node> streams, byte[] buffer, DiagnosticsReporter diagnostics)
    {
        foreach (Node stream in streams)
        {
            if (stream.Length == 0 || CfbSectorLayout.IsMini(stream.Length))
            {
                continue;
            }

            CopyContent(sink, stream, buffer, diagnostics);
            sink.PadSector();
        }
    }

    // Copies exactly the length that the layout was computed from. A source that ends sooner or goes on longer changed after its
    // length was taken, and the layout no longer fits it (PS0553).
    private static void CopyContent(SectorSink sink, Node stream, byte[] buffer, DiagnosticsReporter diagnostics)
    {
        IBlobSource content = stream.Content ?? throw new InvalidOperationException("A stream entry has content.");
        using Stream input = content.OpenRead();
        long remaining = stream.Length;
        while (remaining > 0)
        {
            int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (read == 0)
            {
                diagnostics.ThrowSourceModified(stream.Entry.Name);
            }

            sink.Write(buffer.AsSpan(0, read));
            remaining -= read;
        }

        if (input.Read(buffer, 0, 1) != 0)
        {
            diagnostics.ThrowSourceModified(stream.Entry.Name);
        }
    }

    private static uint Sector(CfbSectorLayout layout, long logical)
    {
        return (uint)layout.ToPhysical(logical);
    }

    /// <summary>One directory entry to write: the entry of the tree, its type, links, color and content.</summary>
    private sealed class Node
    {
        public const int None = -1;

        public Node(CfbEntry entry, CfbObjectType type)
        {
            Entry = entry;
            Type = type;
        }

        public CfbEntry Entry { get; }

        public CfbObjectType Type { get; }

        public CfbNodeColor Color { get; init; } = CfbNodeColor.Black;

        public int Left { get; init; } = None;

        public int Right { get; init; } = None;

        public int Child { get; set; } = None;

        public IBlobSource? Content { get; set; }

        public long Length { get; set; }

        public int StreamIndex { get; set; } = -1;
    }

    /// <summary>Writes FAT entries in the order of the sectors they describe, putting ENDOFCHAIN at the range lock sector.</summary>
    private sealed class FatWriter
    {
        private readonly SectorSink _sink;
        private readonly CfbSectorLayout _layout;
        private long _sector;

        public FatWriter(SectorSink sink, CfbSectorLayout layout)
        {
            _sink = sink;
            _layout = layout;
        }

        public void Run(long count, uint value)
        {
            for (long index = 0; index < count; index++)
            {
                Add(value);
            }
        }

        public void Chain(long start, long count)
        {
            for (long index = 1; index < count; index++)
            {
                Add((uint)_layout.ToPhysical(start + index));
            }

            if (count > 0)
            {
                Add(CfbConstants.EndOfChain);
            }
        }

        public void Finish(long entries)
        {
            if (_sector != _layout.PhysicalSectorCount)
            {
                throw new InvalidOperationException("The FAT does not describe every sector of the layout.");
            }

            for (; _sector < entries; _sector++)
            {
                _sink.WriteUInt32(CfbConstants.FreeSector);
            }
        }

        private void Add(uint value)
        {
            if (_sector == _layout.RangeLockSector)
            {
                _sink.WriteUInt32(CfbConstants.EndOfChain);
                _sector++;
            }

            _sink.WriteUInt32(value);
            _sector++;
        }
    }

    /// <summary>
    /// Writes the sectors after the header in whole sectors, inserting the zero-filled range lock sector where the file reaches it,
    /// and counts them, so that the end can be checked against the layout.
    /// </summary>
    private sealed class SectorSink
    {
        private readonly Stream _output;
        private readonly CfbSectorLayout _layout;
        private readonly byte[] _sector;
        private readonly long _rangeLock;
        private CancellationCheckpoint _checkpoint;
        private byte[]? _zeros;
        private int _filled;
        private long _written;

        public SectorSink(Stream output, CfbSectorLayout layout, CancellationCheckpoint checkpoint)
        {
            _output = output;
            _layout = layout;
            _sector = new byte[layout.SectorSize];
            _rangeLock = layout.RangeLockSector;
            _checkpoint = checkpoint;
        }

        public void WriteUInt32(uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_sector.AsSpan(_filled), value);
            _filled += 4;
            if (_filled == _sector.Length)
            {
                Flush();
            }
        }

        public void Write(ReadOnlySpan<byte> bytes)
        {
            int size = _sector.Length;
            while (!bytes.IsEmpty)
            {
                if (_filled == 0 && bytes.Length >= size)
                {
                    // Whole sectors go to the output directly, up to the range lock sector.
                    if (_written == _rangeLock)
                    {
                        WriteRangeLock();
                    }

                    long sectors = bytes.Length / size;
                    if (_rangeLock > _written)
                    {
                        sectors = Math.Min(sectors, _rangeLock - _written);
                    }

                    int count = (int)(sectors * size);
                    _output.Write(bytes[..count]);
                    _written += sectors;
                    bytes = bytes[count..];
                    _checkpoint.Tick();
                    continue;
                }

                int part = Math.Min(size - _filled, bytes.Length);
                bytes[..part].CopyTo(_sector.AsSpan(_filled));
                _filled += part;
                bytes = bytes[part..];
                if (_filled == size)
                {
                    Flush();
                }
            }
        }

        public void WriteZeros(int count)
        {
            while (count > 0)
            {
                int part = Math.Min(_sector.Length - _filled, count);
                _sector.AsSpan(_filled, part).Clear();
                _filled += part;
                count -= part;
                if (_filled == _sector.Length)
                {
                    Flush();
                }
            }
        }

        public void PadSector()
        {
            if (_filled > 0)
            {
                WriteZeros(_sector.Length - _filled);
            }
        }

        public void Complete()
        {
            if (_filled != 0 || _written != _layout.PhysicalSectorCount)
            {
                throw new InvalidOperationException("The sectors written do not match the layout of the file.");
            }
        }

        private void Flush()
        {
            if (_written == _rangeLock)
            {
                WriteRangeLock();
            }

            _output.Write(_sector);
            _written++;
            _filled = 0;
            _checkpoint.Tick();
        }

        private void WriteRangeLock()
        {
            _zeros ??= new byte[_sector.Length];
            _output.Write(_zeros);
            _written++;
        }
    }
}
