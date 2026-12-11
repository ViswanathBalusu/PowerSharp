// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Testing.Builders;

/// <summary>
/// Builds ZIP archives byte by byte from <see cref="ZipEntrySpec"/> objects, independently of any PowerSharp writer
/// and of <c>System.IO.Compression.ZipArchive</c> (FR-TST-320, FR-TST-321). Defaults produce a valid archive
/// (PKWARE APPNOTE 6.3.x); every property that is set overrides the computed value and is written exactly, so a
/// test can build the malformed archive it needs: wrong CRCs and sizes, mismatching local and central headers,
/// raw names, bad extra fields, missing or odd data descriptors, Zip64 records, reordered or overlapping
/// entries, damaged end records, prefixes and trailing junk.
/// </summary>
/// <remarks>
/// Offsets written to the archive are absolute file offsets (a <see cref="Prefix"/> shifts them, as in a
/// self-extracting archive). All multi-byte values are little-endian.
/// </remarks>
public sealed class ZipBuilder
{
    private const uint LocalHeaderSignature = 0x04034B50;
    private const uint CentralHeaderSignature = 0x02014B50;
    private const uint EndOfCentralDirectorySignature = 0x06054B50;
    private const uint Zip64EndOfCentralDirectorySignature = 0x06064B50;
    private const uint Zip64LocatorSignature = 0x07064B50;
    private const uint DescriptorSignature = 0x08074B50;
    private const ushort Zip64ExtraId = 0x0001;
    private const uint Sentinel32 = 0xFFFFFFFF;
    private const ushort Sentinel16 = 0xFFFF;

    private readonly List<ZipEntrySpec> _entries = [];

    /// <summary>Gets the entries, in the order their local records are written.</summary>
    public IList<ZipEntrySpec> Entries => _entries;

    /// <summary>Gets or sets the order in which entries (by index) appear in the central directory; <see langword="null"/> uses the local order.</summary>
    public IList<int>? CentralDirectoryOrder { get; set; }

    /// <summary>Gets or sets bytes written before the first local header (for example a stub of a self-extracting archive).</summary>
    public byte[] Prefix { get; set; } = [];

    /// <summary>Gets or sets bytes written after the end of central directory record and its comment.</summary>
    public byte[] Suffix { get; set; } = [];

    /// <summary>Gets or sets the archive comment of the end record.</summary>
    public byte[] Comment { get; set; } = [];

    /// <summary>Gets or sets whether no central directory headers are written.</summary>
    public bool OmitCentralDirectory { get; set; }

    /// <summary>Gets or sets whether no end of central directory record is written.</summary>
    public bool OmitEndOfCentralDirectory { get; set; }

    /// <summary>Gets or sets the "number of this disk" of the end record.</summary>
    public ushort? EndDiskNumber { get; set; }

    /// <summary>Gets or sets the "disk where central directory starts" of the end record.</summary>
    public ushort? EndCentralDirectoryDisk { get; set; }

    /// <summary>Gets or sets the "number of central directory records on this disk" of the end record.</summary>
    public ushort? EndEntriesOnDisk { get; set; }

    /// <summary>Gets or sets the "total number of central directory records" of the end record.</summary>
    public ushort? EndTotalEntries { get; set; }

    /// <summary>Gets or sets the "size of central directory" of the end record.</summary>
    public uint? EndCentralDirectorySize { get; set; }

    /// <summary>Gets or sets the "offset of start of central directory" of the end record.</summary>
    public uint? EndCentralDirectoryOffset { get; set; }

    /// <summary>Gets or sets the comment length of the end record; the default is the real length.</summary>
    public ushort? EndCommentLength { get; set; }

    /// <summary>Gets or sets whether a Zip64 end of central directory record and locator are written before the end record.</summary>
    public bool Zip64EndOfCentralDirectory { get; set; }

    /// <summary>Gets or sets whether, with a Zip64 end record, the 16- and 32-bit fields of the end record hold the 0xFFFF and 0xFFFFFFFF markers (the default). Explicit overrides still win.</summary>
    public bool Zip64Markers { get; set; } = true;

    /// <summary>Gets or sets the "version made by" of the Zip64 end record (default 45).</summary>
    public ushort? Zip64VersionMadeBy { get; set; }

    /// <summary>Gets or sets the "version needed to extract" of the Zip64 end record (default 45).</summary>
    public ushort? Zip64VersionNeeded { get; set; }

    /// <summary>Gets or sets the "number of this disk" of the Zip64 end record.</summary>
    public uint? Zip64DiskNumber { get; set; }

    /// <summary>Gets or sets the "disk where central directory starts" of the Zip64 end record.</summary>
    public uint? Zip64CentralDirectoryDisk { get; set; }

    /// <summary>Gets or sets the "entries on this disk" of the Zip64 end record.</summary>
    public ulong? Zip64EntriesOnDisk { get; set; }

    /// <summary>Gets or sets the "total entries" of the Zip64 end record.</summary>
    public ulong? Zip64TotalEntries { get; set; }

    /// <summary>Gets or sets the "size of central directory" of the Zip64 end record.</summary>
    public ulong? Zip64CentralDirectorySize { get; set; }

    /// <summary>Gets or sets the "offset of start of central directory" of the Zip64 end record.</summary>
    public ulong? Zip64CentralDirectoryOffset { get; set; }

    /// <summary>Gets or sets the "size of zip64 end of central directory record" field (the length after its first 12 bytes); the default is 44 plus the extensible data.</summary>
    public ulong? Zip64RecordSize { get; set; }

    /// <summary>Gets or sets the Zip64 extensible data sector.</summary>
    public byte[] Zip64ExtensibleData { get; set; } = [];

    /// <summary>Gets or sets the "disk with the start of the Zip64 end record" of the locator.</summary>
    public uint? Zip64LocatorDisk { get; set; }

    /// <summary>Gets or sets the "offset of the Zip64 end record" of the locator.</summary>
    public ulong? Zip64LocatorRecordOffset { get; set; }

    /// <summary>Gets or sets the "total number of disks" of the locator (default 1).</summary>
    public uint? Zip64LocatorTotalDisks { get; set; }

    /// <summary>Adds an entry.</summary>
    /// <param name="entry">The entry spec; keep a reference to change it before <see cref="Build"/>.</param>
    /// <returns>This builder.</returns>
    public ZipBuilder Add(ZipEntrySpec entry)
    {
        _entries.Add(entry ?? throw new ArgumentNullException(nameof(entry)));
        return this;
    }

    /// <summary>Adds a Stored entry with a UTF-8 name and all defaults.</summary>
    /// <param name="name">The entry name.</param>
    /// <param name="data">The content.</param>
    /// <returns>This builder.</returns>
    public ZipBuilder Add(string name, byte[] data)
    {
        return Add(new ZipEntrySpec(name, data));
    }

    /// <summary>Builds the archive.</summary>
    /// <returns>The bytes.</returns>
    public byte[] Build()
    {
        return BuildLayout().ToArray();
    }

    /// <summary>Builds the archive and reports where each structure is.</summary>
    /// <returns>The bytes and the offsets.</returns>
    public ZipLayout BuildLayout()
    {
        using MemoryStream output = new();
        output.Write(Prefix);

        var layouts = new ZipEntryLayout[_entries.Count];
        for (int i = 0; i < _entries.Count; i++)
        {
            layouts[i] = WriteLocalRecord(output, _entries[i]);
        }

        ZipLayout result = new(layouts);
        long centralStart = output.Position;
        int centralCount = 0;
        if (!OmitCentralDirectory)
        {
            foreach (int index in CentralDirectoryOrder ?? Enumerable.Range(0, _entries.Count).ToList())
            {
                ZipEntrySpec entry = _entries[index];
                if (entry.OmitFromCentralDirectory)
                {
                    continue;
                }

                long offset = entry.CentralOffsetPointsToEntry is { } target
                    ? layouts[target].LocalHeaderOffset
                    : layouts[index].LocalHeaderOffset;
                layouts[index].CentralHeaderOffset = output.Position;
                WriteCentralHeader(output, entry, offset);
                layouts[index].CentralHeaderLength = output.Position - layouts[index].CentralHeaderOffset;
                centralCount++;
            }
        }

        long centralLength = output.Position - centralStart;
        result.CentralDirectoryOffset = centralStart;
        result.CentralDirectoryLength = centralLength;

        if (Zip64EndOfCentralDirectory)
        {
            result.Zip64EndOfCentralDirectoryOffset = output.Position;
            WriteZip64EndRecord(output, centralCount, centralStart, centralLength);
            result.Zip64LocatorOffset = output.Position;
            WriteZip64Locator(output, result.Zip64EndOfCentralDirectoryOffset);
        }

        if (!OmitEndOfCentralDirectory)
        {
            result.EndOfCentralDirectoryOffset = output.Position;
            WriteEndRecord(output, centralCount, centralStart, centralLength);
        }

        output.Write(Suffix);
        result.SetBytes(output.ToArray());
        return result;
    }

    private static ushort DefaultVersionNeeded(ZipEntrySpec entry)
    {
        if (entry.Zip64)
        {
            return 45;
        }

        return entry.Method == ZipEntrySpec.MethodDeflate || entry.DataDescriptor ? (ushort)20 : (ushort)10;
    }

    private static ZipEntryLayout WriteLocalRecord(MemoryStream output, ZipEntrySpec entry)
    {
        output.Write(entry.GapBefore);
        ZipEntryLayout layout = new() { LocalHeaderOffset = output.Position, HasLocalRecord = !entry.OmitLocalRecord };
        if (entry.OmitLocalRecord)
        {
            output.Write(entry.GapAfter);
            return layout;
        }

        byte[] payload = entry.GetPayload();
        uint crc = entry.Crc32 ?? ZipCrc32.Compute(entry.Data);
        ulong compressedSize = entry.CompressedSize ?? (ulong)payload.Length;
        ulong uncompressedSize = entry.UncompressedSize ?? (ulong)entry.Data.Length;

        uint localCrc = entry.LocalCrc32 ?? (entry.DataDescriptor ? 0 : crc);
        ulong localCompressed = entry.LocalCompressedSize ?? (entry.DataDescriptor ? 0 : compressedSize);
        ulong localUncompressed = entry.LocalUncompressedSize ?? (entry.DataDescriptor ? 0 : uncompressedSize);

        List<byte> extra = [];
        byte[] zip64 = entry.Zip64 && !entry.OmitZip64Extra
            ? Zip64Extra(localUncompressed, localCompressed)
            : [];
        byte[] other = Concat(entry.LocalExtraFields);
        extra.AddRange(entry.Zip64ExtraFirst ? zip64 : other);
        extra.AddRange(entry.Zip64ExtraFirst ? other : zip64);

        W32(output, LocalHeaderSignature);
        W16(output, entry.VersionNeeded ?? DefaultVersionNeeded(entry));
        W16(output, entry.GetFlags());
        W16(output, entry.Method);
        W16(output, entry.DosTime);
        W16(output, entry.DosDate);
        W32(output, localCrc);
        W32(output, entry.Zip64 ? Sentinel32 : unchecked((uint)localCompressed));
        W32(output, entry.Zip64 ? Sentinel32 : unchecked((uint)localUncompressed));
        W16(output, entry.LocalNameLength ?? checked((ushort)entry.NameBytes.Length));
        W16(output, entry.LocalExtraLength ?? checked((ushort)extra.Count));
        output.Write(entry.NameBytes);
        output.Write(extra.ToArray());
        layout.LocalHeaderLength = output.Position - layout.LocalHeaderOffset;

        layout.DataOffset = output.Position;
        layout.DataLength = payload.Length;
        output.Write(payload);

        if (entry.DataDescriptor)
        {
            layout.DescriptorOffset = output.Position;
            if (entry.DescriptorSignature)
            {
                W32(output, DescriptorSignature);
            }

            W32(output, entry.DescriptorCrc32 ?? crc);
            ulong descriptorCompressed = entry.DescriptorCompressedSize ?? compressedSize;
            ulong descriptorUncompressed = entry.DescriptorUncompressedSize ?? uncompressedSize;
            if (entry.DescriptorZip64 ?? entry.Zip64)
            {
                W64(output, descriptorCompressed);
                W64(output, descriptorUncompressed);
            }
            else
            {
                W32(output, unchecked((uint)descriptorCompressed));
                W32(output, unchecked((uint)descriptorUncompressed));
            }

            layout.DescriptorLength = output.Position - layout.DescriptorOffset;
        }

        output.Write(entry.GapAfter);
        return layout;
    }

    private static void WriteCentralHeader(MemoryStream output, ZipEntrySpec entry, long localOffset)
    {
        byte[] payload = entry.GetPayload();
        uint crc = entry.Crc32 ?? ZipCrc32.Compute(entry.Data);
        ulong compressedSize = entry.CompressedSize ?? (ulong)payload.Length;
        ulong uncompressedSize = entry.UncompressedSize ?? (ulong)entry.Data.Length;
        ulong offset = entry.CentralLocalHeaderOffset ?? (ulong)localOffset;
        bool offset64 = entry.Zip64Offset || offset > uint.MaxValue;

        byte[] zip64 = [];
        if ((entry.Zip64 || offset64) && !entry.OmitZip64Extra)
        {
            List<ulong> fields = [];
            if (entry.Zip64)
            {
                fields.Add(uncompressedSize);
                fields.Add(compressedSize);
            }

            if (offset64)
            {
                fields.Add(offset);
            }

            zip64 = Zip64Extra(fields);
        }

        List<byte> extra = [];
        byte[] other = Concat(entry.CentralExtraFields);
        extra.AddRange(entry.Zip64ExtraFirst ? zip64 : other);
        extra.AddRange(entry.Zip64ExtraFirst ? other : zip64);
        byte[] name = entry.CentralNameBytes ?? entry.NameBytes;

        W32(output, CentralHeaderSignature);
        W16(output, entry.VersionMadeBy ?? (entry.Zip64 || offset64 ? (ushort)0x002D : (ushort)0x0014));
        W16(output, entry.CentralVersionNeeded ?? entry.VersionNeeded ?? DefaultVersionNeeded(entry));
        W16(output, entry.CentralFlags ?? entry.GetFlags());
        W16(output, entry.CentralMethod ?? entry.Method);
        W16(output, entry.DosTime);
        W16(output, entry.DosDate);
        W32(output, crc);
        W32(output, entry.Zip64 ? Sentinel32 : unchecked((uint)compressedSize));
        W32(output, entry.Zip64 ? Sentinel32 : unchecked((uint)uncompressedSize));
        W16(output, entry.CentralNameLength ?? checked((ushort)name.Length));
        W16(output, entry.CentralExtraLength ?? checked((ushort)extra.Count));
        W16(output, entry.CentralCommentLength ?? checked((ushort)entry.Comment.Length));
        W16(output, entry.DiskNumberStart);
        W16(output, entry.InternalAttributes);
        W32(output, entry.ExternalAttributes);
        W32(output, offset64 ? Sentinel32 : unchecked((uint)offset));
        output.Write(name);
        output.Write(extra.ToArray());
        output.Write(entry.Comment);
    }

    private void WriteEndRecord(MemoryStream output, int count, long centralStart, long centralLength)
    {
        bool markers = Zip64EndOfCentralDirectory && Zip64Markers;
        W32(output, EndOfCentralDirectorySignature);
        W16(output, EndDiskNumber ?? 0);
        W16(output, EndCentralDirectoryDisk ?? 0);
        W16(output, EndEntriesOnDisk ?? (markers ? Sentinel16 : checked((ushort)count)));
        W16(output, EndTotalEntries ?? (markers ? Sentinel16 : checked((ushort)count)));
        W32(output, EndCentralDirectorySize ?? (markers ? Sentinel32 : checked((uint)centralLength)));
        W32(output, EndCentralDirectoryOffset ?? (markers ? Sentinel32 : checked((uint)centralStart)));
        W16(output, EndCommentLength ?? checked((ushort)Comment.Length));
        output.Write(Comment);
    }

    private void WriteZip64EndRecord(MemoryStream output, int count, long centralStart, long centralLength)
    {
        W32(output, Zip64EndOfCentralDirectorySignature);
        W64(output, Zip64RecordSize ?? (44UL + (ulong)Zip64ExtensibleData.Length));
        W16(output, Zip64VersionMadeBy ?? 45);
        W16(output, Zip64VersionNeeded ?? 45);
        W32(output, Zip64DiskNumber ?? 0);
        W32(output, Zip64CentralDirectoryDisk ?? 0);
        W64(output, Zip64EntriesOnDisk ?? (ulong)count);
        W64(output, Zip64TotalEntries ?? (ulong)count);
        W64(output, Zip64CentralDirectorySize ?? (ulong)centralLength);
        W64(output, Zip64CentralDirectoryOffset ?? (ulong)centralStart);
        output.Write(Zip64ExtensibleData);
    }

    private void WriteZip64Locator(MemoryStream output, long recordOffset)
    {
        W32(output, Zip64LocatorSignature);
        W32(output, Zip64LocatorDisk ?? 0);
        W64(output, Zip64LocatorRecordOffset ?? (ulong)recordOffset);
        W32(output, Zip64LocatorTotalDisks ?? 1);
    }

    private static byte[] Zip64Extra(params ulong[] values)
    {
        return Zip64Extra((IReadOnlyCollection<ulong>)values);
    }

    private static byte[] Zip64Extra(IReadOnlyCollection<ulong> values)
    {
        byte[] data = new byte[values.Count * 8];
        int position = 0;
        foreach (ulong value in values)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(position), value);
            position += 8;
        }

        return new ZipExtraField(Zip64ExtraId, data).ToBytes();
    }

    private static byte[] Concat(IList<ZipExtraField> fields)
    {
        return [.. fields.SelectMany(static f => f.ToBytes())];
    }

    private static void W16(Stream stream, ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
        stream.Write(buffer);
    }

    private static void W32(Stream stream, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        stream.Write(buffer);
    }

    private static void W64(Stream stream, ulong value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(buffer, value);
        stream.Write(buffer);
    }
}
