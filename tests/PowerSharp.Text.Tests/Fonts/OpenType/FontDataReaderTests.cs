// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>The bounds-checked reader of font data (T12.01.01, FR-LYT-001, FR-LYT-430, chapter 12 section 6.1.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontDataReaderTests
{
    private static readonly byte[] s_sample = [0x00, 0x01, 0x00, 0x00, 0xFF, 0xFE, 0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC, 0xDE, 0xF0, 0x11, 0x22];

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Reads_AreBigEndianAndAdvance()
    {
        var reader = new FontDataReader(s_sample);

        Assert.AreEqual(0x00010000u, reader.ReadUInt32());
        Assert.AreEqual(4, reader.Position);
        Assert.AreEqual(-2, reader.ReadInt16());
        Assert.AreEqual((ushort)0x1234, reader.ReadUInt16());
        Assert.AreEqual(0x56789Au, reader.ReadUInt24());
        Assert.AreEqual((byte)0xBC, reader.ReadByte());
        Assert.AreEqual((sbyte)-34, reader.ReadSByte());
        Assert.AreEqual(3, reader.Remaining);
        Assert.AreEqual((ushort)0xF011, reader.PeekUInt16());
        Assert.AreEqual((ushort)0xF011, reader.ReadUInt16());
        Assert.AreEqual(1, reader.Remaining);
        Assert.IsFalse(reader.IsFaulted);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void ReadInt32_Int64_AndTag_ReadWholeWords()
    {
        byte[] data = [0xFF, 0xFF, 0xFF, 0xFE, 0x80, 0, 0, 0, 0, 0, 0, 1, 0x4F, 0x54, 0x54, 0x4F];
        var reader = new FontDataReader(data);

        Assert.AreEqual(-2, reader.ReadInt32());
        Assert.AreEqual(long.MinValue + 1, reader.ReadInt64());
        Assert.AreEqual(SfntTag.Make('O', 'T', 'T', 'O'), reader.ReadTag());
        Assert.IsTrue(reader.IsAtEnd);
        Assert.IsFalse(reader.IsFaulted);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void ReadingPastTheEnd_ReturnsZeroConsumesNothingAndFaultsForever()
    {
        var reader = new FontDataReader(new byte[] { 1, 2, 3 });

        Assert.AreEqual(0u, reader.ReadUInt32());
        Assert.IsTrue(reader.IsFaulted);
        Assert.AreEqual(0, reader.Position, "A failed read consumes nothing.");

        // Once faulted, even a read that would fit returns 0.
        Assert.AreEqual((byte)0, reader.ReadByte());
        Assert.AreEqual((ushort)0, reader.ReadUInt16());
        Assert.IsTrue(reader.ReadBytes(1).IsEmpty);
        Assert.IsFalse(reader.Seek(0));
        Assert.IsFalse(reader.CanRead(0));
        Assert.IsTrue(reader.IsFaulted);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void EveryReadWidth_FaultsOneByteTooFar()
    {
        Assert.IsTrue(Faults(static (ref FontDataReader reader) => reader.ReadUInt16(), 1));
        Assert.IsTrue(Faults(static (ref FontDataReader reader) => reader.ReadUInt24(), 2));
        Assert.IsTrue(Faults(static (ref FontDataReader reader) => reader.ReadUInt32(), 3));
        Assert.IsTrue(Faults(static (ref FontDataReader reader) => reader.ReadInt64(), 7));
        Assert.IsTrue(Faults(static (ref FontDataReader reader) => reader.ReadByte(), 0));
        Assert.IsTrue(Faults(static (ref FontDataReader reader) => reader.PeekUInt16(), 1));
        Assert.IsFalse(Faults(static (ref FontDataReader reader) => reader.ReadUInt32(), 4));
        Assert.IsFalse(Faults(static (ref FontDataReader reader) => reader.ReadInt64(), 8));
    }

    private delegate object ReadAction(ref FontDataReader reader);

    private static bool Faults(ReadAction read, int length)
    {
        var reader = new FontDataReader(new byte[length]);
        read(ref reader);
        return reader.IsFaulted;
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Seek_AllowsTheEndAndRejectsEverythingOutside()
    {
        var reader = new FontDataReader(s_sample);
        Assert.IsTrue(reader.Seek(s_sample.Length));
        Assert.IsTrue(reader.IsAtEnd);
        Assert.IsFalse(reader.IsFaulted);
        Assert.IsTrue(reader.Seek(2));
        Assert.AreEqual(2, reader.Position);

        Assert.IsFalse(reader.Seek(s_sample.Length + 1L));
        Assert.IsTrue(reader.IsFaulted);

        foreach (long position in new[] { -1L, long.MinValue, long.MaxValue, (long)int.MaxValue + 1, uint.MaxValue })
        {
            var fresh = new FontDataReader(s_sample);
            Assert.IsFalse(fresh.Seek(position), position.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.IsTrue(fresh.IsFaulted);
            Assert.AreEqual(0, fresh.Position);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Skip_RejectsNegativeAndTooLargeCounts()
    {
        var reader = new FontDataReader(s_sample);
        Assert.IsTrue(reader.Skip(0));
        Assert.IsTrue(reader.Skip(16));
        Assert.IsFalse(reader.IsFaulted);
        Assert.IsFalse(reader.Skip(1));
        Assert.IsTrue(reader.IsFaulted);

        foreach (long count in new[] { -1L, long.MinValue, long.MaxValue, uint.MaxValue, 17L })
        {
            var fresh = new FontDataReader(s_sample);
            Assert.IsFalse(fresh.Skip(count));
            Assert.IsTrue(fresh.IsFaulted);
            Assert.AreEqual(0, fresh.Position);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void ReadBytes_ReturnsTheSpanWithoutCopyAndRejectsBadCounts()
    {
        var reader = new FontDataReader(s_sample);
        ReadOnlySpan<byte> first = reader.ReadBytes(4);
        Assert.IsTrue(first.SequenceEqual(s_sample.AsSpan(0, 4)));
        Assert.IsTrue(reader.ReadBytes(0).IsEmpty);
        Assert.IsFalse(reader.IsFaulted);
        Assert.AreEqual(12, reader.Remaining);

        Assert.IsTrue(reader.ReadBytes(13).IsEmpty);
        Assert.IsTrue(reader.IsFaulted);

        var negative = new FontDataReader(s_sample);
        Assert.IsTrue(negative.ReadBytes(-1).IsEmpty);
        Assert.IsTrue(negative.IsFaulted);
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void CheckCount_NeverTrustsACountAndDoesNotOverflow()
    {
        var reader = new FontDataReader(s_sample);
        Assert.IsTrue(reader.CheckCount(8, 2), "8 pairs of bytes fit in 16 bytes.");
        Assert.IsTrue(reader.CheckCount(0, 1000));
        Assert.IsTrue(reader.CheckCount(5, 0), "Zero-sized elements always fit.");
        Assert.IsFalse(reader.IsFaulted);
        Assert.AreEqual(0, reader.Position, "CheckCount consumes nothing.");

        Assert.IsFalse(reader.CheckCount(9, 2));
        Assert.IsTrue(reader.IsFaulted);

        // A 32-bit count times a 32-bit size would wrap in int and in uint arithmetic.
        foreach ((long count, int size) in new[] { (0x4000_0000L, 4), (uint.MaxValue, 4), (long.MaxValue, 2), (long.MaxValue, int.MaxValue), (-1L, 4), (1L, -4) })
        {
            var fresh = new FontDataReader(s_sample);
            Assert.IsFalse(fresh.CheckCount(count, size), $"{count} x {size}");
            Assert.IsTrue(fresh.IsFaulted);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void IsRangeValid_UsesNoWrappingArithmetic()
    {
        Assert.IsTrue(FontDataReader.IsRangeValid(10, 0, 10));
        Assert.IsTrue(FontDataReader.IsRangeValid(10, 10, 0));
        Assert.IsTrue(FontDataReader.IsRangeValid(0, 0, 0));
        Assert.IsFalse(FontDataReader.IsRangeValid(10, 10, 1));
        Assert.IsFalse(FontDataReader.IsRangeValid(10, 11, 0));
        Assert.IsFalse(FontDataReader.IsRangeValid(10, -1, 2));
        Assert.IsFalse(FontDataReader.IsRangeValid(10, 2, -1));
        Assert.IsFalse(FontDataReader.IsRangeValid(-1, 0, 0));
        Assert.IsFalse(FontDataReader.IsRangeValid(10, long.MaxValue, long.MaxValue));
        Assert.IsFalse(FontDataReader.IsRangeValid(long.MaxValue, long.MaxValue - 1, 2));
        Assert.IsTrue(FontDataReader.IsRangeValid(long.MaxValue, long.MaxValue - 1, 1));
        Assert.IsFalse(FontDataReader.IsRangeValid(uint.MaxValue, 0xFFFF_FFF0L, 0x20));
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Slice_ReadsASubtableRelativeToItsStartAndFaultsBothReadersWhenOutside()
    {
        var reader = new FontDataReader(s_sample);
        FontDataReader sub = reader.Slice(4, 4);
        Assert.AreEqual(4, sub.Length);
        Assert.AreEqual((ushort)0xFFFE, sub.ReadUInt16());
        Assert.AreEqual((ushort)0x1234, sub.ReadUInt16());
        Assert.IsTrue(sub.IsAtEnd);
        Assert.IsFalse(sub.IsFaulted);
        Assert.IsFalse(reader.IsFaulted);
        Assert.AreEqual(0, reader.Position, "Slicing does not move the parent.");

        FontDataReader tail = reader.SliceFrom(14);
        Assert.AreEqual(2, tail.Length);
        Assert.IsFalse(reader.IsFaulted);

        FontDataReader bad = reader.Slice(10, 7);
        Assert.IsTrue(bad.IsFaulted);
        Assert.AreEqual(0, bad.Length);
        Assert.IsTrue(reader.IsFaulted, "A bad subtable offset invalidates the table that holds it.");
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Slice_RejectsOffsetsThatWrap()
    {
        foreach ((long offset, long length) in new[] { (long.MaxValue, 1L), (uint.MaxValue, 1L), (-1L, 1L), (1L, -1L), (long.MinValue, long.MaxValue) })
        {
            var reader = new FontDataReader(s_sample);
            FontDataReader sub = reader.Slice(offset, length);
            Assert.IsTrue(sub.IsFaulted, $"{offset}+{length}");
            Assert.IsTrue(reader.IsFaulted);
        }

        var from = new FontDataReader(s_sample);
        Assert.IsTrue(from.SliceFrom(17).IsFaulted);
        Assert.IsTrue(new FontDataReader(s_sample).SliceFrom(long.MaxValue).IsFaulted);
        Assert.IsTrue(new FontDataReader(s_sample).SliceFrom(long.MinValue).IsFaulted);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void ReadAt_DoesNotMoveAndChecksTheOffset()
    {
        var reader = new FontDataReader(s_sample);
        reader.Skip(3);
        Assert.AreEqual((ushort)0x1234, reader.ReadUInt16At(6));
        Assert.AreEqual(0xFFFE1234u, reader.ReadUInt32At(4));
        Assert.AreEqual(3, reader.Position);
        Assert.IsFalse(reader.IsFaulted);

        Assert.AreEqual((ushort)0x1122, reader.ReadUInt16At(14));
        Assert.AreEqual(0u, reader.ReadUInt32At(13));
        Assert.IsTrue(reader.IsFaulted);

        foreach (long offset in new[] { -1L, 15L, long.MaxValue, uint.MaxValue })
        {
            var fresh = new FontDataReader(s_sample);
            Assert.AreEqual((ushort)0, fresh.ReadUInt16At(offset));
            Assert.IsTrue(fresh.IsFaulted);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void EmptyData_IsReadableAsEmptyAndFaultsOnTheFirstRead()
    {
        var reader = new FontDataReader(default);
        Assert.IsTrue(reader.IsAtEnd);
        Assert.AreEqual(0, reader.Length);
        Assert.IsFalse(reader.IsFaulted);
        Assert.IsTrue(reader.CanRead(0));
        Assert.AreEqual((byte)0, reader.ReadByte());
        Assert.IsTrue(reader.IsFaulted);
    }
}
