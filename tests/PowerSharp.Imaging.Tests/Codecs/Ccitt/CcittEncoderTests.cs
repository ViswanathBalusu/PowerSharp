// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>
/// Tests of the CCITT encoder (T14.21.05, FR-IMG-351, TR-IMG-025): its streams equal, bit for bit, what the test encoder builds from the
/// T.4 and T.6 tables in every layout, equal hand-derived literal streams, and decode back to the same rows through the decoder for Group 4,
/// Group 3 one-dimensional and two-dimensional, and modified Huffman rows, with every alignment, EOL, end-of-block and fill-order setting.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-351")]
[Requirement("TR-IMG-025")]
public sealed class CcittEncoderTests
{
    private static readonly List<Fixture> s_fixtures = BuildFixtures();

    private sealed record Fixture(string Name, int Columns, IReadOnlyList<string> Rows);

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
            new("very-wide", 5200, [P("w5200"), P("b5200"), P("w2433b2767"), P("w2433b2767"), P("w2430b1w2769")]),
            new("narrow-13", 13, [P("w13"), P("b6w7"), P("w1b11w1"), P("b13"), P("b13"), P("w13")]),
            new("one-column", 1, [P("w1"), P("b1"), P("b1"), P("w1")]),
            new("seven-columns", 7, [P("b7"), P("w3b1w3"), P("w2b3w2"), P("b1w5b1"), P("w7")]),
            new("eight-columns", 8, [P("w8"), P("b8"), P("w4b4"), P("b4w4"), P("w1b1w1b1w1b1w1b1")]),
            new("alternating", 70, [P(string.Concat(Enumerable.Repeat("w1b1", 35))), P(string.Concat(Enumerable.Repeat("b1w1", 35)))]),
            new("one-row", 40, [P("w10b20w10")]),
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

    // Rows of runs with lengths between 1 and about twice the mean; a row is often the row before with a few runs moved, as in a scan.
    private static List<string> RandomBitmap(Random random, int width, int rows, int meanRun)
    {
        List<string> bitmap = [];
        string previous = new('.', width);
        for (int y = 0; y < rows; y++)
        {
            string row;
            if (y > 0 && random.Next(3) != 0)
            {
                char[] pixels = previous.ToCharArray();
                int edits = random.Next(1, 4);
                for (int e = 0; e < edits; e++)
                {
                    int at = random.Next(width);
                    int length = random.Next(1, Math.Max(2, meanRun));
                    char colour = random.Next(2) == 0 ? '#' : '.';
                    for (int x = at; x < Math.Min(width, at + length); x++)
                    {
                        pixels[x] = colour;
                    }
                }

                row = new string(pixels);
            }
            else
            {
                StringBuilder text = new(width);
                bool black = random.Next(2) == 0;
                while (text.Length < width)
                {
                    int run = Math.Min(width - text.Length, 1 + random.Next(Math.Max(1, 2 * meanRun)));
                    text.Append(black ? '#' : '.', run);
                    black = !black;
                }

                row = text.ToString();
            }

            bitmap.Add(row);
            previous = row;
        }

        return bitmap;
    }

    private static byte[] ToPacked(IReadOnlyList<string> rows, int columns)
    {
        int rowBytes = (columns + 7) / 8;
        byte[] packed = new byte[rowBytes * rows.Count];
        for (int y = 0; y < rows.Count; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                if (rows[y][x] == '#')
                {
                    packed[(y * rowBytes) + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                }
            }
        }

        return packed;
    }

    private static string ToPixels(ReadOnlySpan<byte> row, int columns)
    {
        StringBuilder pixels = new(columns);
        for (int x = 0; x < columns; x++)
        {
            pixels.Append(((row[x >> 3] >> (7 - (x & 7))) & 1) == 1 ? '#' : '.');
        }

        return pixels.ToString();
    }

    // The layout of the test encoder (built from the standard's tables) that the stream of these parameters has.
    private static CcittTestEncoder.Layout OracleLayout(CcittDecoderOptions options)
    {
        bool align = options.EncodedByteAlign;
        if (options.K < 0)
        {
            return new(Group4: true, AlignRows: align, Rtc: options.EndOfBlock ? 2 : 0);
        }

        if (options.K == 0 && options.ByteAlignedRowsWithoutEol)
        {
            return new(AlignRows: true);
        }

        int rtc = options.EndOfBlock ? 6 : 0;
        return options.EndOfLine
            ? new(Eol: true, PadAfterEol: align, Rtc: rtc, K: options.K)
            : new(AlignRows: align, Rtc: rtc, K: options.K);
    }

    // The bits of the test encoder for the parameters. Rows that are aligned and have no EOL put their RTC on a byte boundary (fill bits
    // before the first EOL, and every EOL padded like the rows), which the decoder needs and the layouts of the test encoder do not have; it is added here by hand.
    private static string OracleBits(IReadOnlyList<string> rows, CcittDecoderOptions options)
    {
        CcittTestEncoder.Layout layout = OracleLayout(options);
        if (options.K < 0 || options.ByteAlignedRowsWithoutEol || options.EndOfLine || !options.EncodedByteAlign || !options.EndOfBlock)
        {
            return CcittTestEncoder.Encode(rows, layout).Bits;
        }

        StringBuilder bits = new(CcittTestEncoder.Encode(rows, layout with { Rtc = 0 }).Bits);
        while (bits.Length % 8 != 0)
        {
            bits.Append('0');
        }

        string tag = options.K > 0 ? "1" : string.Empty;
        for (int i = 0; i < 6; i++)
        {
            bits.Append(CcittTestEncoder.Eol).Append(tag);
            while (bits.Length % 8 != 0)
            {
                bits.Append('0');
            }
        }

        return bits.ToString();
    }

    private static IEnumerable<CcittDecoderOptions> OptionMatrix(int columns)
    {
        foreach (int k in new[] { -1, 0, 1, 4 })
        {
            foreach (bool align in new[] { false, true })
            {
                foreach (bool eol in new[] { false, true })
                {
                    foreach (bool eob in new[] { false, true })
                    {
                        yield return new CcittDecoderOptions(K: k, Columns: columns, EncodedByteAlign: align, EndOfLine: eol, EndOfBlock: eob);
                    }
                }
            }
        }

        yield return new CcittDecoderOptions(K: 0, Columns: columns, ByteAlignedRowsWithoutEol: true, EndOfBlock: false);
    }

    private static string Describe(CcittDecoderOptions o, string fixture)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{fixture}: K={o.K} align={o.EncodedByteAlign} eol={o.EndOfLine} eob={o.EndOfBlock} mh={o.ByteAlignedRowsWithoutEol} lsb={o.LeastSignificantBitFirst} rows={o.Rows}");
    }

    private static List<string> DecodeAll(byte[] data, CcittDecoderOptions options, out List<CcittRowStatus> statuses)
    {
        CcittDecoder decoder = new(data, options);
        byte[] buffer = new byte[decoder.RowBytes];
        List<string> rows = [];
        statuses = [];
        long guard = (data.LongLength * 8) + 8;
        for (long call = 0; call <= guard; call++)
        {
            CcittRowStatus status = decoder.ReadRow(buffer);
            if (status == CcittRowStatus.EndOfData)
            {
                return rows;
            }

            statuses.Add(status);
            rows.Add(ToPixels(buffer, options.Columns));
        }

        Assert.Fail("The decoder does not end.");
        return rows;
    }

    [TestMethod]
    public void Encode_EveryLayout_EqualsTheStreamOfTheTestEncoderBitForBit()
    {
        foreach (Fixture fixture in s_fixtures)
        {
            byte[] packed = ToPacked(fixture.Rows, fixture.Columns);
            foreach (CcittDecoderOptions options in OptionMatrix(fixture.Columns))
            {
                byte[] actual = CcittEncoder.Encode(packed, fixture.Rows.Count, options);
                CollectionAssert.AreEqual(CcittTestBits.Pack(OracleBits(fixture.Rows, options)), actual, Describe(options, fixture.Name));
            }
        }
    }

    [TestMethod]
    public void Encode_EveryLayout_DecodesToTheSameRows()
    {
        foreach (Fixture fixture in s_fixtures)
        {
            byte[] packed = ToPacked(fixture.Rows, fixture.Columns);
            foreach (CcittDecoderOptions options in OptionMatrix(fixture.Columns))
            {
                byte[] data = CcittEncoder.Encode(packed, fixture.Rows.Count, options);
                foreach (int rows in new[] { 0, fixture.Rows.Count })
                {
                    CcittDecoderOptions decodeOptions = options with { Rows = rows };
                    string name = Describe(decodeOptions, fixture.Name);
                    List<string> decoded = DecodeAll(data, decodeOptions, out List<CcittRowStatus> statuses);
                    CollectionAssert.AreEqual(fixture.Rows.ToList(), decoded, name);
                    Assert.IsTrue(statuses.All(static s => s == CcittRowStatus.Row), name + ": statuses " + string.Join(",", statuses));
                }
            }
        }
    }

    [TestMethod]
    public void Encode_LeastSignificantBitFirst_IsTheMostSignificantStreamWithEveryByteReversed()
    {
        foreach (Fixture fixture in s_fixtures.Where(static f => f.Columns <= 257))
        {
            byte[] packed = ToPacked(fixture.Rows, fixture.Columns);
            foreach (CcittDecoderOptions options in OptionMatrix(fixture.Columns))
            {
                byte[] expected = CcittTestBits.Pack(OracleBits(fixture.Rows, options), leastSignificantBitFirst: true);
                CcittDecoderOptions lsb = options with { LeastSignificantBitFirst = true };
                byte[] data = CcittEncoder.Encode(packed, fixture.Rows.Count, lsb);
                CollectionAssert.AreEqual(expected, data, Describe(lsb, fixture.Name));
                List<string> decoded = DecodeAll(data, lsb with { Rows = fixture.Rows.Count }, out _);
                CollectionAssert.AreEqual(fixture.Rows.ToList(), decoded, Describe(lsb, fixture.Name));
            }
        }
    }

    [TestMethod]
    public void Encode_Group4OfOneRow_IsTheStreamDerivedByHand()
    {
        // "..####..": from the imaginary white line a1 = 2 and b1 = 8 are more than three apart, so horizontal mode 001 with a white run
        // of 2 (0111) and a black run of 4 (011); a0 = 6 is white, a1 = b1 = 8 gives V0 (1). Then EOFB.
        byte[] data = CcittEncoder.Encode(ToPacked([P("w2b4w2")], 8), 1, new CcittDecoderOptions(K: -1, Columns: 8));

        CollectionAssert.AreEqual(CcittTestBits.Pack("00101110111" + "000000000001" + "000000000001"), data);
    }

    [TestMethod]
    public void Encode_Group4WithPassAndVerticalModes_IsTheStreamDerivedByHand()
    {
        // Row 1 against row 0 ("..####.." has changes 2 and 6): all white means a1 = 8, b1 = 2, b2 = 6 < a1, so pass mode (0001) moves a0 to 6;
        // there is no change to black right of 6, so b1 = 8 = a1 and V0 (1) ends the row.
        byte[] data = CcittEncoder.Encode(ToPacked([P("w2b4w2"), P("w8")], 8), 2, new CcittDecoderOptions(K: -1, Columns: 8, EndOfBlock: false));

        CollectionAssert.AreEqual(CcittTestBits.Pack("00101110111" + "00011"), data);
    }

    [TestMethod]
    public void Encode_Group4OfRepeatedRows_UsesVerticalZeroForEveryChange()
    {
        // "..##...." twice: the second row is three V0 (1 1 1).
        byte[] data = CcittEncoder.Encode(ToPacked([P("w2b2w4"), P("w2b2w4")], 8), 2, new CcittDecoderOptions(K: -1, Columns: 8, EndOfBlock: false));

        CollectionAssert.AreEqual(CcittTestBits.Pack("0010111111" + "111"), data);
    }

    [TestMethod]
    public void Encode_VerticalOffsets_UseTheSevenVerticalCodes()
    {
        // The reference row has its black run at 10..13; the row below moves its edges by -3..+3 (VL3 .. VR3).
        string reference = P("w10b4w10");
        var cases = new (string Row, string Codes)[]
        {
            (P("w7b4w13"), "0000010" + "0000010"),
            (P("w8b4w12"), "000010" + "000010"),
            (P("w9b4w11"), "010" + "010"),
            (P("w11b4w9"), "011" + "011"),
            (P("w12b4w8"), "000011" + "000011"),
            (P("w13b4w7"), "0000011" + "0000011"),
        };

        foreach ((string row, string codes) in cases)
        {
            byte[] data = CcittEncoder.Encode(ToPacked([reference, row], 24), 2, new CcittDecoderOptions(K: -1, Columns: 24, EndOfBlock: false));
            string first = CcittTestEncoder.EncodeRow2D(new string('.', 24), reference);
            string expected = first + codes + "1";
            CollectionAssert.AreEqual(CcittTestBits.Pack(expected), data, row);
        }
    }

    [TestMethod]
    public void Encode_ModifiedHuffmanRowsWithoutEol_IsTheStreamDerivedByHand()
    {
        // Row "#.......": white run 0 (00110101), black run 1 (010), white run 7 (1111): 15 bits, then padding to the byte boundary; the
        // second row "........" is the white run 8 (10011) starting on a byte boundary.
        byte[] data = CcittEncoder.Encode(
            ToPacked([P("b1w7"), P("w8")], 8),
            2,
            new CcittDecoderOptions(K: 0, Columns: 8, ByteAlignedRowsWithoutEol: true, EndOfBlock: false));

        CollectionAssert.AreEqual(CcittTestBits.Pack("00110101" + "010" + "1111" + "0" + "10011"), data);
    }

    [TestMethod]
    public void Encode_Group3OneDimensionalWithEolAndRtc_IsTheStreamDerivedByHand()
    {
        string eol = "000000000001";
        byte[] data = CcittEncoder.Encode(
            ToPacked([P("b1w7")], 8),
            1,
            new CcittDecoderOptions(K: 0, Columns: 8, EndOfLine: true));

        CollectionAssert.AreEqual(CcittTestBits.Pack(eol + "00110101" + "010" + "1111" + string.Concat(Enumerable.Repeat(eol, 6))), data);
    }

    [TestMethod]
    public void Encode_Group3OneDimensionalWithByteAlignment_PadsAfterEveryEol()
    {
        string eol = "000000000001";
        byte[] data = CcittEncoder.Encode(
            ToPacked([P("w8")], 8),
            1,
            new CcittDecoderOptions(K: 0, Columns: 8, EndOfLine: true, EncodedByteAlign: true, EndOfBlock: false));

        // EOL (12 bits) + 4 pad bits, then the white run 8 (10011) and 3 pad bits.
        CollectionAssert.AreEqual(CcittTestBits.Pack(eol + "0000" + "10011"), data);
    }

    [TestMethod]
    public void Encode_Group3TwoDimensional_WritesTheTagBitsAfterTheEols()
    {
        string eol = "000000000001";
        byte[] data = CcittEncoder.Encode(
            ToPacked([P("w2b4w2"), P("w2b4w2")], 8),
            2,
            new CcittDecoderOptions(K: 2, Columns: 8, EndOfLine: true, EndOfBlock: false));

        // Row 0 one-dimensional (tag 1): white 2, black 4, white 2. Row 1 two-dimensional (tag 0): V0 V0 V0.
        string expected = eol + "1" + "0111" + "011" + "0111" + eol + "0" + "111";
        CollectionAssert.AreEqual(CcittTestBits.Pack(expected), data);
    }

    [TestMethod]
    public void Encode_RunsBeyondTheMakeUpRange_UseSeveralExtendedMakeUpCodes()
    {
        // 6000 white pixels = 2560 + 2560 + 832 + 48: the white make-up code of 2560 (000000011111) twice, the white make-up code of 832
        // (011010010) and the white terminating code of 48 (00001011).
        byte[] data = CcittEncoder.Encode(ToPacked([P("w6000")], 6000), 1, new CcittDecoderOptions(K: 0, Columns: 6000, EndOfBlock: false));

        CollectionAssert.AreEqual(CcittTestBits.Pack("000000011111" + "000000011111" + "011010010" + "00001011"), data);
    }

    [TestMethod]
    public void Encode_BitsPastTheWidth_AreIgnored()
    {
        byte[] clean = ToPacked([P("w3b4w2"), P("b5w4")], 9);
        byte[] dirty = (byte[])clean.Clone();
        dirty[1] |= 0x7F;
        dirty[3] |= 0x7F;
        foreach (CcittDecoderOptions options in OptionMatrix(9))
        {
            CollectionAssert.AreEqual(
                CcittEncoder.Encode(clean, 2, options),
                CcittEncoder.Encode(dirty, 2, options),
                Describe(options, "dirty padding"));
        }
    }

    [TestMethod]
    public void Encode_MoreDataThanRows_ReadsOnlyTheRowsAsked()
    {
        byte[] packed = ToPacked([P("w3b4w1"), P("b8"), P("w8")], 8);
        CcittDecoderOptions options = new(K: -1, Columns: 8);

        CollectionAssert.AreEqual(CcittEncoder.Encode(packed.AsSpan(0, 2), 2, options), CcittEncoder.Encode(packed, 2, options));
    }

    [TestMethod]
    public void Encode_NoRows_WritesOnlyTheEndOfBlock()
    {
        string eol = "000000000001";
        CollectionAssert.AreEqual(CcittTestBits.Pack(eol + eol), CcittEncoder.Encode([], 0, new CcittDecoderOptions(K: -1, Columns: 8)));
        CollectionAssert.AreEqual(CcittTestBits.Pack(string.Concat(Enumerable.Repeat(eol, 6))), CcittEncoder.Encode([], 0, new CcittDecoderOptions(K: 0, Columns: 8)));
        CollectionAssert.AreEqual(CcittTestBits.Pack(string.Concat(Enumerable.Repeat(eol + "1", 6))), CcittEncoder.Encode([], 0, new CcittDecoderOptions(K: 3, Columns: 8)));
        Assert.IsEmpty(CcittEncoder.Encode([], 0, new CcittDecoderOptions(K: 0, Columns: 8, ByteAlignedRowsWithoutEol: true)));
        Assert.IsEmpty(CcittEncoder.Encode([], 0, new CcittDecoderOptions(K: -1, Columns: 8, EndOfBlock: false)));
    }

    [TestMethod]
    public void Encode_ArgumentsOutOfRange_Throw()
    {
        byte[] row = new byte[2];
        Assert.Throws<ArgumentOutOfRangeException>(() => CcittEncoder.Encode(row, 1, new CcittDecoderOptions(Columns: 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => CcittEncoder.Encode(row, -1, new CcittDecoderOptions(Columns: 8)));
        Assert.Throws<ArgumentOutOfRangeException>(() => CcittEncoder.Encode(row, 3, new CcittDecoderOptions(Columns: 8)));
        Assert.Throws<ArgumentOutOfRangeException>(() => CcittEncoder.Encode(row, 1, new CcittDecoderOptions(Columns: 17)));
    }

    [TestMethod]
    public void Encode_CanceledToken_Throws()
    {
        using CancellationTokenSource source = new();
        source.Cancel();
        byte[] row = new byte[1];

        Assert.Throws<OperationCanceledException>(() => CcittEncoder.Encode(row, 1, new CcittDecoderOptions(K: -1, Columns: 8), source.Token));
    }

    [TestMethod]
    public void Encode_ALargeScanLikePage_RoundTripsInGroup4AndGroup3()
    {
        const int Columns = 1728;
        const int Rows = 300;
        Random random = new(7);
        List<string> rows = RandomBitmap(random, Columns, Rows, 40);
        byte[] packed = ToPacked(rows, Columns);

        foreach (int k in new[] { -1, 0, 4 })
        {
            CcittDecoderOptions options = new(K: k, Columns: Columns, EndOfLine: k >= 0);
            byte[] data = CcittEncoder.Encode(packed, Rows, options);
            List<string> decoded = DecodeAll(data, options, out _);
            CollectionAssert.AreEqual(rows, decoded, "K=" + k.ToString(CultureInfo.InvariantCulture));
            Assert.IsLessThan(packed.Length, data.Length, "The page does not compress, K=" + k.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Encode_Group4_IsSmallerThanGroup3OneDimensionalForSimilarRows()
    {
        var rows = Enumerable.Repeat(P("w100b50w100b30w120"), 40).ToList();
        byte[] packed = ToPacked(rows, 400);

        int g4 = CcittEncoder.Encode(packed, rows.Count, new CcittDecoderOptions(K: -1, Columns: 400)).Length;
        int g3 = CcittEncoder.Encode(packed, rows.Count, new CcittDecoderOptions(K: 0, Columns: 400)).Length;

        Assert.IsLessThan(g3, g4);
    }
}
