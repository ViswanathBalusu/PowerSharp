// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// A structure-aware mutator for streams of binary records (FR-TST-212): the records of [MS-PPT] (an 8-byte header of <c>recVer</c>,
/// <c>recInstance</c>, <c>recType</c> and <c>recLen</c> with containers whose <c>recVer</c> is 0xF) and the records of an enhanced metafile
/// (EMF: type and size, then the body). It changes header fields to boundary values, and it deletes, duplicates, swaps, inserts, resizes
/// and wraps records, keeping the lengths of the enclosing containers right with probability <c>1 - inconsistentLengthPercent / 100</c>, so
/// that a mutation reaches the code behind the length checks instead of failing at the first one.
/// </summary>
public sealed class RecordMutator : IMutator
{
    /// <summary>The default share, in percent, of structural mutations that leave the lengths of the enclosing records unchanged.</summary>
    public const int DefaultInconsistentLengthPercent = 25;

    private static readonly StructureOperation<RecordModel>[] s_pptOperations =
    [
        SetVersion,
        SetInstance,
        SetType,
        SetLength,
        BodyValue,
        DeleteRecord,
        DuplicateRecord,
        SwapRecords,
        InsertRecord,
        ResizeRecord,
        WrapRecord,
        TruncateRecords,
    ];

    private static readonly StructureOperation<RecordModel>[] s_emfOperations =
    [
        SetEmfType,
        SetEmfSize,
        EmfHeaderField,
        BodyValue,
        DeleteRecord,
        DuplicateRecord,
        SwapRecords,
        InsertRecord,
        ResizeRecord,
        TruncateRecords,
    ];

    /// <summary>The record types of [MS-PPT] and of the drawing records of [MS-ODRAW] that PowerPoint files contain.</summary>
    private static readonly ushort[] s_pptTypes =
    [
        1000, 1001, 1002, 1006, 1007, 1008, 1009, 1010, 1011, 1016, 1017, 1018, 1019, 1020, 1021, 1022, 1023, 1024, 1025, 1026, 1030, 1031,
        1032, 1033, 1034, 1035, 1036, 1040, 1041, 1042, 2000, 2005, 2019, 2020, 2021, 2022, 2023, 2025, 2032, 3009, 3999, 4000, 4001,
        4002, 4003, 4004, 4005, 4006, 4008, 4009, 4010, 4011, 4023, 4024, 4026, 4033, 4035, 4040, 4041, 4044, 4045, 4046, 4048, 4049,
        4050, 4051, 4055, 4056, 4057, 4058, 4063, 4078, 4081, 4082, 4083, 4085, 4086, 4087, 4088, 4090, 4091, 4100, 4101, 5000, 5001,
        5002, 5003, 6001, 6002, 0xF000, 0xF001, 0xF002, 0xF003, 0xF004, 0xF005, 0xF006, 0xF007, 0xF008, 0xF009, 0xF00A, 0xF00B,
        0xF00C, 0xF00D, 0xF010, 0xF011, 0xF122, 0xF11E, 0xF11F, 0xF200,
    ];

    /// <summary>The record types of an enhanced metafile (EMR_HEADER is 1, EMR_EOF is 14).</summary>
    private static readonly byte[] s_emfTypes = [.. Enumerable.Range(1, 122).Select(static type => (byte)type)];

    private static readonly (int Offset, int Size)[] s_emfHeaderFields =
    [
        (8, 4), (12, 4), (16, 4), (20, 4), (24, 4), (28, 4), (32, 4), (36, 4), (40, 4), (44, 4), (48, 4), (52, 4), (56, 2), (60, 4),
        (64, 4), (68, 4), (72, 4), (76, 4), (80, 4), (84, 4),
    ];

    private readonly int _inconsistentLengthPercent;

    /// <summary>Initializes a new instance with <see cref="DefaultInconsistentLengthPercent"/>.</summary>
    public RecordMutator()
        : this(DefaultInconsistentLengthPercent)
    {
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inconsistentLengthPercent">The share, from 0 to 100, of structural mutations that do not fix the lengths of the enclosing records.</param>
    public RecordMutator(int inconsistentLengthPercent)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(inconsistentLengthPercent, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(inconsistentLengthPercent, 100);
        _inconsistentLengthPercent = inconsistentLengthPercent;
    }

    /// <inheritdoc/>
    public string Name => "records";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.BinaryRecords;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        FuzzRandom random = context.Random;
        if (input.Length < 8)
        {
            return StructureBytes.Cap(random.OneIn(4) ? EmfSkeleton() : PptSkeleton(random), context.MaxLength);
        }

        var model = new RecordModel(input.ToArray())
        {
            Consistent = random.Next(100) >= _inconsistentLengthPercent,
        };
        if (model.Nodes.Count == 0 || !StructureBytes.Apply(model, model.IsEmf ? s_emfOperations : s_pptOperations, context))
        {
            return StructureBytes.Fallback(input, context, []);
        }

        return StructureBytes.Cap(model.Data, context.MaxLength);
    }

    private static byte[] PptSkeleton(FuzzRandom random)
    {
        ushort type = StructureBytes.Pick(random, s_pptTypes);
        return [(byte)(random.OneIn(2) ? 0x0F : 0x00), 0x00, (byte)type, (byte)(type >> 8), 0, 0, 0, 0];
    }

    private static byte[] EmfSkeleton()
    {
        byte[] data = new byte[108];
        StructureBytes.Put(data, 0, 4, 1, bigEndian: false);
        StructureBytes.Put(data, 4, 4, 88, bigEndian: false);
        StructureBytes.Put(data, 40, 4, 0x464D4520, bigEndian: false);
        StructureBytes.Put(data, 44, 4, 0x10000, bigEndian: false);
        StructureBytes.Put(data, 48, 4, 108, bigEndian: false);
        StructureBytes.Put(data, 52, 4, 2, bigEndian: false);
        StructureBytes.Put(data, 56, 2, 1, bigEndian: false);
        StructureBytes.Put(data, 88, 4, 14, bigEndian: false);
        StructureBytes.Put(data, 92, 4, 20, bigEndian: false);
        StructureBytes.Put(data, 100, 4, 16, bigEndian: false);
        StructureBytes.Put(data, 104, 4, 20, bigEndian: false);
        return data;
    }

    /// <summary>The <c>recVer</c> nibble: container or atom, and the other versions.</summary>
    private static bool SetVersion(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int offset = m.Nodes[r.Next(m.Nodes.Count)].Offset;
        uint version = r.OneIn(2) ? (m.Data[offset] & 0xFu) ^ 0xF : StructureBytes.Boundary(r, 4);
        m.Data[offset] = (byte)((m.Data[offset] & 0xF0) | (int)(version & 0xF));
        return true;
    }

    /// <summary>The 12-bit <c>recInstance</c>.</summary>
    private static bool SetInstance(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int offset = m.Nodes[r.Next(m.Nodes.Count)].Offset;
        uint instance = StructureBytes.Boundary(r, 12, [0, 1, 2, 0x7FF, 0x800, 0xFFF]);
        ushort verInstance = StructureBytes.U16(m.Data, offset, bigEndian: false);
        StructureBytes.Put(m.Data, offset, 2, (verInstance & 0xFu) | (instance << 4), bigEndian: false);
        return true;
    }

    /// <summary>The <c>recType</c>: a known type of [MS-PPT] or [MS-ODRAW], or any 16-bit value.</summary>
    private static bool SetType(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int offset = m.Nodes[r.Next(m.Nodes.Count)].Offset;
        uint type = r.OneIn(4) ? StructureBytes.Boundary(r, 16) : StructureBytes.Pick(r, s_pptTypes);
        StructureBytes.Put(m.Data, offset + 2, 2, type, bigEndian: false);
        return true;
    }

    /// <summary>The <c>recLen</c>: around the real length, around what the parent has left, and the 32-bit limits.</summary>
    private static bool SetLength(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int index = r.Next(m.Nodes.Count);
        RecordModel.Node node = m.Nodes[index];
        uint actual = (uint)(node.End - node.Offset - 8);
        int parentEnd = node.Parent >= 0 ? m.Nodes[node.Parent].End : m.Data.Length;
        uint remaining = (uint)(parentEnd - node.Offset - 8);
        uint value = StructureBytes.Boundary(r, 32, [actual, actual + 1, unchecked(actual - 1), remaining, remaining + 1, 0, 4, 8, 0xFFFFFF, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF]);
        StructureBytes.Put(m.Data, node.Offset + 4, 4, value, bigEndian: false);
        return true;
    }

    /// <summary>A 1-, 2- or 4-byte field inside the body of a record: counts, lengths, offsets and flags of the atoms.</summary>
    private static bool BodyValue(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        RecordModel.Node node = m.Nodes[r.Next(m.Nodes.Count)];
        int bodyStart = node.Offset + 8;
        int bodyLength = node.End - bodyStart;
        if (bodyLength < 1)
        {
            return false;
        }

        int size = bodyLength >= 4 && !r.OneIn(3) ? 4 : bodyLength >= 2 && r.OneIn(2) ? 2 : 1;
        int offset = bodyStart + (size == 1 ? r.Next(bodyLength) : (size * r.Next((bodyLength / size) + 1)));
        if (offset + size > node.End)
        {
            offset = node.End - size;
        }

        uint recordSize = (uint)(node.End - node.Offset);
        StructureBytes.Put(m.Data, offset, size, StructureBytes.Boundary(r, size * 8, [recordSize, recordSize - 8, recordSize + 4, (uint)m.Data.Length]), bigEndian: false);
        return true;
    }

    private static bool DeleteRecord(RecordModel m, MutationContext c)
    {
        int index = c.Random.Next(m.Nodes.Count);
        RecordModel.Node node = m.Nodes[index];
        int size = node.End - node.Offset;
        if (m.Consistent)
        {
            m.AdjustLengths(index, -size, includeSelf: false);
        }

        m.Data = StructureBytes.Splice(m.Data, node.Offset, size, []);
        m.Rebuild();
        return true;
    }

    private static bool DuplicateRecord(RecordModel m, MutationContext c)
    {
        int index = c.Random.Next(m.Nodes.Count);
        RecordModel.Node node = m.Nodes[index];
        int size = node.End - node.Offset;
        byte[] copy = m.Data.AsSpan(node.Offset, size).ToArray();
        if (m.Consistent)
        {
            m.AdjustLengths(index, size, includeSelf: false);
        }

        m.Data = StructureBytes.Splice(m.Data, node.End, 0, copy);
        m.Rebuild();
        return true;
    }

    /// <summary>Swaps a record with the sibling that follows it: the order of the records changes, the lengths do not.</summary>
    private static bool SwapRecords(RecordModel m, MutationContext c)
    {
        int index = c.Random.Next(m.Nodes.Count);
        RecordModel.Node first = m.Nodes[index];
        for (int j = index + 1; j < m.Nodes.Count; j++)
        {
            RecordModel.Node second = m.Nodes[j];
            if (second.Parent == first.Parent && second.Offset == first.End)
            {
                byte[] swapped = new byte[second.End - first.Offset];
                m.Data.AsSpan(second.Offset, second.End - second.Offset).CopyTo(swapped);
                m.Data.AsSpan(first.Offset, first.End - first.Offset).CopyTo(swapped.AsSpan(second.End - second.Offset));
                swapped.CopyTo(m.Data.AsSpan(first.Offset));
                m.Rebuild();
                return true;
            }
        }

        return false;
    }

    /// <summary>Inserts a new record of a random type: before a record, or at the end of a container.</summary>
    private static bool InsertRecord(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int index = r.Next(m.Nodes.Count);
        RecordModel.Node node = m.Nodes[index];
        byte[] record;
        if (m.IsEmf)
        {
            int bodyLength = 4 * r.Next(10);
            record = new byte[8 + bodyLength];
            StructureBytes.Put(record, 0, 4, StructureBytes.Pick(r, s_emfTypes), bigEndian: false);
            StructureBytes.Put(record, 4, 4, (uint)record.Length, bigEndian: false);
            r.NextBytes(record.AsSpan(8));
        }
        else
        {
            int bodyLength = r.Next(33);
            record = new byte[8 + bodyLength];
            bool container = r.OneIn(4);
            StructureBytes.Put(record, 0, 2, (container ? 0xFu : StructureBytes.Boundary(r, 4)) | (StructureBytes.Boundary(r, 12, [0, 1, 2]) << 4), bigEndian: false);
            StructureBytes.Put(record, 2, 2, StructureBytes.Pick(r, s_pptTypes), bigEndian: false);
            StructureBytes.Put(record, 4, 4, (uint)bodyLength, bigEndian: false);
            if (!container)
            {
                r.NextBytes(record.AsSpan(8));
            }
        }

        if (node.Container && r.OneIn(2))
        {
            if (m.Consistent)
            {
                m.AdjustLengths(index, record.Length, includeSelf: true);
            }

            m.Data = StructureBytes.Splice(m.Data, node.End, 0, record);
        }
        else
        {
            if (m.Consistent)
            {
                m.AdjustLengths(index, record.Length, includeSelf: false);
            }

            m.Data = StructureBytes.Splice(m.Data, node.Offset, 0, record);
        }

        m.Rebuild();
        return true;
    }

    /// <summary>Grows or shrinks the body of a record, by up to 64 bytes (a multiple of four for EMF).</summary>
    private static bool ResizeRecord(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int index = r.Next(m.Nodes.Count);
        RecordModel.Node node = m.Nodes[index];
        int count = 1 + r.Next(64);
        if (m.IsEmf)
        {
            count = (count + 3) & ~3;
        }

        int bodyLength = node.End - node.Offset - 8;
        if (r.OneIn(2) && bodyLength >= count)
        {
            if (m.Consistent)
            {
                m.AdjustLengths(index, -count, includeSelf: true);
            }

            m.Data = StructureBytes.Splice(m.Data, node.End - count, count, []);
        }
        else
        {
            if (m.Consistent)
            {
                m.AdjustLengths(index, count, includeSelf: true);
            }

            m.Data = StructureBytes.Splice(m.Data, node.End, 0, StructureBytes.RandomBytes(r, count));
        }

        m.Rebuild();
        return true;
    }

    /// <summary>Wraps a record in one to a few hundred containers: the deep nesting that recursive readers overflow on.</summary>
    private static bool WrapRecord(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int index = r.Next(m.Nodes.Count);
        RecordModel.Node node = m.Nodes[index];
        int depth = 1 + r.Next(r.OneIn(4) ? 300 : 8);
        int inner = node.End - node.Offset;
        byte[] prefix = new byte[8 * depth];
        ushort[] containers = [1000, 1006, 1016, 1036, 4057, 5000, 0xF002, 0xF003, 0xF004];
        for (int i = 0; i < depth; i++)
        {
            StructureBytes.Put(prefix, 8 * i, 2, 0xF, bigEndian: false);
            StructureBytes.Put(prefix, (8 * i) + 2, 2, StructureBytes.Pick(r, containers), bigEndian: false);
            StructureBytes.Put(prefix, (8 * i) + 4, 4, (uint)(inner + (8 * (depth - 1 - i))), bigEndian: false);
        }

        if (m.Consistent)
        {
            m.AdjustLengths(index, 8 * depth, includeSelf: false);
        }

        m.Data = StructureBytes.Splice(m.Data, node.Offset, 0, prefix);
        m.Rebuild();
        return true;
    }

    /// <summary>Cuts the stream inside a header, inside a body or before the last record.</summary>
    private static bool TruncateRecords(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        RecordModel.Node node = m.Nodes[r.Next(m.Nodes.Count)];
        int cut = r.Next(3) switch
        {
            0 => node.Offset + r.Next(8),
            1 => node.Offset + r.Next(Math.Max(1, node.End - node.Offset)),
            _ => node.Offset,
        };
        if (cut >= m.Data.Length)
        {
            return false;
        }

        m.Data = m.Data[..cut];
        m.Rebuild();
        return true;
    }

    /// <summary>The type of an EMF record: a known record type, 0, or a value beyond the table.</summary>
    private static bool SetEmfType(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int offset = m.Nodes[r.Next(m.Nodes.Count)].Offset;
        uint type = r.OneIn(3) ? StructureBytes.Boundary(r, 32, [0, 123, 124, 0x100, 0xFFFFFFFF]) : StructureBytes.Pick(r, s_emfTypes);
        StructureBytes.Put(m.Data, offset, 4, type, bigEndian: false);
        return true;
    }

    /// <summary>The size of an EMF record: too small for a header, unaligned, past the end, or huge.</summary>
    private static bool SetEmfSize(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        RecordModel.Node node = m.Nodes[r.Next(m.Nodes.Count)];
        uint size = (uint)(node.End - node.Offset);
        uint remaining = (uint)(m.Data.Length - node.Offset);
        uint value = StructureBytes.Boundary(r, 32, [0, 4, 7, 8, 12, size + 1, unchecked(size - 1), size + 4, unchecked(size - 4), remaining, remaining + 1, remaining + 4, 0x7FFFFFFC, 0x80000000, 0xFFFFFFFF]);
        StructureBytes.Put(m.Data, node.Offset + 4, 4, value, bigEndian: false);
        return true;
    }

    /// <summary>A field of the EMF header: bounds, frame, signature, version, byte count, record count, handle count, description and palette offsets.</summary>
    private static bool EmfHeaderField(RecordModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        (int offset, int size) = StructureBytes.Pick(r, s_emfHeaderFields);
        if (m.Nodes[0].Type != 1 || !StructureBytes.Fits(m.Data.Length, offset, size))
        {
            return false;
        }

        uint length = (uint)m.Data.Length;
        uint value = StructureBytes.Boundary(r, size * 8, [length, length + 4, unchecked(length - 4), 88, 100, (uint)m.Nodes.Count, (uint)m.Nodes.Count + 1, 0x464D4520, 0x10000]);
        StructureBytes.Put(m.Data, offset, size, value, bigEndian: false);
        return true;
    }
}

/// <summary>The records of a stream, as a flat list in document order with their parents, read as far as the lengths allow.</summary>
internal sealed class RecordModel : IStructureModel
{
    private const int MaxNodes = 4096;
    private const int MaxDepth = 64;

    public RecordModel(byte[] data)
    {
        Data = data;
        IsEmf = data.Length >= 44 && StructureBytes.U32(data, 0, bigEndian: false) == 1 && StructureBytes.U32(data, 40, bigEndian: false) == 0x464D4520;
        Reparse();
    }

    /// <summary>A record: the offset of its header, the offset after its last byte (clamped to the parent), the index of its parent in <see cref="Nodes"/> or -1, and its type.</summary>
    internal readonly record struct Node(int Offset, int End, int Parent, bool Container, uint Type);

    public byte[] Data { get; set; }

    public bool IsEmf { get; }

    /// <summary>Gets or sets whether structural mutations keep the enclosing lengths right.</summary>
    public bool Consistent { get; set; } = true;

    public List<Node> Nodes { get; } = [];

    /// <summary>Reads the records again after the bytes changed, and makes the EMF header follow them when the lengths are meant to stay right.</summary>
    public void Rebuild()
    {
        Reparse();
        FixEmfHeader();
    }

    private void Reparse()
    {
        Nodes.Clear();
        if (IsEmf)
        {
            ParseEmf();
        }
        else
        {
            ParsePpt(0, Data.Length, -1, 0);
        }
    }

    /// <summary>Adds an amount to the length field of a record and of its enclosing containers (for EMF, to the size of the record only).</summary>
    /// <param name="index">The index of the record.</param>
    /// <param name="delta">The change of the length.</param>
    /// <param name="includeSelf">Whether the record itself changes, or only its ancestors.</param>
    public void AdjustLengths(int index, int delta, bool includeSelf)
    {
        if (IsEmf)
        {
            if (includeSelf)
            {
                StructureBytes.Add32(Data, Nodes[index].Offset + 4, delta, bigEndian: false);
            }

            return;
        }

        for (int p = includeSelf ? index : Nodes[index].Parent; p >= 0; p = Nodes[p].Parent)
        {
            StructureBytes.Add32(Data, Nodes[p].Offset + 4, delta, bigEndian: false);
        }
    }

    private void ParsePpt(int start, int end, int parent, int depth)
    {
        int position = start;
        while (position + 8 <= end && Nodes.Count < MaxNodes)
        {
            ushort verInstance = StructureBytes.U16(Data, position, bigEndian: false);
            ushort type = StructureBytes.U16(Data, position + 2, bigEndian: false);
            uint length = StructureBytes.U32(Data, position + 4, bigEndian: false);
            long bodyEnd = position + 8L + length;
            int nodeEnd = (int)Math.Min(bodyEnd, end);
            bool container = (verInstance & 0xF) == 0xF;
            int index = Nodes.Count;
            Nodes.Add(new Node(position, nodeEnd, parent, container, type));
            if (container && depth < MaxDepth)
            {
                ParsePpt(position + 8, nodeEnd, index, depth + 1);
            }

            if (bodyEnd > end)
            {
                break;
            }

            position = nodeEnd;
        }
    }

    private void ParseEmf()
    {
        int position = 0;
        while (position + 8 <= Data.Length && Nodes.Count < MaxNodes)
        {
            uint type = StructureBytes.U32(Data, position, bigEndian: false);
            uint size = StructureBytes.U32(Data, position + 4, bigEndian: false);
            long end = position + (size >= 8 ? size : 8L);
            int nodeEnd = (int)Math.Min(end, Data.Length);
            Nodes.Add(new Node(position, nodeEnd, -1, false, type));
            if (end > Data.Length)
            {
                break;
            }

            position = nodeEnd;
        }
    }

    /// <summary>After a structural change the byte count and the record count of the header follow the records, when the lengths are meant to stay right.</summary>
    private void FixEmfHeader()
    {
        if (IsEmf && Consistent && Nodes.Count > 0 && Nodes[0].Type == 1 && StructureBytes.Fits(Data.Length, 52, 4))
        {
            StructureBytes.Put(Data, 48, 4, (uint)Data.Length, bigEndian: false);
            StructureBytes.Put(Data, 52, 4, (uint)Nodes.Count, bigEndian: false);
        }
    }
}
