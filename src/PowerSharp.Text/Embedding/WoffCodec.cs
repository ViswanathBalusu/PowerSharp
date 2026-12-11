// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Converts between WOFF 1.0 web fonts and standard sfnt fonts (W3C WOFF File Format 1.0; chapter 12 sections 3.6 and 4.14,
/// FR-LYT-350, FR-LYT-351).
/// </summary>
/// <remarks>
/// <para>
/// Decoding reads the 44-byte header and the table directory, checks every table against the data (inside the file, after the
/// directory, never overlapping another table, <c>compLength</c> not above <c>origLength</c>), inflates the tables whose compressed
/// length is smaller than the original with zlib (RFC 1950, <see cref="ZLibStream"/>) and requires that each inflates to exactly
/// <c>origLength</c> bytes. The size of the font that the directory declares is limited by <c>Font.MaxDecompressedSize</c> (at most
/// 256 MiB and 100 times the size of the WOFF data) before anything is allocated. The extended metadata and the private data are
/// ignored; blocks that do not lie behind the font data inside the file are reported as PS1202 and ignored. Faults that do not hurt
/// the font (an unsorted directory, a table offset that is not a multiple of 4, a wrong <c>totalSfntSize</c>, a table checksum that
/// differs from the directory) are reported as PS1202 and the font is used. The sfnt is written by
/// <see cref="FontProgramBuilder.Build"/>: tables in tag order, 4-byte padding, fresh checksums and <c>checkSumAdjustment</c>.
/// </para>
/// <para>
/// Encoding writes each table of a font (the first face of a collection) deflated when that is smaller than the table and as it is
/// otherwise, in tag order with 4-byte alignment, without metadata and private data; the version fields come from the font revision
/// of <c>head</c>. The output depends only on the input and the zlib implementation of the runtime. Malformed data throws
/// <see cref="CorruptDocumentException"/> after PS1201 was reported; <c>FontFace.Load</c> decodes WOFF data itself.
/// </para>
/// </remarks>
public static class WoffCodec
{
    /// <summary>The signature <c>wOFF</c>.</summary>
    internal const uint Signature = 0x774F4646;

    /// <summary>The length of the WOFF 1.0 header in bytes.</summary>
    internal const int HeaderLength = 44;

    /// <summary>The length of one table directory entry in bytes.</summary>
    internal const int DirectoryEntryLength = 20;

    /// <summary>Decodes WOFF 1.0 data to a standard sfnt font.</summary>
    /// <param name="woff">The WOFF 1.0 data.</param>
    /// <returns>The bytes of the sfnt font.</returns>
    /// <exception cref="UnsupportedFormatException">The data does not start with the WOFF signature <c>wOFF</c> (PS1201).</exception>
    /// <exception cref="CorruptDocumentException">The data is malformed, larger than <c>Font.MaxFileSize</c>, or inflates to more than <c>Font.MaxDecompressedSize</c> (PS1201).</exception>
    public static byte[] Decode(ReadOnlySpan<byte> woff)
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        FontFaults.RequireFileSize(reporter, null, woff.Length);
        return DecodeCore(woff, reporter, null);
    }

    /// <summary>
    /// Encodes a font as WOFF 1.0 (FR-LYT-351): each table is deflated with zlib only when that makes it smaller, tables are written in
    /// tag order at 4-byte boundaries, and there is no metadata or private data. A collection is encoded as its first face.
    /// </summary>
    /// <param name="sfnt">The font: a TrueType or OpenType font, or a collection.</param>
    /// <returns>The WOFF 1.0 file.</returns>
    /// <exception cref="CorruptDocumentException">The data is not a usable sfnt font or the result would be larger than <c>Font.MaxFileSize</c> (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The data is in another font format, such as WOFF.</exception>
    public static byte[] Encode(ReadOnlySpan<byte> sfnt)
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        FontFaults.RequireFileSize(reporter, null, sfnt.Length);
        byte[] input = sfnt.ToArray();
        var directory = SfntDirectory.Open(TableSource.FromMemory(input, reporter), 0, reporter);
        if (FontCollectionHeader.IsCollection(input))
        {
            byte[] face = FontProgramBuilder.Extract(directory, reporter);
            directory = SfntDirectory.Open(TableSource.FromMemory(face, reporter), 0, reporter);
        }

        return EncodeDirectory(directory, reporter);
    }

    /// <summary>Tells whether data starts with the WOFF 1.0 signature.</summary>
    /// <param name="start">The first bytes of the data.</param>
    /// <returns><see langword="true"/> when the first four bytes are <c>wOFF</c>.</returns>
    internal static bool IsWoff(ReadOnlySpan<byte> start)
    {
        return start.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(start) == Signature;
    }

    /// <summary>
    /// Decodes a font file when it is WOFF 1.0 (the container dispatch of <c>FontFace.Load</c>, FR-LYT-029); any other file is returned
    /// unchanged.
    /// </summary>
    /// <param name="source">The font file.</param>
    /// <param name="reporter">The reporter that receives PS1201 when the WOFF data cannot be decoded, and PS1202 for repaired faults.</param>
    /// <returns>The source itself, or a source over the decoded sfnt font with the same name.</returns>
    /// <exception cref="CorruptDocumentException">The WOFF data is malformed or exceeds a limit (PS1201, reported first).</exception>
    internal static TableSource DecodeIfWoff(TableSource source, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);
        if (!source.TryRead(0, Math.Min(source.Length, 4), out ReadOnlyMemory<byte> start) || !IsWoff(start.Span)
            || !source.TryRead(0, source.Length, out ReadOnlyMemory<byte> data))
        {
            return source;
        }

        byte[] sfnt = DecodeCore(data.Span, reporter, source.Name);
        return TableSource.FromMemory(sfnt, reporter, source.Name);
    }

    private static byte[] DecodeCore(ReadOnlySpan<byte> data, DiagnosticsReporter reporter, string? name)
    {
        if (!IsWoff(data))
        {
            FontFaults.ThrowUnsupported(reporter, name, 0, "The data is not a WOFF 1.0 font: it does not start with 'wOFF'.");
        }

        if (data.Length < HeaderLength)
        {
            FontFaults.ThrowUnusable(reporter, name, 0, "The WOFF header is truncated.");
        }

        uint flavor = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(4));
        uint length = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(8));
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(12));
        int reserved = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(14));
        uint totalSfntSize = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(16));
        if (length != data.Length)
        {
            FontFaults.ThrowUnusable(reporter, name, 8, string.Create(CultureInfo.InvariantCulture, $"The WOFF header gives the length {length}, but the data has {data.Length} bytes."));
        }

        if (tableCount == 0 || tableCount > SfntDirectory.MaxTables)
        {
            FontFaults.ThrowUnusable(reporter, name, 12, "The WOFF font has no tables or more tables than Font.MaxTables (512).");
        }

        if (reserved != 0)
        {
            FontFaults.ThrowUnusable(reporter, name, 14, "The reserved field of the WOFF header is not zero.");
        }

        if (flavor == SfntTag.TrueTypeCollection)
        {
            FontFaults.ThrowUnusable(reporter, name, 4, "The flavor of the WOFF font is 'ttcf'; WOFF 1.0 cannot hold a font collection.");
        }

        long directoryEnd = HeaderLength + ((long)tableCount * DirectoryEntryLength);
        if (directoryEnd > data.Length)
        {
            FontFaults.ThrowUnusable(reporter, name, HeaderLength, "The WOFF table directory is truncated.");
        }

        Entry[] entries = ReadDirectory(data, tableCount, directoryEnd, reporter, name, out long declaredSfntSize, out long fontDataEnd);
        if (declaredSfntSize != totalSfntSize)
        {
            FontFaults.ReportFault(reporter, name, 16, "WOFF/header", "The totalSfntSize does not match the table directory; the size from the directory is used.");
        }

        CheckBlocks(data, fontDataEnd, reporter, name);

        // The limit is checked on the size that the directory declares, before any table is allocated (FR-LYT-350, FR-LYT-430).
        TextLimits.RequireDecompressedSize(reporter, name, data.Length, declaredSfntSize);

        var tables = new KeyValuePair<uint, ReadOnlyMemory<byte>>[tableCount];
        for (int i = 0; i < tableCount; i++)
        {
            Entry entry = entries[i];
            byte[] table;
            if (entry.OriginalLength == 0)
            {
                table = [];
            }
            else if (entry.CompressedLength == entry.OriginalLength)
            {
                table = data.Slice((int)entry.Offset, (int)entry.CompressedLength).ToArray();
            }
            else
            {
                table = new byte[entry.OriginalLength];
                if (!TryInflate(data.Slice((int)entry.Offset, (int)entry.CompressedLength), table))
                {
                    FontFaults.ThrowUnusable(
                        reporter,
                        name,
                        entry.DirectoryPosition,
                        "The zlib stream of the WOFF table '" + SfntTag.ToText(entry.Tag) + "' is damaged or does not inflate to exactly the size the table directory declares.");
                }
            }

            if (!SfntDirectory.VerifyChecksum(new SfntTableRecord(entry.Tag, entry.Checksum, 0, (uint)table.Length), table))
            {
                FontFaults.ReportFault(reporter, name, entry.DirectoryPosition, "WOFF/" + SfntTag.ToText(entry.Tag), "The checksum of the table differs from the one of the table directory; the table is used.");
            }

            tables[i] = new KeyValuePair<uint, ReadOnlyMemory<byte>>(entry.Tag, table);
        }

        return FontProgramBuilder.Build(flavor, tables);
    }

    private static Entry[] ReadDirectory(
        ReadOnlySpan<byte> data,
        int tableCount,
        long directoryEnd,
        DiagnosticsReporter reporter,
        string? name,
        out long declaredSfntSize,
        out long fontDataEnd)
    {
        var entries = new Entry[tableCount];
        var seen = new HashSet<uint>();
        var ranges = new List<long>(tableCount);
        declaredSfntSize = SfntDirectory.OffsetTableLength + ((long)tableCount * SfntDirectory.TableRecordLength);
        fontDataEnd = directoryEnd;
        bool unsorted = false;
        bool misaligned = false;
        for (int i = 0; i < tableCount; i++)
        {
            int position = HeaderLength + (i * DirectoryEntryLength);
            ReadOnlySpan<byte> record = data.Slice(position, DirectoryEntryLength);
            uint tag = BinaryPrimitives.ReadUInt32BigEndian(record);
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(record.Slice(4));
            uint compressedLength = BinaryPrimitives.ReadUInt32BigEndian(record.Slice(8));
            uint originalLength = BinaryPrimitives.ReadUInt32BigEndian(record.Slice(12));
            uint checksum = BinaryPrimitives.ReadUInt32BigEndian(record.Slice(16));
            string text = SfntTag.ToText(tag);

            if (!seen.Add(tag))
            {
                FontFaults.ThrowUnusable(reporter, name, position, "The WOFF table directory lists the table '" + text + "' twice.");
            }

            if (compressedLength > originalLength)
            {
                FontFaults.ThrowUnusable(reporter, name, position, "The WOFF table '" + text + "' has a compLength larger than its origLength.");
            }

            if (compressedLength == 0 && originalLength != 0)
            {
                FontFaults.ThrowUnusable(reporter, name, position, "The WOFF table '" + text + "' has no data but an origLength other than 0.");
            }

            if (compressedLength != 0)
            {
                long end = (long)offset + compressedLength;
                if (offset < directoryEnd || end > data.Length)
                {
                    FontFaults.ThrowUnusable(reporter, name, position, "The data of the WOFF table '" + text + "' lies inside the header or directory, or outside the data.");
                }

                ranges.Add(((long)offset << 9) | (uint)i);
                fontDataEnd = Math.Max(fontDataEnd, end);
            }

            unsorted |= i > 0 && tag < entries[i - 1].Tag;
            misaligned |= (offset & 3) != 0;
            declaredSfntSize += (originalLength + 3L) & ~3L;
            entries[i] = new Entry(tag, offset, compressedLength, originalLength, checksum, position);
        }

        // Sort the ranges by offset (the index in the low bits makes the order total); a range that starts before the end of the
        // previous one overlaps it.
        long[] sorted = [.. ranges];
        Array.Sort(sorted);
        long previousEnd = 0;
        foreach (long key in sorted)
        {
            Entry entry = entries[(int)(key & 0x1FF)];
            if (entry.Offset < previousEnd)
            {
                FontFaults.ThrowUnusable(reporter, name, entry.DirectoryPosition, "The data of the WOFF table '" + SfntTag.ToText(entry.Tag) + "' overlaps the data of another table.");
            }

            previousEnd = (long)entry.Offset + entry.CompressedLength;
        }

        if (unsorted)
        {
            FontFaults.ReportFault(reporter, name, HeaderLength, "WOFF/directory", "The table directory is not sorted by tag; the tables are sorted when the sfnt is written.");
        }

        if (misaligned)
        {
            FontFaults.ReportFault(reporter, name, HeaderLength, "WOFF/directory", "A table does not start at a multiple of 4 bytes; it is read all the same.");
        }

        return entries;
    }

    // The extended metadata and the private data are ignored; a block that does not lie behind the font data inside the file, or a
    // private block that overlaps the metadata, is reported (FR-LYT-350).
    private static void CheckBlocks(ReadOnlySpan<byte> data, long fontDataEnd, DiagnosticsReporter reporter, string? name)
    {
        uint metaOffset = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(24));
        uint metaLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(28));
        uint metaOriginalLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(32));
        uint privateOffset = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(36));
        uint privateLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(40));
        long blocksStart = fontDataEnd;
        if (metaOffset != 0 || metaLength != 0 || metaOriginalLength != 0)
        {
            if (metaOffset < blocksStart || metaLength == 0 || !FontDataReader.IsRangeValid(data.Length, metaOffset, metaLength))
            {
                FontFaults.ReportFault(reporter, name, 24, "WOFF/metadata", "The metadata block is empty, overlaps the font data or lies outside the data; it is ignored.");
            }
            else
            {
                blocksStart = (long)metaOffset + metaLength;
            }
        }

        if ((privateOffset != 0 || privateLength != 0)
            && (privateOffset < blocksStart || privateLength == 0 || !FontDataReader.IsRangeValid(data.Length, privateOffset, privateLength)))
        {
            FontFaults.ReportFault(reporter, name, 36, "WOFF/private", "The private data block is empty, overlaps the font data or the metadata, or lies outside the data; it is ignored.");
        }
    }

    private static bool TryInflate(ReadOnlySpan<byte> compressed, byte[] output)
    {
        try
        {
            using var input = new MemoryStream(compressed.ToArray(), writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            int read = 0;
            while (read < output.Length)
            {
                int count = zlib.Read(output, read, output.Length - read);
                if (count == 0)
                {
                    return false;
                }

                read += count;
            }

            // The stream must end here: one byte more means that it inflates to more than origLength (and reading to the end checks the Adler-32).
            return zlib.ReadByte() < 0;
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            // A damaged stream is an InvalidDataException; a stream that asks for a preset dictionary (the FDICT bit of the zlib header,
            // which WOFF never uses) is the ZLibException of the runtime, an IOException (found by the fuzz target woff, T12.21.04).
            return false;
        }
    }

    private static byte[] EncodeDirectory(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        var tables = new List<EncodedTable>(directory.Count);
        foreach (SfntTableRecord record in directory.Records)
        {
            if (!directory.Source.TryGetTable(record, out ReadOnlyMemory<byte> data))
            {
                continue;
            }

            byte[] deflated = Deflate(data.Span);
            uint checksum = SfntDirectory.ComputeChecksum(data.Span);
            if (record.Tag == SfntTag.Head && data.Length >= 12)
            {
                checksum = unchecked(checksum - BinaryPrimitives.ReadUInt32BigEndian(data.Span.Slice(8)));
            }

            tables.Add(new EncodedTable(record.Tag, checksum, data.Length, deflated.Length < data.Length ? deflated : data.ToArray()));
        }

        if (tables.Count == 0)
        {
            FontFaults.ThrowUnusable(reporter, null, null, "The font has no usable tables.");
        }

        tables.Sort(static (left, right) => left.Tag.CompareTo(right.Tag));
        long total = HeaderLength + ((long)tables.Count * DirectoryEntryLength);
        long sfntSize = SfntDirectory.OffsetTableLength + ((long)tables.Count * SfntDirectory.TableRecordLength);
        foreach (EncodedTable table in tables)
        {
            total += (table.Stored.Length + 3L) & ~3L;
            sfntSize += (table.OriginalLength + 3L) & ~3L;
        }

        if (total > TableSource.MaxFileSize)
        {
            FontFaults.ThrowUnusable(reporter, null, null, "The WOFF file would be larger than Font.MaxFileSize (512 MiB).");
        }

        uint fontRevision = 0;
        if (directory.TryGetTable(SfntTag.Head, out ReadOnlyMemory<byte> head) && head.Length >= 8)
        {
            fontRevision = BinaryPrimitives.ReadUInt32BigEndian(head.Span.Slice(4));
        }

        byte[] output = new byte[total];
        Span<byte> span = output;
        BinaryPrimitives.WriteUInt32BigEndian(span, Signature);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(4), directory.SfntVersion);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(8), (uint)total);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(12), (ushort)tables.Count);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(16), (uint)sfntSize);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(20), (ushort)(fontRevision >> 16));
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(22), (ushort)(fontRevision & 0xFFFF));

        // The metadata and private data fields stay zero: there are no such blocks.
        int position = HeaderLength + (tables.Count * DirectoryEntryLength);
        for (int i = 0; i < tables.Count; i++)
        {
            EncodedTable table = tables[i];
            Span<byte> record = span.Slice(HeaderLength + (i * DirectoryEntryLength), DirectoryEntryLength);
            BinaryPrimitives.WriteUInt32BigEndian(record, table.Tag);
            BinaryPrimitives.WriteUInt32BigEndian(record.Slice(4), (uint)position);
            BinaryPrimitives.WriteUInt32BigEndian(record.Slice(8), (uint)table.Stored.Length);
            BinaryPrimitives.WriteUInt32BigEndian(record.Slice(12), (uint)table.OriginalLength);
            BinaryPrimitives.WriteUInt32BigEndian(record.Slice(16), table.Checksum);
            table.Stored.CopyTo(span.Slice(position));
            position += (table.Stored.Length + 3) & ~3;
        }

        return output;
    }

    private static byte[] Deflate(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return [];
        }

        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>One table directory entry of the WOFF data that is decoded, with the position of the entry for diagnostics.</summary>
    private readonly record struct Entry(uint Tag, uint Offset, uint CompressedLength, uint OriginalLength, uint Checksum, int DirectoryPosition);

    /// <summary>One table as the encoder writes it: the stored bytes are deflated only when that is smaller than the table.</summary>
    private readonly record struct EncodedTable(uint Tag, uint Checksum, int OriginalLength, byte[] Stored);
}
