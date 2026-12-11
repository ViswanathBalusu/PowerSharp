// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Encodes an sfnt font or collection as WOFF 2.0 (W3C WOFF File Format 2.0; chapter 12 sections 3.6 and 6.18.1, FR-LYT-353): the
/// header, the table directory with known-tag flags and <c>UIntBase128</c> lengths, the collection directory, and one Brotli stream
/// (RFC 7932, <see cref="BrotliEncoder"/>) of all tables.
/// </summary>
/// <remarks>
/// <para>
/// Every table is written with the null transform (version 3 for <c>glyf</c> and <c>loca</c>, version 0 for every other table), so the
/// bytes of each table are the bytes of the font and the decoder returns them unchanged; the <c>glyf</c>, <c>loca</c> and <c>hmtx</c>
/// transforms are P2 (FR-LYT-353) and not applied. <c>loca</c> follows <c>glyf</c> in the directory, other tables follow in tag order. A
/// <c>DSIG</c> table is left out: its signature covers the original file and would not verify. No metadata or private data block is
/// written. The compressed block is padded with zeros to a multiple of four bytes at the end of the file.
/// </para>
/// <para>
/// A collection keeps its faces: each distinct table (the same tag at the same place in the file) is stored once and listed by every face
/// that shares it. The Brotli stream uses the window of 22 bits that WOFF 2.0 encoders use. The output depends only on the font and the
/// quality (C8).
/// </para>
/// </remarks>
internal static class Woff2Encoder
{
    private const int BrotliWindow = 22;
    private const int ArbitraryTagIndex = 63;
    private const int NullGlyfTransform = 3;
    private const int MaxTableCount = ushort.MaxValue;

    /// <summary>Encodes an sfnt font or a collection.</summary>
    /// <param name="sfnt">The font: a TrueType or OpenType font, or a collection.</param>
    /// <param name="quality">The Brotli quality, 0 to 11.</param>
    /// <param name="reporter">The reporter that receives PS1201 when the font cannot be encoded and PS1202 for repaired table records.</param>
    /// <returns>The WOFF 2.0 file.</returns>
    /// <exception cref="UnsupportedFormatException">The data is another font format, such as WOFF (PS1201, reported first).</exception>
    /// <exception cref="CorruptDocumentException">The data is not a usable sfnt font, or it is larger than the limits allow (PS1201, reported first).</exception>
    public static byte[] Encode(ReadOnlySpan<byte> sfnt, int quality, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentOutOfRangeException.ThrowIfLessThan(quality, Woff2EncodeOptions.MinQuality);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quality, Woff2EncodeOptions.MaxQuality);
        FontFaults.RequireFileSize(reporter, null, sfnt.Length);

        byte[] input = sfnt.ToArray();
        var source = TableSource.FromMemory(input, reporter);
        bool isCollection = FontCollectionHeader.IsCollection(input);
        int faceCount = SfntDirectory.CountFaces(source, reporter);

        var tables = new List<Table>();
        var tableOf = new Dictionary<(uint Tag, uint Offset, uint Length), int>();
        var faces = new Face[faceCount];
        uint version = 0;
        for (int f = 0; f < faceCount; f++)
        {
            var directory = SfntDirectory.Open(source, f, reporter);
            if (f == 0)
            {
                version = ReadFontVersion(directory);
            }

            SfntTableRecord[] records = OrderRecords(directory);
            if (records.Length == 0)
            {
                FontFaults.ThrowUnusable(reporter, null, null, "The font has no table that WOFF 2.0 can carry (a DSIG table is left out).");
            }

            int[] indices = new int[records.Length];
            for (int i = 0; i < records.Length; i++)
            {
                SfntTableRecord record = records[i];
                if (!tableOf.TryGetValue((record.Tag, record.Offset, record.Length), out int index))
                {
                    index = tables.Count;
                    ReadOnlyMemory<byte> data = source.TryGetTable(record, out ReadOnlyMemory<byte> table) ? table : ReadOnlyMemory<byte>.Empty;
                    tables.Add(new Table(record.Tag, data));
                    tableOf.Add((record.Tag, record.Offset, record.Length), index);
                    if (tables.Count > MaxTableCount)
                    {
                        FontFaults.ThrowUnusable(reporter, null, null, "The font has more distinct tables than a WOFF 2.0 table directory can list (65535).");
                    }
                }

                indices[i] = index;
            }

            faces[f] = new Face(directory.SfntVersion, indices);
        }

        long streamLength = 0;
        foreach (Table table in tables)
        {
            streamLength += table.Data.Length;
        }

        if (streamLength > TextLimits.MaxDecompressedSize)
        {
            FontFaults.ThrowUnusable(reporter, null, null, "The tables are larger than Font.MaxDecompressedSize (256 MiB), which a WOFF 2.0 decoder would refuse.");
        }

        byte[] stream = new byte[streamLength];
        int streamPosition = 0;
        foreach (Table table in tables)
        {
            table.Data.Span.CopyTo(stream.AsSpan(streamPosition));
            streamPosition += table.Data.Length;
        }

        byte[] compressed = Compress(stream, quality, reporter);
        var directoryBytes = new ByteList(tables.Count * 8);
        foreach (Table table in tables)
        {
            WriteTableEntry(directoryBytes, table);
        }

        if (isCollection)
        {
            WriteCollectionDirectory(directoryBytes, input, faces);
        }

        long totalSfntSize = ComputeSfntSize(tables, faces, isCollection, input);
        long compressedOffset = 48L + directoryBytes.Length;
        long length = (compressedOffset + compressed.Length + 3) & ~3L;
        if (length > TableSource.MaxFileSize)
        {
            FontFaults.ThrowUnusable(reporter, null, null, "The WOFF 2.0 file would be larger than Font.MaxFileSize (512 MiB).");
        }

        byte[] output = new byte[length];
        Span<byte> span = output;
        BinaryPrimitives.WriteUInt32BigEndian(span, Woff2Decoder.Signature);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(4), isCollection ? SfntTag.TrueTypeCollection : faces[0].Flavor);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(8), (uint)length);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(12), (ushort)tables.Count);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(16), (uint)Math.Min(totalSfntSize, uint.MaxValue));
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(20), (uint)compressed.Length);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(24), version);

        // The metadata and private data fields (offsets 28 to 47) stay zero: neither block is written.
        directoryBytes.AsSpan().CopyTo(span.Slice(48));
        compressed.CopyTo(span.Slice((int)compressedOffset));
        return output;
    }

    /// <summary>Writes a <c>UIntBase128</c> (WOFF 2.0 section 4.1) in the fewest bytes.</summary>
    /// <param name="output">The list to append to.</param>
    /// <param name="value">The value.</param>
    internal static void WriteUIntBase128(ByteList output, uint value)
    {
        int size = 1;
        while (size < 5 && (value >> (7 * size)) != 0)
        {
            size++;
        }

        for (int i = size - 1; i >= 0; i--)
        {
            byte part = (byte)((value >> (7 * i)) & 0x7F);
            output.Add(i > 0 ? (byte)(part | 0x80) : part);
        }
    }

    /// <summary>Writes a <c>255UInt16</c> (WOFF 2.0 section 4.1) in the fewest bytes.</summary>
    /// <param name="output">The list to append to.</param>
    /// <param name="value">The value, 0 to 65535.</param>
    internal static void Write255UInt16(ByteList output, int value)
    {
        if (value < 253)
        {
            output.Add((byte)value);
        }
        else if (value < 506)
        {
            output.Add(255);
            output.Add((byte)(value - 253));
        }
        else if (value < 762)
        {
            output.Add(254);
            output.Add((byte)(value - 506));
        }
        else
        {
            output.Add(253);
            output.Add((byte)(value >> 8));
            output.Add((byte)value);
        }
    }

    private static uint ReadFontVersion(SfntDirectory directory)
    {
        // majorVersion and minorVersion of the header are the version of the font: the two halves of head.fontRevision.
        return directory.TryGetTable(SfntTag.Head, out ReadOnlyMemory<byte> head) && head.Length >= 8
            ? BinaryPrimitives.ReadUInt32BigEndian(head.Span.Slice(4))
            : 0;
    }

    private static SfntTableRecord[] OrderRecords(SfntDirectory directory)
    {
        var records = new List<SfntTableRecord>(directory.Count);
        foreach (SfntTableRecord record in directory.Records)
        {
            if (record.Tag != SfntTag.Dsig)
            {
                records.Add(record);
            }
        }

        records.Sort(static (left, right) => left.Tag.CompareTo(right.Tag));

        // WOFF 2.0 lists loca right after glyf.
        int glyf = records.FindIndex(static record => record.Tag == SfntTag.Glyf);
        int loca = records.FindIndex(static record => record.Tag == SfntTag.Loca);
        if (glyf >= 0 && loca >= 0 && loca != glyf + 1)
        {
            SfntTableRecord moved = records[loca];
            records.RemoveAt(loca);
            records.Insert(loca > glyf ? glyf + 1 : glyf, moved);
        }

        return [.. records];
    }

    private static void WriteTableEntry(ByteList output, Table table)
    {
        int index = Woff2Decoder.KnownTags.IndexOf(table.Tag);
        bool isGlyfOrLoca = table.Tag is SfntTag.Glyf or SfntTag.Loca;
        int transform = isGlyfOrLoca ? NullGlyfTransform : 0;
        output.Add((byte)((transform << 6) | (index < 0 ? ArbitraryTagIndex : index)));
        if (index < 0)
        {
            output.AddUInt32(table.Tag);
        }

        WriteUIntBase128(output, (uint)table.Data.Length);
    }

    private static void WriteCollectionDirectory(ByteList output, byte[] input, Face[] faces)
    {
        // The directory keeps the major version of the collection; DSIG fields of version 2.0 are not carried over.
        uint major = BinaryPrimitives.ReadUInt16BigEndian(input.AsSpan(4));
        output.AddUInt32(major == 2 ? 0x00020000u : 0x00010000u);
        Write255UInt16(output, faces.Length);
        foreach (Face face in faces)
        {
            Write255UInt16(output, face.TableIndices.Length);
            output.AddUInt32(face.Flavor);
            foreach (int index in face.TableIndices)
            {
                Write255UInt16(output, index);
            }
        }
    }

    private static long ComputeSfntSize(List<Table> tables, Face[] faces, bool isCollection, byte[] input)
    {
        // totalSfntSize: the size of the font or collection that decoding rebuilds, a hint for the reader.
        long size = 0;
        if (isCollection)
        {
            size += 12 + (4L * faces.Length) + (BinaryPrimitives.ReadUInt16BigEndian(input.AsSpan(4)) == 2 ? 12 : 0);
        }

        bool[] used = new bool[tables.Count];
        foreach (Face face in faces)
        {
            size += SfntDirectory.OffsetTableLength + ((long)face.TableIndices.Length * SfntDirectory.TableRecordLength);
            foreach (int index in face.TableIndices)
            {
                used[index] = true;
            }
        }

        for (int i = 0; i < tables.Count; i++)
        {
            if (used[i])
            {
                size += (tables[i].Data.Length + 3L) & ~3L;
            }
        }

        return size;
    }

    private static byte[] Compress(byte[] data, int quality, DiagnosticsReporter reporter)
    {
        byte[] buffer = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
        if (!BrotliEncoder.TryCompress(data, buffer, out int written, quality, BrotliWindow))
        {
            FontFaults.ThrowUnusable(reporter, null, null, string.Create(CultureInfo.InvariantCulture, $"The Brotli compression of the {data.Length} bytes of tables failed."));
        }

        return buffer.AsSpan(0, written).ToArray();
    }

    /// <summary>One table of the table directory: its tag and the bytes that go into the Brotli stream.</summary>
    private readonly record struct Table(uint Tag, ReadOnlyMemory<byte> Data);

    /// <summary>One face: its <c>sfntVersion</c> and the indices of its tables in the table directory.</summary>
    private readonly record struct Face(uint Flavor, int[] TableIndices);

    /// <summary>A growable list of bytes for the directory.</summary>
    internal sealed class ByteList(int capacity)
    {
        private byte[] _items = new byte[Math.Max(capacity, 16)];

        /// <summary>Gets the number of bytes written.</summary>
        public int Length { get; private set; }

        /// <summary>Appends a byte.</summary>
        /// <param name="value">The byte.</param>
        public void Add(byte value)
        {
            if (Length == _items.Length)
            {
                Array.Resize(ref _items, _items.Length * 2);
            }

            _items[Length++] = value;
        }

        /// <summary>Appends a big-endian <c>uint32</c>.</summary>
        /// <param name="value">The value.</param>
        public void AddUInt32(uint value)
        {
            Add((byte)(value >> 24));
            Add((byte)(value >> 16));
            Add((byte)(value >> 8));
            Add((byte)value);
        }

        /// <summary>Gets the bytes written.</summary>
        /// <returns>A span over the bytes.</returns>
        public ReadOnlySpan<byte> AsSpan()
        {
            return _items.AsSpan(0, Length);
        }
    }
}
