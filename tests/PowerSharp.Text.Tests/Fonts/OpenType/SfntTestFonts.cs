// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>One raw table record for <see cref="SfntTestFonts.Raw"/>.</summary>
/// <param name="Tag">The tag.</param>
/// <param name="Checksum">The checksum field.</param>
/// <param name="Offset">The offset field.</param>
/// <param name="Length">The length field.</param>
internal readonly record struct RawRecord(uint Tag, uint Checksum, uint Offset, uint Length);

/// <summary>Builds sfnt fonts and collections byte by byte, so that tests do not depend on font files and can break every field.</summary>
internal static class SfntTestFonts
{
    public const uint TrueType = 0x00010000;
    public const uint AppleTrueType = 0x74727565;
    public const uint OpenTypeCff = 0x4F54544F;

    /// <summary>Makes a tag from its four characters.</summary>
    public static uint Tag(string text)
    {
        return (uint)((text[0] << 24) | (text[1] << 16) | (text[2] << 8) | text[3]);
    }

    /// <summary>An independent implementation of the table checksum of the OpenType specification.</summary>
    public static uint Checksum(byte[] data, bool zeroHeadAdjustment = false)
    {
        byte[] padded = new byte[(data.Length + 3) & ~3];
        data.CopyTo(padded, 0);
        if (zeroHeadAdjustment && padded.Length >= 12)
        {
            padded[8] = padded[9] = padded[10] = padded[11] = 0;
        }

        uint sum = 0;
        for (int i = 0; i < padded.Length; i += 4)
        {
            sum = unchecked(sum + ((uint)padded[i] << 24) + ((uint)padded[i + 1] << 16) + ((uint)padded[i + 2] << 8) + padded[i + 3]);
        }

        return sum;
    }

    /// <summary>A table of <paramref name="length"/> bytes with a recognizable pattern.</summary>
    public static byte[] Pattern(int length, byte seed)
    {
        byte[] data = new byte[length];
        for (int i = 0; i < length; i++)
        {
            data[i] = unchecked((byte)(seed + (i * 7)));
        }

        return data;
    }

    /// <summary>Builds a single font with correct offsets, padding and checksums. Records are sorted by tag unless <paramref name="sort"/> is false.</summary>
    public static byte[] Font(uint version, IReadOnlyList<(string Tag, byte[] Data)> tables, bool sort = true)
    {
        var entries = tables.Select(static table => (Tag: Tag(table.Tag), table.Data)).ToList();
        if (sort)
        {
            entries.Sort(static (left, right) => left.Tag.CompareTo(right.Tag));
        }

        var body = new List<byte>();
        int dataStart = 12 + (16 * entries.Count);
        var records = new List<RawRecord>();
        foreach ((uint tag, byte[] data) in entries)
        {
            records.Add(new RawRecord(tag, Checksum(data, tag == Tag("head")), (uint)(dataStart + body.Count), (uint)data.Length));
            body.AddRange(data);
            while (body.Count % 4 != 0)
            {
                body.Add(0);
            }
        }

        return Raw(version, (ushort)entries.Count, records, [.. body]);
    }

    /// <summary>Builds the offset table, the given records and a body that follows the directory directly.</summary>
    public static byte[] Raw(uint version, ushort tableCountField, IReadOnlyList<RawRecord> records, byte[] body)
    {
        var bytes = new List<byte>();
        U32(bytes, version);
        U16(bytes, tableCountField);
        U16(bytes, 0);
        U16(bytes, 0);
        U16(bytes, 0);
        foreach (RawRecord record in records)
        {
            U32(bytes, record.Tag);
            U32(bytes, record.Checksum);
            U32(bytes, record.Offset);
            U32(bytes, record.Length);
        }

        bytes.AddRange(body);
        return [.. bytes];
    }

    /// <summary>
    /// Builds a collection. Tables of different faces that are the same <see cref="byte"/> array instance are stored once and
    /// shared, as in a real collection.
    /// </summary>
    public static byte[] Collection(int major, IReadOnlyList<IReadOnlyList<(string Tag, byte[] Data)>> faces, bool signature = false, uint[]? faceOffsetOverrides = null)
    {
        int headerLength = 12 + (4 * faces.Count) + (major == 2 ? 12 : 0);
        var directoryOffsets = new List<int>();
        int position = headerLength;
        foreach (IReadOnlyList<(string Tag, byte[] Data)> face in faces)
        {
            directoryOffsets.Add(position);
            position += 12 + (16 * face.Count);
        }

        var dataOffsets = new Dictionary<byte[], int>(ReferenceEqualityComparer.Instance);
        var data = new List<byte>();
        foreach (IReadOnlyList<(string Tag, byte[] Data)> face in faces)
        {
            foreach ((string _, byte[] table) in face)
            {
                if (!dataOffsets.ContainsKey(table))
                {
                    dataOffsets[table] = position + data.Count;
                    data.AddRange(table);
                    while (data.Count % 4 != 0)
                    {
                        data.Add(0);
                    }
                }
            }
        }

        int signatureOffset = position + data.Count;
        byte[] signatureBlock = [1, 2, 3, 4];
        var bytes = new List<byte>();
        U32(bytes, SfntTag.TrueTypeCollection);
        U16(bytes, (ushort)major);
        U16(bytes, 0);
        U32(bytes, (uint)faces.Count);
        for (int i = 0; i < faces.Count; i++)
        {
            U32(bytes, faceOffsetOverrides is not null ? faceOffsetOverrides[i] : (uint)directoryOffsets[i]);
        }

        if (major == 2)
        {
            U32(bytes, signature ? SfntTag.Dsig : 0);
            U32(bytes, signature ? (uint)signatureBlock.Length : 0);
            U32(bytes, signature ? (uint)signatureOffset : 0);
        }

        foreach (IReadOnlyList<(string Tag, byte[] Data)> face in faces)
        {
            var records = face
                .Select(table => new RawRecord(Tag(table.Tag), Checksum(table.Data, table.Tag == "head"), (uint)dataOffsets[table.Data], (uint)table.Data.Length))
                .OrderBy(static record => record.Tag)
                .ToList();
            bytes.AddRange(Raw(TrueType, (ushort)records.Count, records, []));
        }

        bytes.AddRange(data);
        if (signature)
        {
            bytes.AddRange(signatureBlock);
        }

        return [.. bytes];
    }

    /// <summary>A reporter with a sink that keeps every diagnostic.</summary>
    public static (DiagnosticsReporter Reporter, CollectingDiagnosticsSink Sink) NewReporter()
    {
        var sink = new CollectingDiagnosticsSink();
        return (new DiagnosticsReporter(sink), sink);
    }

    /// <summary>The diagnostics with a code, in delivery order.</summary>
    public static IReadOnlyList<Diagnostic> Of(CollectingDiagnosticsSink sink, string code)
    {
        return [.. sink.Diagnostics.Where(diagnostic => diagnostic.Code.Value == code)];
    }

    private static void U16(List<byte> bytes, ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, value);
        bytes.AddRange(buffer.ToArray());
    }

    private static void U32(List<byte> bytes, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        bytes.AddRange(buffer.ToArray());
    }
}

/// <summary>A blob that is not resident (no <c>TryGetMemory</c>) and counts what is read from it.</summary>
internal sealed class CountingBlob : IBlobSource
{
    private readonly byte[] _data;
    private long _bytesRead;
    private int _opens;

    public CountingBlob(byte[] data)
    {
        _data = data;
    }

    public long Length => _data.Length;

    public long BytesRead => Interlocked.Read(ref _bytesRead);

    public int Opens => Volatile.Read(ref _opens);

    public Stream OpenRead()
    {
        Interlocked.Increment(ref _opens);
        return new CountingStream(_data, this);
    }

    private void Count(int bytes)
    {
        Interlocked.Add(ref _bytesRead, bytes);
    }

    private sealed class CountingStream : MemoryStream
    {
        private readonly CountingBlob _owner;

        public CountingStream(byte[] data, CountingBlob owner)
            : base(data, writable: false)
        {
            _owner = owner;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            _owner.Count(read);
            return read;
        }
    }
}
