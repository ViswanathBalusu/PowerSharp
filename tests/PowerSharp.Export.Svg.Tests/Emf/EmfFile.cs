// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>A record of a metafile: its type, its flags (EMF+ only) and its data after the header of the record.</summary>
internal sealed record EmfFileRecord(uint Type, ushort Flags, byte[] Data)
{
    public uint U32(int at)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(Data.AsSpan(at));
    }

    public int I32(int at)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(Data.AsSpan(at));
    }

    public float F32(int at)
    {
        return BinaryPrimitives.ReadSingleLittleEndian(Data.AsSpan(at));
    }
}

/// <summary>The records of a metafile, read only by their sizes and apart from the reader of the library; it asserts the framing that every file must have.</summary>
internal sealed class EmfFile
{
    public const uint Comment = 70;

    public EmfFile(byte[] file)
    {
        Bytes = file;
        for (int at = 0; at < file.Length;)
        {
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
            int size = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at + 4));
            Assert.IsTrue(size >= 8 && size % 4 == 0 && at + size <= file.Length, $"Record {Records.Count} of type {type} has {size} bytes at {at}.");
            var record = new EmfFileRecord(type, 0, file[(at + 8)..(at + size)]);
            Records.Add(record);
            Order.Add(type);
            if (type == Comment)
            {
                ReadPlus(record);
            }

            at += size;
        }

        Assert.AreEqual(1u, Records[0].Type);
        Assert.AreEqual(14u, Records[^1].Type);
        Assert.AreEqual((uint)file.Length, Records[0].U32(40), "nBytes");
        Assert.AreEqual((uint)Records.Count, Records[0].U32(44), "nRecords");
        CheckHandles();
    }

    public static void AreEqual<T>(T[] expected, IEnumerable<T> actual)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    public static void AreEqual(uint[] expected, IEnumerable<uint> actual)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    public byte[] Bytes { get; }

    public List<EmfFileRecord> Records { get; } = [];

    public List<EmfFileRecord> Plus { get; } = [];

    /// <summary>The types of the records of both sets in the order of the file; those of EMF+ are above 0x4000.</summary>
    public List<uint> Order { get; } = [];

    public IEnumerable<EmfFileRecord> OfType(uint type)
    {
        return (type > 0x4000 ? Plus : Records).Where(r => r.Type == type);
    }

    public int Count(uint type)
    {
        return OfType(type).Count();
    }

    private void ReadPlus(EmfFileRecord comment)
    {
        uint size = comment.U32(0);
        Assert.AreEqual(0x2B464D45u, comment.U32(4));
        byte[] data = comment.Data;
        int end = 4 + (int)size;
        Assert.IsLessThanOrEqualTo(data.Length, end);
        for (int at = 8; at < end;)
        {
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at));
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 2));
            int length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4));
            int content = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 8));
            Assert.IsTrue(length >= 12 && length % 4 == 0 && at + length <= end && content == length - 12, $"EMF+ record {type:X4} has {length} bytes.");
            Plus.Add(new EmfFileRecord(type, flags, data[(at + 12)..(at + length)]));
            Order.Add(type);
            at += length;
        }
    }

    // Every object is made under a free handle below the declared number, is not deleted while it is selected, and is gone at the end.
    private void CheckHandles()
    {
        int handles = BinaryPrimitives.ReadUInt16LittleEndian(Records[0].Data.AsSpan(48));
        var live = new HashSet<uint>();
        uint highest = 0;
        int depth = 0;
        foreach (EmfFileRecord record in Records)
        {
            switch (record.Type)
            {
                case 39 or 82 or 95:
                    Assert.IsTrue(live.Add(record.U32(0)) && record.U32(0) > 0, "A handle is used twice.");
                    highest = Math.Max(highest, record.U32(0));
                    break;
                case 37 when record.U32(0) < 0x80000000:
                    Assert.Contains(record.U32(0), live);
                    break;
                case 40:
                    Assert.IsTrue(live.Remove(record.U32(0)), "An object is deleted twice.");
                    break;
                case 33:
                    depth++;
                    break;
                case 34:
                    Assert.AreEqual(-1, record.I32(0));
                    Assert.IsGreaterThanOrEqualTo(0, --depth);
                    break;
                default:
                    break;
            }
        }

        Assert.IsEmpty(live);
        Assert.AreEqual(0, depth);
        Assert.AreEqual(highest + 1, (uint)handles, "nHandles");
    }
}
