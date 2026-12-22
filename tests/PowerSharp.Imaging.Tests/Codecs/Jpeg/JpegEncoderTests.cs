// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the baseline JPEG encoder (T14.03.06, FR-IMG-270..274, NFR-IMG-010, TR-IMG-008): the tables of annex K, the segments and their
/// order, the forward DCT against a double-precision transform, the Huffman tables of annex K.2, restart intervals, byte stuffing, alpha
/// flattening, determinism and the round trip through the decoder. The expectations come from T.81, JFIF and the spec, not from the encoder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-270")]
public sealed class JpegEncoderTests
{
    // The luminance table at quality 75 (scale 50) in natural order: floor((base × 50 + 50) ÷ 100) of table K.1.
    private static readonly int[] s_luminanceQuality75 =
    [
        8, 6, 5, 8, 12, 20, 26, 31,
        6, 6, 7, 10, 13, 29, 30, 28,
        7, 7, 8, 12, 20, 29, 35, 28,
        7, 9, 11, 15, 26, 44, 40, 31,
        9, 11, 19, 28, 34, 55, 52, 39,
        12, 18, 28, 32, 41, 52, 57, 46,
        25, 32, 39, 44, 52, 61, 60, 51,
        36, 46, 48, 49, 56, 50, 52, 50,
    ];

    private static readonly int[] s_zigzag =
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    ];

    public static IEnumerable<object[]> Subsamplings =>
    [
        [ChromaSubsampling.Yuv444],
        [ChromaSubsampling.Yuv422],
        [ChromaSubsampling.Yuv420],
    ];

    // The SHA-256 of the bytes of fixed configurations: the encoder uses integer arithmetic only, so they hold on every platform.
    private static readonly Dictionary<string, string> s_goldenHashes = new(StringComparer.Ordinal)
    {
        ["rgb-420-q90"] = "e607073cd9824a4b0d57f9fe09dbbd3c47fc8c239937349da2ccb469ed753973",
        ["rgb-444-q75-optimized"] = "d431d2e3d603d3e0f0657f2d19100a9dbae156068403b80a7b8dc56530e2da0c",
        ["gray-q50-restart"] = "0c2ca150807263ed9dbf5caf0d0e551a28d387ae64445100dcea10346a34d075",
        ["rgb-422-q25-restart-dpi"] = "1d59f6c4daaa089d280c350dae7e9ef7eb6e89e9d30f6662630162263168c4dc",
    };

    // ---- Tables (FR-IMG-271) ----

    [TestMethod]
    [Requirement("FR-IMG-271")]
    public void Scale_QualityOne_GivesTheMaximumEntries()
    {
        ushort[] table = new ushort[64];

        JpegStandardTables.Scale(JpegStandardTables.LuminanceQuantization, 1, table);
        Assert.IsTrue(table.All(static v => v == 255));

        JpegStandardTables.Scale(JpegStandardTables.ChrominanceQuantization, 1, table);
        Assert.IsTrue(table.All(static v => v == 255));
    }

    [TestMethod]
    [Requirement("FR-IMG-271")]
    public void Scale_QualityFifty_IsTheTableOfAnnexK()
    {
        ushort[] luminance = new ushort[64];
        ushort[] chrominance = new ushort[64];

        JpegStandardTables.Scale(JpegStandardTables.LuminanceQuantization, 50, luminance);
        JpegStandardTables.Scale(JpegStandardTables.ChrominanceQuantization, 50, chrominance);

        // Annex K.1 in natural order, typed again here from table K.1 and K.2 (first row, diagonal and last row).
        int[] luminanceNatural = [16, 11, 10, 16, 24, 40, 51, 61];
        int[] chrominanceNatural = [17, 18, 24, 47, 99, 99, 99, 99];
        for (int i = 0; i < 8; i++)
        {
            Assert.AreEqual(luminanceNatural[i], luminance[Array.IndexOf(s_zigzag, i)], "luminance " + i);
            Assert.AreEqual(chrominanceNatural[i], chrominance[Array.IndexOf(s_zigzag, i)], "chrominance " + i);
        }

        Assert.AreEqual(99, luminance[Array.IndexOf(s_zigzag, 63)]);
        Assert.AreEqual(99, chrominance[Array.IndexOf(s_zigzag, 63)]);
        Assert.AreEqual(120, luminance[Array.IndexOf(s_zigzag, 54)]);
        Assert.AreEqual(109, luminance[Array.IndexOf(s_zigzag, 37)]);
    }

    [TestMethod]
    [Requirement("FR-IMG-271")]
    public void Scale_QualityTwentyFive_RoundsTheExactQuotient()
    {
        ushort[] table = new ushort[64];

        JpegStandardTables.Scale(JpegStandardTables.LuminanceQuantization, 25, table);

        // scale = 5000 ÷ 25 = 200: floor((base × 200 + 50) ÷ 100) = 2 × base, so the table is twice table K.1 before the clamp.
        for (int k = 0; k < 64; k++)
        {
            int natural = s_zigzag[k];
            Assert.AreEqual(Math.Min(255, 2 * KnownLuminance(natural)), table[k], "k = " + k);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-271")]
    public void Scale_QualityThirty_UsesTheExactQuotientOfScale()
    {
        ushort[] table = new ushort[64];

        JpegStandardTables.Scale(JpegStandardTables.LuminanceQuantization, 30, table);

        // 5000 ÷ 30 = 166.67: floor((16 × 166.67 + 50) ÷ 100) = floor(27.17) = 27, floor((11 × 166.67 + 50) ÷ 100) = floor(18.83) = 18.
        Assert.AreEqual(27, table[0]);
        Assert.AreEqual(18, table[1]);
        Assert.AreEqual(Math.Floor(((99 * 5000.0 / 30) + 50) / 100), (double)table[63]);
    }

    [TestMethod]
    [Requirement("FR-IMG-271")]
    public void Scale_QualitySeventyFive_IsTheFamousTable()
    {
        ushort[] table = new ushort[64];

        JpegStandardTables.Scale(JpegStandardTables.LuminanceQuantization, 75, table);

        for (int k = 0; k < 64; k++)
        {
            Assert.AreEqual(s_luminanceQuality75[s_zigzag[k]], table[k], "k = " + k);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-271")]
    public void Scale_QualityHundred_GivesOnes()
    {
        ushort[] table = new ushort[64];

        JpegStandardTables.Scale(JpegStandardTables.LuminanceQuantization, 100, table);
        Assert.IsTrue(table.All(static v => v == 1));

        JpegStandardTables.Scale(JpegStandardTables.ChrominanceQuantization, 100, table);
        Assert.IsTrue(table.All(static v => v == 1));
    }

    [TestMethod]
    [Requirement("FR-IMG-271")]
    public void Scale_EveryQuality_MatchesTheFormulaInDoublePrecision()
    {
        ushort[] table = new ushort[64];
        for (int quality = 1; quality <= 100; quality++)
        {
            double scale = quality < 50 ? 5000.0 / quality : 200.0 - (2 * quality);
            JpegStandardTables.Scale(JpegStandardTables.ChrominanceQuantization, quality, table);
            for (int k = 0; k < 64; k++)
            {
                double expected = Math.Clamp(Math.Floor(((KnownChrominance(s_zigzag[k]) * scale) + 50) / 100), 1, 255);
                Assert.AreEqual(expected, (double)table[k], "q = " + quality + ", k = " + k);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-271")]
    public void EncodedTables_AreTheScaledTablesOfAnnexK()
    {
        using RasterImage image = Photo(1, 24, 16);
        foreach (int quality in new[] { 1, 50, 75, 100 })
        {
            byte[] file = Encode(image, new JpegEncoderOptions(Quality: quality));
            ParsedJpeg parsed = Parse(file);
            byte[] dqt = parsed.Segment(0xDB).Payload;

            Assert.AreEqual(1 + 64 + 1 + 64, dqt.Length, "q = " + quality);
            Assert.AreEqual(0, dqt[0]);
            Assert.AreEqual(1, dqt[65]);
            for (int k = 0; k < 64; k++)
            {
                Assert.AreEqual(ExpectedQuantizer(KnownLuminance(s_zigzag[k]), quality), dqt[1 + k], "luma q = " + quality + " k = " + k);
                Assert.AreEqual(ExpectedQuantizer(KnownChrominance(s_zigzag[k]), quality), dqt[66 + k], "chroma q = " + quality + " k = " + k);
            }
        }
    }

    // ---- Huffman tables (FR-IMG-272) ----

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void StandardAcTables_HaveTheSymbolsOfAnnexK3()
    {
        // Every run/size pair (run 0 to 15, size 1 to 10), EOB and ZRL: 162 symbols, each once.
        HashSet<int> expected = [0x00, 0xF0];
        for (int run = 0; run < 16; run++)
        {
            for (int size = 1; size <= 10; size++)
            {
                expected.Add((run << 4) | size);
            }
        }

        foreach ((byte[] counts, byte[] symbols) in new[]
        {
            (JpegStandardTables.LuminanceAcCounts.ToArray(), JpegStandardTables.LuminanceAcSymbols.ToArray()),
            (JpegStandardTables.ChrominanceAcCounts.ToArray(), JpegStandardTables.ChrominanceAcSymbols.ToArray()),
        })
        {
            Assert.AreEqual(162, counts.Sum(static c => c));
            Assert.AreEqual(162, symbols.Length);
            Assert.IsTrue(expected.SetEquals(symbols.Select(static s => (int)s)));
            Assert.IsTrue(HuffmanTable.TryCreate(counts, symbols, HuffmanTable.MaxAcSymbol, out _, out string? problem), problem);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void StandardTables_GiveTheCodesOfAnnexK3()
    {
        var dc = HuffmanEncoder.FromCounts(JpegStandardTables.LuminanceDcCounts, JpegStandardTables.DcSymbols);
        var ac = HuffmanEncoder.FromCounts(JpegStandardTables.LuminanceAcCounts, JpegStandardTables.LuminanceAcSymbols);
        var chromaAc = HuffmanEncoder.FromCounts(JpegStandardTables.ChrominanceAcCounts, JpegStandardTables.ChrominanceAcSymbols);

        // Table K.3: category 0 is 00, 1 is 010, 5 is 110, 6 is 1110, 11 is 111111110.
        AssertCode(dc, 0, "00");
        AssertCode(dc, 1, "010");
        AssertCode(dc, 5, "110");
        AssertCode(dc, 6, "1110");
        AssertCode(dc, 11, "111111110");

        // Table K.5: EOB 1010, 0/1 00, 0/2 01, 0/3 100, 0/4 1011, 1/1 1100, ZRL 11111111001.
        AssertCode(ac, 0x00, "1010");
        AssertCode(ac, 0x01, "00");
        AssertCode(ac, 0x02, "01");
        AssertCode(ac, 0x03, "100");
        AssertCode(ac, 0x04, "1011");
        AssertCode(ac, 0x11, "1100");
        AssertCode(ac, 0xF0, "11111111001");

        // Table K.6: EOB 00, 0/1 01, 0/2 100, 0/3 1010, 1/1 1011.
        AssertCode(chromaAc, 0x00, "00");
        AssertCode(chromaAc, 0x01, "01");
        AssertCode(chromaAc, 0x02, "100");
        AssertCode(chromaAc, 0x03, "1010");
        AssertCode(chromaAc, 0x11, "1011");
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void Optimize_FourSymbols_GivesTheTableOfTheProcedureOfAnnexK2()
    {
        long[] frequencies = new long[256];
        frequencies[10] = 5;
        frequencies[20] = 2;
        frequencies[30] = 1;
        frequencies[40] = 1;

        var table = HuffmanEncoder.Optimize(frequencies);

        // Worked by hand with figures K.1 to K.4 (the reserved symbol 256 has frequency 1 and loses ties): code sizes 1, 2, 3 and 4 for
        // 5, 2, 1, 1 occurrences; the reserved code of four bits is removed again.
        CollectionAssert.AreEqual(new byte[] { 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, table.Counts.ToArray());
        CollectionAssert.AreEqual(new byte[] { 10, 20, 30, 40 }, table.Symbols.ToArray());
        AssertCode(table, 10, "0");
        AssertCode(table, 20, "10");
        AssertCode(table, 30, "110");
        AssertCode(table, 40, "1110");
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void Optimize_OneSymbol_GetsOneBit()
    {
        long[] frequencies = new long[256];
        frequencies[7] = 1000;

        var table = HuffmanEncoder.Optimize(frequencies);

        CollectionAssert.AreEqual(new byte[] { 7 }, table.Symbols.ToArray());
        AssertCode(table, 7, "0");
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void Optimize_NoSymbol_GivesAnEmptyTable()
    {
        var table = HuffmanEncoder.Optimize(new long[256]);

        Assert.AreEqual(0, table.Symbols.Length);
        Assert.AreEqual(0, table.Counts.ToArray().Sum(static c => c));
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    [DataRow(30)]
    [DataRow(40)]
    public void Optimize_SkewedFrequencies_KeepEveryCodeWithinSixteenBitsAndLeaveAllOnesFree(int count)
    {
        // Fibonacci frequencies force a deep tree: the code lengths of figure K.2 exceed 16 and figure K.3 shortens them. With 40 symbols
        // the lengths exceed even the 32 bits of figure K.2, and the encoder halves the frequencies until they fit.
        long[] frequencies = new long[256];
        long a = 1;
        long b = 2;
        for (int i = 0; i < count; i++)
        {
            frequencies[i * 3] = a;
            (a, b) = (b, a + b);
        }

        var table = HuffmanEncoder.Optimize(frequencies);

        Assert.AreEqual(count, table.Symbols.Length);
        Assert.IsTrue(HuffmanTable.TryCreate(table.Counts, table.Symbols, HuffmanTable.MaxAcSymbol, out HuffmanTable? decoder, out string? problem), problem);
        for (int symbol = 0; symbol < 256; symbol++)
        {
            int length = table.LengthOf(symbol);
            if (length > 0)
            {
                Assert.IsLessThanOrEqualTo(16, length);
                Assert.AreNotEqual((1 << length) - 1, table.CodeOf(symbol), "the code of all ones is reserved: symbol " + symbol);
                Assert.IsTrue(decoder!.TryDecode((uint)(table.CodeOf(symbol) << (16 - length)) | (uint)((1 << (16 - length)) - 1), out int decoded, out int decodedLength));
                Assert.AreEqual(symbol, decoded);
                Assert.AreEqual(length, decodedLength);
            }
        }

        // The frequencies grow with i: more frequent symbols never have longer codes than less frequent ones (the halving of the deepest
        // case makes frequencies equal, so only the first case keeps this strict).
        for (int i = 1; i < count && count <= 30; i++)
        {
            Assert.IsLessThanOrEqualTo(table.LengthOf((i - 1) * 3), table.LengthOf(i * 3));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void Optimize_AnyFrequencies_GiveAPrefixCodeThatCostsNoMoreThanTheStandardWouldForTheSameSymbols()
    {
        long[] frequencies = new long[256];
        for (int symbol = 0; symbol < 256; symbol++)
        {
            frequencies[symbol] = symbol % 7 == 0 ? 0 : 1 + (((symbol * 2_654_435_761L) >> 5) % 1000);
        }

        var table = HuffmanEncoder.Optimize(frequencies);

        Assert.IsTrue(HuffmanTable.TryCreate(table.Counts, table.Symbols, HuffmanTable.MaxAcSymbol, out _, out string? problem), problem);
        int nonzero = frequencies.Count(static f => f > 0);
        Assert.AreEqual(nonzero, table.Symbols.Length);
        long optimized = 0;
        long flat = 0;
        for (int symbol = 0; symbol < 256; symbol++)
        {
            optimized += frequencies[symbol] * table.LengthOf(symbol);
            flat += frequencies[symbol] * 8;
        }

        Assert.IsLessThan(flat, optimized);
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void FromCounts_OverfullCounts_Throws()
    {
        byte[] counts = [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

        Assert.ThrowsExactly<ArgumentException>(() => HuffmanEncoder.FromCounts(counts, [0, 1, 2]));
        Assert.ThrowsExactly<ArgumentException>(() => HuffmanEncoder.FromCounts(new byte[16], [0]));
        Assert.ThrowsExactly<ArgumentException>(() => HuffmanEncoder.FromCounts(new byte[15], []));
    }

    // ---- Bit writer ----

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void BitWriter_StuffsAZeroAfterEveryDataByteOfFF()
    {
        using var stream = new MemoryStream();
        var writer = new JpegBitWriter(stream);

        writer.PutBits(0xFF, 8);
        writer.PutBits(0x1, 1);
        writer.PutBits(0x7F, 7);
        writer.PutBits(0x5, 3);
        writer.AlignWithOnes();
        writer.WriteMarker(0xD0);
        writer.Flush();

        // FF 00, then 1 0x7F = 1111 1111 -> FF 00, then 101 + 11111 = BF, then the marker without stuffing.
        CollectionAssert.AreEqual(new byte[] { 0xFF, 0x00, 0xFF, 0x00, 0xBF, 0xFF, 0xD0 }, stream.ToArray());
    }

    // ---- Forward DCT ----

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void ForwardDct_AgreesWithTheDoublePrecisionTransformOfT81()
    {
        int worst = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            int[] block = new int[64];
            for (int i = 0; i < 64; i++)
            {
                uint hash = (uint)((seed * 7919) + (i * 104_729) + 13) * 2_654_435_761u;
                block[i] = seed % 4 == 0 ? (int)((hash >> 9) % 256) - 128 : (int)((hash >> 9) % 40) - 20 + (seed % 3 * 60) - 60;
                block[i] = Math.Clamp(block[i], -128, 127);
            }

            double[] expected = ReferenceDct(block);
            int[] actual = (int[])block.Clone();
            ForwardDct.Transform(actual);
            for (int i = 0; i < 64; i++)
            {
                // Transform returns 8 × F.
                worst = Math.Max(worst, (int)Math.Ceiling(Math.Abs(actual[i] - (8 * expected[i]))));
            }
        }

        // A coefficient is off by less than a quarter of a unit of F (2 units of 8 × F), far below the step of any quantizer.
        Assert.IsLessThanOrEqualTo(2, worst);
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void ForwardDct_ConstantBlock_HasOnlyADcCoefficient()
    {
        int[] block = new int[64];
        Array.Fill(block, 100);

        ForwardDct.Transform(block);

        // F(0, 0) = 8 × 100 = 800 in T.81 units, so the scaled output is 6,400.
        Assert.AreEqual(6400, block[0]);
        Assert.IsTrue(block.Skip(1).All(static v => v == 0));
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Quantize_RoundsHalfAwayFromZeroAndWritesZigzag()
    {
        int[] transformed = new int[64];
        transformed[0] = 8 * 16 * 3;
        transformed[1] = (8 * 11 * 2) + (8 * 11 / 2);
        transformed[8] = -((8 * 12 * 2) + (8 * 12 / 2));
        transformed[2] = 8 * 10 * 5000;
        ushort[] table = new ushort[64];
        JpegStandardTables.Scale(JpegStandardTables.LuminanceQuantization, 50, table);
        short[] zigzag = new short[64];

        ForwardDct.Quantize(transformed, table, zigzag);

        Assert.AreEqual(3, zigzag[0]);
        Assert.AreEqual(3, zigzag[1], "2.5 rounds away from zero to 3");
        Assert.AreEqual(-3, zigzag[2], "-2.5 rounds away from zero to -3");
        Assert.AreEqual(1023, zigzag[5], "AC coefficients are bounded to size 10");
    }

    // ---- Segments and order (FR-IMG-270) ----

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_WritesTheSegmentsInOrder()
    {
        using RasterImage image = Photo(2, 40, 24);

        byte[] file = Encode(image, new JpegEncoderOptions());
        ParsedJpeg parsed = Parse(file);

        Assert.AreEqual(0xFF, file[0]);
        Assert.AreEqual(0xD8, file[1]);
        CollectionAssert.AreEqual(new byte[] { 0xE0, 0xDB, 0xC0, 0xC4, 0xDA, 0xD9 }, parsed.Segments.Select(static s => s.Marker).ToArray());
        Assert.AreEqual(0xD9, file[^1]);
        Assert.AreEqual(0xFF, file[^2]);
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_Jfif_HasVersionOneZeroTwoAndNoThumbnail()
    {
        using RasterImage image = Photo(2, 16, 16);

        ParsedJpeg parsed = Parse(Encode(image, new JpegEncoderOptions()));
        byte[] app0 = parsed.Segment(0xE0).Payload;

        Assert.AreEqual(14, app0.Length);
        CollectionAssert.AreEqual("JFIF\0"u8.ToArray(), app0[..5]);
        Assert.AreEqual(1, app0[5]);
        Assert.AreEqual(2, app0[6]);
        Assert.AreEqual(0, app0[7], "units: aspect ratio only without a resolution");
        Assert.AreEqual(1, BinaryPrimitives.ReadUInt16BigEndian(app0.AsSpan(8)));
        Assert.AreEqual(1, BinaryPrimitives.ReadUInt16BigEndian(app0.AsSpan(10)));
        Assert.AreEqual(0, app0[12]);
        Assert.AreEqual(0, app0[13]);
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_Dpi_IsWrittenAsDotsPerInch()
    {
        using RasterImage image = Photo(2, 16, 16);

        byte[] app0 = Parse(Encode(image, new JpegEncoderOptions(Dpi: 300))).Segment(0xE0).Payload;

        Assert.AreEqual(1, app0[7]);
        Assert.AreEqual(300, BinaryPrimitives.ReadUInt16BigEndian(app0.AsSpan(8)));
        Assert.AreEqual(300, BinaryPrimitives.ReadUInt16BigEndian(app0.AsSpan(10)));
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_ImageResolution_IsWrittenWhenNoDpiIsSet_AndTheDecoderReadsItBack()
    {
        using RasterImage image = Photo(2, 16, 16);
        image.SetDpi(150, 200);

        byte[] file = Encode(image, new JpegEncoderOptions());
        byte[] app0 = Parse(file).Segment(0xE0).Payload;
        using var decoded = RasterImage.Decode(file);

        Assert.AreEqual(1, app0[7]);
        Assert.AreEqual(150, BinaryPrimitives.ReadUInt16BigEndian(app0.AsSpan(8)));
        Assert.AreEqual(200, BinaryPrimitives.ReadUInt16BigEndian(app0.AsSpan(10)));
        Assert.AreEqual(150, decoded.DpiX);
        Assert.AreEqual(200, decoded.DpiY);
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_OptionDpiWinsOverTheImageResolution()
    {
        using RasterImage image = Photo(2, 16, 16);
        image.SetDpi(150, 200);

        byte[] app0 = Parse(Encode(image, new JpegEncoderOptions(Dpi: 72))).Segment(0xE0).Payload;

        Assert.AreEqual(72, BinaryPrimitives.ReadUInt16BigEndian(app0.AsSpan(8)));
        Assert.AreEqual(72, BinaryPrimitives.ReadUInt16BigEndian(app0.AsSpan(10)));
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_SofIsBaselineEightBitWithTheSamplingOfTheOption()
    {
        using RasterImage image = Photo(3, 37, 21);
        (ChromaSubsampling Subsampling, byte Luma)[] cases =
        [
            (ChromaSubsampling.Yuv444, 0x11),
            (ChromaSubsampling.Yuv422, 0x21),
            (ChromaSubsampling.Yuv420, 0x22),
        ];

        foreach ((ChromaSubsampling subsampling, byte luma) in cases)
        {
            byte[] sof = Parse(Encode(image, new JpegEncoderOptions(Subsampling: subsampling))).Segment(0xC0).Payload;

            Assert.AreEqual(8, sof[0]);
            Assert.AreEqual(21, BinaryPrimitives.ReadUInt16BigEndian(sof.AsSpan(1)));
            Assert.AreEqual(37, BinaryPrimitives.ReadUInt16BigEndian(sof.AsSpan(3)));
            Assert.AreEqual(3, sof[5]);
            CollectionAssert.AreEqual(new byte[] { 1, luma, 0, 2, 0x11, 1, 3, 0x11, 1 }, sof[6..].ToArray(), subsampling.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-273")]
    public void Encode_GrayImage_IsOneComponent()
    {
        using RasterImage image = GrayPhoto(40, 24);

        ParsedJpeg parsed = Parse(Encode(image, new JpegEncoderOptions()));

        CollectionAssert.AreEqual(new byte[] { 8, 0, 24, 0, 40, 1, 1, 0x11, 0 }, parsed.Segment(0xC0).Payload);
        Assert.AreEqual(1 + 64, parsed.Segment(0xDB).Payload.Length);
        Assert.AreEqual(1 + 16 + 12 + 1 + 16 + 162, parsed.Segment(0xC4).Payload.Length);
        CollectionAssert.AreEqual(new byte[] { 1, 1, 0x00, 0, 63, 0 }, parsed.Segment(0xDA).Payload);
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void Encode_DefaultHuffmanTables_AreTheTablesOfAnnexK3()
    {
        using RasterImage image = Photo(4, 40, 24);

        byte[] dht = Parse(Encode(image, new JpegEncoderOptions())).Segment(0xC4).Payload;

        var expected = new List<byte>();
        AppendTable(expected, 0x00, JpegStandardTables.LuminanceDcCounts, JpegStandardTables.DcSymbols);
        AppendTable(expected, 0x10, JpegStandardTables.LuminanceAcCounts, JpegStandardTables.LuminanceAcSymbols);
        AppendTable(expected, 0x01, JpegStandardTables.ChrominanceDcCounts, JpegStandardTables.DcSymbols);
        AppendTable(expected, 0x11, JpegStandardTables.ChrominanceAcCounts, JpegStandardTables.ChrominanceAcSymbols);
        CollectionAssert.AreEqual(expected.ToArray(), dht);
    }

    // ---- ICC profile (FR-IMG-270) ----

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_RgbProfile_IsWrittenAsApp2WhenEmbedded()
    {
        using RasterImage image = Photo(5, 16, 16);
        byte[] profile = Profile("RGB ", 500);
        image.SetProfile(IccProfile.Parse(profile));

        ParsedJpeg parsed = Parse(Encode(image, new JpegEncoderOptions()));

        Assert.AreEqual(1, parsed.Segments.Count(static s => s.Marker == 0xE2));
        byte[] app2 = parsed.Segment(0xE2).Payload;
        CollectionAssert.AreEqual("ICC_PROFILE\0"u8.ToArray(), app2[..12]);
        Assert.AreEqual(1, app2[12]);
        Assert.AreEqual(1, app2[13]);
        CollectionAssert.AreEqual(profile, app2[14..]);
        CollectionAssert.AreEqual(new byte[] { 0xE0, 0xE2, 0xDB, 0xC0, 0xC4, 0xDA, 0xD9 }, parsed.Segments.Select(static s => s.Marker).ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_LargeProfile_IsSplitIntoNumberedChunks()
    {
        using RasterImage image = Photo(5, 16, 16);
        byte[] profile = Profile("RGB ", 65_519 + 65_519 + 100);
        image.SetProfile(IccProfile.Parse(profile));

        ParsedJpeg parsed = Parse(Encode(image, new JpegEncoderOptions()));

        List<byte[]> chunks = [.. parsed.Segments.Where(static s => s.Marker == 0xE2).Select(static s => s.Payload)];
        Assert.HasCount(3, chunks);
        var joined = new List<byte>();
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(i + 1, chunks[i][12]);
            Assert.AreEqual(3, chunks[i][13]);
            joined.AddRange(chunks[i][14..]);
        }

        CollectionAssert.AreEqual(profile, joined.ToArray());
        Assert.AreEqual(65_519 + 14, chunks[0].Length);
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_ProfileWhenEmbeddingIsOff_OrWhenTheImageHasNone_WritesNoApp2()
    {
        using RasterImage image = Photo(5, 16, 16);

        Assert.IsFalse(Parse(Encode(image, new JpegEncoderOptions())).Segments.Any(static s => s.Marker == 0xE2));

        image.SetProfile(IccProfile.Parse(Profile("RGB ", 300)));
        Assert.IsFalse(Parse(Encode(image, new JpegEncoderOptions(EmbedProfile: false))).Segments.Any(static s => s.Marker == 0xE2));
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_ProfileOfAnotherColorSpace_IsNotWrittenAndPS1407IsReported()
    {
        using RasterImage image = GrayPhoto(16, 16);
        image.SetProfile(IccProfile.Parse(Profile("RGB ", 300)));
        var sink = new CollectingDiagnosticsSink();

        byte[] file = Encode(image, new JpegEncoderOptions(Diagnostics: sink));

        Assert.IsFalse(Parse(file).Segments.Any(static s => s.Marker == 0xE2));
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS1407"));

        image.SetProfile(IccProfile.Parse(Profile("GRAY", 300)));
        Assert.IsTrue(Parse(Encode(image, new JpegEncoderOptions())).Segments.Any(static s => s.Marker == 0xE2));
    }

    // ---- Restart intervals (FR-IMG-273) ----

    [TestMethod]
    [Requirement("FR-IMG-273")]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(7)]
    [DataRow(1000)]
    public void Encode_RestartInterval_WritesDriAndCyclingMarkers_AndDecodesToTheSamePixels(int interval)
    {
        using RasterImage image = Photo(6, 100, 40);
        byte[] plain = Encode(image, new JpegEncoderOptions(Subsampling: ChromaSubsampling.Yuv420));

        byte[] file = Encode(image, new JpegEncoderOptions(Subsampling: ChromaSubsampling.Yuv420, RestartInterval: interval));
        ParsedJpeg parsed = Parse(file);

        int mcus = ((100 + 15) / 16) * ((40 + 15) / 16);
        byte[] dri = parsed.Segment(0xDD).Payload;
        Assert.AreEqual(interval, BinaryPrimitives.ReadUInt16BigEndian(dri));
        int expectedMarkers = (mcus - 1) / interval;
        Assert.AreEqual(expectedMarkers, parsed.Restarts.Count);
        for (int i = 0; i < parsed.Restarts.Count; i++)
        {
            Assert.AreEqual(0xD0 + (i & 7), parsed.Restarts[i], "marker " + i);
        }

        AssertSamePixels(plain, file);
        Assert.IsFalse(Parse(plain).Segments.Any(static s => s.Marker == 0xDD));
    }

    // ---- Entropy data ----

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_EntropyData_HasNoUnstuffedFF()
    {
        // Noise makes large coefficients and so many 0xFF bytes in the entropy-coded data.
        using RasterImage image = Noise(64, 64);
        byte[] file = Encode(image, new JpegEncoderOptions(Quality: 95, RestartInterval: 5));

        ParsedJpeg parsed = Parse(file);

        Assert.IsGreaterThan(0, parsed.StuffedBytes);
        Assert.AreEqual(0, parsed.UnstuffedMarkersInEntropy);
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void Encode_OptimizedTables_DecodeToTheSamePixelsAsTheStandardTables_AndAreSmallerOnAPhoto()
    {
        using RasterImage image = Photo(7, 96, 64);
        byte[] standard = Encode(image, new JpegEncoderOptions(Quality: 80));

        byte[] optimized = Encode(image, new JpegEncoderOptions(Quality: 80, OptimizeHuffman: true));

        AssertSamePixels(standard, optimized);
        Assert.IsLessThan(standard.Length, optimized.Length);
        ParsedJpeg parsed = Parse(optimized);
        Assert.IsTrue(HuffmanTablesOf(parsed).All(static t => t.Counts.Sum(static c => c) == t.Symbols.Length));
        Assert.IsFalse(Parse(standard).Segment(0xC4).Payload.AsSpan().SequenceEqual(parsed.Segment(0xC4).Payload));
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void Encode_OptimizedTables_WithRestartIntervals_CountTheResetPredictors()
    {
        using RasterImage image = Photo(7, 80, 48);
        byte[] standard = Encode(image, new JpegEncoderOptions(Quality: 60, RestartInterval: 2));

        byte[] optimized = Encode(image, new JpegEncoderOptions(Quality: 60, RestartInterval: 2, OptimizeHuffman: true));

        AssertSamePixels(standard, optimized);
    }

    [TestMethod]
    [Requirement("FR-IMG-272")]
    public void Encode_OptimizedTables_OfAFlatImage_AreValid()
    {
        using var image = RasterImage.Create(33, 17, PixelFormat.Rgb24);
        for (int y = 0; y < 17; y++)
        {
            image.GetRowSpan(y).Fill(77);
        }

        byte[] file = Encode(image, new JpegEncoderOptions(OptimizeHuffman: true));
        using var decoded = RasterImage.Decode(file);

        Assert.AreEqual(33, decoded.Width);
        Assert.AreEqual(17, decoded.Height);
        Assert.IsLessThanOrEqualTo(1, MaxDifference(image, decoded));
    }

    // ---- Pixels (FR-IMG-273, FR-IMG-274) ----

    [TestMethod]
    [Requirement("FR-IMG-273")]
    [DynamicData(nameof(Subsamplings))]
    public void Encode_AnySize_DecodesToTheSameSize(ChromaSubsampling subsampling)
    {
        foreach ((int width, int height) in new[] { (1, 1), (2, 3), (8, 8), (9, 17), (16, 16), (17, 9), (33, 31), (130, 7) })
        {
            using RasterImage image = Photo(8, width, height);

            byte[] file = Encode(image, new JpegEncoderOptions(Subsampling: subsampling, RestartInterval: 2));
            using var decoded = RasterImage.Decode(file);

            Assert.AreEqual(width, decoded.Width, subsampling + " " + width + "x" + height);
            Assert.AreEqual(height, decoded.Height, subsampling + " " + width + "x" + height);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-273")]
    public void Encode_GrayAtTopQuality_RoundTripsWithinOneLevel()
    {
        using RasterImage image = GrayPhoto(61, 43);

        byte[] file = Encode(image, new JpegEncoderOptions(Quality: 100));
        using var decoded = RasterImage.Decode(file);

        Assert.AreEqual(PixelFormat.Gray8, decoded.PixelFormat);
        Assert.IsLessThanOrEqualTo(2, MaxDifference(image, decoded));
    }

    [TestMethod]
    [Requirement("FR-IMG-273")]
    public void Encode_RgbAtTopQuality_With444_RoundTripsWithinAFewLevels()
    {
        using RasterImage image = Photo(9, 61, 43);

        byte[] file = Encode(image, new JpegEncoderOptions(Quality: 100, Subsampling: ChromaSubsampling.Yuv444));
        using var decoded = RasterImage.Decode(file);

        Assert.AreEqual(PixelFormat.Rgb24, decoded.PixelFormat);
        Assert.IsLessThanOrEqualTo(4, MaxDifference(image, decoded));
    }

    [TestMethod]
    [Requirement("TR-IMG-008")]
    [DynamicData(nameof(Subsamplings))]
    public void Encode_QualityNinety_ReachesFortyDecibelsOnThePhotoSet(ChromaSubsampling subsampling)
    {
        for (int seed = 0; seed < 6; seed++)
        {
            using RasterImage image = Photo(seed, 160, 120);

            byte[] file = Encode(image, new JpegEncoderOptions(Quality: 90, Subsampling: subsampling));
            using var decoded = RasterImage.Decode(file);

            double psnr = Psnr(image, decoded);
            Assert.IsGreaterThanOrEqualTo(40.0, psnr, subsampling + " seed " + seed + ": " + psnr);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-273")]
    public void Encode_LowerQuality_MakesSmallerFilesAndLowerPsnr()
    {
        using RasterImage image = Photo(3, 160, 120);
        byte[] previous = [];
        double previousPsnr = double.MaxValue;
        foreach (int quality in new[] { 95, 75, 50, 25, 5 })
        {
            byte[] file = Encode(image, new JpegEncoderOptions(Quality: quality));
            using var decoded = RasterImage.Decode(file);
            double psnr = Psnr(image, decoded);

            if (previous.Length > 0)
            {
                Assert.IsLessThan(previous.Length, file.Length, "quality " + quality);
                Assert.IsLessThan(previousPsnr, psnr, "quality " + quality);
            }

            previous = file;
            previousPsnr = psnr;
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-273")]
    public void Encode_EverySupportedPixelFormat_DecodesToTheSameLookingPicture()
    {
        using RasterImage rgb = Photo(2, 40, 30);
        using var reference = RasterImage.Decode(Encode(rgb, new JpegEncoderOptions(Quality: 95, Subsampling: ChromaSubsampling.Yuv444)));
        foreach (PixelFormat format in new[] { PixelFormat.Rgb48, PixelFormat.Rgba32, PixelFormat.Rgba64, PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied })
        {
            using RasterImage converted = PixelConverter.Convert(rgb, format);

            byte[] file = Encode(converted, new JpegEncoderOptions(Quality: 95, Subsampling: ChromaSubsampling.Yuv444));
            using var decoded = RasterImage.Decode(file);

            Assert.AreEqual(PixelFormat.Rgb24, decoded.PixelFormat, format.ToString());
            Assert.IsLessThanOrEqualTo(1, MaxDifference(reference, decoded), format.ToString());
        }

        using RasterImage gray = GrayPhoto(40, 30);
        using RasterImage gray16 = PixelConverter.Convert(gray, PixelFormat.Gray16);
        using RasterImage grayAlpha = PixelConverter.Convert(gray, PixelFormat.GrayAlpha16);
        using var grayReference = RasterImage.Decode(Encode(gray, new JpegEncoderOptions(Quality: 95)));
        foreach (RasterImage source in new[] { gray16, grayAlpha })
        {
            using var decoded = RasterImage.Decode(Encode(source, new JpegEncoderOptions(Quality: 95)));

            Assert.AreEqual(PixelFormat.Gray8, decoded.PixelFormat, source.PixelFormat.ToString());
            Assert.AreEqual(0, MaxDifference(grayReference, decoded), source.PixelFormat.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-274")]
    public void Encode_Alpha_IsFlattenedOnWhiteByDefault_AndPS1421IsReportedOnce()
    {
        using var image = RasterImage.Create(32, 32, PixelFormat.Rgba32);
        for (int y = 0; y < 32; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 32; x++)
            {
                bool inside = x >= 8 && x < 24 && y >= 8 && y < 24;
                row[x * 4] = 200;
                row[(x * 4) + 1] = 30;
                row[(x * 4) + 2] = 60;
                row[(x * 4) + 3] = (byte)(inside ? 255 : 0);
            }
        }

        var sink = new CollectingDiagnosticsSink();

        byte[] file = Encode(image, new JpegEncoderOptions(Quality: 100, Subsampling: ChromaSubsampling.Yuv444, Diagnostics: sink));
        using var decoded = RasterImage.Decode(file);

        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS1421"));
        ReadOnlySpan<byte> outside = decoded.GetRowSpan(2);
        Assert.IsGreaterThanOrEqualTo(253, outside[3]);
        Assert.IsGreaterThanOrEqualTo(253, outside[4]);
        Assert.IsGreaterThanOrEqualTo(253, outside[5]);
        ReadOnlySpan<byte> inner = decoded.GetRowSpan(16);
        Assert.IsLessThanOrEqualTo(3, Math.Abs(inner[16 * 3] - 200));
        Assert.IsLessThanOrEqualTo(3, Math.Abs(inner[(16 * 3) + 1] - 30));
        Assert.IsLessThanOrEqualTo(3, Math.Abs(inner[(16 * 3) + 2] - 60));
    }

    [TestMethod]
    [Requirement("FR-IMG-274")]
    public void Encode_AlphaOnABackground_UsesTheBackground()
    {
        using var image = RasterImage.Create(16, 16, PixelFormat.Rgba32);
        for (int y = 0; y < 16; y++)
        {
            image.GetRowSpan(y).Clear();
        }

        byte[] file = Encode(image, new JpegEncoderOptions(Quality: 100, Subsampling: ChromaSubsampling.Yuv444, Background: new Rgba32(10, 120, 240, 255)));
        using var decoded = RasterImage.Decode(file);

        ReadOnlySpan<byte> row = decoded.GetRowSpan(7);
        Assert.IsLessThanOrEqualTo(2, Math.Abs(row[24] - 10));
        Assert.IsLessThanOrEqualTo(2, Math.Abs(row[25] - 120));
        Assert.IsLessThanOrEqualTo(2, Math.Abs(row[26] - 240));
    }

    [TestMethod]
    [Requirement("FR-IMG-274")]
    public void Encode_OpaqueImagesWithAnAlphaChannel_ReportNothing()
    {
        foreach (PixelFormat format in new[] { PixelFormat.Rgba32, PixelFormat.Rgba64, PixelFormat.GrayAlpha16, PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied })
        {
            using RasterImage rgb = Photo(1, 20, 20);
            using RasterImage image = PixelConverter.Convert(rgb, format);
            var sink = new CollectingDiagnosticsSink();

            Encode(image, new JpegEncoderOptions(Diagnostics: sink));

            Assert.AreEqual(0, sink.Diagnostics.Count(static d => d.Code.Value == "PS1421"), format.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-274")]
    public void Encode_ImagesWithSomeAlpha_ReportPS1421ForEachFormat()
    {
        foreach (PixelFormat format in new[] { PixelFormat.Rgba32, PixelFormat.Rgba64, PixelFormat.GrayAlpha16, PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied })
        {
            using RasterImage rgb = Photo(1, 20, 20);
            using RasterImage image = PixelConverter.Convert(rgb, format);
            MakeOnePixelTranslucent(image);
            var sink = new CollectingDiagnosticsSink();

            Encode(image, new JpegEncoderOptions(Diagnostics: sink));

            Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS1421"), format.ToString());
        }
    }

    // ---- Determinism and registration (FR-IMG-196, NFR-IMG-010, TR-IMG-008) ----

    [TestMethod]
    [Requirement("NFR-IMG-010")]
    public void Encode_SameInputs_GiveIdenticalBytes_AlsoOnAStreamThatCannotSeek()
    {
        using RasterImage image = Photo(4, 70, 50);
        var options = new JpegEncoderOptions(Quality: 77, OptimizeHuffman: true, RestartInterval: 4);

        byte[] first = Encode(image, options);
        byte[] second = Encode(image, options);
        using var forward = new ForwardOnlyStream();
        image.Encode(forward, options);

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual(first, forward.ToArray());
    }

    [TestMethod]
    [Requirement("NFR-IMG-010")]
    public void Encode_FixedConfigurations_MatchTheGoldenHashes()
    {
        using RasterImage photo = IntegerPicture(75, 53, gray: false);
        using RasterImage gray = IntegerPicture(65, 41, gray: true);
        Dictionary<string, byte[]> files = new(StringComparer.Ordinal)
        {
            ["rgb-420-q90"] = Encode(photo, new JpegEncoderOptions()),
            ["rgb-444-q75-optimized"] = Encode(photo, new JpegEncoderOptions(Quality: 75, Subsampling: ChromaSubsampling.Yuv444, OptimizeHuffman: true)),
            ["gray-q50-restart"] = Encode(gray, new JpegEncoderOptions(Quality: 50, RestartInterval: 3)),
            ["rgb-422-q25-restart-dpi"] = Encode(photo, new JpegEncoderOptions(Quality: 25, Subsampling: ChromaSubsampling.Yuv422, RestartInterval: 2, Dpi: 144)),
        };

        foreach ((string name, byte[] file) in files)
        {
            Assert.AreEqual(s_goldenHashes[name], Convert.ToHexStringLower(SHA256.HashData(file)), name);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-196")]
    public void Encode_IsRegisteredInTheCodecTable()
    {
        Assert.IsTrue(ImageCodecs.CanEncode(ImageFormat.Jpeg));
        Assert.IsTrue(ImageCodecs.CanDecode(ImageFormat.Jpeg));
    }

    [TestMethod]
    [Requirement("FR-IMG-196")]
    public void Encode_CancelledToken_Throws()
    {
        using RasterImage image = Photo(1, 64, 64);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var stream = new MemoryStream();

        Assert.ThrowsExactly<OperationCanceledException>(() => image.Encode(stream, new JpegEncoderOptions(), cancelled.Token));
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_FormatsWithoutAJpegModel_AreRefusedWithPS1404()
    {
        foreach (PixelFormat format in new[] { PixelFormat.Cmyk32, PixelFormat.Indexed8 })
        {
            using var image = RasterImage.Create(8, 8, format);
            using var stream = new MemoryStream();

            UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => image.Encode(stream, new JpegEncoderOptions()));

            Assert.AreEqual("PS1404", exception.Code.Value, format.ToString());
            Assert.AreEqual(0, stream.Length);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_MoreThan65535PixelsWide_IsRefusedWithPS1404()
    {
        using var image = RasterImage.Create(65_536, 1, PixelFormat.Gray8);
        using var stream = new MemoryStream();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => image.Encode(stream, new JpegEncoderOptions()));

        Assert.AreEqual("PS1404", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Encode_LargestWidth_IsWritten()
    {
        using var image = RasterImage.Create(65_535, 2, PixelFormat.Gray8);
        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 65_535; x++)
            {
                image.GetRowSpan(y)[x] = (byte)(x * 7);
            }
        }

        byte[] file = Encode(image, new JpegEncoderOptions(Quality: 100));

        // The default limits of the decoder do not admit this width; the frame header carries the size.
        byte[] sof = Parse(file).Segment(0xC0).Payload;
        Assert.AreEqual(2, BinaryPrimitives.ReadUInt16BigEndian(sof.AsSpan(1)));
        Assert.AreEqual(65_535, BinaryPrimitives.ReadUInt16BigEndian(sof.AsSpan(3)));
        Assert.AreEqual(0xD9, file[^1]);
    }

    [TestMethod]
    [Requirement("FR-IMG-270")]
    public void Options_OutOfRangeValues_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncoderOptions(Quality: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncoderOptions(Quality: 101));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncoderOptions(RestartInterval: -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncoderOptions(RestartInterval: 65_536));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncoderOptions(Dpi: double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncoderOptions(Dpi: 0.5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncoderOptions(Subsampling: (ChromaSubsampling)9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncoderOptions { Quality = 200 });

        var options = new JpegEncoderOptions();
        Assert.AreEqual(90, options.Quality);
        Assert.AreEqual(ChromaSubsampling.Yuv420, options.Subsampling);
        Assert.IsFalse(options.OptimizeHuffman);
        Assert.AreEqual(0, options.RestartInterval);
        Assert.IsNull(options.Dpi);
        Assert.IsTrue(options.EmbedProfile);
        Assert.IsNull(options.Background);
    }

    // ---- Helpers ----

    private static void AssertCode(HuffmanEncoder table, int symbol, string bits)
    {
        Assert.AreEqual(bits.Length, table.LengthOf(symbol), "length of " + symbol);
        Assert.AreEqual(Convert.ToInt32(bits, 2), table.CodeOf(symbol), "code of " + symbol);
    }

    private static void AppendTable(List<byte> output, byte classAndSlot, ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols)
    {
        output.Add(classAndSlot);
        output.AddRange(counts.ToArray());
        output.AddRange(symbols.ToArray());
    }

    private static int ExpectedQuantizer(int baseValue, int quality)
    {
        double scale = quality < 50 ? 5000.0 / quality : 200.0 - (2 * quality);
        return (int)Math.Clamp(Math.Floor(((baseValue * scale) + 50) / 100), 1, 255);
    }

    // Tables K.1 and K.2 of T.81 as printed (natural order), typed independently of the encoder.
    private static int KnownLuminance(int natural)
    {
        int[] table =
        [
            16, 11, 10, 16, 24, 40, 51, 61,
            12, 12, 14, 19, 26, 58, 60, 55,
            14, 13, 16, 24, 40, 57, 69, 56,
            14, 17, 22, 29, 51, 87, 80, 62,
            18, 22, 37, 56, 68, 109, 103, 77,
            24, 35, 55, 64, 81, 104, 113, 92,
            49, 64, 78, 87, 103, 121, 120, 101,
            72, 92, 95, 98, 112, 100, 103, 99,
        ];
        return table[natural];
    }

    private static int KnownChrominance(int natural)
    {
        int[] first = [17, 18, 24, 47, 99, 99, 99, 99, 18, 21, 26, 66, 99, 99, 99, 99, 24, 26, 56, 99, 99, 99, 99, 99, 47, 66, 99, 99, 99, 99, 99, 99];
        return natural < first.Length ? first[natural] : 99;
    }

    private static byte[] Profile(string space, int length)
    {
        byte[] profile = new byte[length];
        for (int i = 132; i < length; i++)
        {
            profile[i] = (byte)(i * 31);
        }

        BinaryPrimitives.WriteUInt32BigEndian(profile, (uint)length);
        System.Text.Encoding.ASCII.GetBytes(space).CopyTo(profile, 16);
        profile[8] = 4;
        "acsp"u8.CopyTo(profile.AsSpan(36));
        return profile;
    }

    private static byte[] Encode(RasterImage image, JpegEncoderOptions options)
    {
        using var stream = new MemoryStream();
        image.Encode(stream, options);
        return stream.ToArray();
    }

    // A deterministic picture with smooth colour fields, soft edges and a little grain; the stand-in for the photo set.
    private static RasterImage Photo(int seed, int width, int height)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                double u = (x + 0.5) / width;
                double v = (y + 0.5) / height;
                double phase = seed * 0.9;
                double disc = Smooth(0.18 - Math.Sqrt(Math.Pow(u - (0.3 + (0.05 * seed % 3)), 2) + Math.Pow(v - 0.55, 2)), 0.06);
                double red = 120 + (60 * Math.Sin((2 * Math.PI * ((u * 1.3) + (0.2 * seed))) + (v * 2))) + (40 * Math.Cos(2 * Math.PI * v * 0.9)) + (50 * disc);
                double green = 125 + (55 * Math.Sin((2 * Math.PI * (u + v) * 1.7) + phase)) - (35 * disc);
                double blue = 130 + (60 * Math.Cos((2 * Math.PI * ((u * 0.8) - v)) + phase)) + (25 * Math.Sin(2 * Math.PI * u * 3.1)) - (40 * disc);
                uint hash = (uint)((x * 73_856_093) ^ (y * 19_349_663) ^ (seed * 83_492_791)) * 2_654_435_761u;
                double grain = (int)((hash >> 24) % 5) - 2;
                row[x * 3] = ToByte(red + grain);
                row[(x * 3) + 1] = ToByte(green + grain);
                row[(x * 3) + 2] = ToByte(blue + grain);
            }
        }

        return image;
    }

    // Integer arithmetic only, so that the golden hashes do not depend on the floating-point library of a platform: gradients, a checker
    // of soft contrast and a little grain.
    private static RasterImage IntegerPicture(int width, int height, bool gray)
    {
        var image = RasterImage.Create(width, height, gray ? PixelFormat.Gray8 : PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                uint hash = (uint)((x * 73_856_093) ^ (y * 19_349_663)) * 2_654_435_761u;
                int grain = (int)((hash >> 24) % 5) - 2;
                int checker = (((x / 8) + (y / 8)) % 2) * 40;
                int red = 10 + (x * 200 / width) + (y * 40 / height) + grain;
                int green = 20 + (y * 200 / height) + checker + grain;
                int blue = 240 - (x * 100 / width) - (y * 60 / height) + (checker / 2) + grain;
                if (gray)
                {
                    row[x] = (byte)Math.Clamp((red + green + blue) / 3, 0, 255);
                }
                else
                {
                    row[x * 3] = (byte)Math.Clamp(red, 0, 255);
                    row[(x * 3) + 1] = (byte)Math.Clamp(green, 0, 255);
                    row[(x * 3) + 2] = (byte)Math.Clamp(blue, 0, 255);
                }
            }
        }

        return image;
    }

    private static RasterImage GrayPhoto(int width, int height)
    {
        using RasterImage color = Photo(5, width, height);
        return PixelConverter.Convert(color, PixelFormat.Gray8);
    }

    private static RasterImage Noise(int width, int height)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < row.Length; i++)
            {
                uint hash = (uint)((y * 7919) + (i * 104_729) + 5) * 2_654_435_761u;
                row[i] = (byte)(hash >> 24);
            }
        }

        return image;
    }

    private static double Smooth(double distance, double softness)
    {
        double t = Math.Clamp((distance / softness) + 0.5, 0, 1);
        return t * t * (3 - (2 * t));
    }

    private static byte ToByte(double value)
    {
        return (byte)Math.Clamp(Math.Round(value), 0, 255);
    }

    private static void MakeOnePixelTranslucent(RasterImage image)
    {
        Span<byte> row = image.GetRowSpan(3);
        switch (image.PixelFormat)
        {
            case PixelFormat.GrayAlpha16:
                row[(5 * 2) + 1] = 100;
                break;
            case PixelFormat.Rgba64:
                BinaryPrimitives.WriteUInt16LittleEndian(row[((5 * 8) + 6)..], 20_000);
                break;
            default:
                row[(5 * 4) + 3] = 100;
                break;
        }
    }

    private static RasterImage ToRgb(RasterImage image)
    {
        return PixelConverter.Convert(image, PixelFormat.Rgb24);
    }

    private static int MaxDifference(RasterImage a, RasterImage b)
    {
        using RasterImage left = ToRgb(a);
        using RasterImage right = ToRgb(b);
        int worst = 0;
        for (int y = 0; y < a.Height; y++)
        {
            ReadOnlySpan<byte> l = left.GetRowSpan(y);
            ReadOnlySpan<byte> r = right.GetRowSpan(y);
            for (int i = 0; i < a.Width * 3; i++)
            {
                worst = Math.Max(worst, Math.Abs(l[i] - r[i]));
            }
        }

        return worst;
    }

    private static double Psnr(RasterImage original, RasterImage decoded)
    {
        using RasterImage left = ToRgb(original);
        using RasterImage right = ToRgb(decoded);
        double sum = 0;
        for (int y = 0; y < original.Height; y++)
        {
            ReadOnlySpan<byte> l = left.GetRowSpan(y);
            ReadOnlySpan<byte> r = right.GetRowSpan(y);
            for (int i = 0; i < original.Width * 3; i++)
            {
                double d = l[i] - r[i];
                sum += d * d;
            }
        }

        double mse = sum / ((double)original.Width * original.Height * 3);
        return mse == 0 ? double.PositiveInfinity : 10 * Math.Log10(255.0 * 255.0 / mse);
    }

    private static void AssertSamePixels(byte[] expectedFile, byte[] actualFile)
    {
        using var expected = RasterImage.Decode(expectedFile);
        using var actual = RasterImage.Decode(actualFile);
        Assert.AreEqual(0, MaxDifference(expected, actual));
    }

    private static double[] ReferenceDct(int[] block)
    {
        double[] result = new double[64];
        for (int v = 0; v < 8; v++)
        {
            for (int u = 0; u < 8; u++)
            {
                double sum = 0;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        sum += block[(y * 8) + x] * Math.Cos(((2 * x) + 1) * u * Math.PI / 16) * Math.Cos(((2 * y) + 1) * v * Math.PI / 16);
                    }
                }

                double cu = u == 0 ? Math.Sqrt(0.5) : 1;
                double cv = v == 0 ? Math.Sqrt(0.5) : 1;
                result[(v * 8) + u] = 0.25 * cu * cv * sum;
            }
        }

        return result;
    }

    private static List<(byte[] Counts, byte[] Symbols)> HuffmanTablesOf(ParsedJpeg parsed)
    {
        byte[] payload = parsed.Segment(0xC4).Payload;
        var tables = new List<(byte[], byte[])>();
        int offset = 0;
        while (offset < payload.Length)
        {
            byte[] counts = payload[(offset + 1)..(offset + 17)];
            int total = counts.Sum(static c => c);
            tables.Add((counts, payload[(offset + 17)..(offset + 17 + total)]));
            offset += 17 + total;
        }

        return tables;
    }

    // A small marker walker: the segments before the scan, the entropy-coded data with its restart markers, and the stuffing counts.
    private static ParsedJpeg Parse(byte[] data)
    {
        var parsed = new ParsedJpeg();
        Assert.AreEqual(0xFF, data[0]);
        Assert.AreEqual(0xD8, data[1]);
        int position = 2;
        while (position < data.Length)
        {
            Assert.AreEqual(0xFF, data[position], "marker at " + position);
            byte marker = data[position + 1];
            if (marker == 0xD9)
            {
                parsed.Segments.Add(new JpegSegment(marker, []));
                Assert.AreEqual(data.Length, position + 2, "nothing follows EOI");
                return parsed;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position + 2));
            parsed.Segments.Add(new JpegSegment(marker, data[(position + 4)..(position + 2 + length)]));
            position += 2 + length;
            if (marker != 0xDA)
            {
                continue;
            }

            while (true)
            {
                if (data[position] != 0xFF)
                {
                    position++;
                    continue;
                }

                byte next = data[position + 1];
                if (next == 0x00)
                {
                    parsed.StuffedBytes++;
                    position += 2;
                }
                else if (next is >= 0xD0 and <= 0xD7)
                {
                    parsed.Restarts.Add(next);
                    position += 2;
                }
                else if (next == 0xD9)
                {
                    break;
                }
                else
                {
                    parsed.UnstuffedMarkersInEntropy++;
                    position += 2;
                }
            }
        }

        Assert.Fail("The stream has no EOI.");
        return parsed;
    }

    private sealed record JpegSegment(byte Marker, byte[] Payload);

    private sealed class ParsedJpeg
    {
        internal List<JpegSegment> Segments { get; } = [];

        internal List<int> Restarts { get; } = [];

        internal int StuffedBytes { get; set; }

        internal int UnstuffedMarkersInEntropy { get; set; }

        internal JpegSegment Segment(byte marker)
        {
            return Segments.First(s => s.Marker == marker);
        }
    }

    // A stream that only writes forward: no seeking, no position, no length (FR-IMG-196).
    private sealed class ForwardOnlyStream : Stream
    {
        private readonly MemoryStream _bytes = new();

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        internal byte[] ToArray()
        {
            return _bytes.ToArray();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _bytes.Write(buffer, offset, count);
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _bytes.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
