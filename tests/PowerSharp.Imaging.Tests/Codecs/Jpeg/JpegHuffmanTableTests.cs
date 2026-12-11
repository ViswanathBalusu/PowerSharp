// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the Huffman table of a DHT segment (T14.03.01, FR-IMG-250): the canonical codes of ITU-T T.81 annex C, the lookup table and
/// the decoding of longer codes of annex F.2.2.3, and the tables that must be rejected.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-250")]
public sealed class JpegHuffmanTableTests
{
    private static HuffmanTable Create(byte[] counts, byte[] symbols, int maxSymbol = HuffmanTable.MaxAcSymbol)
    {
        Assert.IsTrue(HuffmanTable.TryCreate(counts, symbols, maxSymbol, out HuffmanTable? table, out string? problem), problem);
        Assert.IsNotNull(table);
        return table;
    }

    private static byte[] Counts(params (int Length, int Count)[] entries)
    {
        byte[] counts = new byte[16];
        foreach ((int length, int count) in entries)
        {
            counts[length - 1] = (byte)count;
        }

        return counts;
    }

    // The codes of figure C.2, written out independently of the implementation: the code of the first symbol of a length continues from
    // the last code of the previous length, shifted left once per length step.
    private static List<(int Code, int Length, byte Symbol)> ReferenceCodes(byte[] counts, byte[] symbols)
    {
        List<(int, int, byte)> codes = [];
        int code = 0;
        int index = 0;
        for (int length = 1; length <= 16; length++)
        {
            for (int i = 0; i < counts[length - 1]; i++)
            {
                codes.Add((code, length, symbols[index]));
                code++;
                index++;
            }

            code <<= 1;
        }

        return codes;
    }

    [TestMethod]
    public void TryCreate_AnnexKDcLuminanceTable_HasTheCodesOfTheStandard()
    {
        HuffmanTable table = Create(JpegBytes.DcCounts, JpegBytes.DcSymbols, HuffmanTable.MaxDcSymbol);

        // Annex K.3.1, table K.3: 00, 010, 011, 100, 101, 110, 1110, 11110, 111110, 1111110, 11111110, 111111110.
        (string Bits, int Symbol)[] expected =
        [
            ("00", 0), ("010", 1), ("011", 2), ("100", 3), ("101", 4), ("110", 5),
            ("1110", 6), ("11110", 7), ("111110", 8), ("1111110", 9), ("11111110", 10), ("111111110", 11),
        ];
        foreach ((string bits, int symbol) in expected)
        {
            // Pad with ones and with zeros: the code decides, not the bits after it.
            foreach (char pad in "01")
            {
                string padded = bits.PadRight(16, pad);
                uint window = Convert.ToUInt32(padded, 2);
                Assert.IsTrue(table.TryDecode(window, out int actualSymbol, out int length), padded);
                Assert.AreEqual(symbol, actualSymbol, padded);
                Assert.AreEqual(bits.Length, length, padded);
            }
        }

        Assert.AreEqual(12, table.SymbolCount);
        CollectionAssert.AreEqual(JpegBytes.DcCounts, table.Counts.ToArray());
        CollectionAssert.AreEqual(JpegBytes.DcSymbols, table.Symbols.ToArray());
    }

    [TestMethod]
    public void TryDecode_BitsThatAreNoCodeOfAnIncompleteTable_Fail()
    {
        HuffmanTable table = Create(JpegBytes.DcCounts, JpegBytes.DcSymbols, HuffmanTable.MaxDcSymbol);

        // The twelve codes end at 111111110; 111111111 is not a code (the table is incomplete).
        Assert.IsFalse(table.TryDecode(0xFFFF, out int symbol, out int length));
        Assert.AreEqual(0, symbol);
        Assert.AreEqual(0, length);
    }

    [TestMethod]
    public void TryDecode_OneCodeOfEveryLengthFromOneToSixteen_DecodesTheLongCodesThroughTheSlowPath()
    {
        byte[] counts = Counts([.. Enumerable.Range(1, 16).Select(static length => (length, 1))]);
        byte[] symbols = [.. Enumerable.Range(0, 16).Select(static i => (byte)(200 - i))];
        HuffmanTable table = Create(counts, symbols);

        // Length n has the code of n - 1 ones and a zero: 0, 10, 110, ..., and 16 bits 1111111111111110.
        for (int length = 1; length <= 16; length++)
        {
            uint code = (uint)(((1 << (length - 1)) - 1) << 1);
            foreach (uint tail in new uint[] { 0, (1u << (16 - length)) - 1 })
            {
                uint window = (code << (16 - length)) | tail;
                Assert.IsTrue(table.TryDecode(window, out int symbol, out int actualLength), $"length {length}");
                Assert.AreEqual(200 - (length - 1), symbol, $"length {length}");
                Assert.AreEqual(length, actualLength, $"length {length}");
            }
        }

        Assert.IsFalse(table.TryDecode(0xFFFF, out _, out _), "The code of sixteen ones is unused.");
    }

    [TestMethod]
    public void TryDecode_ShortCodes_AreResolvedByTheFastLookup()
    {
        HuffmanTable table = Create(JpegBytes.AcCounts, JpegBytes.AcSymbols);

        ReadOnlySpan<ushort> lookup = table.FastLookup;

        Assert.AreEqual(1 << HuffmanTable.LookupBits, lookup.Length);
        // Codes 00 and 01 (symbols 0x00 and 0x01), then 100 and 101 (0x02 and 0x11); 11 is no code.
        Assert.AreEqual((2 << 8) | 0x00, lookup[0]);
        Assert.AreEqual((2 << 8) | 0x00, lookup[(1 << (HuffmanTable.LookupBits - 2)) - 1]);
        Assert.AreEqual((2 << 8) | 0x01, lookup[1 << (HuffmanTable.LookupBits - 2)]);
        Assert.AreEqual((3 << 8) | 0x02, lookup[0b100 << (HuffmanTable.LookupBits - 3)]);
        Assert.AreEqual((3 << 8) | 0x11, lookup[0b101 << (HuffmanTable.LookupBits - 3)]);
        Assert.AreEqual((3 << 8) | 0x11, lookup[(0b110 << (HuffmanTable.LookupBits - 3)) - 1]);
        Assert.AreEqual(0, lookup[0b110 << (HuffmanTable.LookupBits - 3)], "11 is not a code.");
        Assert.AreEqual(0, lookup[^1]);
    }

    [TestMethod]
    public void TryDecode_CodeOfAllOneBits_IsAccepted()
    {
        // Two codes of one bit: 0 and 1. Annex C reserves the all-ones code for encoders; libjpeg decodes it, and so do we.
        HuffmanTable table = Create(Counts((1, 2)), [5, 6]);

        Assert.IsTrue(table.TryDecode(0x8000, out int symbol, out int length));
        Assert.AreEqual(6, symbol);
        Assert.AreEqual(1, length);
    }

    [TestMethod]
    public void TryCreate_TableWithoutSymbols_IsAcceptedAndNeverDecodes()
    {
        HuffmanTable table = Create(new byte[16], []);

        Assert.AreEqual(0, table.SymbolCount);
        Assert.IsFalse(table.TryDecode(0, out _, out _));
        Assert.IsFalse(table.TryDecode(0xFFFF, out _, out _));
    }

    [TestMethod]
    public void TryCreate_RepeatedSymbols_AreAccepted()
    {
        HuffmanTable table = Create(Counts((2, 2)), [7, 7]);

        Assert.IsTrue(table.TryDecode(0x4000, out int symbol, out _));
        Assert.AreEqual(7, symbol);
    }

    [TestMethod]
    public void TryCreate_TableOfTwoHundredFiftySixSymbols_IsAccepted()
    {
        byte[] symbols = [.. Enumerable.Range(0, 256).Select(static i => (byte)i)];

        HuffmanTable table = Create(Counts((8, 255), (9, 1)), symbols);

        Assert.AreEqual(256, table.SymbolCount);
        Assert.IsTrue(table.TryDecode(0xFE00, out int last8, out int length8));
        Assert.AreEqual(254, last8);
        Assert.AreEqual(8, length8);
        Assert.IsTrue(table.TryDecode(0xFF00, out int ninth, out int length9));
        Assert.AreEqual(255, ninth);
        Assert.AreEqual(9, length9);
        Assert.IsFalse(table.TryDecode(0xFF80, out _, out _));
    }

    [TestMethod]
    public void TryCreate_NoCopyOfTheCallersArrays_IsKept()
    {
        byte[] counts = [.. JpegBytes.DcCounts];
        byte[] symbols = [.. JpegBytes.DcSymbols];
        HuffmanTable table = Create(counts, symbols, HuffmanTable.MaxDcSymbol);

        counts[1] = 9;
        symbols[0] = 99;

        Assert.AreEqual(1, table.Counts[1]);
        Assert.AreEqual(0, table.Symbols[0]);
        Assert.IsTrue(table.TryDecode(0x0000, out int symbol, out _));
        Assert.AreEqual(0, symbol);
    }

    [TestMethod]
    [DataRow(new[] { 3 }, "three codes of one bit")]
    [DataRow(new[] { 1, 3 }, "three codes of two bits after one of one bit")]
    [DataRow(new[] { 0, 5 }, "five codes of two bits")]
    [DataRow(new[] { 2, 1 }, "a code of two bits after both codes of one bit")]
    [DataRow(new[] { 0, 0, 9 }, "nine codes of three bits")]
    [DataRow(new[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 3 }, "three codes of sixteen bits in a full tree")]
    public void TryCreate_OverFullTable_IsRejected(int[] countsOfShortLengths, string why)
    {
        byte[] counts = new byte[16];
        for (int i = 0; i < countsOfShortLengths.Length; i++)
        {
            counts[i] = (byte)countsOfShortLengths[i];
        }

        byte[] symbols = [.. Enumerable.Range(0, counts.Sum(static c => (int)c)).Select(static i => (byte)i)];

        Assert.IsFalse(HuffmanTable.TryCreate(counts, symbols, 255, out HuffmanTable? table, out string? problem), why);
        Assert.IsNull(table, why);
        Assert.Contains("over-full", problem!, why);
    }

    [TestMethod]
    public void TryCreate_SymbolCountThatDoesNotMatchTheCounts_IsRejected()
    {
        Assert.IsFalse(HuffmanTable.TryCreate(Counts((2, 2)), [1, 2, 3], 255, out _, out string? tooMany));
        Assert.IsFalse(HuffmanTable.TryCreate(Counts((2, 2)), [1], 255, out _, out string? tooFew));
        Assert.Contains("do not match", tooMany!);
        Assert.Contains("do not match", tooFew!);
    }

    [TestMethod]
    public void TryCreate_MoreThan256Symbols_IsRejected()
    {
        Assert.IsFalse(HuffmanTable.TryCreate(Counts((8, 129), (9, 128)), new byte[257], 255, out _, out string? problem));
        Assert.Contains("256", problem!);
    }

    [TestMethod]
    public void TryCreate_CountsOfTheWrongLength_AreRejected()
    {
        Assert.IsFalse(HuffmanTable.TryCreate(new byte[15], [], 255, out _, out _));
        Assert.IsFalse(HuffmanTable.TryCreate(new byte[17], [], 255, out _, out _));
    }

    [TestMethod]
    public void TryCreate_SymbolAboveTheLargestOfItsKind_IsRejected()
    {
        Assert.IsFalse(HuffmanTable.TryCreate(Counts((2, 1)), [17], HuffmanTable.MaxDcSymbol, out _, out _));
        Assert.IsTrue(HuffmanTable.TryCreate(Counts((2, 1)), [16], HuffmanTable.MaxDcSymbol, out _, out _));
        Assert.IsTrue(HuffmanTable.TryCreate(Counts((2, 1)), [255], HuffmanTable.MaxAcSymbol, out _, out _));
    }

    [TestMethod]
    public void TryDecode_RandomValidTables_MatchTheCodesOfFigureC2()
    {
        var random = new Random(8_17_2026);
        for (int round = 0; round < 300; round++)
        {
            // A random table that fits: at each length take some of the codes that are still free.
            byte[] counts = new byte[16];
            long free = 2;
            int total = 0;
            for (int length = 1; length <= 16; length++)
            {
                int most = (int)Math.Min(Math.Min(free, 255), 256 - total);
                int count = random.Next(3) == 0 ? 0 : random.Next(0, Math.Min(most, 1 + random.Next(40)) + 1);
                counts[length - 1] = (byte)count;
                total += count;
                free = (free - count) * 2;
            }

            byte[] symbols = new byte[total];
            random.NextBytes(symbols);
            HuffmanTable table = Create(counts, symbols);
            List<(int Code, int Length, byte Symbol)> codes = ReferenceCodes(counts, symbols);

            foreach ((int code, int length, byte symbol) in codes)
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    uint tail = attempt == 0 ? 0 : attempt == 1 ? (1u << (16 - length)) - 1 : (uint)random.Next(1 << (16 - length));
                    uint window = ((uint)code << (16 - length)) | tail;
                    Assert.IsTrue(table.TryDecode(window, out int actualSymbol, out int actualLength), $"round {round} code {code}/{length}");
                    Assert.AreEqual(symbol, actualSymbol, $"round {round} code {code}/{length}");
                    Assert.AreEqual(length, actualLength, $"round {round} code {code}/{length}");
                }
            }

            // Every window that no code starts is refused, and every other one is decoded to the code that is its prefix.
            for (int probe = 0; probe < 200; probe++)
            {
                uint window = (uint)random.Next(1 << 16);
                var prefix = codes.Where(c => (window >> (16 - c.Length)) == (uint)c.Code).ToList();
                bool decoded = table.TryDecode(window, out int actualSymbol, out int actualLength);
                Assert.AreEqual(prefix.Count == 1, decoded, $"round {round} window {window:X4}");
                if (decoded)
                {
                    Assert.AreEqual(prefix[0].Symbol, (byte)actualSymbol, $"round {round} window {window:X4}");
                    Assert.AreEqual(prefix[0].Length, actualLength, $"round {round} window {window:X4}");
                }
            }
        }
    }
}
