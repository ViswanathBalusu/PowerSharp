// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// A structure-aware mutator for font files (FR-TST-212): the sfnt table directory (table count, search fields, table records with
/// tags, offsets, lengths and checksums, their order and duplicates), the headers of font collections (TTC), the fields of the tables
/// that readers depend on (<c>head</c>, <c>maxp</c>, <c>hhea</c>, <c>cmap</c>, <c>name</c>), the size of tables, and the length of the file.
/// </summary>
/// <remarks>
/// Table checksums and the <c>head</c> checksum adjustment are recomputed after a mutation with probability
/// <c>1 - staleChecksumPercent / 100</c>, so that a mutated table gets past the checksum verification of a reader.
/// </remarks>
public sealed class FontMutator : IMutator
{
    /// <summary>The default share, in percent, of mutations that leave the checksums as the mutation left them.</summary>
    public const int DefaultStaleChecksumPercent = 20;

    private static readonly StructureOperation<FontModel>[] s_operations =
    [
        SetTableCount,
        SearchFields,
        SfntVersion,
        RecordTag,
        RecordOffset,
        RecordLength,
        RecordChecksum,
        DeleteRecord,
        DuplicateRecord,
        SwapRecords,
        TableField,
        ResizeTable,
        Truncate,
        CollectionField,
    ];

    /// <summary>The table tags of OpenType that readers handle.</summary>
    private static readonly uint[] s_tags =
    [
        .. new[]
        {
            "cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "glyf", "loca", "CFF ", "CFF2", "GSUB", "GPOS", "GDEF", "kern",
            "fpgm", "prep", "cvt ", "gasp", "DSIG", "EBDT", "EBLC", "CBDT", "CBLC", "sbix", "COLR", "CPAL", "SVG ", "MATH", "BASE", "vhea",
            "vmtx", "VORG", "avar", "fvar", "gvar", "HVAR", "STAT", "MVAR", "cvar", "meta", "bdat", "bloc", "Zapf", "morx", "mort", "feat",
        }.Select(static tag => FontModel.Tag(tag)),
    ];

    private static readonly uint[] s_versions = [0x00010000, 0x4F54544F, 0x74727565, 0x74797031, 0x74746366, 0x00020000, 0, 0x00010001];

    private readonly int _staleChecksumPercent;

    /// <summary>Initializes a new instance with <see cref="DefaultStaleChecksumPercent"/>.</summary>
    public FontMutator()
        : this(DefaultStaleChecksumPercent)
    {
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="staleChecksumPercent">The share, from 0 to 100, of mutations after which the checksums are not recomputed.</param>
    public FontMutator(int staleChecksumPercent)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(staleChecksumPercent, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(staleChecksumPercent, 100);
        _staleChecksumPercent = staleChecksumPercent;
    }

    /// <inheritdoc/>
    public string Name => "font";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.Font;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        FuzzRandom random = context.Random;
        if (input.Length < 12)
        {
            return StructureBytes.Cap(Skeleton(), context.MaxLength);
        }

        bool repair = random.Next(100) >= _staleChecksumPercent;
        var model = FontModel.TryCreate(input.ToArray());
        byte[] output = model is null || !StructureBytes.Apply(model, s_operations, context)
            ? StructureBytes.Fallback(input, context, [0x00, 0x01, 0x00, 0x00])
            : StructureBytes.Cap(model.Data, context.MaxLength);
        if (repair && FontModel.TryCreate(output) is { } font)
        {
            font.FixChecksums();
            output = font.Data;
        }

        return output;
    }

    /// <summary>A minimal TrueType font: one <c>head</c> table with the magic number and valid checksums.</summary>
    private static byte[] Skeleton()
    {
        byte[] data = new byte[28 + 56];
        StructureBytes.Put(data, 0, 4, 0x00010000, bigEndian: true);
        StructureBytes.Put(data, 4, 2, 1, bigEndian: true);
        StructureBytes.Put(data, 6, 2, 16, bigEndian: true);
        StructureBytes.Put(data, 12, 4, FontModel.Tag("head"), bigEndian: true);
        StructureBytes.Put(data, 20, 4, 28, bigEndian: true);
        StructureBytes.Put(data, 24, 4, 54, bigEndian: true);
        StructureBytes.Put(data, 28 + 12, 4, 0x5F0F3CF5, bigEndian: true);
        StructureBytes.Put(data, 28 + 18, 2, 1000, bigEndian: true);
        FontModel model = FontModel.TryCreate(data) ?? throw new InvalidOperationException("The skeleton font is not a font.");
        model.FixChecksums();
        return model.Data;
    }

    private static bool SetTableCount(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int header = m.Headers[r.Next(m.Headers.Count)];
        uint actual = StructureBytes.U16(m.Data, header + 4, bigEndian: true);
        uint value = StructureBytes.Boundary(r, 16, [actual, actual + 1, unchecked(actual - 1), 0, 1, 0xFFFF, 0x7FFF, 0x100, 0x1000]);
        StructureBytes.Put(m.Data, header + 4, 2, value, bigEndian: true);
        return true;
    }

    /// <summary>The searchRange, entrySelector and rangeShift fields, which a reader should not trust.</summary>
    private static bool SearchFields(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int header = m.Headers[r.Next(m.Headers.Count)];
        StructureBytes.Put(m.Data, header + 6 + (2 * r.Next(3)), 2, StructureBytes.Boundary(r, 16), bigEndian: true);
        return true;
    }

    private static bool SfntVersion(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int header = m.Headers[r.Next(m.Headers.Count)];
        StructureBytes.Put(m.Data, header, 4, r.OneIn(4) ? StructureBytes.Boundary(r, 32) : StructureBytes.Pick(r, s_versions), bigEndian: true);
        return true;
    }

    private static bool RecordTag(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Records.Count == 0)
        {
            return false;
        }

        int record = m.Records[r.Next(m.Records.Count)];
        uint tag = r.Next(4) switch
        {
            0 => (uint)r.NextUInt64(),
            1 => StructureBytes.U32(m.Data, m.Records[r.Next(m.Records.Count)], bigEndian: true),
            _ => StructureBytes.Pick(r, s_tags),
        };
        StructureBytes.Put(m.Data, record, 4, tag, bigEndian: true);
        return true;
    }

    /// <summary>The offset of a table: inside the directory, at its end, odd, beyond the file, or at another table.</summary>
    private static bool RecordOffset(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Records.Count == 0)
        {
            return false;
        }

        int record = m.Records[r.Next(m.Records.Count)];
        uint length = (uint)m.Data.Length;
        uint other = StructureBytes.U32(m.Data, m.Records[r.Next(m.Records.Count)] + 8, bigEndian: true);
        uint current = StructureBytes.U32(m.Data, record + 8, bigEndian: true);
        uint value = StructureBytes.Boundary(r, 32, [0, 4, 12, (uint)record, (uint)m.Headers[0] + 12 + (16u * (uint)m.Records.Count), length, length - 1, length + 1, length - 4, 0xFFFFFFFF, other, current + 1, current + 2, current + 3, unchecked(current - 4)]);
        StructureBytes.Put(m.Data, record + 8, 4, value, bigEndian: true);
        return true;
    }

    /// <summary>The length of a table: zero, tiny, to the end of the file, past it, or overlapping the next table.</summary>
    private static bool RecordLength(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Records.Count == 0)
        {
            return false;
        }

        int record = m.Records[r.Next(m.Records.Count)];
        uint length = (uint)m.Data.Length;
        uint current = StructureBytes.U32(m.Data, record + 12, bigEndian: true);
        uint offset = StructureBytes.U32(m.Data, record + 8, bigEndian: true);
        uint toEnd = unchecked(length - offset);
        uint value = StructureBytes.Boundary(r, 32, [0, 1, 3, 4, current + 1, unchecked(current - 1), current + 4, length, toEnd, toEnd + 1, 0x7FFFFFFF, 0xFFFFFFFF]);
        StructureBytes.Put(m.Data, record + 12, 4, value, bigEndian: true);
        return true;
    }

    /// <summary>A table checksum that does not match the table (a reader that verifies checksums rejects the font; one that does not has to cope).</summary>
    private static bool RecordChecksum(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Records.Count == 0)
        {
            return false;
        }

        int record = m.Records[r.Next(m.Records.Count)];
        StructureBytes.Put(m.Data, record + 4, 4, StructureBytes.Boundary(r, 32), bigEndian: true);
        return true;
    }

    private static bool DeleteRecord(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Records.Count == 0)
        {
            return false;
        }

        int index = r.Next(m.Records.Count);
        int record = m.Records[index];
        int header = m.Headers[m.RecordHeader[index]];
        bool consistent = !m.IsCollection && !r.OneIn(4);
        if (consistent)
        {
            m.ShiftTables(-16);
            StructureBytes.Put(m.Data, header + 4, 2, (uint)(StructureBytes.U16(m.Data, header + 4, bigEndian: true) - 1), bigEndian: true);
        }

        m.Data = StructureBytes.Splice(m.Data, record, 16, []);
        return true;
    }

    private static bool DuplicateRecord(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Records.Count == 0)
        {
            return false;
        }

        int index = r.Next(m.Records.Count);
        int record = m.Records[index];
        int header = m.Headers[m.RecordHeader[index]];
        byte[] copy = m.Data.AsSpan(record, 16).ToArray();
        if (!m.IsCollection && !r.OneIn(4))
        {
            m.ShiftTables(16);
            StructureBytes.Put(m.Data, header + 4, 2, (uint)(StructureBytes.U16(m.Data, header + 4, bigEndian: true) + 1), bigEndian: true);
        }

        m.Data = StructureBytes.Splice(m.Data, record + 16, 0, copy);
        return true;
    }

    /// <summary>Swaps two table records: a directory that is not sorted by tag.</summary>
    private static bool SwapRecords(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Records.Count < 2)
        {
            return false;
        }

        int a = m.Records[r.Next(m.Records.Count)];
        int b = m.Records[r.Next(m.Records.Count)];
        byte[] copy = m.Data.AsSpan(a, 16).ToArray();
        m.Data.AsSpan(b, 16).CopyTo(m.Data.AsSpan(a, 16));
        copy.CopyTo(m.Data.AsSpan(b, 16));
        return true;
    }

    /// <summary>A field inside a table: a known field of head, maxp, hhea, cmap or name, or any 1-, 2- or 4-byte field of any table.</summary>
    private static bool TableField(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> tables = [.. m.Records.Where(rec => m.TableFits(rec) && StructureBytes.U32(m.Data, rec + 12, bigEndian: true) > 0)];
        if (tables.Count == 0)
        {
            return false;
        }

        int record = tables[r.Next(tables.Count)];
        uint tag = StructureBytes.U32(m.Data, record, bigEndian: true);
        int offset = (int)StructureBytes.U32(m.Data, record + 8, bigEndian: true);
        int length = (int)StructureBytes.U32(m.Data, record + 12, bigEndian: true);
        (int Offset, int Size)[] known = KnownFields(tag);
        (int fieldOffset, int size) = known.Length > 0 && !r.OneIn(3) ? StructureBytes.Pick(r, known) : RandomField(length, r);
        if (fieldOffset + size > length)
        {
            return false;
        }

        uint value = StructureBytes.Boundary(r, size * 8, [0xFFFF, 0x5F0F3CF5, 1000, 2048, 16384, 0x10000, 0x00005000]);
        StructureBytes.Put(m.Data, offset + fieldOffset, size, value, bigEndian: true);
        return true;
    }

    private static (int Offset, int Size)[] KnownFields(uint tag)
    {
        if (tag == FontModel.Tag("head"))
        {
            return [(8, 4), (12, 4), (16, 2), (18, 2), (36, 2), (38, 2), (40, 2), (42, 2), (44, 2), (46, 2), (50, 2), (52, 2)];
        }

        if (tag == FontModel.Tag("maxp"))
        {
            return [(0, 4), (4, 2), (6, 2), (8, 2), (10, 2), (12, 2), (14, 2), (16, 2)];
        }

        if (tag == FontModel.Tag("hhea"))
        {
            return [(0, 4), (4, 2), (6, 2), (34, 2)];
        }

        if (tag == FontModel.Tag("cmap"))
        {
            return [(0, 2), (2, 2), (4, 2), (6, 2), (8, 4), (12, 2), (14, 2), (16, 4)];
        }

        if (tag == FontModel.Tag("name"))
        {
            return [(0, 2), (2, 2), (4, 2), (6, 2), (8, 2), (10, 2), (12, 2), (14, 2), (16, 2), (18, 2)];
        }

        return [];
    }

    private static (int Offset, int Size) RandomField(int tableLength, FuzzRandom r)
    {
        int size = tableLength >= 4 && r.OneIn(2) ? 4 : tableLength >= 2 && r.OneIn(2) ? 2 : 1;
        return (r.Next(tableLength - size + 1), size);
    }

    /// <summary>Grows or shrinks a table by up to 64 bytes (a multiple of four) at its end, moving the tables after it and fixing the length when the mutation is meant to stay consistent.</summary>
    private static bool ResizeTable(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> tables = [.. m.Records.Where(rec => m.TableFits(rec))];
        if (tables.Count == 0)
        {
            return false;
        }

        int record = tables[r.Next(tables.Count)];
        int offset = (int)StructureBytes.U32(m.Data, record + 8, bigEndian: true);
        int length = (int)StructureBytes.U32(m.Data, record + 12, bigEndian: true);
        int count = 4 * (1 + r.Next(16));
        bool consistent = !r.OneIn(4);
        int end = offset + length;
        if (r.OneIn(2) && length >= count)
        {
            if (consistent)
            {
                StructureBytes.Put(m.Data, record + 12, 4, (uint)(length - count), bigEndian: true);
                m.ShiftTablesAfter(offset, -count, record);
            }

            m.Data = StructureBytes.Splice(m.Data, end - count, count, []);
        }
        else
        {
            if (consistent)
            {
                StructureBytes.Put(m.Data, record + 12, 4, (uint)(length + count), bigEndian: true);
                m.ShiftTablesAfter(offset, count, record);
            }

            m.Data = StructureBytes.Splice(m.Data, end, 0, StructureBytes.RandomBytes(r, count));
        }

        return true;
    }

    private static bool Truncate(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int cut;
        if (m.Records.Count == 0 || r.OneIn(4))
        {
            cut = 12 + r.Next(Math.Max(1, m.Data.Length - 12));
        }
        else
        {
            int record = m.Records[r.Next(m.Records.Count)];
            long offset = StructureBytes.U32(m.Data, record + 8, bigEndian: true);
            long length = StructureBytes.U32(m.Data, record + 12, bigEndian: true);
            long[] cuts = [offset, offset + length, offset + length - 1, offset + (length / 2), record];
            cut = (int)Math.Min(StructureBytes.Pick(r, cuts), m.Data.Length);
        }

        if (cut >= m.Data.Length || cut < 4)
        {
            return false;
        }

        m.Data = m.Data[..cut];
        return true;
    }

    /// <summary>The header of a font collection: version, font count and the offsets of the fonts (a cycle through the header, an offset of 0, one beyond the file).</summary>
    private static bool CollectionField(FontModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (!m.IsCollection)
        {
            return false;
        }

        uint length = (uint)m.Data.Length;
        uint fonts = StructureBytes.U32(m.Data, 8, bigEndian: true);
        switch (r.Next(3))
        {
            case 0:
                StructureBytes.Put(m.Data, 4, 4, StructureBytes.Boundary(r, 32, [0x10000, 0x20000, 0x30000, 0]), bigEndian: true);
                break;
            case 1:
                StructureBytes.Put(m.Data, 8, 4, StructureBytes.Boundary(r, 32, [fonts + 1, unchecked(fonts - 1), 0, 1, 0x10000, 0x7FFFFFFF]), bigEndian: true);
                break;
            default:
                int slot = 12 + (4 * r.Next((int)Math.Min(Math.Max(fonts, 1), 16)));
                if (!StructureBytes.Fits(m.Data.Length, slot, 4))
                {
                    return false;
                }

                StructureBytes.Put(m.Data, slot, 4, StructureBytes.Boundary(r, 32, [0, 4, 12, length, length - 1, length + 1, 0xFFFFFFFF, (uint)m.Headers[r.Next(m.Headers.Count)]]), bigEndian: true);
                break;
        }

        return true;
    }
}

/// <summary>The table directories of an sfnt font or of the fonts of a collection, read as far as the bytes allow.</summary>
internal sealed class FontModel : IStructureModel
{
    private const int MaxFonts = 16;
    private const int MaxTables = 512;
    private const uint CollectionTag = 0x74746366;

    private static readonly uint[] s_versions = [0x00010000, 0x4F54544F, 0x74727565, 0x74797031, 0x74746366, 0x00020000];

    private FontModel(byte[] data)
    {
        Data = data;
        Reparse();
    }

    public byte[] Data { get; set; }

    public bool IsCollection => StructureBytes.U32(Data, 0, bigEndian: true) == CollectionTag;

    /// <summary>Gets the offsets of the sfnt headers: one for a single font, one per font of a collection.</summary>
    public List<int> Headers { get; } = [];

    /// <summary>Gets the offsets of the 16-byte table records.</summary>
    public List<int> Records { get; } = [];

    /// <summary>Gets, for each record, the index of its header in <see cref="Headers"/>.</summary>
    public List<int> RecordHeader { get; } = [];

    public static uint Tag(string name)
    {
        return (uint)((name[0] << 24) | (name[1] << 16) | (name[2] << 8) | name[3]);
    }

    public static FontModel? TryCreate(byte[] data)
    {
        return data.Length >= 12 && Array.IndexOf(s_versions, StructureBytes.U32(data, 0, bigEndian: true)) >= 0 ? new FontModel(data) : null;
    }

    public void Reparse()
    {
        Headers.Clear();
        Records.Clear();
        RecordHeader.Clear();
        if (IsCollection)
        {
            uint fonts = StructureBytes.U32(Data, 8, bigEndian: true);
            for (int i = 0; i < Math.Min(fonts, MaxFonts); i++)
            {
                int slot = 12 + (4 * i);
                if (!StructureBytes.Fits(Data.Length, slot, 4))
                {
                    break;
                }

                uint offset = StructureBytes.U32(Data, slot, bigEndian: true);
                if (StructureBytes.Fits(Data.Length, offset, 12))
                {
                    Headers.Add((int)offset);
                }
            }

            if (Headers.Count == 0)
            {
                Headers.Add(0);
            }
        }
        else
        {
            Headers.Add(0);
        }

        for (int h = 0; h < Headers.Count; h++)
        {
            int header = Headers[h];
            if (!StructureBytes.Fits(Data.Length, header, 12))
            {
                continue;
            }

            int count = Math.Min(Math.Min((int)StructureBytes.U16(Data, header + 4, bigEndian: true), MaxTables), (Data.Length - header - 12) / 16);
            for (int i = 0; i < count; i++)
            {
                Records.Add(header + 12 + (16 * i));
                RecordHeader.Add(h);
            }
        }
    }

    /// <summary>Whether the table of a record lies inside the file.</summary>
    public bool TableFits(int record)
    {
        return StructureBytes.Fits(Data.Length, StructureBytes.U32(Data, record + 8, bigEndian: true), StructureBytes.U32(Data, record + 12, bigEndian: true));
    }

    /// <summary>Adds an amount to the offset of every table (the directory grew or shrank by 16 bytes).</summary>
    public void ShiftTables(int delta)
    {
        foreach (int record in Records)
        {
            StructureBytes.Add32(Data, record + 8, delta, bigEndian: true);
        }
    }

    /// <summary>Adds an amount to the offset of every table that starts after a given offset, except one record.</summary>
    public void ShiftTablesAfter(int offset, int delta, int except)
    {
        foreach (int record in Records)
        {
            if (record != except && StructureBytes.U32(Data, record + 8, bigEndian: true) > offset)
            {
                StructureBytes.Add32(Data, record + 8, delta, bigEndian: true);
            }
        }
    }

    /// <summary>
    /// Recomputes the checksum of every table that lies inside the file and the checksum adjustment of every <c>head</c> table: the
    /// sum of the 32-bit words of the table padded with zeros, and 0xB1B0AFBA minus the sum of the whole file.
    /// </summary>
    public void FixChecksums()
    {
        Reparse();
        uint head = Tag("head");
        List<int> heads = [];
        foreach (int record in Records)
        {
            if (TableFits(record) && StructureBytes.U32(Data, record, bigEndian: true) == head && StructureBytes.U32(Data, record + 12, bigEndian: true) >= 12)
            {
                heads.Add((int)StructureBytes.U32(Data, record + 8, bigEndian: true) + 8);
            }
        }

        foreach (int adjustment in heads)
        {
            StructureBytes.Put(Data, adjustment, 4, 0, bigEndian: true);
        }

        foreach (int record in Records)
        {
            if (TableFits(record))
            {
                int offset = (int)StructureBytes.U32(Data, record + 8, bigEndian: true);
                int length = (int)StructureBytes.U32(Data, record + 12, bigEndian: true);
                StructureBytes.Put(Data, record + 4, 4, Sum(Data.AsSpan(offset, length)), bigEndian: true);
            }
        }

        uint adjusted = unchecked(0xB1B0AFBA - Sum(Data));
        foreach (int adjustment in heads)
        {
            StructureBytes.Put(Data, adjustment, 4, adjusted, bigEndian: true);
        }
    }

    private static uint Sum(ReadOnlySpan<byte> bytes)
    {
        uint sum = 0;
        int i = 0;
        for (; i + 4 <= bytes.Length; i += 4)
        {
            sum = unchecked(sum + System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes[i..]));
        }

        if (i < bytes.Length)
        {
            Span<byte> last = stackalloc byte[4];
            bytes[i..].CopyTo(last);
            sum = unchecked(sum + System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(last));
        }

        return sum;
    }
}
