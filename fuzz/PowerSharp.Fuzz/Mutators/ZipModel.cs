// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// One entry of a <see cref="ZipModel"/>, field by field: every value of the local header, the payload, the data descriptor and the central
/// directory record is stored separately, so a mutation can make the two headers disagree. The model is the fuzzer's own; it mirrors what the
/// test package builder describes (method, flags, sizes, CRC, raw names, extra fields, descriptors, Zip64, order, overlaps) but lives in the
/// fuzz assembly, which must not reference test projects.
/// </summary>
internal sealed class ZipEntryModel
{
    // The central directory record.
    public ushort VersionMadeBy { get; set; } = 20;

    public ushort CentralVersionNeeded { get; set; } = 10;

    public ushort CentralFlags { get; set; }

    public ushort CentralMethod { get; set; }

    public ushort CentralTime { get; set; }

    public ushort CentralDate { get; set; } = 0x0021;

    public uint CentralCrc { get; set; }

    public uint CentralCompressedSize { get; set; }

    public uint CentralUncompressedSize { get; set; }

    public ushort DiskNumber { get; set; }

    public ushort InternalAttributes { get; set; }

    public uint ExternalAttributes { get; set; }

    public byte[] CentralName { get; set; } = [];

    public byte[] CentralExtra { get; set; } = [];

    public byte[] Comment { get; set; } = [];

    public ushort? CentralNameLength { get; set; }

    public ushort? CentralExtraLength { get; set; }

    public ushort? CommentLength { get; set; }

    /// <summary>Gets or sets a local header offset written to the central directory instead of the real one.</summary>
    public uint? OffsetOverride { get; set; }

    /// <summary>Gets or sets the entry whose local header this record points to, for records that share or overlap another entry's data.</summary>
    public ZipEntryModel? OffsetFrom { get; set; }

    // The local record.
    public bool HasLocal { get; set; } = true;

    /// <summary>Gets or sets the position in the file: records are written in ascending slot order.</summary>
    public int LocalSlot { get; set; }

    public byte[] GapBefore { get; set; } = [];

    public ushort LocalVersionNeeded { get; set; } = 10;

    public ushort LocalFlags { get; set; }

    public ushort LocalMethod { get; set; }

    public ushort LocalTime { get; set; }

    public ushort LocalDate { get; set; } = 0x0021;

    public uint LocalCrc { get; set; }

    public uint LocalCompressedSize { get; set; }

    public uint LocalUncompressedSize { get; set; }

    public byte[] LocalName { get; set; } = [];

    public byte[] LocalExtra { get; set; } = [];

    public ushort? LocalNameLength { get; set; }

    public ushort? LocalExtraLength { get; set; }

    public byte[] Payload { get; set; } = [];

    /// <summary>Gets or sets the raw data descriptor that follows the payload, or <see langword="null"/> for none.</summary>
    public byte[]? Descriptor { get; set; }

    /// <summary>Gets the offset at which the local record was written by the last <see cref="ZipModel.Write"/>.</summary>
    public long WrittenOffset { get; set; }

    /// <summary>Creates a conforming entry that stores <paramref name="data"/> uncompressed.</summary>
    /// <param name="name">The name bytes.</param>
    /// <param name="data">The content.</param>
    /// <returns>The entry.</returns>
    public static ZipEntryModel CreateStored(byte[] name, byte[] data)
    {
        var entry = new ZipEntryModel { LocalName = name, CentralName = name };
        entry.SetContent(data, 0, data, ZipModel.Crc32(data));
        return entry;
    }

    /// <summary>Copies the entry.</summary>
    /// <returns>An entry that equals this one, with its own arrays; <see cref="OffsetFrom"/> is not copied.</returns>
    public ZipEntryModel Clone()
    {
        var copy = (ZipEntryModel)MemberwiseClone();
        copy.OffsetFrom = null;
        copy.OffsetOverride = null;
        copy.CentralName = [.. CentralName];
        copy.CentralExtra = [.. CentralExtra];
        copy.Comment = [.. Comment];
        copy.GapBefore = [];
        copy.LocalName = [.. LocalName];
        copy.LocalExtra = [.. LocalExtra];
        copy.Payload = [.. Payload];
        copy.Descriptor = Descriptor is null ? null : [.. Descriptor];
        return copy;
    }

    /// <summary>
    /// Sets the payload and makes both headers consistent with it: method, sizes and CRC, no data descriptor, no Zip64 extra field.
    /// </summary>
    /// <param name="payload">The bytes as stored.</param>
    /// <param name="method">The compression method of <paramref name="payload"/>.</param>
    /// <param name="content">The uncompressed content.</param>
    /// <param name="crc">The CRC-32 of <paramref name="content"/>.</param>
    public void SetContent(byte[] payload, ushort method, byte[] content, uint crc)
    {
        Payload = payload;
        Descriptor = null;
        LocalExtra = ZipModel.RemoveExtra(LocalExtra, 0x0001);
        CentralExtra = ZipModel.RemoveExtra(CentralExtra, 0x0001);
        LocalFlags = CentralFlags = (ushort)(CentralFlags & ~0x0009);
        LocalMethod = CentralMethod = method;
        LocalVersionNeeded = CentralVersionNeeded = method == 8 ? (ushort)20 : (ushort)10;
        LocalCrc = CentralCrc = crc;
        LocalCompressedSize = CentralCompressedSize = (uint)payload.Length;
        LocalUncompressedSize = CentralUncompressedSize = (uint)content.Length;
    }
}

/// <summary>An archive as the fuzzer's ZIP mutator sees it: entries, archive-level records and every deliberate inconsistency.</summary>
internal sealed class ZipModel
{
    public const uint LocalSignature = 0x04034B50;
    public const uint CentralSignature = 0x02014B50;
    public const uint EndSignature = 0x06054B50;
    public const uint Zip64EndSignature = 0x06064B50;
    public const uint Zip64LocatorSignature = 0x07064B50;
    public const uint DescriptorSignature = 0x08074B50;

    private const int MaxEntries = 256;
    private const int MaxGap = 1024;

    /// <summary>Gets the entries in central directory order.</summary>
    public List<ZipEntryModel> Entries { get; } = [];

    public byte[] Prefix { get; set; } = [];

    public byte[] GapBeforeCentral { get; set; } = [];

    public byte[] Suffix { get; set; } = [];

    public byte[] Comment { get; set; } = [];

    public bool Zip64End { get; set; }

    public bool OmitCentralDirectory { get; set; }

    public bool OmitEnd { get; set; }

    /// <summary>Gets or sets the length to which the written archive is cut, or <see langword="null"/> for no cut.</summary>
    public int? TruncateTo { get; set; }

    public ushort? EndDisk { get; set; }

    public ushort? EndCentralDisk { get; set; }

    public ushort? EndEntriesOnDisk { get; set; }

    public ushort? EndTotalEntries { get; set; }

    public uint? EndCentralSize { get; set; }

    public uint? EndCentralOffset { get; set; }

    public ushort? EndCommentLength { get; set; }

    public ulong? Zip64RecordSize { get; set; }

    public ulong? Zip64Entries { get; set; }

    public ulong? Zip64CentralSize { get; set; }

    public ulong? Zip64CentralOffset { get; set; }

    public ulong? Zip64LocatorOffset { get; set; }

    public ushort? Zip64VersionNeeded { get; set; }

    public byte[] Zip64Extensible { get; set; } = [];

    /// <summary>Creates a small, conforming archive that looks like the start of an OPC package.</summary>
    /// <param name="random">The generator that picks the parts.</param>
    /// <returns>The model.</returns>
    public static ZipModel CreateMinimal(FuzzRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        var model = new ZipModel();
        model.Entries.Add(ZipEntryModel.CreateStored(
            "[Content_Types].xml"u8.ToArray(),
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"u8.ToArray()));
        model.Entries.Add(ZipEntryModel.CreateStored(
            "_rels/.rels"u8.ToArray(),
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/></Relationships>"u8.ToArray()));
        if (random.OneIn(2))
        {
            model.Entries.Add(ZipEntryModel.CreateStored("ppt/presentation.xml"u8.ToArray(), "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>"u8.ToArray()));
        }

        model.Renumber();
        return model;
    }

    /// <summary>Computes the CRC-32 (the polynomial of ZIP) of some bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The checksum.</returns>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc = CrcTable.Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    /// <summary>Computes the CRC-32 of a run of zero bytes without building it.</summary>
    /// <param name="count">The number of zero bytes.</param>
    /// <returns>The checksum.</returns>
    public static uint CrcOfZeros(ulong count)
    {
        uint crc = 0xFFFFFFFF;
        for (ulong i = 0; i < count; i++)
        {
            crc = CrcTable.Table[crc & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    /// <summary>Removes the extra fields of one header id (a field that does not fit the extra data is kept as it is).</summary>
    /// <param name="extra">The extra field bytes.</param>
    /// <param name="id">The header id.</param>
    /// <returns>The extra field bytes without the fields of that id.</returns>
    public static byte[] RemoveExtra(byte[] extra, ushort id)
    {
        List<byte> kept = [];
        int position = 0;
        while (position + 4 <= extra.Length)
        {
            int size = BinaryPrimitives.ReadUInt16LittleEndian(extra.AsSpan(position + 2));
            int end = position + 4 + size;
            if (end > extra.Length)
            {
                break;
            }

            if (BinaryPrimitives.ReadUInt16LittleEndian(extra.AsSpan(position)) != id)
            {
                kept.AddRange(extra.AsSpan(position, end - position).ToArray());
            }

            position = end;
        }

        kept.AddRange(extra.AsSpan(position).ToArray());
        return [.. kept];
    }

    /// <summary>Makes the local slots 0, 1, 2 ... in the order of the entries.</summary>
    public void Renumber()
    {
        for (int i = 0; i < Entries.Count; i++)
        {
            Entries[i].LocalSlot = i;
        }
    }

    /// <summary>Reads an archive, tolerating what a hostile one gets wrong.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The model, or <see langword="null"/> when the data has no end record or no readable central directory entry.</returns>
    public static ZipModel? TryParse(ReadOnlySpan<byte> data)
    {
        int end = FindEnd(data);
        if (end < 0)
        {
            return null;
        }

        var model = new ZipModel();
        int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(data[(end + 20)..]);
        int commentAvailable = Math.Min(commentLength, data.Length - end - 22);
        model.Comment = data.Slice(end + 22, commentAvailable).ToArray();
        model.Suffix = data[(end + 22 + commentAvailable)..].ToArray();

        ulong centralOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[(end + 16)..]);
        ulong total = BinaryPrimitives.ReadUInt16LittleEndian(data[(end + 10)..]);
        if (end >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(data[(end - 20)..]) == Zip64LocatorSignature)
        {
            ulong recordOffset = BinaryPrimitives.ReadUInt64LittleEndian(data[(end - 12)..]);
            if (data.Length >= 56 && recordOffset <= (ulong)(data.Length - 56) && BinaryPrimitives.ReadUInt32LittleEndian(data[(int)recordOffset..]) == Zip64EndSignature)
            {
                model.Zip64End = true;
                ReadOnlySpan<byte> record = data[(int)recordOffset..];
                if (centralOffset == uint.MaxValue)
                {
                    centralOffset = BinaryPrimitives.ReadUInt64LittleEndian(record[48..]);
                }

                if (total == ushort.MaxValue)
                {
                    total = BinaryPrimitives.ReadUInt64LittleEndian(record[32..]);
                }
            }
        }

        var offsets = new List<ulong>();
        ulong position = centralOffset;
        for (ulong i = 0; i < total && i < MaxEntries; i++)
        {
            if (!Fits(position, 46, data.Length) || BinaryPrimitives.ReadUInt32LittleEndian(data[(int)position..]) != CentralSignature)
            {
                break;
            }

            ReadOnlySpan<byte> header = data[(int)position..];
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
            int entryCommentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            if (!Fits(position, 46UL + (ulong)nameLength + (ulong)extraLength + (ulong)entryCommentLength, data.Length))
            {
                break;
            }

            var entry = new ZipEntryModel
            {
                VersionMadeBy = BinaryPrimitives.ReadUInt16LittleEndian(header[4..]),
                CentralVersionNeeded = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]),
                CentralFlags = BinaryPrimitives.ReadUInt16LittleEndian(header[8..]),
                CentralMethod = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]),
                CentralTime = BinaryPrimitives.ReadUInt16LittleEndian(header[12..]),
                CentralDate = BinaryPrimitives.ReadUInt16LittleEndian(header[14..]),
                CentralCrc = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]),
                CentralCompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]),
                CentralUncompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]),
                DiskNumber = BinaryPrimitives.ReadUInt16LittleEndian(header[34..]),
                InternalAttributes = BinaryPrimitives.ReadUInt16LittleEndian(header[36..]),
                ExternalAttributes = BinaryPrimitives.ReadUInt32LittleEndian(header[38..]),
                CentralName = header.Slice(46, nameLength).ToArray(),
                CentralExtra = header.Slice(46 + nameLength, extraLength).ToArray(),
                Comment = header.Slice(46 + nameLength + extraLength, entryCommentLength).ToArray(),
            };
            ulong offset = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
            ZipExtraReader.ReadZip64(entry.CentralExtra, entry.CentralUncompressedSize == uint.MaxValue, entry.CentralCompressedSize == uint.MaxValue, offset == uint.MaxValue, out ulong uncompressed, out ulong compressed, out ulong zip64Offset);
            if (offset == uint.MaxValue)
            {
                offset = zip64Offset;
            }

            entry.LocalName = entry.CentralName;
            model.Entries.Add(entry);
            offsets.Add(offset);
            ReadLocal(data, entry, offset, entry.CentralUncompressedSize == uint.MaxValue ? uncompressed : entry.CentralUncompressedSize, entry.CentralCompressedSize == uint.MaxValue ? compressed : entry.CentralCompressedSize, centralOffset < (ulong)data.Length ? centralOffset : (ulong)data.Length);
            position += 46 + (ulong)nameLength + (ulong)extraLength + (ulong)entryCommentLength;
        }

        if (model.Entries.Count == 0)
        {
            return null;
        }

        model.AssignLayout(data, offsets, centralOffset);
        return model;
    }

    /// <summary>Writes the archive: records in slot order, then the central directory, the Zip64 records and the end record.</summary>
    /// <returns>The bytes.</returns>
    public byte[] Write()
    {
        using var output = new MemoryStream();
        output.Write(Prefix);
        foreach (ZipEntryModel entry in Entries.Where(static entry => entry.HasLocal).OrderBy(static entry => entry.LocalSlot))
        {
            WriteLocal(output, entry);
        }

        output.Write(GapBeforeCentral);
        long centralStart = output.Position;
        int count = 0;
        if (!OmitCentralDirectory)
        {
            foreach (ZipEntryModel entry in Entries)
            {
                WriteCentral(output, entry);
                count++;
            }
        }

        long centralLength = output.Position - centralStart;
        if (Zip64End)
        {
            long recordOffset = output.Position;
            WriteInt(output, Zip64EndSignature, 4);
            WriteInt(output, Zip64RecordSize ?? (44UL + (ulong)Zip64Extensible.Length), 8);
            WriteInt(output, 45, 2);
            WriteInt(output, Zip64VersionNeeded ?? (ushort)45, 2);
            WriteInt(output, 0, 4);
            WriteInt(output, 0, 4);
            WriteInt(output, (ulong)count, 8);
            WriteInt(output, Zip64Entries ?? (ulong)count, 8);
            WriteInt(output, Zip64CentralSize ?? (ulong)centralLength, 8);
            WriteInt(output, Zip64CentralOffset ?? (ulong)centralStart, 8);
            output.Write(Zip64Extensible);
            WriteInt(output, Zip64LocatorSignature, 4);
            WriteInt(output, 0, 4);
            WriteInt(output, Zip64LocatorOffset ?? (ulong)recordOffset, 8);
            WriteInt(output, 1, 4);
        }

        if (!OmitEnd)
        {
            WriteInt(output, EndSignature, 4);
            WriteInt(output, EndDisk ?? (ushort)0, 2);
            WriteInt(output, EndCentralDisk ?? (ushort)0, 2);
            WriteInt(output, EndEntriesOnDisk ?? (ushort)count, 2);
            WriteInt(output, EndTotalEntries ?? (ushort)count, 2);
            WriteInt(output, EndCentralSize ?? (uint)centralLength, 4);
            WriteInt(output, EndCentralOffset ?? (uint)centralStart, 4);
            WriteInt(output, EndCommentLength ?? (ushort)Comment.Length, 2);
            output.Write(Comment);
        }

        output.Write(Suffix);
        byte[] bytes = output.ToArray();
        return TruncateTo is { } length && length < bytes.Length ? bytes[..Math.Max(length, 0)] : bytes;
    }

    // Whether length bytes from a position that was read from the data lie inside it; the sum is never formed, so a huge value cannot wrap.
    private static bool Fits(ulong position, ulong length, int dataLength)
    {
        return position <= (ulong)dataLength && length <= (ulong)dataLength - position;
    }

    private static int FindEnd(ReadOnlySpan<byte> data)
    {
        int lowest = Math.Max(0, data.Length - 22 - ushort.MaxValue);
        for (int i = data.Length - 22; i >= lowest; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(data[i..]) == EndSignature)
            {
                return i;
            }
        }

        return -1;
    }

    private static void ReadLocal(ReadOnlySpan<byte> data, ZipEntryModel entry, ulong offset, ulong uncompressed, ulong compressed, ulong limit)
    {
        entry.LocalVersionNeeded = entry.CentralVersionNeeded;
        entry.LocalFlags = entry.CentralFlags;
        entry.LocalMethod = entry.CentralMethod;
        entry.LocalTime = entry.CentralTime;
        entry.LocalDate = entry.CentralDate;
        entry.LocalCrc = entry.CentralCrc;
        entry.LocalCompressedSize = entry.CentralCompressedSize;
        entry.LocalUncompressedSize = entry.CentralUncompressedSize;
        if (!Fits(offset, 30, data.Length) || BinaryPrimitives.ReadUInt32LittleEndian(data[(int)offset..]) != LocalSignature)
        {
            entry.HasLocal = false;
            entry.OffsetOverride = (uint)offset;
            return;
        }

        ReadOnlySpan<byte> header = data[(int)offset..];
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[26..]);
        int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
        ulong dataStart = offset + 30 + (ulong)nameLength + (ulong)extraLength;
        if (!Fits(dataStart, 0, data.Length))
        {
            entry.HasLocal = false;
            entry.OffsetOverride = (uint)offset;
            return;
        }

        entry.LocalVersionNeeded = BinaryPrimitives.ReadUInt16LittleEndian(header[4..]);
        entry.LocalFlags = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]);
        entry.LocalMethod = BinaryPrimitives.ReadUInt16LittleEndian(header[8..]);
        entry.LocalTime = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
        entry.LocalDate = BinaryPrimitives.ReadUInt16LittleEndian(header[12..]);
        entry.LocalCrc = BinaryPrimitives.ReadUInt32LittleEndian(header[14..]);
        entry.LocalCompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(header[18..]);
        entry.LocalUncompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(header[22..]);
        entry.LocalName = header.Slice(30, nameLength).ToArray();
        entry.LocalExtra = header.Slice(30 + nameLength, extraLength).ToArray();

        ulong available = (ulong)data.Length - dataStart;
        int payloadLength = (int)Math.Min(compressed, available);
        entry.Payload = data.Slice((int)dataStart, payloadLength).ToArray();
        if ((entry.LocalFlags & 0x0008) != 0)
        {
            ulong descriptorStart = dataStart + (ulong)payloadLength;
            bool zip64 = uncompressed > uint.MaxValue || compressed > uint.MaxValue || ZipExtraReader.Contains(entry.CentralExtra, 0x0001) || ZipExtraReader.Contains(entry.LocalExtra, 0x0001);
            bool signed = descriptorStart + 4 <= (ulong)data.Length && BinaryPrimitives.ReadUInt32LittleEndian(data[(int)descriptorStart..]) == DescriptorSignature;
            ulong size = (signed ? 4UL : 0UL) + 4 + (zip64 ? 16UL : 8UL);
            ulong stop = descriptorStart < limit ? Math.Min(limit, (ulong)data.Length) : (ulong)data.Length;
            if (descriptorStart + size <= stop)
            {
                entry.Descriptor = data.Slice((int)descriptorStart, (int)size).ToArray();
            }
        }
    }

    /// <summary>Sorts the entries by their position in the file, records the bytes between records and the entries that share a record.</summary>
    private void AssignLayout(ReadOnlySpan<byte> data, List<ulong> offsets, ulong centralOffset)
    {
        int[] order = [.. Enumerable.Range(0, Entries.Count).Where(i => Entries[i].HasLocal).OrderBy(i => offsets[i]).ThenBy(static i => i)];
        ulong firstOffset = order.Length == 0 ? 0 : offsets[order[0]];
        if (firstOffset > 0 && firstOffset <= MaxGap * 64UL && firstOffset <= (ulong)data.Length)
        {
            Prefix = data[..(int)firstOffset].ToArray();
        }

        ulong cursor = (ulong)Prefix.Length;
        int slot = 0;
        ZipEntryModel? previous = null;
        ulong previousOffset = ulong.MaxValue;
        foreach (int index in order)
        {
            ZipEntryModel entry = Entries[index];
            if (offsets[index] == previousOffset && previous is not null)
            {
                // A second central directory record for the same local record.
                entry.HasLocal = false;
                entry.OffsetFrom = previous;
                continue;
            }

            entry.LocalSlot = slot++;
            previousOffset = offsets[index];
            previous = entry;
            if (offsets[index] > cursor && offsets[index] - cursor <= MaxGap)
            {
                entry.GapBefore = data.Slice((int)cursor, (int)(offsets[index] - cursor)).ToArray();
                cursor = offsets[index];
            }
            else if (offsets[index] != cursor)
            {
                entry.OffsetOverride = (uint)offsets[index];
            }

            cursor += RecordLength(entry);
        }

        foreach (ZipEntryModel entry in Entries.Where(static entry => !entry.HasLocal && entry.OffsetFrom is null))
        {
            entry.LocalSlot = slot++;
        }

        if (centralOffset > cursor && centralOffset - cursor <= MaxGap && centralOffset <= (ulong)data.Length)
        {
            GapBeforeCentral = data.Slice((int)cursor, (int)(centralOffset - cursor)).ToArray();
        }
    }

    private static ulong RecordLength(ZipEntryModel entry)
    {
        return 30UL + (ulong)entry.LocalName.Length + (ulong)entry.LocalExtra.Length + (ulong)entry.Payload.Length + (ulong)(entry.Descriptor?.Length ?? 0);
    }

    private static void WriteLocal(MemoryStream output, ZipEntryModel entry)
    {
        output.Write(entry.GapBefore);
        entry.WrittenOffset = output.Position;
        WriteInt(output, LocalSignature, 4);
        WriteInt(output, entry.LocalVersionNeeded, 2);
        WriteInt(output, entry.LocalFlags, 2);
        WriteInt(output, entry.LocalMethod, 2);
        WriteInt(output, entry.LocalTime, 2);
        WriteInt(output, entry.LocalDate, 2);
        WriteInt(output, entry.LocalCrc, 4);
        WriteInt(output, entry.LocalCompressedSize, 4);
        WriteInt(output, entry.LocalUncompressedSize, 4);
        WriteInt(output, entry.LocalNameLength ?? (ushort)entry.LocalName.Length, 2);
        WriteInt(output, entry.LocalExtraLength ?? (ushort)entry.LocalExtra.Length, 2);
        output.Write(entry.LocalName);
        output.Write(entry.LocalExtra);
        output.Write(entry.Payload);
        if (entry.Descriptor is not null)
        {
            output.Write(entry.Descriptor);
        }
    }

    private static void WriteCentral(MemoryStream output, ZipEntryModel entry)
    {
        ZipEntryModel owner = entry.OffsetFrom ?? entry;
        WriteInt(output, CentralSignature, 4);
        WriteInt(output, entry.VersionMadeBy, 2);
        WriteInt(output, entry.CentralVersionNeeded, 2);
        WriteInt(output, entry.CentralFlags, 2);
        WriteInt(output, entry.CentralMethod, 2);
        WriteInt(output, entry.CentralTime, 2);
        WriteInt(output, entry.CentralDate, 2);
        WriteInt(output, entry.CentralCrc, 4);
        WriteInt(output, entry.CentralCompressedSize, 4);
        WriteInt(output, entry.CentralUncompressedSize, 4);
        WriteInt(output, entry.CentralNameLength ?? (ushort)entry.CentralName.Length, 2);
        WriteInt(output, entry.CentralExtraLength ?? (ushort)entry.CentralExtra.Length, 2);
        WriteInt(output, entry.CommentLength ?? (ushort)entry.Comment.Length, 2);
        WriteInt(output, entry.DiskNumber, 2);
        WriteInt(output, entry.InternalAttributes, 2);
        WriteInt(output, entry.ExternalAttributes, 4);
        WriteInt(output, entry.OffsetOverride ?? (uint)owner.WrittenOffset, 4);
        output.Write(entry.CentralName);
        output.Write(entry.CentralExtra);
        output.Write(entry.Comment);
    }

    private static void WriteInt(MemoryStream output, ulong value, int width)
    {
        Span<byte> bytes = stackalloc byte[8];
        ByteMutators.WriteInteger(bytes, width, value, bigEndian: false);
        output.Write(bytes[..width]);
    }

    private static class CrcTable
    {
        public static readonly uint[] Table = Build();

        private static uint[] Build()
        {
            uint[] table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                }

                table[n] = c;
            }

            return table;
        }
    }
}

/// <summary>Reads the extra fields that the ZIP mutator needs to understand.</summary>
internal static class ZipExtraReader
{
    /// <summary>Gets whether an extra field of a header id is present.</summary>
    /// <param name="extra">The extra field bytes.</param>
    /// <param name="id">The header id.</param>
    /// <returns><see langword="true"/> when a field with that id fits the data.</returns>
    public static bool Contains(ReadOnlySpan<byte> extra, ushort id)
    {
        return Find(extra, id, out _);
    }

    /// <summary>Reads the 64-bit values of the Zip64 extra field that replace 32-bit sentinels, in the order of APPNOTE 4.5.3.</summary>
    /// <param name="extra">The extra field bytes.</param>
    /// <param name="uncompressed">Whether the uncompressed size is a sentinel.</param>
    /// <param name="compressed">Whether the compressed size is a sentinel.</param>
    /// <param name="offset">Whether the local header offset is a sentinel.</param>
    /// <param name="uncompressedSize">The uncompressed size, or 0.</param>
    /// <param name="compressedSize">The compressed size, or 0.</param>
    /// <param name="localOffset">The offset, or 0.</param>
    public static void ReadZip64(ReadOnlySpan<byte> extra, bool uncompressed, bool compressed, bool offset, out ulong uncompressedSize, out ulong compressedSize, out ulong localOffset)
    {
        uncompressedSize = compressedSize = localOffset = 0;
        if (!Find(extra, 0x0001, out ReadOnlySpan<byte> field))
        {
            return;
        }

        if (uncompressed && field.Length >= 8)
        {
            uncompressedSize = BinaryPrimitives.ReadUInt64LittleEndian(field);
            field = field[8..];
        }

        if (compressed && field.Length >= 8)
        {
            compressedSize = BinaryPrimitives.ReadUInt64LittleEndian(field);
            field = field[8..];
        }

        if (offset && field.Length >= 8)
        {
            localOffset = BinaryPrimitives.ReadUInt64LittleEndian(field);
        }
    }

    private static bool Find(ReadOnlySpan<byte> extra, ushort id, out ReadOnlySpan<byte> field)
    {
        int position = 0;
        while (position + 4 <= extra.Length)
        {
            int size = BinaryPrimitives.ReadUInt16LittleEndian(extra[(position + 2)..]);
            if (position + 4 + size > extra.Length)
            {
                break;
            }

            if (BinaryPrimitives.ReadUInt16LittleEndian(extra[position..]) == id)
            {
                field = extra.Slice(position + 4, size);
                return true;
            }

            position += 4 + size;
        }

        field = default;
        return false;
    }
}

/// <summary>Builds Deflate streams by hand, so that the bytes do not depend on the runtime's zlib.</summary>
internal static class DeflateWriter
{
    /// <summary>The longest match a Deflate stream can code, in bytes.</summary>
    public const int MatchLength = 258;

    /// <summary>
    /// Creates a stream of one fixed-Huffman block that codes a zero byte followed by <paramref name="matches"/> copies of the previous
    /// 258 bytes (length 258, distance 1): 13 bits for 258 bytes, a ratio of about 160 to 1.
    /// </summary>
    /// <param name="matches">The number of matches.</param>
    /// <returns>The stream; it inflates to <c>1 + 258 * matches</c> zero bytes.</returns>
    public static byte[] ZeroBomb(int matches)
    {
        var bits = new BitWriter();
        bits.WriteBits(1, 1, msbFirst: false);
        bits.WriteBits(1, 2, msbFirst: false);
        bits.WriteBits(0x30, 8, msbFirst: true);
        for (int i = 0; i < matches; i++)
        {
            bits.WriteBits(0xC5, 8, msbFirst: true);
            bits.WriteBits(0, 5, msbFirst: true);
        }

        bits.WriteBits(0, 7, msbFirst: true);
        return bits.ToArray();
    }

    /// <summary>Wraps data in uncompressed Deflate blocks (RFC 1951 BTYPE 00).</summary>
    /// <param name="data">The data.</param>
    /// <returns>The stream.</returns>
    public static byte[] StoredBlocks(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        Span<byte> header = stackalloc byte[4];
        int position = 0;
        do
        {
            int length = Math.Min(data.Length - position, ushort.MaxValue);
            bool last = position + length >= data.Length;
            output.WriteByte(last ? (byte)1 : (byte)0);
            BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)length);
            BinaryPrimitives.WriteUInt16LittleEndian(header[2..], (ushort)~length);
            output.Write(header);
            output.Write(data.Slice(position, length));
            position += length;
        }
        while (position < data.Length);

        return output.ToArray();
    }

    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _bitCount;

        public void WriteBits(int value, int count, bool msbFirst)
        {
            for (int i = 0; i < count; i++)
            {
                int bit = msbFirst ? (value >> (count - 1 - i)) & 1 : (value >> i) & 1;
                if (_bitCount % 8 == 0)
                {
                    _bytes.Add(0);
                }

                _bytes[^1] |= (byte)(bit << (_bitCount % 8));
                _bitCount++;
            }
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }
    }
}
