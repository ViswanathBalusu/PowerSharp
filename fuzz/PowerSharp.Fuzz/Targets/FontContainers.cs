// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using PowerSharp.Text.Embedding;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// What the font container targets share: the check of a decoded font, the writers of the containers that the seeds and the
/// decompression bombs are made with, and the compressors that the layouts of the inner-structure targets need.
/// </summary>
internal static class FontContainers
{
    /// <summary>The input length that the engine cuts to by default; seeds are kept below it.</summary>
    public const int SeedLimit = 4096;

    private const uint TrueType = 0x00010000;
    private const uint Collection = 0x74746366;
    private const int TableRecordLength = 16;

    /// <summary>
    /// Judges the output of a decoder: it must be an sfnt font or a font collection (any sfnt version), and when the decoder rebuilt the font it must be
    /// consistent in itself (a table directory that lies inside the data, tables that lie inside the data, face offsets that lie inside
    /// the data), because every reader after the decoder relies on that.
    /// </summary>
    /// <param name="font">What the decoder returned.</param>
    /// <param name="rebuilt">
    /// <see langword="true"/> for a decoder that writes the sfnt itself (WOFF, WOFF 2.0, MicroType Express); <see langword="false"/> for
    /// font data that a container hands on as it is (EOT without compression), whose tables are checked by the font loader.
    /// </param>
    /// <returns>The result for the engine: the number of tables (or faces) and a digest of the bytes.</returns>
    /// <exception cref="InvalidOperationException">The output is not an sfnt font or collection, or a rebuilt font is not consistent.</exception>
    public static FuzzRunResult Judge(ReadOnlySpan<byte> font, bool rebuilt = true)
    {
        if (font.Length < 12)
        {
            throw new InvalidOperationException($"The decoder returned {font.Length} bytes, fewer than the 12 of an sfnt header.");
        }

        uint version = BinaryPrimitives.ReadUInt32BigEndian(font);
        int elements;
        if (version == Collection)
        {
            uint faces = BinaryPrimitives.ReadUInt32BigEndian(font[8..]);
            if (rebuilt)
            {
                if (faces == 0 || (12L + (4L * faces)) > font.Length)
                {
                    throw new InvalidOperationException($"The collection returned by the decoder lists {faces} faces, which its {font.Length} bytes cannot hold.");
                }

                for (int i = 0; i < faces; i++)
                {
                    uint offset = BinaryPrimitives.ReadUInt32BigEndian(font[(12 + (4 * i))..]);
                    RequireDirectory(font, offset);
                }
            }

            elements = (int)Math.Min(faces, ushort.MaxValue);
        }
        else
        {
            // The flavor of a WOFF file is copied into the sfnt version without a check; a font loader rejects an unknown version, so
            // only the structure is judged here (the first run of the fuzz target found 0x000100ED, 0x0001000A and 0x08010000).
            elements = rebuilt ? RequireDirectory(font, 0) : BinaryPrimitives.ReadUInt16BigEndian(font[4..]);
        }

        return new FuzzRunResult(elements, TextInput.Ok, Convert.ToHexString(SHA256.HashData(font)));
    }
    /// <summary>Writes a WOFF 1.0 file around tables that are stored as given (no check of the directory is made, so a bomb can lie).</summary>
    /// <param name="flavor">The flavor.</param>
    /// <param name="tables">Per table: the tag, the bytes as stored (zlib or plain) and the original length that the directory declares.</param>
    /// <returns>The file.</returns>
    public static byte[] WoffFile(uint flavor, IReadOnlyList<(string Tag, byte[] Stored, uint OriginalLength)> tables)
    {
        int directoryEnd = 44 + (20 * tables.Count);
        int length = directoryEnd;
        long sfntSize = 12 + (16L * tables.Count);
        foreach ((string _, byte[] stored, uint original) in tables)
        {
            length += (stored.Length + 3) & ~3;
            sfntSize += (original + 3L) & ~3L;
        }

        byte[] file = new byte[length];
        Span<byte> span = file;
        BinaryPrimitives.WriteUInt32BigEndian(span, 0x774F4646);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], flavor);
        BinaryPrimitives.WriteUInt32BigEndian(span[8..], (uint)length);
        BinaryPrimitives.WriteUInt16BigEndian(span[12..], (ushort)tables.Count);
        BinaryPrimitives.WriteUInt32BigEndian(span[16..], (uint)Math.Min(sfntSize, uint.MaxValue));
        BinaryPrimitives.WriteUInt16BigEndian(span[20..], 1);
        int position = directoryEnd;
        for (int i = 0; i < tables.Count; i++)
        {
            (string tag, byte[] stored, uint original) = tables[i];
            Span<byte> record = span[(44 + (20 * i))..];
            BinaryPrimitives.WriteUInt32BigEndian(record, Tag(tag));
            BinaryPrimitives.WriteUInt32BigEndian(record[4..], (uint)position);
            BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)stored.Length);
            BinaryPrimitives.WriteUInt32BigEndian(record[12..], original);
            stored.CopyTo(span[position..]);
            position += (stored.Length + 3) & ~3;
        }

        return file;
    }

    /// <summary>Writes a WOFF 2.0 file around a table directory and a Brotli stream that are used as given.</summary>
    /// <param name="flavor">The flavor.</param>
    /// <param name="tableCount">The number of table entries that <paramref name="directory"/> holds (and the header states).</param>
    /// <param name="directory">The table directory, with the collection directory behind it for a collection.</param>
    /// <param name="brotli">The compressed stream.</param>
    /// <returns>The file.</returns>
    public static byte[] Woff2File(uint flavor, int tableCount, ReadOnlySpan<byte> directory, ReadOnlySpan<byte> brotli)
    {
        byte[] file = new byte[48 + directory.Length + brotli.Length];
        Span<byte> span = file;
        BinaryPrimitives.WriteUInt32BigEndian(span, 0x774F4632);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], flavor);
        BinaryPrimitives.WriteUInt32BigEndian(span[8..], (uint)file.Length);
        BinaryPrimitives.WriteUInt16BigEndian(span[12..], (ushort)tableCount);
        BinaryPrimitives.WriteUInt32BigEndian(span[20..], (uint)brotli.Length);
        BinaryPrimitives.WriteUInt16BigEndian(span[24..], 1);
        directory.CopyTo(span[48..]);
        brotli.CopyTo(span[(48 + directory.Length)..]);
        return file;
    }

    /// <summary>Writes one table directory entry of WOFF 2.0 with a known tag (flags with the tag index and the transform version, then the lengths).</summary>
    /// <param name="directory">The directory so far.</param>
    /// <param name="tagIndex">The index of the tag in the list of known tags (0 to 62).</param>
    /// <param name="transformVersion">The transform version, 0 to 3.</param>
    /// <param name="originalLength">The <c>origLength</c>.</param>
    /// <param name="transformLength">The <c>transformLength</c>, or <see langword="null"/> for none.</param>
    public static void KnownEntry(List<byte> directory, int tagIndex, int transformVersion, uint originalLength, uint? transformLength = null)
    {
        directory.Add((byte)((transformVersion << 6) | tagIndex));
        UIntBase128(directory, originalLength);
        if (transformLength is { } transform)
        {
            UIntBase128(directory, transform);
        }
    }

    /// <summary>Writes one table directory entry of WOFF 2.0 with an arbitrary tag.</summary>
    /// <param name="directory">The directory so far.</param>
    /// <param name="tag">The four-character tag.</param>
    /// <param name="originalLength">The <c>origLength</c>.</param>
    public static void ArbitraryEntry(List<byte> directory, string tag, uint originalLength)
    {
        directory.Add(63);
        directory.AddRange(System.Text.Encoding.ASCII.GetBytes(tag));
        UIntBase128(directory, originalLength);
    }

    /// <summary>Writes a <c>UIntBase128</c> in the fewest bytes.</summary>
    /// <param name="output">The output.</param>
    /// <param name="value">The value.</param>
    public static void UIntBase128(List<byte> output, uint value)
    {
        int size = 1;
        while (size < 5 && (value >> (7 * size)) != 0)
        {
            size++;
        }

        for (int i = size - 1; i >= 0; i--)
        {
            byte part = (byte)((value >> (7 * i)) & 0x7F);
            output.Add(i == 0 ? part : (byte)(part | 0x80));
        }
    }

    /// <summary>Writes the transformed <c>glyf</c> header (WOFF 2.0, "Transformed glyf table format") and the streams as zeros.</summary>
    /// <param name="glyphCount">The number of glyphs.</param>
    /// <param name="contourStreamLength">The length of the contour count stream.</param>
    /// <returns>The transformed table: the 36-byte header, the contour stream of zeros and the bounding box bitmap of zeros.</returns>
    public static byte[] ZeroGlyfTable(int glyphCount, int contourStreamLength)
    {
        int bitmap = ((glyphCount + 31) >> 5) << 2;
        byte[] table = new byte[36 + contourStreamLength + bitmap];
        Span<byte> span = table;
        BinaryPrimitives.WriteUInt16BigEndian(span[4..], (ushort)glyphCount);
        BinaryPrimitives.WriteUInt32BigEndian(span[8..], (uint)contourStreamLength);
        BinaryPrimitives.WriteUInt32BigEndian(span[28..], (uint)bitmap);
        return table;
    }

    /// <summary>Compresses zeros as a zlib stream (RFC 1950) at the smallest size.</summary>
    /// <param name="count">The number of zero bytes.</param>
    /// <returns>The stream.</returns>
    public static byte[] ZlibZeros(int count)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            byte[] chunk = new byte[8192];
            for (int remaining = count; remaining > 0; remaining -= chunk.Length)
            {
                zlib.Write(chunk, 0, Math.Min(chunk.Length, remaining));
            }
        }

        return output.ToArray();
    }

    /// <summary>Compresses bytes as a Brotli stream.</summary>
    /// <param name="data">The data.</param>
    /// <param name="quality">The Brotli quality, 0 to 11.</param>
    /// <returns>The stream.</returns>
    public static byte[] Brotli(ReadOnlySpan<byte> data, int quality)
    {
        byte[] buffer = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
        if (!BrotliEncoder.TryCompress(data, buffer, out int written, quality, 22))
        {
            throw new InvalidOperationException("The Brotli encoder did not fit its own maximum length.");
        }

        return buffer.AsSpan(0, written).ToArray();
    }

    /// <summary>Compresses zeros as a Brotli stream.</summary>
    /// <param name="count">The number of zero bytes.</param>
    /// <returns>The stream.</returns>
    public static byte[] BrotliZeros(int count)
    {
        return Brotli(new byte[count], 5);
    }

    /// <summary>
    /// Writes a MicroType Express file: the 10-byte header (version, a 24-bit copy limit, the 24-bit offsets of the second and third
    /// block) and the three blocks as given.
    /// </summary>
    /// <param name="version">The version byte.</param>
    /// <param name="block1">The first block, the font in the Compact Table Format.</param>
    /// <param name="block2">The second block, the push data.</param>
    /// <param name="block3">The third block, the glyph programs.</param>
    /// <returns>The file.</returns>
    public static byte[] MtxFile(byte version, ReadOnlySpan<byte> block1, ReadOnlySpan<byte> block2, ReadOnlySpan<byte> block3)
    {
        byte[] file = new byte[10 + block1.Length + block2.Length + block3.Length];
        file[0] = version;
        Put24(file, 1, 0x7FFFFF);
        Put24(file, 4, 10 + block1.Length);
        Put24(file, 7, 10 + block1.Length + block2.Length);
        block1.CopyTo(file.AsSpan(10));
        block2.CopyTo(file.AsSpan(10 + block1.Length));
        block3.CopyTo(file.AsSpan(10 + block1.Length + block2.Length));
        return file;
    }

    /// <summary>Wraps font data in the header of an EOT file made by <see cref="EotCodec.Encode"/> from the seed font.</summary>
    /// <param name="fontData">The font data as it is stored: plain, MicroType Express or either one XOR-obfuscated.</param>
    /// <param name="flags">The <c>Flags</c> of the header.</param>
    /// <param name="xor">Whether to obfuscate the font data with the key 0x50 (the caller sets the flag).</param>
    /// <returns>The EOT file.</returns>
    public static byte[] EotFile(ReadOnlySpan<byte> fontData, EotAttributes flags, bool xor)
    {
        byte[] template = EotCodec.Encode(FontSeedData.Sfnt.Span);
        int header = template.Length - FontSeedData.Sfnt.Length;
        byte[] file = new byte[header + fontData.Length];
        template.AsSpan(0, header).CopyTo(file);
        fontData.CopyTo(file.AsSpan(header));
        if (xor)
        {
            for (int i = header; i < file.Length; i++)
            {
                file[i] ^= 0x50;
            }
        }

        BinaryPrimitives.WriteUInt32LittleEndian(file, (uint)file.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)fontData.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), (uint)flags);
        return file;
    }

    /// <summary>Gets the tables of the seed font: tag, bytes.</summary>
    /// <returns>The tables in directory order.</returns>
    public static List<(string Tag, byte[] Data)> SeedTables()
    {
        ReadOnlySpan<byte> sfnt = FontSeedData.Sfnt.Span;
        int count = BinaryPrimitives.ReadUInt16BigEndian(sfnt[4..]);
        List<(string, byte[])> tables = [];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = sfnt[(12 + (TableRecordLength * i))..];
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            tables.Add((System.Text.Encoding.ASCII.GetString(record[..4]), sfnt.Slice(offset, length).ToArray()));
        }

        return tables;
    }

    /// <summary>Writes an sfnt font of the tables as given: tags in the order given (the caller sorts them), checksums computed, 4-byte alignment.</summary>
    /// <param name="tables">The tables.</param>
    /// <returns>The font.</returns>
    public static byte[] Sfnt(IReadOnlyList<(string Tag, byte[] Data)> tables)
    {
        int length = 12 + (TableRecordLength * tables.Count);
        foreach ((string _, byte[] data) in tables)
        {
            length += (data.Length + 3) & ~3;
        }

        byte[] font = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(font, TrueType);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), (ushort)tables.Count);
        int position = 12 + (TableRecordLength * tables.Count);
        for (int i = 0; i < tables.Count; i++)
        {
            (string tag, byte[] data) = tables[i];
            Span<byte> record = font.AsSpan(12 + (TableRecordLength * i));
            BinaryPrimitives.WriteUInt32BigEndian(record, Tag(tag));
            BinaryPrimitives.WriteUInt32BigEndian(record[4..], Checksum(data));
            BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)position);
            BinaryPrimitives.WriteUInt32BigEndian(record[12..], (uint)data.Length);
            data.CopyTo(font.AsSpan(position));
            position += (data.Length + 3) & ~3;
        }

        return font;
    }

    /// <summary>Packs a four-character ASCII tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The tag as a big-endian number.</returns>
    public static uint Tag(string tag)
    {
        return (uint)((tag[0] << 24) | (tag[1] << 16) | (tag[2] << 8) | tag[3]);
    }

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        Span<byte> word = stackalloc byte[4];
        for (int i = 0; i < data.Length; i += 4)
        {
            word.Clear();
            data.Slice(i, Math.Min(4, data.Length - i)).CopyTo(word);
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(word));
        }

        return sum;
    }

    private static void Put24(byte[] data, int offset, int value)
    {
        data[offset] = (byte)(value >> 16);
        data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)value;
    }

    private static int RequireDirectory(ReadOnlySpan<byte> font, uint offset)
    {
        if (offset > font.Length || font.Length - offset < 12)
        {
            throw new InvalidOperationException($"The decoder returned a font whose header at {offset} lies outside its {font.Length} bytes.");
        }

        ReadOnlySpan<byte> header = font[(int)offset..];
        int count = BinaryPrimitives.ReadUInt16BigEndian(header[4..]);
        if (12L + (TableRecordLength * (long)count) > header.Length)
        {
            throw new InvalidOperationException($"The table directory of {count} tables at {offset} lies outside the {font.Length} bytes of the decoded font.");
        }

        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = header[(12 + (TableRecordLength * i))..];
            uint start = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            uint size = BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            if ((long)start + size > font.Length)
            {
                throw new InvalidOperationException($"Table {i} of the decoded font (offset {start}, length {size}) lies outside its {font.Length} bytes.");
            }
        }

        return count;
    }
}
