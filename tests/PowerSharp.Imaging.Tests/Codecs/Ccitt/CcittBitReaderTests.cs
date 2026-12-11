// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>
/// Tests of the bit reader of the CCITT codec (T14.21.01, FR-IMG-345, TR-IMG-025): both fill orders, peeking over byte and window
/// boundaries, alignment, and the bounds at the end of the data.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-345")]
public sealed class CcittBitReaderTests
{
    [TestMethod]
    public void MostSignificantBitFirst_ReadsTheBitsOfAByteFromTheTop()
    {
        CcittBitReader reader = new([0xB4]); // 1011 0100

        Assert.IsTrue(reader.TryRead(1, out uint first));
        Assert.AreEqual(1u, first);
        Assert.IsTrue(reader.TryRead(3, out uint next));
        Assert.AreEqual(0b011u, next);
        Assert.IsTrue(reader.TryRead(4, out uint last));
        Assert.AreEqual(0b0100u, last);
        Assert.IsTrue(reader.IsAtEnd);
    }

    [TestMethod]
    public void LeastSignificantBitFirst_ReadsTheBitsOfAByteFromTheBottom()
    {
        CcittBitReader reader = new([0xB4], leastSignificantBitFirst: true); // 1011 0100 read as 0,0,1,0,1,1,0,1

        Assert.IsTrue(reader.LeastSignificantBitFirst);
        Assert.AreEqual(0b00101101u, reader.Peek(8));
        Assert.IsTrue(reader.TryRead(2, out uint first));
        Assert.AreEqual(0b00u, first);
        Assert.IsTrue(reader.TryRead(6, out uint rest));
        Assert.AreEqual(0b101101u, rest);
    }

    [TestMethod]
    public void BothFillOrders_ReadAPackedBitStringBackUnchanged()
    {
        const string Bits = "0011010100001101110101111000000000001";
        foreach (bool lsb in new[] { false, true })
        {
            CcittBitReader reader = new(CcittTestBits.Pack(Bits, lsb), lsb);
            System.Text.StringBuilder read = new();
            for (int i = 0; i < Bits.Length; i++)
            {
                Assert.IsTrue(reader.TryRead(1, out uint bit));
                read.Append(bit == 1 ? '1' : '0');
            }

            Assert.AreEqual(Bits, read.ToString(), lsb ? "least significant bit first" : "most significant bit first");
        }
    }

    [TestMethod]
    public void Peek_AtEveryOffsetAndWidth_MatchesABitByBitReference()
    {
        // A seeded generator keeps the data, and so the test, identical on every run.
        Random random = new(14210101);
        byte[] data = new byte[24];
        random.NextBytes(data);
        foreach (bool lsb in new[] { false, true })
        {
            string bits = CcittTestBits.Unpack(data, lsb);
            CcittBitReader reader = new(data, lsb);
            for (int position = 0; position <= bits.Length; position++)
            {
                Assert.IsTrue(reader.TrySeek(position));
                for (int count = 0; count <= 32; count++)
                {
                    uint expected = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int at = position + i;
                        expected = (expected << 1) | (at < bits.Length && bits[at] == '1' ? 1u : 0u);
                    }

                    Assert.AreEqual(expected, reader.Peek(count), $"lsb={lsb} position={position} count={count}");
                }

                Assert.AreEqual(position, reader.Position, "Peek moves nothing.");
            }
        }
    }

    [TestMethod]
    public void Peek_ZeroBits_IsZero_AndThirtyTwoBitsAreAllowed()
    {
        CcittBitReader reader = new([0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);

        Assert.AreEqual(0u, reader.Peek(0));
        Assert.AreEqual(uint.MaxValue, reader.Peek(32));
        Assert.IsTrue(reader.TrySkip(7));
        Assert.AreEqual(uint.MaxValue, reader.Peek(32));
    }

    [TestMethod]
    public void Peek_PastTheEnd_ReadsZeroBits()
    {
        CcittBitReader reader = new([0xFF]);
        Assert.IsTrue(reader.TrySkip(6));

        Assert.AreEqual(0b1100_0000u, reader.Peek(8));
        Assert.AreEqual(2L, reader.BitsRemaining);
        Assert.AreEqual(0u, new CcittBitReader([]).Peek(32));
    }

    [TestMethod]
    public void TryRead_WithTooFewBitsLeft_FailsAndStaysPut()
    {
        CcittBitReader reader = new([0xAA, 0x55]);
        Assert.IsTrue(reader.TrySkip(10));

        Assert.IsFalse(reader.TryRead(7, out uint value));
        Assert.AreEqual(0u, value);
        Assert.AreEqual(10L, reader.Position);
        Assert.IsTrue(reader.TryRead(6, out value));
        Assert.AreEqual(0b010101u, value);
        Assert.IsTrue(reader.IsAtEnd);
        Assert.IsFalse(reader.TryRead(1, out _));
        Assert.IsTrue(reader.TryRead(0, out value), "Zero bits can always be read.");
    }

    [TestMethod]
    public void TrySkip_And_TrySeek_RefuseWhatLiesOutsideTheData()
    {
        CcittBitReader reader = new([1, 2, 3]);

        Assert.IsFalse(reader.TrySkip(25));
        Assert.AreEqual(0L, reader.Position);
        Assert.IsTrue(reader.TrySkip(24));
        Assert.IsTrue(reader.IsAtEnd);
        Assert.IsFalse(reader.TrySeek(25));
        Assert.IsFalse(reader.TrySeek(-1));
        Assert.AreEqual(24L, reader.Position);
        Assert.IsTrue(reader.TrySeek(5));
        Assert.AreEqual(19L, reader.BitsRemaining);
        Assert.AreEqual(24L, reader.BitLength);
    }

    [TestMethod]
    public void AlignToByte_MovesToTheNextBoundaryAndNeverPastTheEnd()
    {
        CcittBitReader reader = new([1, 2, 3]);

        Assert.IsTrue(reader.IsByteAligned);
        Assert.AreEqual(0, reader.AlignToByte());
        Assert.IsTrue(reader.TrySkip(1));
        Assert.IsFalse(reader.IsByteAligned);
        Assert.AreEqual(7, reader.AlignToByte());
        Assert.AreEqual(8L, reader.Position);
        Assert.IsTrue(reader.TrySkip(15));
        Assert.AreEqual(1, reader.AlignToByte());
        Assert.AreEqual(24L, reader.Position);
        Assert.IsTrue(reader.IsAtEnd);
        Assert.IsTrue(reader.IsByteAligned);
        Assert.AreEqual(0, reader.AlignToByte());
    }

    [TestMethod]
    public void SkipZeroBits_StopsOnTheFirstOneBit_AcrossChunksAndBytes()
    {
        foreach (bool lsb in new[] { false, true })
        {
            foreach (int zeros in new[] { 0, 1, 7, 8, 11, 31, 32, 33, 64, 95, 100 })
            {
                CcittBitReader reader = new(CcittTestBits.Pack(new string('0', zeros) + "1" + "0101", lsb), lsb);

                Assert.AreEqual(zeros, reader.SkipZeroBits(), $"lsb={lsb} zeros={zeros}");
                Assert.AreEqual(zeros, reader.Position);
                Assert.IsTrue(reader.TryRead(1, out uint one));
                Assert.AreEqual(1u, one);
            }
        }
    }

    [TestMethod]
    public void SkipZeroBits_OnlyZeros_StopsAtTheEnd_AndOnEmptyData()
    {
        CcittBitReader zeros = new(new byte[5]);
        Assert.AreEqual(40L, zeros.SkipZeroBits());
        Assert.IsTrue(zeros.IsAtEnd);

        CcittBitReader empty = new([]);
        Assert.AreEqual(0L, empty.SkipZeroBits());
        Assert.IsTrue(empty.IsAtEnd);
        Assert.IsTrue(empty.IsByteAligned);
        Assert.AreEqual(0L, empty.BitsRemaining);
    }

    [TestMethod]
    public void EmptyData_ReadsNothing()
    {
        CcittBitReader reader = new([], leastSignificantBitFirst: true);

        Assert.IsTrue(reader.IsAtEnd);
        Assert.IsFalse(reader.TryRead(1, out _));
        Assert.IsFalse(reader.TrySkip(1));
        Assert.IsTrue(reader.TrySeek(0));
        Assert.AreEqual(0u, reader.Peek(32));
    }

    [TestMethod]
    public void InvalidArguments_RaiseArgumentOutOfRange()
    {
        byte[] data = [1, 2, 3, 4, 5];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CcittBitReader(data).Peek(33));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CcittBitReader(data).Peek(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CcittBitReader(data).TryRead(33, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CcittBitReader(data).TrySkip(-1));
    }

    [TestMethod]
    public void Reading_IsDeterministic()
    {
        byte[] data = new byte[64];
        new Random(14210102).NextBytes(data);

        static List<uint> ReadAll(byte[] bytes, bool lsb)
        {
            CcittBitReader reader = new(bytes, lsb);
            List<uint> values = [];
            int width = 1;
            while (reader.TryRead(width, out uint value))
            {
                values.Add(value);
                width = (width % 13) + 1;
            }

            return values;
        }

        CollectionAssert.AreEqual(ReadAll(data, false), ReadAll(data, false));
        CollectionAssert.AreEqual(ReadAll(data, true), ReadAll(data, true));
    }
}
