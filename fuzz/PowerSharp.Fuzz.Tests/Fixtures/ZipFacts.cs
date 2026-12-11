// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;

namespace PowerSharp.Fuzz.Tests.Fixtures;

/// <summary>One central directory record, as the test's own reader sees it.</summary>
internal sealed record ZipFactEntry(
    byte[] Name,
    ushort Method,
    ushort Flags,
    uint Crc,
    uint CompressedSize,
    uint UncompressedSize,
    uint Offset,
    bool LocalHeaderFound,
    ushort LocalMethod,
    uint LocalCompressedSize,
    uint LocalCrc,
    byte[] CentralExtra)
{
    public string NameText => System.Text.Encoding.Latin1.GetString(Name);
}

/// <summary>
/// A small, tolerant ZIP reader that the tests use to look at what the ZIP mutator wrote. It reads the end record and the central
/// directory with bounds checks and never throws; it is independent of the mutator's own model.
/// </summary>
internal sealed class ZipFacts
{
    private ZipFacts(IReadOnlyList<ZipFactEntry> entries, int totalEntriesField, bool zip64Locator, uint zip64RecordSizeLow, int length, int commentLength)
    {
        CommentLength = commentLength;
        Entries = entries;
        TotalEntriesField = totalEntriesField;
        HasZip64Locator = zip64Locator;
        Zip64RecordSizeLow = zip64RecordSizeLow;
        Length = length;
    }

    public IReadOnlyList<ZipFactEntry> Entries { get; }

    public int TotalEntriesField { get; }

    public bool HasZip64Locator { get; }

    public uint Zip64RecordSizeLow { get; }

    public int Length { get; }

    public int CommentLength { get; }

    /// <summary>Reads the central directory.</summary>
    /// <param name="data">The archive.</param>
    /// <returns>The facts, or <see langword="null"/> when the data has no end record or its central directory cannot be read.</returns>
    public static ZipFacts? TryRead(ReadOnlySpan<byte> data)
    {
        int end = -1;
        for (int i = data.Length - 22; i >= Math.Max(0, data.Length - 22 - 65535); i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(data[i..]) == 0x06054B50)
            {
                end = i;
                break;
            }
        }

        if (end < 0)
        {
            return null;
        }

        int count = BinaryPrimitives.ReadUInt16LittleEndian(data[(end + 10)..]);
        long position = BinaryPrimitives.ReadUInt32LittleEndian(data[(end + 16)..]);
        List<ZipFactEntry> entries = [];
        for (int i = 0; i < 4096 && position + 46 <= data.Length; i++)
        {
            ReadOnlySpan<byte> header = data[(int)position..];
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x02014B50)
            {
                break;
            }

            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            if (position + 46 + nameLength + extraLength + commentLength > data.Length)
            {
                break;
            }

            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
            bool found = offset + 30UL <= (ulong)data.Length && BinaryPrimitives.ReadUInt32LittleEndian(data[(int)offset..]) == 0x04034B50;
            entries.Add(new ZipFactEntry(
                header.Slice(46, nameLength).ToArray(),
                BinaryPrimitives.ReadUInt16LittleEndian(header[10..]),
                BinaryPrimitives.ReadUInt16LittleEndian(header[8..]),
                BinaryPrimitives.ReadUInt32LittleEndian(header[16..]),
                BinaryPrimitives.ReadUInt32LittleEndian(header[20..]),
                BinaryPrimitives.ReadUInt32LittleEndian(header[24..]),
                offset,
                found,
                found ? BinaryPrimitives.ReadUInt16LittleEndian(data[((int)offset + 8)..]) : (ushort)0,
                found ? BinaryPrimitives.ReadUInt32LittleEndian(data[((int)offset + 18)..]) : 0,
                found ? BinaryPrimitives.ReadUInt32LittleEndian(data[((int)offset + 14)..]) : 0,
                header.Slice(46 + nameLength, extraLength).ToArray()));
            position += 46 + nameLength + extraLength + commentLength;
        }

        bool locator = end >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(data[(end - 20)..]) == 0x07064B50;
        uint recordSize = 0;
        if (locator)
        {
            ulong recordOffset = BinaryPrimitives.ReadUInt64LittleEndian(data[(end - 12)..]);
            if (data.Length >= 12 && recordOffset <= (ulong)data.Length - 12 && BinaryPrimitives.ReadUInt32LittleEndian(data[(int)recordOffset..]) == 0x06064B50)
            {
                recordSize = BinaryPrimitives.ReadUInt32LittleEndian(data[((int)recordOffset + 4)..]);
            }
        }

        return new ZipFacts(entries, count, locator, recordSize, data.Length, BinaryPrimitives.ReadUInt16LittleEndian(data[(end + 20)..]));
    }

    /// <summary>Reads the content of the first entry of a name with <see cref="ZipArchive"/>.</summary>
    /// <param name="data">The archive.</param>
    /// <param name="name">The entry name.</param>
    /// <returns>The content, or <see langword="null"/> when the archive does not open or has no such entry.</returns>
    public static byte[]? ReadEntry(byte[] data, string name)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read);
            ZipArchiveEntry? entry = archive.GetEntry(name);
            if (entry is null)
            {
                return null;
            }

            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Reads every entry with <see cref="ZipArchive"/>, the reference reader of the platform.</summary>
    /// <param name="data">The archive.</param>
    /// <returns><see langword="true"/> when the archive opens and every entry reads to the end.</returns>
    public static bool IsReadable(byte[] data)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                using Stream stream = entry.Open();
                stream.CopyTo(Stream.Null);
            }

            return true;
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException or ArgumentException or OverflowException)
        {
            return false;
        }
    }
}
