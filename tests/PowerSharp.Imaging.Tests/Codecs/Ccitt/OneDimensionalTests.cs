// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>
/// Tests of the one-dimensional CCITT decoder (T14.21.02, FR-IMG-345 to FR-IMG-347, TR-IMG-025): K = 0 streams in every layout of EOL,
/// fill bits, RTC and byte alignment, in both fill orders, against golden bitmaps; the row and block limits; rows that over- or under-run
/// the width and invalid codes; and truncation at every bit. The streams are made by the test encoder from the T.4 tables, not by the codec.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-345")]
[Requirement("FR-IMG-346")]
[Requirement("FR-IMG-347")]
[Requirement("TR-IMG-025")]
public sealed class OneDimensionalTests
{
    private const byte Sentinel = 0xAA;

    private static readonly CcittTestEncoder.Layout s_plain = new();

    private static readonly IReadOnlyList<Case> s_cases =
    [
        new("mh-no-eol", s_plain, new CcittDecoderOptions(), CcittEndReason.EndOfData),
        new("eol-optional-accepted", new(Eol: true, Rtc: 6), new CcittDecoderOptions(EndOfLine: false), CcittEndReason.EndOfBlock),
        new("eol-required", new(Eol: true, Rtc: 6), new CcittDecoderOptions(EndOfLine: true), CcittEndReason.EndOfBlock),
        new("eol-required-no-rtc", new(Eol: true), new CcittDecoderOptions(EndOfLine: true), CcittEndReason.EndOfData),
        new("eol-rtc-of-two", new(Eol: true, Rtc: 2), new CcittDecoderOptions(EndOfLine: true), CcittEndReason.EndOfBlock),
        new("eol-fill-3", new(Eol: true, FillBeforeEol: 3, Rtc: 6), new CcittDecoderOptions(EndOfLine: true), CcittEndReason.EndOfBlock),
        new("eol-fill-30", new(Eol: true, FillBeforeEol: 30, Rtc: 6), new CcittDecoderOptions(EndOfLine: true), CcittEndReason.EndOfBlock),
        new("eol-tiff-aligned", new(Eol: true, AlignEol: true, Rtc: 6), new CcittDecoderOptions(EncodedByteAlign: true, EndOfLine: true), CcittEndReason.EndOfBlock),
        new("eol-pad-after", new(Eol: true, PadAfterEol: true, Rtc: 6), new CcittDecoderOptions(EncodedByteAlign: true, EndOfLine: true), CcittEndReason.EndOfBlock),
        new("rows-aligned-pdf", new(AlignRows: true), new CcittDecoderOptions(EncodedByteAlign: true), CcittEndReason.EndOfData),
        new("mh-aligned-tiff2", new(AlignRows: true), new CcittDecoderOptions(ByteAlignedRowsWithoutEol: true), CcittEndReason.EndOfData),
    ];

    private static readonly IReadOnlyList<Fixture> s_fixtures =
    [
        new(
            100,
            [
                P("w100"),
                P("b100"),
                P("b3w97"),
                P("w5b10w20b1w64"),
                P("w1b1w1b1w1b1w1b1w92"),
                P("w36b64"),
                P("w99b1"),
            ]),
        new(
            2600,
            [
                P("w2600"),
                P("w1792b808"),
                P("w2000b64w536"),
                P("b2560w40"),
                P("w5b2590w5"),
            ]),
        new(5000, [P("w5000"), P("b5000"), P("w2433b2567")]),
        new(13, [P("w13"), P("b6w7"), P("w1b11w1"), P("b13")]),
        new(1, [P("w1"), P("b1"), P("b1")]),
    ];

    private sealed record Case(string Name, CcittTestEncoder.Layout Layout, CcittDecoderOptions Options, CcittEndReason EndReason);

    private sealed record Fixture(int Columns, IReadOnlyList<string> Rows);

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

    private static string ToPixels(ReadOnlySpan<byte> row, int columns)
    {
        StringBuilder pixels = new(columns);
        for (int x = 0; x < columns; x++)
        {
            pixels.Append(((row[x >> 3] >> (7 - (x & 7))) & 1) == 1 ? '#' : '.');
        }

        // The bits after the last pixel of the row are zero.
        for (int x = columns; x < row.Length * 8; x++)
        {
            Assert.AreEqual(0, (row[x >> 3] >> (7 - (x & 7))) & 1, "A padding bit of the row is set.");
        }

        return pixels.ToString();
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

            if (status is CcittRowStatus.EndOfData or CcittRowStatus.Unsupported)
            {
                Assert.IsTrue(buffer.Take(decoder.RowBytes).All(static b => b == 0xFF), "The decoder touched the row buffer without a row.");
                result.Statuses.Add(status);
                return result with { EndReason = decoder.EndReason, Position = decoder.BitPosition, RowsRead = decoder.RowsRead };
            }

            result.Statuses.Add(status);
            result.Rows.Add(ToPixels(buffer.AsSpan(0, decoder.RowBytes), options.Columns));
            result.Damages.Add(status == CcittRowStatus.Damaged ? decoder.Damage : CcittDamage.None);
            result.DamagePositions.Add(status == CcittRowStatus.Damaged ? decoder.DamageBitPosition : -1);
        }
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

    // ------------------------------------------------------------------ literal streams

    [TestMethod]
    public void LiteralRow_DecodesTheRunsOfTheStandardCodes()
    {
        // white 2 "0111", black 3 "10", white 2 "0111", black 1 "010": the row ..###..# in 13 bits, then zero padding.
        byte[] data = [0x79, 0xD0];

        Decoded decoded = Decode(data, new CcittDecoderOptions(Columns: 8));

        AssertRows(["..###..#"], decoded, "literal");
        Assert.AreEqual(CcittEndReason.EndOfData, decoded.EndReason);
    }

    [TestMethod]
    public void LiteralRow_LeastSignificantBitFirst_DecodesTheSameRow()
    {
        // The bytes of the previous test with the bits of each byte reversed (TIFF FillOrder 2).
        byte[] data = [0x9E, 0x0B];

        Decoded decoded = Decode(data, new CcittDecoderOptions(Columns: 8, LeastSignificantBitFirst: true));

        AssertRows(["..###..#"], decoded, "literal lsb");
    }

    [TestMethod]
    public void LiteralRows_WithEncodedByteAlign_StartEachRowOnAByteBoundary()
    {
        // Row 1 ..###..# takes 13 bits and three padding bits; row 2 (white 8 "10011") starts at bit 16.
        byte[] data = [0x79, 0xD0, 0x98];

        Decoded decoded = Decode(data, new CcittDecoderOptions(Columns: 8, EncodedByteAlign: true));

        AssertRows(["..###..#", "........"], decoded, "literal aligned");
    }

    [TestMethod]
    public void RowWithPaddingBitsInTheLastByte_KeepsThemZero()
    {
        // 13 columns: two bytes per row, the last three bits of the second byte must stay zero (checked by ToPixels).
        Decoded decoded = Decode(Pack(CcittTestEncoder.EncodeRow(P("b13")), false), new CcittDecoderOptions(Columns: 13));

        AssertRows([P("b13")], decoded, "13 black");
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

                    string name = $"{testCase.Name} columns {fixture.Columns} lsb {lsb}";
                    AssertRows(fixture.Rows, decoded, name);
                    Assert.AreEqual(testCase.EndReason, decoded.EndReason, name + ": end reason");
                    Assert.AreEqual(fixture.Rows.Count, decoded.RowsRead, name + ": rows read");
                }
            }
        }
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
            CcittDecoderOptions options = WithColumns(testCase.Options, fixture.Columns, false) with { Rows = 3, EndOfBlock = false };

            Decoded decoded = Decode(Pack(encoded.Bits, false), options);

            AssertRows(fixture.Rows.Take(3).ToList(), decoded, testCase.Name);
            Assert.AreEqual(CcittEndReason.RowLimit, decoded.EndReason, testCase.Name);
        }
    }

    [TestMethod]
    public void Rows_AboveTheRowCount_EndsWithTheData()
    {
        Fixture fixture = s_fixtures[0];
        foreach (Case testCase in s_cases)
        {
            CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, testCase.Layout);
            CcittDecoderOptions options = WithColumns(testCase.Options, fixture.Columns, false) with { Rows = 50 };

            Decoded decoded = Decode(Pack(encoded.Bits, false), options);

            AssertRows(fixture.Rows, decoded, testCase.Name);
            Assert.AreEqual(testCase.EndReason, decoded.EndReason, testCase.Name);
        }
    }

    // ------------------------------------------------------------------ EOL, fill bits and RTC

    [TestMethod]
    public void Rtc_EndsTheBlock_AndWhatFollowsIsNotRead()
    {
        Fixture fixture = s_fixtures[0];
        CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, new(Eol: true, Rtc: 6));
        // Bits after the RTC that would decode as rows if they were read.
        string stream = encoded.Bits + CcittTestEncoder.Eol + CcittTestEncoder.EncodeRow(fixture.Rows[1]);

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 100, EndOfLine: true));

        AssertRows(fixture.Rows, decoded, "rtc");
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
    }

    [TestMethod]
    public void Rtc_WithFillBitsBetweenItsEols_EndsTheBlock()
    {
        Fixture fixture = s_fixtures[0];
        CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode(fixture.Rows, new(Eol: true, FillBeforeEol: 9, Rtc: 6));

        Decoded decoded = Decode(Pack(encoded.Bits, false), new CcittDecoderOptions(Columns: 100));

        AssertRows(fixture.Rows, decoded, "rtc with fill");
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
    }

    [TestMethod]
    public void Rtc_AloneIsAStreamOfNoRows()
    {
        string rtc = string.Concat(Enumerable.Repeat(CcittTestEncoder.Eol, 6));

        Decoded decoded = Decode(Pack(rtc, false), new CcittDecoderOptions(Columns: 100, EndOfLine: true));

        Assert.IsEmpty(decoded.Rows);
        Assert.AreEqual(CcittEndReason.EndOfBlock, decoded.EndReason);
    }

    [TestMethod]
    public void AnEolWithNothingAfterIt_EndsTheData()
    {
        Fixture fixture = s_fixtures[0];
        string stream = CcittTestEncoder.Encode(fixture.Rows, new(Eol: true)).Bits + CcittTestEncoder.Eol;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 100, EndOfLine: true));

        AssertRows(fixture.Rows, decoded, "trailing eol");
        Assert.AreEqual(CcittEndReason.EndOfData, decoded.EndReason);
    }

    [TestMethod]
    public void ZeroBitsAtTheEnd_AreFillAndNotARow()
    {
        Fixture fixture = s_fixtures[0];
        foreach (int fill in new[] { 1, 7, 8, 11, 12, 30, 64 })
        {
            foreach (bool eol in new[] { false, true })
            {
                string stream = CcittTestEncoder.Encode(fixture.Rows, new(Eol: eol)).Bits + new string('0', fill);

                Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 100, EndOfLine: eol));

                AssertRows(fixture.Rows, decoded, $"fill {fill} eol {eol}");
                Assert.AreEqual(CcittEndReason.EndOfData, decoded.EndReason);
            }
        }
    }

    [TestMethod]
    public void EndOfBlockFalse_ReadsExactlyTheRows_AndDoesNotLookForAnRtc()
    {
        Fixture fixture = s_fixtures[0];
        string stream = CcittTestEncoder.Encode(fixture.Rows, new(Eol: true, Rtc: 6)).Bits;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 100, Rows: 7, EndOfLine: true, EndOfBlock: false));

        AssertRows(fixture.Rows, decoded, "exact rows");
        Assert.AreEqual(CcittEndReason.RowLimit, decoded.EndReason);
    }

    [TestMethod]
    public void EndOfBlockFalse_WithoutRowLimit_TreatsAnRtcAsRowsWithoutData()
    {
        Fixture fixture = s_fixtures[0];
        string stream = CcittTestEncoder.Encode(fixture.Rows, new(Eol: true, Rtc: 6)).Bits;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 100, EndOfLine: true, EndOfBlock: false));

        // Seven rows, then each of the first five EOLs of the RTC stands before a "row" that is the next EOL.
        Assert.AreEqual(12, decoded.Rows.Count);
        CollectionAssert.AreEqual(fixture.Rows.ToList(), decoded.Rows.Take(7).ToList());
        Assert.IsTrue(decoded.Damages.Skip(7).All(static damage => damage == CcittDamage.RowTooShort));
        Assert.AreEqual(CcittEndReason.EndOfData, decoded.EndReason);
    }

    // ------------------------------------------------------------------ EOL required and missing

    [TestMethod]
    public void EndOfLineRequired_AMissingEol_DamagesTheRow_AndTheDecoderResynchronizes()
    {
        string good = CcittTestEncoder.EncodeRow(P("w4b6"));
        // The first row has no EOL before it; the second row has one.
        string stream = good + CcittTestEncoder.Eol + good + CcittTestEncoder.Eol;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10, EndOfLine: true));

        CollectionAssert.AreEqual(
            new[] { CcittRowStatus.Damaged, CcittRowStatus.Row, CcittRowStatus.EndOfData },
            decoded.Statuses);
        Assert.AreEqual(CcittDamage.MissingEol, decoded.Damages[0]);
        Assert.AreEqual(0L, decoded.DamagePositions[0]);
        Assert.AreEqual("..........", decoded.Rows[0]);
        Assert.AreEqual("....######", decoded.Rows[1]);
    }

    [TestMethod]
    public void EndOfLineNotRequired_AnEolBeforeTheFirstRow_IsAccepted()
    {
        string good = CcittTestEncoder.EncodeRow(P("w4b6"));
        string stream = CcittTestEncoder.Eol + good + good;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10));

        AssertRows(["....######", "....######"], decoded, "optional eol");
    }

    // ------------------------------------------------------------------ rows that over- and under-run the width

    [TestMethod]
    public void ARunPastTheWidth_DamagesTheRow_AndTheNextRowIsReadAfterItsEol()
    {
        // Width 10: white 5 then black 8 reaches 13. The black run is not drawn; the row after the next EOL is intact.
        string stream = CcittTestEncoder.Eol + CcittTestEncoder.EncodeRun(false, 5) + CcittTestEncoder.EncodeRun(true, 8)
            + CcittTestEncoder.Eol + CcittTestEncoder.EncodeRow(P("b10"));

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10, EndOfLine: true));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Damaged, CcittRowStatus.Row, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual(CcittDamage.RowTooLong, decoded.Damages[0]);
        Assert.AreEqual(12L + CcittTestEncoder.EncodeRun(false, 5).Length, decoded.DamagePositions[0]);
        Assert.AreEqual("..........", decoded.Rows[0]);
        Assert.AreEqual("##########", decoded.Rows[1]);
    }

    [TestMethod]
    public void AMakeUpRunPastTheWidth_IsRowTooLong()
    {
        // Width 100, a white run of 128 (make-up 128 + terminating 0).
        string stream = CcittTestEncoder.Eol + CcittTestEncoder.EncodeRun(false, 128) + CcittTestEncoder.Eol + CcittTestEncoder.EncodeRow(P("w100"));

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 100, EndOfLine: true));

        Assert.AreEqual(CcittRowStatus.Damaged, decoded.Statuses[0]);
        Assert.AreEqual(CcittDamage.RowTooLong, decoded.Damages[0]);
        Assert.AreEqual(CcittRowStatus.Row, decoded.Statuses[1]);
        Assert.AreEqual(P("w100"), decoded.Rows[1]);
    }

    [TestMethod]
    public void AnEolBeforeTheWidthIsReached_DamagesTheRow_AndKeepsTheRunsDecodedSoFar()
    {
        string stream = CcittTestEncoder.Eol + CcittTestEncoder.EncodeRun(false, 3) + CcittTestEncoder.EncodeRun(true, 2)
            + CcittTestEncoder.Eol + CcittTestEncoder.EncodeRow(P("w4b6"));

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10, EndOfLine: true));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Damaged, CcittRowStatus.Row, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual(CcittDamage.RowTooShort, decoded.Damages[0]);
        Assert.AreEqual("...##.....", decoded.Rows[0]);
        Assert.AreEqual("....######", decoded.Rows[1]);
    }

    [TestMethod]
    public void BitsThatAreNoCode_DamageTheRow_WithTheirPosition()
    {
        // After "white 3" come eight zero bits and ones: no code of the black table starts with them, and it is no EOL.
        string stream = CcittTestEncoder.Eol + CcittTestEncoder.EncodeRun(false, 3) + "000000001111" + CcittTestEncoder.Eol
            + CcittTestEncoder.EncodeRow(P("w4b6"));

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10, EndOfLine: true));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Damaged, CcittRowStatus.Row, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual(CcittDamage.InvalidCode, decoded.Damages[0]);
        Assert.AreEqual(12L + CcittTestEncoder.EncodeRun(false, 3).Length, decoded.DamagePositions[0]);
        Assert.AreEqual("....######", decoded.Rows[1]);
    }

    [TestMethod]
    public void DamageInAStreamWithoutEols_DropsTheRestOfTheData()
    {
        string good = CcittTestEncoder.EncodeRow(P("w4b6"));
        string stream = good + CcittTestEncoder.EncodeRun(false, 3) + "000000001111" + good;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Row, CcittRowStatus.Damaged, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual("...", decoded.Rows[1][..3]);
    }

    [TestMethod]
    public void DamageInAStreamThatHadAnEol_ResynchronizesEvenWhenEndOfLineIsNotSet()
    {
        string good = CcittTestEncoder.EncodeRow(P("w4b6"));
        string stream = CcittTestEncoder.Eol + good + CcittTestEncoder.EncodeRun(false, 3) + "000000001111" + CcittTestEncoder.Eol + good;

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Row, CcittRowStatus.Damaged, CcittRowStatus.Row, CcittRowStatus.EndOfData }, decoded.Statuses);
    }

    [TestMethod]
    public void DataThatEndsInsideARow_IsTruncated_AndKeepsTheRunsSoFar()
    {
        string good = CcittTestEncoder.EncodeRow(P("w4b6"));
        // White 4, then the first bits of a black code only.
        string stream = good + CcittTestEncoder.EncodeRun(false, 4) + "0000";

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10));

        CollectionAssert.AreEqual(new[] { CcittRowStatus.Row, CcittRowStatus.Truncated, CcittRowStatus.EndOfData }, decoded.Statuses);
        Assert.AreEqual("..........", decoded.Rows[1]);
        Assert.AreEqual(CcittEndReason.EndOfData, decoded.EndReason);
    }

    [TestMethod]
    public void ABlackRunBeforeTruncation_IsKept()
    {
        string stream = CcittTestEncoder.EncodeRun(false, 2) + CcittTestEncoder.EncodeRun(true, 3) + CcittTestEncoder.EncodeRun(false, 1)[..2];

        Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 10));

        Assert.AreEqual(CcittRowStatus.Truncated, decoded.Statuses[0]);
        Assert.AreEqual("..###.....", decoded.Rows[0]);
    }

    // ------------------------------------------------------------------ byte alignment

    [TestMethod]
    public void EncodedByteAlign_WithRowsStartingWithAnExtendedMakeUpCode_IsNotTakenForFillAndAnEol()
    {
        // A byte-aligned row that starts with seven zeros and a one (white make-up 1792 and up) after up to seven padding zeros looks
        // like fill and an EOL when the EOL is optional; the reader aligns first, so it is read as a row.
        int pads = 0;
        for (int tail = 1; tail <= 40; tail++)
        {
            string first = P("w1b" + tail + "w" + (2599 - tail));
            string second = P("w1800b800");
            CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode([first, second], new(AlignRows: true));
            int padding = (8 - (encoded.RowEnds[0] % 8)) % 8;
            pads |= 1 << padding;

            Decoded decoded = Decode(Pack(encoded.Bits, false), new CcittDecoderOptions(Columns: 2600, EncodedByteAlign: true));

            AssertRows([first, second], decoded, "tail " + tail);
        }

        Assert.AreNotEqual(0, pads & 0xF0, "The test did not cover a padding of four to seven bits, the case that looks like an EOL.");
    }

    [TestMethod]
    public void ByteAlignedRowsWithoutEol_NeverTakeZeroBitsForAnEol()
    {
        string first = P("w1b1w2598");
        string second = P("w1800b800");
        CcittTestEncoder.Encoded encoded = CcittTestEncoder.Encode([first, second], new(AlignRows: true));

        Decoded decoded = Decode(Pack(encoded.Bits, false), new CcittDecoderOptions(Columns: 2600, ByteAlignedRowsWithoutEol: true));

        AssertRows([first, second], decoded, "aligned without eol");
    }

    [TestMethod]
    public void EndOfLineRequiredWithAlignment_ReadsFillBitsBeforeTheEol_AndDataAfterIt()
    {
        Fixture fixture = s_fixtures[0];
        foreach (bool aligned in new[] { false, true })
        {
            string stream = CcittTestEncoder.Encode(fixture.Rows, aligned ? new(Eol: true, AlignEol: true) : new(Eol: true, FillBeforeEol: 5)).Bits;

            Decoded decoded = Decode(Pack(stream, false), new CcittDecoderOptions(Columns: 100, EndOfLine: true, EncodedByteAlign: aligned));

            AssertRows(fixture.Rows, decoded, "aligned " + aligned);
        }
    }

    // ------------------------------------------------------------------ truncation at every bit

    [TestMethod]
    public void Truncation_AtEveryBit_KeepsTheCompleteRows_InEveryLayout()
    {
        Fixture fixture = s_fixtures[0];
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

                if (complete == fixture.Rows.Count)
                {
                    Assert.AreEqual(complete, decoded.Rows.Count, name + ": no row beyond the last");
                }
            }
        }
    }

    [TestMethod]
    public void Truncation_AtEveryByte_InBothFillOrders_NeverReadsPastTheData()
    {
        Fixture fixture = s_fixtures[1];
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

    // ------------------------------------------------------------------ the decoder as a unit

    [TestMethod]
    public void RandomData_NeverEscapesTheBuffer_AndAlwaysEnds()
    {
        Random random = new(20261211);
        for (int iteration = 0; iteration < 3000; iteration++)
        {
            byte[] data = new byte[random.Next(0, 80)];
            random.NextBytes(data);
            if (iteration % 3 == 0)
            {
                // Mostly zero bytes make long fill and EOL-like runs.
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] = random.Next(4) == 0 ? data[i] : (byte)0;
                }
            }

            CcittDecoderOptions options = new(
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
    public void SetBlackRun_MatchesAPixelByPixelFill_ForEveryStartAndLength()
    {
        for (int start = 0; start < 40; start++)
        {
            for (int length = 0; length <= 40; length++)
            {
                byte[] row = new byte[10];
                CcittDecoder.SetBlackRun(row, start, length);

                for (int x = 0; x < 80; x++)
                {
                    int expected = x >= start && x < start + length ? 1 : 0;
                    Assert.AreEqual(expected, (row[x >> 3] >> (7 - (x & 7))) & 1, $"start {start} length {length} pixel {x}");
                }
            }
        }
    }

    [TestMethod]
    public void TwoDimensionalModes_AreNotDecodedYet()
    {
        byte[] row = new byte[4];
        foreach (int k in new[] { -1, 1, 4 })
        {
            CcittDecoder decoder = new([0x80], new CcittDecoderOptions(K: k, Columns: 8));

            Assert.AreEqual(CcittRowStatus.Unsupported, decoder.ReadRow(row));
            Assert.AreEqual(0L, decoder.BitPosition);
        }
    }

    [TestMethod]
    public void Constructor_RejectsAWidthBelowOneAndANegativeRowCount()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new CcittDecoder([], new CcittDecoderOptions(Columns: 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new CcittDecoder([], new CcittDecoderOptions(Columns: -5)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new CcittDecoder([], new CcittDecoderOptions(Rows: -1)));
    }

    [TestMethod]
    public void RowBuffer_ShorterThanTheRow_IsRefused()
    {
        byte[] shortBuffer = new byte[1];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            CcittDecoder decoder = new([0x79, 0xD0], new CcittDecoderOptions(Columns: 9));
            _ = decoder.ReadRow(shortBuffer);
        });
    }

    [TestMethod]
    public void RowBytes_OfTheWidestRow_DoesNotOverflow()
    {
        CcittDecoder decoder = new([], new CcittDecoderOptions(Columns: int.MaxValue));

        Assert.AreEqual(268_435_456, decoder.RowBytes);
    }

    [TestMethod]
    public void EmptyData_IsAStreamOfNoRows()
    {
        Decoded decoded = Decode([], new CcittDecoderOptions(Columns: 100));

        Assert.IsEmpty(decoded.Rows);
        Assert.AreEqual(CcittEndReason.EndOfData, decoded.EndReason);
    }

    [TestMethod]
    public void AfterTheEnd_EveryCallReturnsEndOfData()
    {
        CcittDecoder decoder = new([], new CcittDecoderOptions(Columns: 8));
        byte[] row = new byte[1];

        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(CcittRowStatus.EndOfData, decoder.ReadRow(row));
        }
    }
}
