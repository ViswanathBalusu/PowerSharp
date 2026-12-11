// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>
/// Tests of the two-dimensional CCITT decoder (T14.21.03, FR-IMG-345, FR-IMG-347, TR-IMG-025): Group 3 mixed rows (K above 0, EOL and tag
/// bit) and Group 4 (K below 0, imaginary white reference line, EOFB) in every layout and both fill orders, against golden bitmaps, with
/// hand-derived literal streams, the nine modes, long runs, damaged rows, the uncompressed-mode extension and truncation at every bit. The
/// streams are made by the test encoder from the T.4 and T.6 tables, not by the codec.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-345")]
[Requirement("FR-IMG-347")]
[Requirement("TR-IMG-025")]
public sealed class TwoDimensionalTests
{
    private const byte Sentinel = 0xAA;

    private const string Eofb = CcittTestEncoder.Eol + CcittTestEncoder.Eol;

    private static readonly string s_rtc = string.Concat(Enumerable.Repeat(CcittTestEncoder.Eol + "1", 6));

    private static readonly IReadOnlyList<Case> s_cases =
    [
        new("g4-eofb", new(Group4: true, Rtc: 2), new CcittDecoderOptions(K: -1), CcittEndReason.EndOfBlock),
        new("g4-no-eofb", new(Group4: true), new CcittDecoderOptions(K: -1), CcittEndReason.EndOfData),
        new("g4-aligned", new(Group4: true, AlignRows: true), new CcittDecoderOptions(K: -1, EncodedByteAlign: true), CcittEndReason.EndOfData),
        new("g4-aligned-eofb", new(Group4: true, AlignRows: true, Rtc: 2), new CcittDecoderOptions(K: -1, EncodedByteAlign: true), CcittEndReason.EndOfBlock),
        new("g4-end-of-line-flag-ignored", new(Group4: true, Rtc: 2), new CcittDecoderOptions(K: -1, EndOfLine: true), CcittEndReason.EndOfBlock),
        new("g3-k2-eol-rtc", new(Eol: true, Rtc: 6, K: 2), new CcittDecoderOptions(K: 2), CcittEndReason.EndOfBlock),
        new("g3-k4-eol-required", new(Eol: true, Rtc: 6, K: 4), new CcittDecoderOptions(K: 4, EndOfLine: true), CcittEndReason.EndOfBlock),
        new("g3-k4-eol-no-rtc", new(Eol: true, K: 4), new CcittDecoderOptions(K: 4, EndOfLine: true), CcittEndReason.EndOfData),
        new("g3-k3-fill", new(Eol: true, FillBeforeEol: 5, Rtc: 6, K: 3), new CcittDecoderOptions(K: 3, EndOfLine: true), CcittEndReason.EndOfBlock),
        new("g3-k2-tiff-aligned", new(Eol: true, AlignEol: true, Rtc: 6, K: 2), new CcittDecoderOptions(K: 2, EncodedByteAlign: true, EndOfLine: true), CcittEndReason.EndOfBlock),
        new("g3-k4-pad-after", new(Eol: true, PadAfterEol: true, Rtc: 6, K: 4), new CcittDecoderOptions(K: 4, EncodedByteAlign: true, EndOfLine: true), CcittEndReason.EndOfBlock),
        new("g3-k2-no-eol", new(K: 2), new CcittDecoderOptions(K: 2), CcittEndReason.EndOfData),
        new("g3-k4-no-eol-aligned", new(AlignRows: true, K: 4), new CcittDecoderOptions(K: 4, EncodedByteAlign: true), CcittEndReason.EndOfData),
    ];

    private static readonly List<Fixture> s_fixtures = BuildFixtures();

    private sealed record Case(string Name, CcittTestEncoder.Layout Layout, CcittDecoderOptions Options, CcittEndReason EndReason);

    private sealed record Fixture(string Name, int Columns, IReadOnlyList<string> Rows);

    private sealed record Decoded(
        List<string> Rows,
        List<CcittRowStatus> Statuses,
        List<CcittDamage> Damages,
        List<long> DamagePositions,
        CcittEndReason EndReason,
        long Position,
        int RowsRead);

    // Expands "w10b5w85" into ten white, five black and 85 white pixels.
    private static string P(string spec)
    {
        StringBuilder pixels = new();
        int index = 0;
        while (index < spec.Length)
        {
            char colour = spec[index] == 'b' ? '#' : '.';
            index++;
            int start = index;
            while (index < spec.Length && char.IsAsciiDigit(spec[index]))
            {
                index++;
            }

            pixels.Append(colour, int.Parse(spec.AsSpan(start, index - start), NumberStyles.None, CultureInfo.InvariantCulture));
        }

        return pixels.ToString();
    }

    // The positions of the changing elements of a row (T.4 section 4.2.1), rebuilt as pixels by FromChanges.
    private static List<int> ChangesOf(string row)
    {
        List<int> changes = [];
        char previous = '.';
        for (int i = 0; i < row.Length; i++)
        {
            if (row[i] != previous)
            {
                changes.Add(i);
                previous = row[i];
            }
        }

        return changes;
    }

    private static string FromChanges(IEnumerable<int> positions, int width)
    {
        char[] pixels = new char[width];
        Array.Fill(pixels, '.');
        bool black = false;
        int last = 0;
        foreach (int position in positions.Order().Distinct())
        {
            if (position < 0 || position >= width)
            {
                continue;
            }

            if (black)
            {
                Array.Fill(pixels, '#', last, position - last);
            }

            black = !black;
            last = position;
        }

        if (black)
        {
            Array.Fill(pixels, '#', last, width - last);
        }

        return new string(pixels);
    }

    private static string RandomRow(Random random, int width, int meanRun)
    {
        List<int> positions = [];
        int at = random.Next(0, Math.Max(1, meanRun / 2));
        while (at < width)
        {
            positions.Add(at);
            at += 1 + random.Next(0, 2 * meanRun);
        }

        return FromChanges(positions, width);
    }

    // A row like the one before it, with every edge moved by a few pixels, some edges dropped and some added: the shapes of scanned pages.
    private static string Similar(Random random, string previous, int shift)
    {
        int width = previous.Length;
        List<int> positions = [];
        foreach (int change in ChangesOf(previous))
        {
            int roll = random.Next(10);
            if (roll == 0)
            {
                continue;
            }

            positions.Add(roll < 4 ? change : Math.Clamp(change + random.Next(-shift, shift + 1), 0, width - 1));
        }

        if (random.Next(5) == 0)
        {
            positions.Add(random.Next(0, width));
        }

        return FromChanges(positions, width);
    }

    private static List<string> RandomBitmap(Random random, int width, int rows, int meanRun)
    {
        List<string> bitmap = [RandomRow(random, width, meanRun)];
        for (int i = 1; i < rows; i++)
        {
            bitmap.Add(random.Next(8) == 0 ? RandomRow(random, width, meanRun) : Similar(random, bitmap[i - 1], random.Next(1, 6)));
        }

        return bitmap;
    }

    private static List<Fixture> BuildFixtures()
    {
        Random random = new(20261211);
        List<Fixture> fixtures =
        [
            new(
                "shapes",
                100,
                [
                    P("w100"),
                    P("b100"),
                    P("w40b20w40"),
                    P("w40b20w40"),
                    P("w38b24w38"),
                    P("w5b10w20b1w64"),
                    P("w1b1w1b1w1b1w1b1w92"),
                    P("w36b64"),
                    P("w99b1"),
                    P("w100"),
                    P("b3w97"),
                ]),
            new(
                "runs-beyond-the-make-up-range",
                2600,
                [
                    P("w2600"),
                    P("w1792b808"),
                    P("w2000b64w536"),
                    P("b2560w40"),
                    P("w5b2590w5"),
                    P("w5b2590w5"),
                    P("w2600"),
                ]),
            new("very-wide", 5000, [P("w5000"), P("b5000"), P("w2433b2567"), P("w2433b2567"), P("w2430b1w2569")]),
            new("narrow-13", 13, [P("w13"), P("b6w7"), P("w1b11w1"), P("b13"), P("b13"), P("w13")]),
            new("one-column", 1, [P("w1"), P("b1"), P("b1"), P("w1")]),
            new("seven-columns", 7, [P("b7"), P("w3b1w3"), P("w2b3w2"), P("b1w5b1"), P("w7")]),
            new("eight-columns", 8, [P("w8"), P("b8"), P("w4b4"), P("b4w4"), P("w1b1w1b1w1b1w1b1")]),
        ];

        foreach (int width in new[] { 2, 9, 31, 64, 100, 257, 1728, 2600 })
        {
            foreach (int meanRun in new[] { 2, 12, 150 })
            {
                fixtures.Add(new Fixture($"random-{width}-{meanRun}", width, RandomBitmap(random, width, 14, meanRun)));
            }
        }

        return fixtures;
    }

    private static Decoded Decode(byte[] data, CcittDecoderOptions options)
    {
        CcittDecoder decoder = new(data, options);
        byte[] buffer = new byte[decoder.RowBytes + 3];
        Decoded result = new([], [], [], [], CcittEndReason.None, 0, 0);
        long previous = 0;
        long maxCalls = (data.LongLength * 8) + 8;
        for (long call = 0; ; call++)
        {
            Assert.IsLessThanOrEqualTo(maxCalls, call, "The decoder does not end: it returned more rows than the data has bits.");
            Array.Fill(buffer, (byte)0xFF, 0, decoder.RowBytes);
            Array.Fill(buffer, Sentinel, decoder.RowBytes, 3);
            CcittRowStatus status = decoder.ReadRow(buffer);
            Assert.IsGreaterThanOrEqualTo(previous, decoder.BitPosition, "The decoder moved backwards.");
            Assert.IsLessThanOrEqualTo(data.LongLength * 8, decoder.BitPosition, "The decoder moved past the data.");
            previous = decoder.BitPosition;
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(Sentinel, buffer[decoder.RowBytes + i], "The decoder wrote past the row.");
            }

            result.Statuses.Add(status);
            if (status == CcittRowStatus.EndOfData)
            {
                Assert.IsTrue(buffer.Take(decoder.RowBytes).All(static b => b == 0xFF), "The decoder touched the row buffer without a row.");
                return result with { EndReason = decoder.EndReason, Position = decoder.BitPosition, RowsRead = decoder.RowsRead };
            }

            result.Rows.Add(ToPixels(buffer.AsSpan(0, decoder.RowBytes), options.Columns));
            bool damaged = status is CcittRowStatus.Damaged;
            result.Damages.Add(damaged ? decoder.Damage : CcittDamage.None);
            result.DamagePositions.Add(damaged || status == CcittRowStatus.UnsupportedExtension ? decoder.DamageBitPosition : -1);
        }
    }

    private static string ToPixels(ReadOnlySpan<byte> row, int columns)
    {
        StringBuilder pixels = new(columns);
        for (int x = 0; x < columns; x++)
        {
            pixels.Append(((row[x >> 3] >> (7 - (x & 7))) & 1) == 1 ? '#' : '.');
        }

        for (int x = columns; x < row.Length * 8; x++)
        {
            Assert.AreEqual(0, (row[x >> 3] >> (7 - (x & 7))) & 1, "A padding bit of the row is set.");
        }

        return pixels.ToString();
    }

    private static byte[] Pack(string bits, bool lsb)
    {
        return CcittTestBits.Pack(bits, lsb);
    }

    private static CcittDecoderOptions WithColumns(CcittDecoderOptions options, int columns, bool lsb)
    {
        return options with { Columns = columns, LeastSignificantBitFirst = lsb };
    }

    private static void AssertRows(IReadOnlyList<string> expected, Decoded actual, string name)
    {
        Assert.AreEqual(expected.Count, actual.Rows.Count, name + ": row count; statuses " + string.Join(",", actual.Statuses));
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.AreEqual(CcittRowStatus.Row, actual.Statuses[i], name + ": status of row " + i);
            Assert.AreEqual(expected[i], actual.Rows[i], name + ": row " + i);
        }
    }

    // ------------------------------------------------------------------ the test encoder against hand-derived streams

    [TestMethod]
    public void TestEncoder_ProducesTheHandDerivedCodes()
    {
        // Row "...##..." against a white line: a1 = 3, b1 = 8 (more than 3 apart), so horizontal mode: 001, white 3 (1000), black 2 (11);
        // then a0 = 5, a1 = b1 = 8: V0 (1).
        Assert.AreEqual("0011000111", CcittTestEncoder.EncodeRow2D(P("w8"), P("w3b2w3")));

        // The all-white row against it: b2 = 5 lies left of a1 = 8, so pass mode (0001); then a0 = 5 and a1 = b1 = 8: V0.
        Assert.AreEqual("00011", CcittTestEncoder.EncodeRow2D(P("w3b2w3"), P("w8")));

        // "..####.." against "...###..": a1 = 2 is one left of b1 = 3 (VL1, 010), then a1 = b1 = 6 (V0), then a1 = b1 = 8 (V0).
        Assert.AreEqual("01011", CcittTestEncoder.EncodeRow2D(P("w3b3w2"), P("w2b4w2")));

        // A row that starts black: horizontal mode with a white run of 0 (00110101) and black 2 (11), then V0.
        Assert.AreEqual("0010011010111" + "1", CcittTestEncoder.EncodeRow2D(P("w8"), P("b2w6")));
    }

    // ------------------------------------------------------------------ literal streams

    [TestMethod]
    public void LiteralGroup4_WithAnEqualRow_DecodesVerticalAndHorizontalModes()
    {
        // Row 1 "..###..#" against white: H(white 2 "0111", black 3 "10"), VL1 (a1 = 7, b1 = 8), V0; row 2 equals row 1: four V0.
        string stream = "001" + "0111" + "10" + "010" + "1" + "1111" + Eofb;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 8));

        AssertRows(["..###..#", "..###..#"], decoded, "literal group 4");
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
        Assert.AreEqual(stream.Length, decoded.Position);
    }

    [TestMethod]
    public void LiteralGroup4_PassMode_SkipsAWholeRunOfTheReferenceLine()
    {
        // Row 1 "...##..." as H(white 3 "1000", black 2 "11") then V0; row 2 all white as pass (0001) then V0.
        string stream = "001" + "1000" + "11" + "1" + "0001" + "1" + Eofb;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 8));

        AssertRows(["...##...", "........"], decoded, "literal pass");
    }

    [TestMethod]
    public void LiteralGroup4_VerticalLeftMode_MovesTheEdgeLeftOfTheReference()
    {
        // Row 1 "...###.." as H(white 3 "1000", black 3 "10") then V0; row 2 "..####.." as VL1 (010), V0, V0.
        string stream = "001" + "1000" + "10" + "1" + "010" + "1" + "1" + Eofb;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 8));

        AssertRows(["...###..", "..####.."], decoded, "literal vl1");
    }

    [TestMethod]
    public void LiteralGroup4_ARowThatStartsBlack_UsesAWhiteRunOfZero()
    {
        // H(white 0 "00110101", black 2 "11") then V0.
        string stream = "001" + "00110101" + "11" + "1" + Eofb;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 8));

        AssertRows(["##......"], decoded, "literal black start");
    }

    [TestMethod]
    public void LiteralGroup4_LeastSignificantBitFirst_DecodesTheSameRows()
    {
        string stream = "001" + "0111" + "10" + "010" + "1" + "1111" + Eofb;

        Decoded decoded = Decode(Pack(stream, true), new CcittDecoderOptions(K: -1, Columns: 8, LeastSignificantBitFirst: true));

        AssertRows(["..###..#", "..###..#"], decoded, "literal group 4 lsb");
    }

    [TestMethod]
    public void LiteralGroup3_TwoDimensional_ReadsTheTagBitAfterEachEol()
    {
        // EOL+1, row 0 "...##..." one-dimensional (white 3 "1000", black 2 "11", white 3 "1000"), EOL+0, row 1 all white as pass + V0, RTC.
        string stream = CcittTestEncoder.Eol + "1" + "1000" + "11" + "1000" + CcittTestEncoder.Eol + "0" + "0001" + "1" + s_rtc;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: 2, Columns: 8, EndOfLine: true));

        AssertRows(["...##...", "........"], decoded, "literal group 3 2d");
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
        Assert.AreEqual(stream.Length, decoded.Position);
    }

    [TestMethod]
    public void LiteralGroup3_TwoDimensional_ARowAfterAOneDimensionalRowUsesItAsTheReference()
    {
        // Row 0 is one-dimensional "..###..#"; row 1, tagged 0, is the four V0 codes that repeat it.
        string stream = CcittTestEncoder.Eol + "1" + "0111" + "10" + "0111" + "010" + CcittTestEncoder.Eol + "0" + "1111";

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: 4, Columns: 8));

        AssertRows(["..###..#", "..###..#"], decoded, "literal reference from a 1d row");
    }

    // ------------------------------------------------------------------ golden bitmaps in every layout

    [TestMethod]
    public void EveryLayout_DecodesTheGoldenRows_InBothFillOrders()
    {
        foreach (Case testCase in s_cases)
        {
            foreach (Fixture fixture in s_fixtures)
            {
                foreach (bool lsb in new[] { false, true })
                {
                    CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, testCase.Layout);
                    Decoded decoded = Decode(Pack(encoded.Bits, lsb), WithColumns(testCase.Options, fixture.Columns, lsb));

                    string name = $"{testCase.Name} {fixture.Name} lsb {lsb}";
                    AssertRows(fixture.Rows, decoded, name);
                    Assert.AreEqual(testCase.EndReason, decoded.EndReason, name + ": end reason");
                    Assert.AreEqual(fixture.Rows.Count, decoded.RowsRead, name + ": rows read");
                }
            }
        }
    }

    [TestMethod]
    public void TheFixtures_UseEveryModeOfTheStandard()
    {
        HashSet<string> used = [];
        foreach (Fixture fixture in s_fixtures)
        {
            _ = CcittTestEncoder.Encode(fixture.Rows, new CcittTestEncoder.Layout(Group4: true), used);
        }

        CollectionAssert.AreEquivalent(CcittTestEncoder.ModeNames.ToList(), used.ToList());
    }

    [TestMethod]
    public void EveryLayout_WithRowsEqualToTheRowCount_StopsAtTheLimit()
    {
        foreach (Case testCase in s_cases)
        {
            Fixture fixture = s_fixtures[0];
            CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, testCase.Layout);
            CcittDecoderOptions options = WithColumns(testCase.Options, fixture.Columns, false) with { Rows = fixture.Rows.Count };

            Decoded decoded = Decode(Pack(encoded.Bits, false), options);

            AssertRows(fixture.Rows, decoded, testCase.Name);
            Assert.AreEqual(CcittEndReason.RowLimit, decoded.EndReason, testCase.Name);
        }
    }

    [TestMethod]
    public void Rows_BelowTheRowCount_LimitsTheRowsAndLeavesTheRest()
    {
        foreach (Case testCase in s_cases)
        {
            Fixture fixture = s_fixtures[0];
            CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, testCase.Layout);
            CcittDecoderOptions options = WithColumns(testCase.Options, fixture.Columns, false) with { Rows = 4, EndOfBlock = false };

            Decoded decoded = Decode(Pack(encoded.Bits, false), options);

            AssertRows(fixture.Rows.Take(4).ToList(), decoded, testCase.Name);
            Assert.AreEqual(CcittEndReason.RowLimit, decoded.EndReason, testCase.Name);
        }
    }

    [TestMethod]
    public void Rows_AboveTheRowCount_EndsWithTheData()
    {
        foreach (Case testCase in s_cases)
        {
            Fixture fixture = s_fixtures[0];
            CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, testCase.Layout);
            CcittDecoderOptions options = WithColumns(testCase.Options, fixture.Columns, false) with { Rows = 50 };

            Decoded decoded = Decode(Pack(encoded.Bits, false), options);

            AssertRows(fixture.Rows, decoded, testCase.Name);
            Assert.AreEqual(testCase.EndReason, decoded.EndReason, testCase.Name);
        }
    }

    [TestMethod]
    public void ARowOfEveryKind_FollowedByTheOtherKind_KeepsTheReferenceLine()
    {
        // K = 2 alternates one-dimensional and two-dimensional rows; K = 1 makes every row one-dimensional (the reference is not used).
        Fixture fixture = s_fixtures.First(static f => f.Name == "random-257-12");
        foreach (int k in new[] { 1, 2, 3, 7 })
        {
            CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, new(Eol: true, Rtc: 6, K: k));

            Decoded decoded = Decode(Pack(encoded.Bits, false), new CcittDecoderOptions(K: k, Columns: fixture.Columns));

            AssertRows(fixture.Rows, decoded, "k " + k);
        }
    }

    // ------------------------------------------------------------------ EOFB, RTC and the end of the data

    [TestMethod]
    public void Eofb_EndsTheData_AndWhatFollowsIsNotRead()
    {
        Fixture fixture = s_fixtures[0];
        string stream = CcittTestEncoder.Encode(fixture.Rows, new(Group4: true, Rtc: 2)).Bits + CcittTestEncoder.EncodeRow2D(fixture.Rows[^1], fixture.Rows[1]);

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 100));

        AssertRows(fixture.Rows, decoded, "eofb");
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
    }

    [TestMethod]
    public void Eofb_AloneIsAStreamOfNoRows()
    {
        Decoded decoded = Decode(Pack(Eofb, false), new CcittDecoderOptions(K: -1, Columns: 100));

        Assert.IsEmpty(decoded.Rows);
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
    }

    [TestMethod]
    public void Eofb_WithEndOfBlockFalse_StillEndsTheDataWhenTheRowCountIsNotReached()
    {
        Fixture fixture = s_fixtures[0];
        string stream = CcittTestEncoder.Encode(fixture.Rows, new(Group4: true, Rtc: 2)).Bits;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 100, Rows: 40, EndOfBlock: false));

        AssertRows(fixture.Rows, decoded, "eofb with a larger row count");
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
    }

    [TestMethod]
    public void Eofb_WithEndOfBlockFalseAndTheRowCountReached_IsNotRead()
    {
        Fixture fixture = s_fixtures[0];
        string stream = CcittTestEncoder.Encode(fixture.Rows, new(Group4: true, Rtc: 2)).Bits;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 100, Rows: fixture.Rows.Count, EndOfBlock: false));

        AssertRows(fixture.Rows, decoded, "exact rows");
        Assert.AreEqual(CcittEndReason.RowLimit, decoded.EndReason);
    }

    [TestMethod]
    public void Eofb_ALoneEolOrOneWithFillBits_AlsoEndsTheData()
    {
        Fixture fixture = s_fixtures[0];
        string rows = CcittTestEncoder.Encode(fixture.Rows, new(Group4: true)).Bits;
        foreach (string tail in new[] { CcittTestEncoder.Eol, "0000" + CcittTestEncoder.Eol, "000" + Eofb, Eofb + "0000000", CcittTestEncoder.Eol + "00000" })
        {
            Decoded decoded = Decode(Pack(rows + tail, false), new CcittDecoderOptions(K: -1, Columns: 100));

            AssertRows(fixture.Rows, decoded, "tail " + tail);
            Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason, "tail " + tail);
        }
    }

    [TestMethod]
    public void Eofb_AfterAlignedRows_IsFoundWhereverItStands()
    {
        // The last row of every prefix of the fixture ends at another bit position, so the EOFB starts at every offset in its byte.
        Fixture fixture = s_fixtures.First(static f => f.Name == "random-100-12");
        int offsets = 0;
        for (int count = 1; count <= fixture.Rows.Count; count++)
        {
            var rows = fixture.Rows.Take(count).ToList();
            string bits = CcittTestEncoder.Encode(rows, new(Group4: true, AlignRows: true)).Bits;
            offsets |= 1 << (bits.Length % 8);

            // The EOFB follows the last row at once (padding comes after it) or starts on the next byte boundary.
            foreach (string stream in new[] { bits + Eofb, bits + new string('0', (8 - (bits.Length % 8)) % 8) + Eofb })
            {
                Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 100, EncodedByteAlign: true));

                AssertRows(rows, decoded, "rows " + count);
                Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason, "rows " + count);
            }
        }

        Assert.IsGreaterThan(2, int.PopCount(offsets), "The test did not cover several offsets of the EOFB in its byte.");
    }

    [TestMethod]
    public void AlignedGroup4Rows_StartingWithAModeOfFourZeros_AfterSevenPaddingBits_AreNotTakenForAnEol()
    {
        // Seven padding zeros and a mode code that starts with four zeros (VR2, VL2, VR3, VL3) make eleven zeros and a one, like an EOL.
        Random random = new(7);
        int covered = 0;
        for (int attempt = 0; attempt < 60; attempt++)
        {
            List<string> rows = RandomBitmap(random, 40, 30, 3);
            CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(rows, new(Group4: true, AlignRows: true, Rtc: 2));
            for (int i = 0; i + 1 < rows.Count; i++)
            {
                bool sevenPadding = encoded.RowEnds[i] % 8 == 1;
                if (sevenPadding && CcittTestEncoder.EncodeRow2D(rows[i], rows[i + 1]).StartsWith("0000", StringComparison.Ordinal))
                {
                    covered++;
                }
            }

            Decoded decoded = Decode(Pack(encoded.Bits, false), new CcittDecoderOptions(K: -1, Columns: 40, EncodedByteAlign: true));

            AssertRows(rows, decoded, "attempt " + attempt);
        }

        Assert.IsGreaterThan(0, covered, "No row started with a four-zero mode code after seven padding bits.");
    }

    [TestMethod]
    public void Group4_ZeroBitsAtTheEnd_AreFillAndNotARow()
    {
        Fixture fixture = s_fixtures[0];
        foreach (int fill in new[] { 1, 7, 8, 10, 64 })
        {
            string stream = CcittTestEncoder.Encode(fixture.Rows, new(Group4: true)).Bits + new string('0', fill);

            Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 100));

            AssertRows(fixture.Rows, decoded, "fill " + fill);
            Assert.AreEqual(CcittEndReason.EndOfData, decoded.EndReason);
        }
    }

    [TestMethod]
    public void Rtc_InATwoDimensionalStream_EndsTheBlock_AndWhatFollowsIsNotRead()
    {
        Fixture fixture = s_fixtures[0];
        string stream = CcittTestEncoder.Encode(fixture.Rows, new(Eol: true, Rtc: 6, K: 4)).Bits + CcittTestEncoder.Eol + "1" + CcittTestEncoder.EncodeRow(fixture.Rows[1]);

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: 4, Columns: 100, EndOfLine: true));

        AssertRows(fixture.Rows, decoded, "rtc");
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
    }

    [TestMethod]
    public void Rtc_AloneInATwoDimensionalStream_IsAStreamOfNoRows()
    {
        Decoded decoded = Decode(Pack(s_rtc, false), new CcittDecoderOptions(K: 2, Columns: 100, EndOfLine: true));

        Assert.IsEmpty(decoded.Rows);
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
    }

    [TestMethod]
    public void EndOfLineRequired_AMissingEolInATwoDimensionalStream_DamagesTheRow_AndTheDecoderResynchronizes()
    {
        string good = CcittTestEncoder.EncodeRow(P("w4b6"));
        string stream = "1" + good + CcittTestEncoder.Eol + "1" + good + CcittTestEncoder.Eol;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: 2, Columns: 10, EndOfLine: true));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Damaged, CcittRowStatus.Row, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual(CcittDamage.MissingEol, decoded.Damages[0]);
        Assert.AreEqual("....######", decoded.Rows[1]);
    }

    // ------------------------------------------------------------------ damaged rows

    [TestMethod]
    public void Group4_BitsThatAreNoMode_DamageTheRow_WithTheirPosition_AndTheRestIsDropped()
    {
        string first = CcittTestEncoder.EncodeRow2D(P("w10"), P("w4b6"));
        string good = CcittTestEncoder.EncodeRow2D(P("w4b6"), P("w4b6"));
        string stream = first + "00000001111" + good + good;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 10));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Row, CcittRowStatus.Damaged, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual(CcittDamage.InvalidCode, decoded.Damages[1]);
        Assert.AreEqual((long)first.Length, decoded.DamagePositions[1]);
        Assert.AreEqual("..........", decoded.Rows[1]);
        Assert.AreEqual(CcittEndReason.EndOfData, decoded.EndReason);
    }

    [TestMethod]
    public void Group4_ARunPastTheWidth_IsRowTooLong_AndKeepsTheRunsBefore()
    {
        // Width 10: H(white 5, black 8) reaches 13; the black code is where the damage is found.
        string whiteFive = CcittTestEncoder.EncodeRun(false, 5);
        string stream = CcittTestEncoder.HorizontalCode + whiteFive + CcittTestEncoder.EncodeRun(true, 8) + "1111";

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 10));

        Assert.AreEqual(CcittRowStatus.Damaged, decoded.Statuses[0]);
        Assert.AreEqual(CcittDamage.RowTooLong, decoded.Damages[0]);
        Assert.AreEqual(3L + whiteFive.Length, decoded.DamagePositions[0]);
        Assert.AreEqual("..........", decoded.Rows[0]);
    }

    [TestMethod]
    public void Group4_AVerticalModePastTheWidth_IsRowTooLong()
    {
        // Against a white line b1 is the width, so VR1 puts a1 one pixel past the row.
        Decoded decoded = Decode(Pack("011" + "1111", false), new CcittDecoderOptions(K: -1, Columns: 10));

        Assert.AreEqual(CcittRowStatus.Damaged, decoded.Statuses[0]);
        Assert.AreEqual(CcittDamage.RowTooLong, decoded.Damages[0]);
        Assert.AreEqual(0L, decoded.DamagePositions[0]);
    }

    [TestMethod]
    public void Group4_AVerticalModeLeftOfA0_IsInvalid()
    {
        // Row 0 ".......###" as H(white 7, black 3). Row 1: H(white 5, black 1) puts a0 at 6; b1 is 7, so VL2 would put a1 at 5.
        string row0 = CcittTestEncoder.HorizontalCode + CcittTestEncoder.EncodeRun(false, 7) + CcittTestEncoder.EncodeRun(true, 3);
        string row1Start = CcittTestEncoder.HorizontalCode + CcittTestEncoder.EncodeRun(false, 5) + CcittTestEncoder.EncodeRun(true, 1);
        string stream = row0 + row1Start + "000010" + "1111";

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 10));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Row, CcittRowStatus.Damaged, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual(".......###", decoded.Rows[0]);
        Assert.AreEqual(CcittDamage.InvalidCode, decoded.Damages[1]);
        Assert.AreEqual((long)(row0.Length + row1Start.Length), decoded.DamagePositions[1]);
        Assert.AreEqual(".....#....", decoded.Rows[1]);
    }

    [TestMethod]
    public void Group4_AnEolBeforeTheRowIsComplete_IsRowTooShort_AndKeepsThePixelsDecoded()
    {
        // Width 10: V0 twice against a white line cannot happen (a1 = 10 at once); H(white 3, then the EOL where black 2 should be).
        string stream = CcittTestEncoder.HorizontalCode + CcittTestEncoder.EncodeRun(false, 3) + CcittTestEncoder.Eol + "11";

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 10));

        Assert.AreEqual(CcittRowStatus.Damaged, decoded.Statuses[0]);
        Assert.AreEqual(CcittDamage.RowTooShort, decoded.Damages[0]);
        Assert.AreEqual("..........", decoded.Rows[0]);
    }

    [TestMethod]
    public void Group4_DamageKeepsTheRunsDrawnBeforeIt()
    {
        // V0 against the reference "...###..." draws nothing yet; two V0 codes draw the black run 3..6; then garbage.
        string first = CcittTestEncoder.EncodeRow2D(P("w10"), P("w3b3w4"));
        string stream = first + "1" + "1" + "00000001111";

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 10));

        Assert.AreEqual(CcittRowStatus.Row, decoded.Statuses[0]);
        Assert.AreEqual(CcittRowStatus.Damaged, decoded.Statuses[1]);
        Assert.AreEqual("...###....", decoded.Rows[1]);
    }

    [TestMethod]
    public void GroupThree_ADamagedTwoDimensionalRow_ResynchronizesAtTheNextEol_AndKeepsTheReferenceLine()
    {
        string row0 = P("w10b4w6");
        string row2 = P("w12b3w5");
        // Row 1 is damaged; row 2 is coded against row 0, which is what the caller's repair from the previous good row leaves.
        string stream = CcittTestEncoder.Eol + "1" + CcittTestEncoder.EncodeRow(row0)
            + CcittTestEncoder.Eol + "0" + "00000001111"
            + CcittTestEncoder.Eol + "0" + CcittTestEncoder.EncodeRow2D(row0, row2)
            + CcittTestEncoder.Eol + "0" + CcittTestEncoder.EncodeRow2D(row2, row2);

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: 4, Columns: 20, EndOfLine: true));

        CollectionAssert.AreEqual(
            new[] { CcittRowStatus.Row, CcittRowStatus.Damaged, CcittRowStatus.Row, CcittRowStatus.Row, CcittRowStatus.EndOfData },
            decoded.Statuses);
        Assert.AreEqual(CcittDamage.InvalidCode, decoded.Damages[1]);
        Assert.AreEqual(row0, decoded.Rows[0]);
        Assert.AreEqual(row2, decoded.Rows[2]);
        Assert.AreEqual(row2, decoded.Rows[3]);
    }

    [TestMethod]
    public void GroupThree_ADamagedRowInAStreamWithoutEols_DropsTheRestOfTheData()
    {
        string row0 = P("w10b4w6");
        string stream = "1" + CcittTestEncoder.EncodeRow(row0) + "0" + "00000001111" + "0" + CcittTestEncoder.EncodeRow2D(row0, row0);

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: 4, Columns: 20));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Row, CcittRowStatus.Damaged, CcittRowStatus.EndOfData }, decoded.Statuses);
    }

    [TestMethod]
    public void GroupThree_ADamagedOneDimensionalRow_LeavesTheReferenceLineAsItWas()
    {
        string row0 = P("w10b4w6");
        string row2 = P("w11b4w5");
        string stream = CcittTestEncoder.Eol + "1" + CcittTestEncoder.EncodeRow(row0)
            + CcittTestEncoder.Eol + "1" + CcittTestEncoder.EncodeRun(false, 3) + "000000001111"
            + CcittTestEncoder.Eol + "0" + CcittTestEncoder.EncodeRow2D(row0, row2);

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: 4, Columns: 20, EndOfLine: true));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Row, CcittRowStatus.Damaged, CcittRowStatus.Row, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual(row2, decoded.Rows[2]);
    }

    // ------------------------------------------------------------------ the uncompressed-mode extension

    [TestMethod]
    public void TheUncompressedModeCode_ReportsAnUnsupportedExtension_WithThePixelsBefore_AndStops()
    {
        // Row 0 "..###..#"; row 1 starts V0, V0 (the black run 2..5 is drawn) and then 0000001111, the entry of the uncompressed mode.
        string row0 = "001" + "0111" + "10" + "010" + "1";
        string stream = row0 + "1" + "1" + "0000001111" + "0101010101" + Eofb;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: -1, Columns: 8));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Row, CcittRowStatus.UnsupportedExtension, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual("..###..#", decoded.Rows[0]);
        Assert.AreEqual("..###...", decoded.Rows[1]);
        Assert.AreEqual((long)(row0.Length + 2), decoded.DamagePositions[1]);
        Assert.AreEqual(CcittEndReason.UnsupportedExtension, decoded.EndReason);
        Assert.AreEqual(2, decoded.RowsRead);
    }

    [TestMethod]
    public void AReservedExtensionCode_IsAlsoUnsupported()
    {
        Decoded decoded = Decode(Pack("0000001" + "000" + "1111", false), new CcittDecoderOptions(K: -1, Columns: 8));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.UnsupportedExtension, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual(0L, decoded.DamagePositions[0]);
        Assert.AreEqual("........", decoded.Rows[0]);
    }

    [TestMethod]
    public void TheExtensionPrefixCutOffByTheEndOfTheData_IsTruncated()
    {
        Decoded decoded = Decode(Pack("0000001" + "11", false)[..1], new CcittDecoderOptions(K: -1, Columns: 8));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Truncated, CcittRowStatus.EndOfData }, decoded.Statuses);
    }

    [TestMethod]
    public void TheUncompressedModeCode_InAGroupThreeRow_IsAlsoUnsupported()
    {
        string stream = CcittTestEncoder.Eol + "0" + "0000001111";

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(K: 2, Columns: 8, EndOfLine: true));

        Assert.AreEqual(CcittRowStatus.UnsupportedExtension, decoded.Statuses[0]);
        Assert.AreEqual(CcittEndReason.UnsupportedExtension, decoded.EndReason);
    }

    // ------------------------------------------------------------------ truncation

    [TestMethod]
    public void Truncation_AtEveryBit_KeepsTheCompleteRows_InEveryLayout()
    {
        Fixture fixture = s_fixtures.First(static f => f.Name == "random-31-2");
        foreach (Case testCase in s_cases)
        {
            CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, testCase.Layout);
            CcittDecoderOptions options = WithColumns(testCase.Options, fixture.Columns, false);
            for (int length = 0; length <= encoded.Bits.Length; length++)
            {
                Decoded decoded = Decode(Pack(encoded.Bits[..length], false), options);

                int complete = encoded.RowEnds.Count(end => end <= length);
                string name = $"{testCase.Name} bits {length}";
                Assert.IsGreaterThanOrEqualTo(complete, decoded.Rows.Count, name + ": rows returned");
                for (int i = 0; i < complete; i++)
                {
                    Assert.AreEqual(CcittRowStatus.Row, decoded.Statuses[i], name + ": status of row " + i);
                    Assert.AreEqual(fixture.Rows[i], decoded.Rows[i], name + ": row " + i);
                }

                // A cut EOFB behind byte-aligned Group 4 rows is not told from a row that follows padding: the decoder aligns first (a row
                // may start with a mode code of up to six zeros after seven padding zeros), and so may return a damaged last row.
                bool alignedEofb = testCase.Layout is { Group4: true, AlignRows: true, Rtc: > 0 };
                if (complete == fixture.Rows.Count && !alignedEofb)
                {
                    Assert.AreEqual(complete, decoded.Rows.Count, name + ": no row beyond the last");
                }
            }
        }
    }

    [TestMethod]
    public void Truncation_AtEveryByte_InBothFillOrders_NeverReadsPastTheData()
    {
        Fixture fixture = s_fixtures.First(static f => f.Name == "runs-beyond-the-make-up-range");
        foreach (Case testCase in s_cases)
        {
            foreach (bool lsb in new[] { false, true })
            {
                CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, testCase.Layout);
                byte[] data = Pack(encoded.Bits, lsb);
                CcittDecoderOptions options = WithColumns(testCase.Options, fixture.Columns, lsb);
                for (int length = 0; length <= data.Length; length++)
                {
                    Decoded decoded = Decode(data[..length], options);

                    int complete = encoded.RowEnds.Count(end => end <= length * 8);
                    for (int i = 0; i < complete; i++)
                    {
                        Assert.AreEqual(fixture.Rows[i], decoded.Rows[i], $"{testCase.Name} lsb {lsb} bytes {length}: row {i}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ATruncatedRow_KeepsThePixelsDecodedSoFar()
    {
        // Row 1 "...###..." is H(white 3, black 3) and V0; cut after the white run.
        string stream = CcittTestEncoder.HorizontalCode + CcittTestEncoder.EncodeRun(false, 3) + CcittTestEncoder.EncodeRun(true, 3)[..1];

        Decoded decoded = Decode(Pack(stream, false)[..1], new CcittDecoderOptions(K: -1, Columns: 8));

        Assert.AreEqual(CcittRowStatus.Truncated, decoded.Statuses[0]);
        Assert.AreEqual("........", decoded.Rows[0]);
    }

    // ------------------------------------------------------------------ the decoder as a unit

    [TestMethod]
    public void RandomData_NeverEscapesTheBuffer_AndAlwaysEnds()
    {
        Random random = new(20261212);
        int[] ks = [-1, 1, 2, 4];
        for (int iteration = 0; iteration < 6000; iteration++)
        {
            byte[] data = new byte[random.Next(0, 80)];
            random.NextBytes(data);
            if (iteration % 3 == 0)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] = random.Next(4) == 0 ? data[i] : (byte)0;
                }
            }
            else if (iteration % 3 == 1)
            {
                // Mostly ones: runs of vertical modes.
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] = random.Next(3) == 0 ? data[i] : (byte)0xFF;
                }
            }

            CcittDecoderOptions options = new(
                K: ks[random.Next(ks.Length)],
                Columns: random.Next(1, 3000),
                Rows: random.Next(0, 5),
                EncodedByteAlign: random.Next(2) == 0,
                EndOfLine: random.Next(2) == 0,
                EndOfBlock: random.Next(2) == 0,
                ByteAlignedRowsWithoutEol: random.Next(5) == 0,
                LeastSignificantBitFirst: random.Next(2) == 0);

            Decoded decoded = Decode(data, options);

            if (options.Rows > 0)
            {
                Assert.IsLessThanOrEqualTo(options.Rows, decoded.Rows.Count);
            }
        }
    }

    [TestMethod]
    public void CorruptedStreams_NeverEscapeTheBuffer_AndAlwaysEnd()
    {
        Random random = new(20261213);
        Fixture fixture = s_fixtures.First(static f => f.Name == "random-100-12");
        foreach (Case testCase in s_cases)
        {
            byte[] clean = Pack(CcittTestEncoder.Encode(fixture.Rows, testCase.Layout).Bits, false);
            for (int iteration = 0; iteration < 150; iteration++)
            {
                byte[] data = (byte[])clean.Clone();
                for (int flips = random.Next(1, 4); flips > 0; flips--)
                {
                    data[random.Next(data.Length)] ^= (byte)(1 << random.Next(8));
                }

                Decoded decoded = Decode(data, WithColumns(testCase.Options, fixture.Columns, false));

                Assert.IsLessThanOrEqualTo(data.Length * 8, decoded.Rows.Count);
            }
        }
    }

    [TestMethod]
    public void AHugeWidth_DoesNotAllocateForTheReferenceLine()
    {
        CcittDecoder decoder = new([0xFF], new CcittDecoderOptions(K: -1, Columns: int.MaxValue));

        Assert.AreEqual(268_435_456, decoder.RowBytes);
    }

    [TestMethod]
    public void ARowOfManyChanges_GrowsTheChangeListsBeyondTheirInitialSize()
    {
        // 3000 columns of alternating pixels: 3000 changing elements per row, in the reference line and the current line.
        string row = new(Enumerable.Range(0, 3000).Select(static i => i % 2 == 1 ? '#' : '.').ToArray());
        string other = new(Enumerable.Range(0, 3000).Select(static i => i % 2 == 0 ? '#' : '.').ToArray());
        List<string> rows = [row, other, row, row];
        CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(rows, new(Group4: true, Rtc: 2));

        Decoded decoded = Decode(Pack(encoded.Bits, false), new CcittDecoderOptions(K: -1, Columns: 3000));

        AssertRows(rows, decoded, "alternating pixels");
    }

    // ------------------------------------------------------------------ the changing elements

    [TestMethod]
    public void ChangingElements_AddCancelsAPositionEqualToTheLastOne()
    {
        CcittChangingElements elements = new();

        Assert.IsTrue(elements.Add(5));
        Assert.IsTrue(elements.Add(9));
        Assert.IsTrue(elements.Add(9));
        Assert.AreEqual(1, elements.Count);
        Assert.AreEqual(5, elements[0]);
        Assert.IsTrue(elements.Add(7));
        Assert.AreEqual(2, elements.Count);
        Assert.AreEqual(7, elements[1]);
    }

    [TestMethod]
    public void ChangingElements_ReadPastTheEnd_GiveTheWidth()
    {
        CcittChangingElements elements = new();
        _ = elements.Add(3);

        Assert.AreEqual(3, elements.GetOrEnd(0, 10));
        Assert.AreEqual(10, elements.GetOrEnd(1, 10));
        Assert.AreEqual(10, elements.GetOrEnd(5, 10));
    }

    [TestMethod]
    public void ChangingElements_Grow_AndClear()
    {
        CcittChangingElements elements = new();
        for (int i = 0; i < 5000; i++)
        {
            Assert.IsTrue(elements.Add(i * 2));
        }

        Assert.AreEqual(5000, elements.Count);
        Assert.AreEqual(9998, elements[4999]);

        elements.Clear();

        Assert.AreEqual(0, elements.Count);
    }

    [TestMethod]
    public void Render_DrawsTheBlackRunsUpToTheDecodedPixels()
    {
        CcittChangingElements elements = new();
        foreach (int position in new[] { 2, 5, 9, 12 })
        {
            _ = elements.Add(position);
        }

        byte[] full = new byte[2];
        CcittTwoDimensional.Render(full, elements, 16);
        byte[] partial = new byte[2];
        CcittTwoDimensional.Render(partial, elements, 10);
        byte[] open = new byte[2];
        CcittTwoDimensional.Render(open, elements, 4);

        Assert.AreEqual("..###..." + ".###....", Pixels(full));
        Assert.AreEqual("..###..." + ".#......", Pixels(partial));
        Assert.AreEqual("..##...." + "........", Pixels(open));
    }

    private static string Pixels(byte[] row)
    {
        return ToPixels(row, row.Length * 8);
    }
}
