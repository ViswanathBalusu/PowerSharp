// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Fuzz.Tests.Fixtures;

/// <summary>
/// Small valid inputs of every format of T36.06.06, built byte by byte here and not with the mutators' own helpers, so that the tests
/// check the mutators against an independent reading of the formats.
/// </summary>
internal static class StructureSeeds
{
    public static CfbLayout CfbLayout()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec storage = builder.Root.AddStorage("Storage");
        _ = storage.AddStream("Small", Pattern(100));
        _ = builder.Root.AddStream("Medium", Pattern(1000));
        _ = builder.Root.AddStream("Large", Pattern(4096));
        return builder.BuildLayout();
    }

    public static byte[] Cfb()
    {
        return CfbLayout().ToArray();
    }

    /// <summary>A PowerPoint-style record tree: a document container with an atom, a slide container with two atoms, and an end atom.</summary>
    public static byte[] PptRecords()
    {
        byte[] slide = Container(1006, Atom(1007, Pattern(24)), Atom(4000, Pattern(12)));
        return Container(1000, Atom(1001, Pattern(20)), slide, Atom(1002, []));
    }

    public static byte[] Atom(ushort type, byte[] body, ushort instance = 0)
    {
        byte[] record = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(record, (ushort)(instance << 4));
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), (uint)body.Length);
        body.CopyTo(record, 8);
        return record;
    }

    public static byte[] Container(ushort type, params byte[][] children)
    {
        byte[] body = [.. children.SelectMany(static child => child)];
        byte[] record = Atom(type, body);
        record[0] = 0x0F;
        return record;
    }

    /// <summary>An enhanced metafile: the 88-byte header, a polygon record and the end record.</summary>
    public static byte[] Emf()
    {
        byte[] header = new byte[88];
        BinaryPrimitives.WriteUInt32LittleEndian(header, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), 88);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), 0x464D4520);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(44), 0x10000);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(56), 1);
        byte[] polygon = new byte[8 + 16 + 4 + 16];
        BinaryPrimitives.WriteUInt32LittleEndian(polygon, 3);
        BinaryPrimitives.WriteUInt32LittleEndian(polygon.AsSpan(4), (uint)polygon.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(polygon.AsSpan(24), 2);
        byte[] end = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(end, 14);
        BinaryPrimitives.WriteUInt32LittleEndian(end.AsSpan(4), 20);
        BinaryPrimitives.WriteUInt32LittleEndian(end.AsSpan(12), 16);
        BinaryPrimitives.WriteUInt32LittleEndian(end.AsSpan(16), 20);
        byte[] emf = [.. header, .. polygon, .. end];
        BinaryPrimitives.WriteUInt32LittleEndian(emf.AsSpan(48), (uint)emf.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(emf.AsSpan(52), 3);
        return emf;
    }

    public static byte[] Png()
    {
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, 16);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), 16);
        ihdr[8] = 8;
        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            .. PngChunk("IHDR", ihdr),
            .. PngChunk("tEXt", "Comment\0hello"u8),
            .. PngChunk("IDAT", [0x78, 0x9C, 0x63, 0x60, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01]),
            .. PngChunk("IEND", []),
        ];
    }

    public static byte[] PngChunk(string type, ReadOnlySpan<byte> body)
    {
        byte[] chunk = new byte[12 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)body.Length);
        Encoding.ASCII.GetBytes(type, chunk.AsSpan(4));
        body.CopyTo(chunk.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + body.Length), Crc32(chunk.AsSpan(4, 4 + body.Length)));
        return chunk;
    }

    /// <summary>The CRC-32 of PNG, bit by bit (the mutators use a table: this is the independent reading).</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    public static byte[] Jpeg()
    {
        byte[] quantization = new byte[69];
        quantization[0] = 0xFF;
        quantization[1] = 0xDB;
        quantization[3] = 67;
        Array.Fill(quantization, (byte)8, 5, 64);
        byte[] frame = [0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x10, 0x00, 0x10, 0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01];
        byte[] counts = new byte[16];
        counts[0] = 1;
        byte[] huffman = [0xFF, 0xC4, 0x00, 0x14, 0x00, .. counts, 0x05];
        byte[] scan = [0xFF, 0xDA, 0x00, 0x0C, 0x03, 0x01, 0x00, 0x02, 0x11, 0x03, 0x11, 0x00, 0x3F, 0x00, 0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD0, 0x56];
        return
        [
            0xFF, 0xD8,
            0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00,
            .. quantization,
            .. frame,
            .. huffman,
            .. scan,
            0xFF, 0xD9,
        ];
    }

    public static byte[] Gif()
    {
        return
        [
            .. "GIF89a"u8, 0x02, 0x00, 0x02, 0x00, 0x80, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00,
            0x21, 0xF9, 0x04, 0x00, 0x0A, 0x00, 0x00, 0x00,
            0x21, 0xFE, 0x03, 0x61, 0x62, 0x63, 0x00,
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00, 0x02, 0x02, 0x44, 0x01, 0x00,
            0x3B,
        ];
    }

    public static byte[] Tiff()
    {
        byte[] tiff = new byte[8 + 2 + (12 * 7) + 4 + 8];
        tiff[0] = (byte)'I';
        tiff[1] = (byte)'I';
        tiff[2] = 42;
        tiff[4] = 8;
        tiff[8] = 7;
        (ushort Tag, ushort Type, uint Value)[] entries =
        [
            (256, 3, 16), (257, 3, 16), (258, 3, 8), (259, 3, 1), (262, 3, 1), (273, 4, 98), (282, 5, 98),
        ];
        for (int i = 0; i < entries.Length; i++)
        {
            int entry = 10 + (12 * i);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(entry), entries[i].Tag);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(entry + 2), entries[i].Type);
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(entry + 4), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(entry + 8), entries[i].Value);
        }

        return tiff;
    }

    public static byte[] Bmp()
    {
        byte[] bmp = new byte[58];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(2), 58);
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(10), 54);
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(18), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(28), 24);
        return bmp;
    }

    /// <summary>A TrueType font with <c>head</c>, <c>maxp</c> and <c>name</c> tables and valid checksums.</summary>
    public static byte[] Font()
    {
        byte[] head = new byte[54];
        BinaryPrimitives.WriteUInt32BigEndian(head, 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(12), 0x5F0F3CF5);
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(18), 1000);
        byte[] maxp = new byte[32];
        BinaryPrimitives.WriteUInt32BigEndian(maxp, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), 3);
        byte[] name = new byte[60];
        Encoding.ASCII.GetBytes("PowerSharp").CopyTo(name, 40);
        return BuildFont([("head", head), ("maxp", maxp), ("name", name)]);
    }

    /// <summary>A font collection with two fonts that have the same tables (not shared).</summary>
    public static byte[] FontCollection()
    {
        byte[] first = Font();
        byte[] second = Font();
        byte[] collection = new byte[12 + 8 + first.Length + second.Length];
        Encoding.ASCII.GetBytes("ttcf").CopyTo(collection, 0);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(12), 20);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(16), (uint)(20 + first.Length));
        first.CopyTo(collection, 20);
        second.CopyTo(collection, 20 + first.Length);
        return collection;
    }

    /// <summary>Builds an sfnt font from tables in tag order; table offsets and checksums are valid and relative to the file.</summary>
    public static byte[] BuildFont((string Tag, byte[] Data)[] tables)
    {
        int directory = 12 + (16 * tables.Length);
        byte[] bytes = new byte[directory];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), (ushort)tables.Length);
        int position = directory;
        List<byte[]> bodies = [];
        for (int i = 0; i < tables.Length; i++)
        {
            int record = 12 + (16 * i);
            Encoding.ASCII.GetBytes(tables[i].Tag, bytes.AsSpan(record));
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(record + 4), WordSum(tables[i].Data));
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(record + 8), (uint)position);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(record + 12), (uint)tables[i].Data.Length);
            byte[] padded = new byte[(tables[i].Data.Length + 3) & ~3];
            tables[i].Data.CopyTo(padded, 0);
            bodies.Add(padded);
            position += padded.Length;
        }

        byte[] font = [.. bytes, .. bodies.SelectMany(static body => body)];
        int headIndex = Array.FindIndex(tables, static table => table.Tag == "head");
        if (headIndex >= 0)
        {
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(12 + (16 * headIndex) + 8));
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(offset + 8), 0xB1B0AFBA - WordSum(font));
        }

        return font;
    }

    /// <summary>The sum of the big-endian 32-bit words of the bytes, zero-padded to a multiple of four.</summary>
    public static uint WordSum(ReadOnlySpan<byte> bytes)
    {
        uint sum = 0;
        Span<byte> word = stackalloc byte[4];
        for (int i = 0; i < bytes.Length; i += 4)
        {
            word.Clear();
            bytes[i..Math.Min(i + 4, bytes.Length)].CopyTo(word);
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(word));
        }

        return sum;
    }

    private static byte[] Pattern(int length)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * 7) + 3);
        }

        return bytes;
    }
}
