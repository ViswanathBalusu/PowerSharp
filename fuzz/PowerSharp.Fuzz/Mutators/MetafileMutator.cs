// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// A record-level mutator for metafiles (spec 14 TR-IMG-017): the records of EMF ([MS-EMF]: type and size in bytes), of WMF ([MS-WMF]: size in
/// 16-bit words and function, after an optional placeable header) and of the EMF+ records ([MS-EMFPLUS]) inside the comment records of an EMF.
/// Records are deleted, repeated (which nests saves, containers and embedded drawings), swapped, inserted and resized, and their types, sizes and
/// values are set to boundary values. Three of four mutations keep the sizes of the file right, so they reach the code behind the size checks.
/// </summary>
public sealed class MetafileMutator : IMutator
{
    private const int MaxRecords = 4096;
    private const uint EmfPlusSignature = 0x2B464D45;

    private enum Framing
    {
        Emf,
        EmfPlus,
        Wmf,
    }

    private static readonly ushort[] s_wmfTypes =
    [
        0x0000, 0x001E, 0x0035, 0x0102, 0x0103, 0x0104, 0x0105, 0x0106, 0x0107, 0x012A, 0x012B, 0x012C, 0x012D, 0x012E, 0x0139, 0x0142, 0x01F0,
        0x0201, 0x0209, 0x020A, 0x020B, 0x020C, 0x020D, 0x020E, 0x020F, 0x0211, 0x0213, 0x0214, 0x0220, 0x0228, 0x0231, 0x0234, 0x0324, 0x0325,
        0x0410, 0x0412, 0x0415, 0x0416, 0x0418, 0x041B, 0x041F, 0x0436, 0x0521, 0x0538, 0x0548, 0x061C, 0x061D, 0x0626, 0x0817, 0x081A, 0x0830,
        0x0922, 0x0940, 0x0A32, 0x0B23, 0x0B41, 0x0D33, 0x0F43,
    ];

    /// <inheritdoc/>
    public string Name => "metafile-records";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.Metafile;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        FuzzRandom random = context.Random;
        byte[] data = input.ToArray();
        bool consistent = !random.OneIn(4);
        byte[]? output = null;
        if (data.Length >= 8 && StructureBytes.U32(data, 0, bigEndian: false) == 1)
        {
            output = MutateEmf(data, context, consistent);
        }
        else if (data.Length >= 18)
        {
            output = MutateWmf(data, context, consistent);
        }

        // An empty input becomes the start of an EMF header record.
        return output is null ? StructureBytes.Fallback(input, context, [1, 0, 0, 0]) : StructureBytes.Cap(output, context.MaxLength);
    }

    private static byte[]? MutateEmf(byte[] data, MutationContext context, bool consistent)
    {
        List<byte[]> records = Split(data, 0, Framing.Emf, out byte[] tail);
        if (records.Count < 2)
        {
            return null;
        }

        FuzzRandom random = context.Random;

        // The EMF+ records live in comments: most mutations of a file that has them change one of those.
        int[] comments = [.. Enumerable.Range(0, records.Count).Where(i => IsEmfPlusComment(records[i]))];
        if (comments.Length > 0 && !random.OneIn(3))
        {
            int at = comments[random.Next(comments.Length)];
            List<byte[]> inner = Split(records[at], 16, Framing.EmfPlus, out byte[] rest);
            Change(inner, Framing.EmfPlus, context, consistent);
            byte[] comment = Join(records[at].AsSpan(0, 16), inner, rest);
            if (consistent)
            {
                StructureBytes.Put(comment, 4, 4, (uint)comment.Length, bigEndian: false);
                StructureBytes.Put(comment, 8, 4, (uint)(comment.Length - 12), bigEndian: false);
            }

            records[at] = comment;
        }
        else
        {
            Change(records, Framing.Emf, context, consistent);
        }

        byte[] output = Join([], records, tail);
        if (consistent && output.Length >= 56 && StructureBytes.U32(output, 0, bigEndian: false) == 1)
        {
            StructureBytes.Put(output, 48, 4, (uint)output.Length, bigEndian: false);
            StructureBytes.Put(output, 52, 4, (uint)records.Count, bigEndian: false);
        }

        return output;
    }

    private static byte[]? MutateWmf(byte[] data, MutationContext context, bool consistent)
    {
        int header = StructureBytes.U32(data, 0, bigEndian: false) == 0x9AC6CDD7 ? 22 : 0;
        if (data.Length < header + 24)
        {
            return null;
        }

        List<byte[]> records = Split(data, header + 18, Framing.Wmf, out byte[] tail);
        if (records.Count == 0)
        {
            return null;
        }

        Change(records, Framing.Wmf, context, consistent);
        byte[] output = Join(data.AsSpan(0, header + 18), records, tail);
        if (context.Random.OneIn(8))
        {
            // A field of one of the headers: the bounds and the units of the placeable header, or the counts of the header.
            int at = context.Random.Next((header + 18) / 2) * 2;
            StructureBytes.Put(output, at, 2, StructureBytes.Boundary(context.Random, 16), bigEndian: false);
        }
        else if (consistent)
        {
            StructureBytes.Put(output, header + 6, 4, (uint)((output.Length - header) / 2), bigEndian: false);
        }

        return output;
    }

    private static bool IsEmfPlusComment(byte[] record)
    {
        return record.Length >= 24 && StructureBytes.U32(record, 0, bigEndian: false) == 70 && StructureBytes.U32(record, 12, bigEndian: false) == EmfPlusSignature;
    }

    private static List<byte[]> Split(byte[] data, int start, Framing framing, out byte[] tail)
    {
        List<byte[]> records = [];
        int at = start;
        while (records.Count < MaxRecords && data.Length - at >= (framing == Framing.Wmf ? 6 : 8))
        {
            long size = framing == Framing.Wmf
                ? StructureBytes.U32(data, at, bigEndian: false) * 2L
                : StructureBytes.U32(data, at + 4, bigEndian: false);
            if (size < (framing == Framing.Wmf ? 6 : 8) || size > data.Length - at)
            {
                break;
            }

            records.Add(data.AsSpan(at, (int)size).ToArray());
            at += (int)size;
        }

        tail = data[at..];
        return records;
    }

    private static byte[] Join(ReadOnlySpan<byte> head, List<byte[]> records, byte[] tail)
    {
        byte[] output = new byte[head.Length + records.Sum(static record => record.Length) + tail.Length];
        head.CopyTo(output);
        int at = head.Length;
        foreach (byte[] record in records)
        {
            record.CopyTo(output, at);
            at += record.Length;
        }

        tail.CopyTo(output, at);
        return output;
    }

    private static void Change(List<byte[]> records, Framing framing, MutationContext context, bool consistent)
    {
        FuzzRandom random = context.Random;
        int count = 1 + random.Next(random.OneIn(4) ? 4 : 2);
        for (int step = 0; step < count && records.Count > 0; step++)
        {
            int i = random.Next(records.Count);
            byte[] record = records[i];
            int body = framing switch { Framing.Emf => 8, Framing.EmfPlus => 12, _ => 6 };
            switch (random.Next(8))
            {
                case 0 when records.Count > 1:
                    records.RemoveAt(i);
                    break;
                case 1:
                    int times = 1 + random.Next(random.OneIn(8) ? 512 : 3);
                    int length = records.Sum(static r => r.Length);
                    for (int k = 0; k < times && length + record.Length <= context.MaxLength && records.Count < MaxRecords; k++)
                    {
                        records.Insert(i, record.ToArray());
                        length += record.Length;
                    }

                    break;
                case 2:
                    int j = random.Next(records.Count);
                    (records[i], records[j]) = (records[j], records[i]);
                    break;
                case 3:
                    records.Insert(i, NewRecord(framing, random));
                    break;
                case 4:
                    // The type, or in EMF+ also the flags.
                    if (framing == Framing.Wmf)
                    {
                        StructureBytes.Put(record, 4, 2, StructureBytes.Pick(random, s_wmfTypes), bigEndian: false);
                    }
                    else if (framing == Framing.Emf)
                    {
                        StructureBytes.Put(record, 0, 4, (uint)(1 + random.Next(122)), bigEndian: false);
                    }
                    else if (random.OneIn(2))
                    {
                        StructureBytes.Put(record, 0, 2, (uint)(0x4001 + random.Next(0x3A)), bigEndian: false);
                    }
                    else
                    {
                        StructureBytes.Put(record, 2, 2, StructureBytes.Boundary(random, 16, [0x0300, 0x0500, 0x8000, 0x0501]), bigEndian: false);
                    }

                    break;
                case 5 when record.Length > body:
                    // A value of the body.
                    int width = random.OneIn(3) || record.Length - body < 4 ? 2 : 4;
                    if (record.Length - body >= width)
                    {
                        int at = body + (random.Next(((record.Length - body - width) / 2) + 1) * 2);
                        StructureBytes.Put(record, at, width, StructureBytes.Boundary(random, width * 8, [(uint)record.Length]), bigEndian: false);
                    }

                    break;
                case 6:
                    // A shorter or longer body, with a size that says so or not.
                    int add = ((random.Next(13) - 6) * 4) is int n && record.Length + n >= body ? n : 4;
                    Array.Resize(ref record, record.Length + add);
                    if (consistent)
                    {
                        PutSize(record, framing, record.Length);
                    }

                    records[i] = record;
                    break;
                default:
                    PutSize(record, framing, (int)StructureBytes.Boundary(random, 16, [(uint)record.Length + 4, (uint)Math.Max(0, record.Length - 4)]));
                    break;
            }
        }
    }

    private static void PutSize(byte[] record, Framing framing, int bytes)
    {
        if (framing == Framing.Wmf)
        {
            if (record.Length >= 4)
            {
                StructureBytes.Put(record, 0, 4, (uint)(bytes / 2), bigEndian: false);
            }
        }
        else if (record.Length >= 8)
        {
            StructureBytes.Put(record, 4, 4, (uint)bytes, bigEndian: false);
            if (framing == Framing.EmfPlus && record.Length >= 12)
            {
                StructureBytes.Put(record, 8, 4, (uint)Math.Max(0, bytes - 12), bigEndian: false);
            }
        }
    }

    private static byte[] NewRecord(Framing framing, FuzzRandom random)
    {
        int values = random.Next(9);
        byte[] record = new byte[(framing == Framing.EmfPlus ? 12 : framing == Framing.Emf ? 8 : 6) + (values * 4)];
        random.NextBytes(record);
        for (int at = record.Length - (values * 4); at < record.Length; at += 4)
        {
            if (!random.OneIn(3))
            {
                StructureBytes.Put(record, at, 4, (uint)random.Next(200), bigEndian: false);
            }
        }

        switch (framing)
        {
            case Framing.Emf:
                StructureBytes.Put(record, 0, 4, (uint)(1 + random.Next(122)), bigEndian: false);
                break;
            case Framing.EmfPlus:
                StructureBytes.Put(record, 0, 2, (uint)(0x4001 + random.Next(0x3A)), bigEndian: false);
                break;
            default:
                StructureBytes.Put(record, 4, 2, StructureBytes.Pick(random, s_wmfTypes), bigEndian: false);
                break;
        }

        PutSize(record, framing, record.Length);
        return record;
    }
}
