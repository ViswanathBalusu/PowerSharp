// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Formats.Ppt.Pictures;

/// <summary>BLIP records written byte by byte after [MS-ODRAW] 2.2.22 to 2.2.31, and small images to put into them.</summary>
internal static class BlipRecords
{
    public const uint NoDelay = 0xFFFFFFFF;

    /// <summary><c>OfficeArtFBSE</c> with 36 bytes, an optional name and an optional embedded blip.</summary>
    public static byte[] Entry(byte type, byte[]? blip, uint delay = NoDelay, string? name = null, uint references = 1)
    {
        byte[] text = name is null ? [] : System.Text.Encoding.Unicode.GetBytes(name + "\0");
        byte[] body = new byte[36];
        body[0] = type;
        body[1] = type;
        body.AsSpan(2, 16).Fill(0xAB);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(20), (uint)(blip?.Length ?? 0));
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(24), references);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(28), delay);
        body[33] = (byte)text.Length;
        return PptRecords.Record(0xF007, 2, type, [.. body, .. text, .. blip ?? []]);
    }

    /// <summary>A bitmap blip: one identifier, or two for an odd instance, and the tag byte.</summary>
    public static byte[] Bitmap(ushort recordType, ushort instance, byte[] image)
    {
        return PptRecords.Atom(recordType, [.. Uids(instance), 0xFF, .. image], instance);
    }

    /// <summary>A metafile blip with its 34-byte header; <paramref name="size"/> is the size that the header states.</summary>
    public static byte[] Metafile(ushort recordType, ushort instance, byte[] metafile, bool isCompressed, int? size = null)
    {
        byte[] stored = isCompressed ? Deflate(metafile) : metafile;
        byte[] header = new byte[34];
        BinaryPrimitives.WriteInt32LittleEndian(header, size ?? metafile.Length);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), 1000);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), 500);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(20), 914400);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(24), 457200);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(28), stored.Length);
        header[32] = (byte)(isCompressed ? 0 : 0xFE);
        header[33] = 0xFE;
        return PptRecords.Atom(recordType, [.. Uids(instance), .. header, .. stored], instance);
    }

    /// <summary>A PNG image of 8 × 8 pixels with one bit each; a set bit of the mask is white.</summary>
    public static byte[] PatternPng(ulong mask)
    {
        byte[] rows = new byte[16];
        for (int y = 0; y < 8; y++)
        {
            rows[(y * 2) + 1] = (byte)(mask >> (56 - (y * 8)));
        }

        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            .. Chunk("IHDR"u8, [0, 0, 0, 8, 0, 0, 0, 8, 1, 0, 0, 0, 0]),
            .. Chunk("IDAT"u8, Deflate(rows)),
            .. Chunk("IEND"u8, []),
        ];
    }

    /// <summary>A device-independent bitmap of 8 × 8 pixels with one bit each, without the header of a file.</summary>
    public static byte[] PatternDib(ulong mask)
    {
        byte[] bitmap = new byte[40 + 8 + 32];
        BinaryPrimitives.WriteInt32LittleEndian(bitmap, 40);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap.AsSpan(4), 8);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap.AsSpan(8), 8);
        bitmap[12] = 1;
        bitmap[14] = 1;
        bitmap.AsSpan(44, 3).Fill(0xFF);
        for (int y = 0; y < 8; y++)
        {
            bitmap[48 + ((7 - y) * 4)] = (byte)(mask >> (56 - (y * 8)));
        }

        return bitmap;
    }

    public static byte[] Deflate(byte[] data)
    {
        using var target = new MemoryStream();
        using (var zlib = new ZLibStream(target, CompressionLevel.Optimal, true))
        {
            zlib.Write(data);
        }

        return target.ToArray();
    }

    private static byte[] Uids(ushort instance)
    {
        byte[] uids = new byte[(instance & 1) == 0 ? 16 : 32];
        Array.Fill(uids, (byte)0xCD);
        return uids;
    }

    private static byte[] Chunk(ReadOnlySpan<byte> type, byte[] data)
    {
        byte[] length = new byte[4];
        byte[] check = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        byte[] content = [.. type, .. data];
        uint crc = 0xFFFFFFFF;
        foreach (byte value in content)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xEDB88320;
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(check, ~crc);
        return [.. length, .. content, .. check];
    }
}
