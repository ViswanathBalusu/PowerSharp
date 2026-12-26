// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The MicroType Express decoder (T12.06.05, FR-LYT-355). There are no PowerPoint <c>.fntdata</c> fixtures, so the compressed data is
/// made by the independent test encoder (<see cref="MtxTestEncoder"/>, written from the W3C Member Submission) from the bundled test
/// fonts and from a small hinted font built here, and compared glyph by glyph and table by table with the originals. Hand-made vectors
/// with values worked out from the submission's tables and formulas check the codes the round trips share, and damaged data and the
/// <c>Font.MaxDecompressedSize</c> limit are checked last.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MtxDecoderTests
{
    private const string NotoSans = "Noto Sans";
    private const string Hebrew = "Noto Sans Hebrew";
    private const string Thai = "Noto Sans Thai";

    // ------------------------------------------------------------------ round trips of the bundled fonts

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(Hebrew, "default")]
    [DataRow(Thai, "run-length")]
    [DataRow(NotoSans, "default")]
    [DataRow("Noto Sans Arabic", "explicit-boxes")]
    [DataRow("Noto Sans Devanagari", "version-1")]
    [DataRow(Hebrew, "empty-glyph-counts")]
    [DataRow(Thai, "literals-only")]
    public void Decode_BundledFont_RebuildsEveryGlyphAndKeepsEveryOtherTable(string family, string variant)
    {
        byte[] original = TestFontFiles.Get(family).ReadAllBytes();
        byte[] mtx = MtxTestEncoder.Encode(original, Options(variant));
        Assert.IsLessThan(original.Length, mtx.Length, "The fixture is compressed.");
        var sink = new CollectingDiagnosticsSink();

        byte[] decoded = MtxDecoder.Decode(mtx, sink);

        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(original), BinaryPrimitives.ReadUInt32BigEndian(decoded));
        List<(string Tag, byte[] Data)> before = Woff2TestEncoder.ReadTables(original);
        List<(string Tag, byte[] Data)> after = Woff2TestEncoder.ReadTables(decoded);
        AssertTablesEqual(before, after);
        AssertGlyphsEqual(before, after);
        AssertWellFormedSfnt(decoded);
        AssertOutlinesEqual(original, decoded);
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void Decode_GlyphsTooLargeForTheShortLocaFormat_SwitchToTheLongFormat()
    {
        byte[] original = TestFontFiles.Get(NotoSans).ReadAllBytes();
        List<(string Tag, byte[] Data)> before = Woff2TestEncoder.ReadTables(original);
        Assert.IsGreaterThan(0x1FFFE, Table(before, "glyf").Length, "The test font needs more glyph data than short offsets reach.");

        byte[] decoded = MtxDecoder.Decode(MtxTestEncoder.Encode(original, new MtxTestOptions { ShortLocaFormat = true }));

        List<(string Tag, byte[] Data)> after = Woff2TestEncoder.ReadTables(decoded);
        Assert.AreEqual(1, BinaryPrimitives.ReadInt16BigEndian(Table(after, "head").AsSpan(50)));
        AssertGlyphsEqual(before, after);
        AssertWellFormedSfnt(decoded);
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void Decode_IsDeterministic()
    {
        byte[] mtx = MtxTestEncoder.Encode(TestFontFiles.Get(Thai).ReadAllBytes(), new MtxTestOptions { RunLength = true });

        CollectionAssert.AreEqual(MtxDecoder.Decode(mtx), MtxDecoder.Decode(mtx));
    }

    // ------------------------------------------------------------------ a hinted font: glyph programs, composites, cvt, hdmx and VDMX

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow("default")]
    [DataRow("run-length")]
    [DataRow("version-1")]
    [DataRow("empty-glyph-counts")]
    [DataRow("explicit-boxes")]
    [DataRow("no-hop-codes")]
    [DataRow("literals-only")]
    [DataRow("stored-device-metrics")]
    public void Decode_HintedFont_RebuildsProgramsCompositesCvtHdmxAndVdmx(string variant)
    {
        byte[] original = HintedFont.Build();
        var sink = new CollectingDiagnosticsSink();

        byte[] decoded = MtxDecoder.Decode(MtxTestEncoder.Encode(original, Options(variant)), sink);

        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
        List<(string Tag, byte[] Data)> before = Woff2TestEncoder.ReadTables(original);
        List<(string Tag, byte[] Data)> after = Woff2TestEncoder.ReadTables(decoded);
        Assert.IsFalse(after.Any(static t => t.Tag == "DSIG"), "The signature of the original file is left out.");
        foreach (string tag in new[] { "cvt ", "fpgm", "hdmx", "VDMX", "hhea", "hmtx" })
        {
            CollectionAssert.AreEqual(Table(before, tag), Table(after, tag), tag);
        }

        AssertGlyphsEqual(before, after);
        AssertWellFormedSfnt(decoded);

        // The rebuilt programs, worked out by hand from the push values (section 6.2) and the PUSHB/PUSHW forms of TrueType.
        byte[][] programs = Programs(after);
        CollectionAssert.AreEqual(new byte[] { 0xB2, 1, 2, 3, 0x2C }, programs[2], "Three byte values become one PUSHB[2].");
        CollectionAssert.AreEqual(new byte[] { 0xB0, 4, 0x2B }, programs[3], "The composite keeps its program.");
        CollectionAssert.AreEqual(new byte[] { 0xB0, 1, 0xB8, 0x01, 0x2C }, programs[5], "A byte value and a word value take PUSHB[0] and PUSHW[0].");
        Assert.HasCount(HintedFont.Glyph1ProgramLength, programs[1]);
        Assert.AreEqual(HintedFont.Glyph1ProgramLength, BinaryPrimitives.ReadUInt16BigEndian(Table(after, "maxp").AsSpan(26)), "maxSizeOfInstructions grows to the longest rebuilt program.");
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void Decode_ZeroContourGlyphWithAProgram_IsKeptWhenTheCountsFollowIt()
    {
        byte[] program = [0xB1, 7, 8, 0x2B];
        byte[] zeroContours = [.. new byte[10], 0, (byte)program.Length, .. program];
        byte[] original = HintedFont.Build(extraGlyph: zeroContours);

        byte[] decoded = MtxDecoder.Decode(MtxTestEncoder.Encode(original, new MtxTestOptions { EmptyGlyphCounts = true }));

        byte[][] programs = Programs(Woff2TestEncoder.ReadTables(decoded));
        CollectionAssert.AreEqual(program, programs[^1]);
    }

    // ------------------------------------------------------------------ hand-made vectors

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void Decode_HandMadeCompactGlyph_FollowsTheTripletTable()
    {
        // One contour whose end point is 3; the flags are rows 1, 11, 21 (off-curve) and 125 of the triplet table of section 5.11.
        byte[] glyf =
        [
            0x00, 0x01, 3,
            0x01, 0x0B, 0x80 | 21, 125,
            0x0A,                   // row 1: dx 0, dy +10
            0x14,                   // row 11: dx +20, dy 0
            0x23,                   // row 21: dx +(1 + 2), dy -(1 + 3)
            0x01, 0x00, 0x00, 0x05, // row 125: dx +256, dy -5
            0, 0,                   // push count and code size
        ];
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [("glyf", glyf), ("head", HintedFont.Head(indexFormat: 0)), ("loca", []), ("maxp", HintedFont.Maxp(1))]);
        byte[] mtx = MtxTestEncoder.Assemble(3, MtxTestEncoder.Compress(font, new MtxTestOptions()), MtxTestEncoder.Compress([], new MtxTestOptions()), MtxTestEncoder.Compress([], new MtxTestOptions()));

        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(MtxDecoder.Decode(mtx));

        var glyph = TestGlyph.Parse(Table(tables, "glyf"));
        Assert.AreEqual(1, glyph.Contours);
        Assert.AreEqual("0,1,279,10", $"{glyph.XMin},{glyph.YMin},{glyph.XMax},{glyph.YMax}", "The box is computed from the points.");
        CollectionAssert.AreEqual(new ushort[] { 3 }, glyph.EndPoints);
        Assert.AreEqual("0,10 20,10 23,6' 279,1", string.Join(" ", glyph.Points.Select(static p => $"{p.X},{p.Y}{(p.OnCurve ? "" : "'")}")));
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16BigEndian(Table(tables, "loca")));
        Assert.AreEqual(Table(tables, "glyf").Length / 2, BinaryPrimitives.ReadUInt16BigEndian(Table(tables, "loca").AsSpan(2)));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void Decode_HandMadeCvtHdmxAndVdmx_FollowSectionsFiveTwoToFiveFive()
    {
        // cvt: 3 values; 10, then +243 (248 = 1 x 238 + 5), then -241 (240 = -(1 x 238 + 3)).
        byte[] cvt = [0x00, 0x03, 0x0A, 0xF8, 0x05, 0xF0, 0x03];

        // hdmx: one record at 12 ppem for one glyph of advance 500 at 1000 units per em; predicted ((64 x 12 x 500 + 500) / 1000 + 32) / 64 = 6;
        // the surprise +1 (bits 1, 0, 0) makes 7. The stored record size 4 is 2 + 1 glyph, long-aligned.
        byte[] hdmx = [0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x04, 12, 7, 0x01];

        // VDMX: one ratio and one group of one entry, multipliers 1.0 and 0.5 (2048 and 1024 in 21.11); the surprises +2, -1 and 0 give
        // ppem 8 + 2 = 10, yMax (10 x 2048 + 1024) / 2048 - 1 = 9 and yMin -((10 x 1024 + 1024) / 2048) + 0 = -5. Bits 1,1,0,0, 1,0,1, 0.
        byte[] vdmx = [0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 1, 1, 1, 1, 0x00, 0x0C, 0x00, 0x01, 0x08, 0x00, 0x04, 0x00, 0x53, 0x00];
        byte[] font = SfntTestFonts.Font(
            SfntTestFonts.TrueType,
            [("cvt ", cvt), ("hdmx", hdmx), ("VDMX", vdmx), ("head", HintedFont.Head(indexFormat: 0)), ("hhea", HintedFont.Hhea(1)), ("hmtx", [0x01, 0xF4, 0x00, 0x00]), ("maxp", HintedFont.Maxp(1))]);
        byte[] mtx = MtxTestEncoder.Assemble(3, MtxTestEncoder.Compress(font, new MtxTestOptions()), [], []);

        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(MtxDecoder.Decode(mtx));

        CollectionAssert.AreEqual(new byte[] { 0x00, 0x0A, 0x00, 0xFD, 0x00, 0x0C }, Table(tables, "cvt "));
        CollectionAssert.AreEqual(new byte[] { 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x04, 12, 7, 7, 0 }, Table(tables, "hdmx"));
        CollectionAssert.AreEqual(
            new byte[] { 0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 1, 1, 1, 1, 0x00, 0x0C, 0x00, 0x01, 10, 10, 0x00, 0x0A, 0x00, 0x09, 0xFF, 0xFB },
            Table(tables, "VDMX"));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void MagnitudeBits_ReadTheExampleOfSectionFiveThree()
    {
        var reader = new CompactTables.MagnitudeBits([0x90, 0x48, 0x84]);
        int[] values = new int[13];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadValue();
        }

        int[] expected = [0, 0, 0, 0, 1, 1, 0, 1, 1, 0, 1, 0, 0];
        CollectionAssert.AreEqual(expected, values);
        Assert.IsFalse(reader.IsFaulted);

        // 0x05: bits 1, 0, 1 (magnitude 1, sign set), then five zeros; 0x0B: bits 1, 1, 0, 1 (magnitude 2, sign set).
        var negative = new CompactTables.MagnitudeBits([0x05]);
        Assert.AreEqual(-1, negative.ReadValue());
        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(0, negative.ReadValue());
        }

        Assert.IsFalse(negative.IsFaulted);
        _ = negative.ReadValue();
        Assert.IsTrue(negative.IsFaulted, "Reading past the data faults the reader.");
        var two = new CompactTables.MagnitudeBits([0x0B]);
        Assert.AreEqual(-2, two.ReadValue());
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(new byte[] { 5 }, 5)]
    [DataRow(new byte[] { 237 }, 237)]
    [DataRow(new byte[] { 248, 0 }, 238)]
    [DataRow(new byte[] { 255, 255 }, 2159)]
    [DataRow(new byte[] { 239, 0 }, 0)]
    [DataRow(new byte[] { 239, 7 }, -7)]
    [DataRow(new byte[] { 247, 255 }, -2159)]
    [DataRow(new byte[] { 238, 0x80, 0x00 }, -32768)]
    [DataRow(new byte[] { 238, 0x12, 0x34 }, 0x1234)]
    public void ReadCvtValue_ReadsEveryCodeOfSectionFiveTwo(byte[] bytes, int expected)
    {
        var reader = new FontDataReader(bytes);

        Assert.AreEqual(expected, CompactTables.ReadCvtValue(ref reader));
        Assert.AreEqual(bytes.Length, reader.Position);
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(new byte[] { 100 }, 100)]
    [DataRow(new byte[] { 255, 0 }, 250)]
    [DataRow(new byte[] { 255, 255 }, 505)]
    [DataRow(new byte[] { 254, 0 }, 500)]
    [DataRow(new byte[] { 254, 255 }, 755)]
    [DataRow(new byte[] { 250, 0 }, 0)]
    [DataRow(new byte[] { 250, 7 }, -7)]
    [DataRow(new byte[] { 250, 255, 0 }, -250)]
    [DataRow(new byte[] { 250, 254, 255 }, -755)]
    [DataRow(new byte[] { 253, 0x80, 0x00 }, -32768)]
    [DataRow(new byte[] { 253, 0x7F, 0xFF }, 32767)]
    public void Read255Short_ReadsEveryFormOfSectionSixOneTwo(byte[] bytes, int expected)
    {
        var reader = new FontDataReader(bytes);

        Assert.AreEqual(expected, CompactTables.Read255Short(reader.ReadByte(), ref reader));
        Assert.AreEqual(bytes.Length, reader.Position);
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(new byte[] { 7, 1, 251, 2 }, new[] { 7, 1, 7, 2, 7 })]
    [DataRow(new byte[] { 7, 1, 252, 2, 3 }, new[] { 7, 1, 7, 2, 7, 3, 7 })]
    [DataRow(new byte[] { 7, 1, 252, 250, 2, 253, 0x01, 0x00 }, new[] { 7, 1, 7, -2, 7, 256, 7 })]
    public void ReadPushValues_ExpandsTheHopCodesOfSectionSixTwoFour(byte[] bytes, int[] expected)
    {
        var reader = new FontDataReader(bytes);
        int[] values = new int[expected.Length];

        Assert.IsNull(CompactTables.ReadPushValues(ref reader, values));
        CollectionAssert.AreEqual(expected, values);
        Assert.AreEqual(bytes.Length, reader.Position);
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(new byte[] { 251, 1 }, 3, DisplayName = "Hop3 with no value two back")]
    [DataRow(new byte[] { 7, 1, 252, 2, 3 }, 5, DisplayName = "Hop4 past the push count")]
    [DataRow(new byte[] { 7, 255 }, 2, DisplayName = "truncated value")]
    public void ReadPushValues_RejectsBrokenPushData(byte[] bytes, int count)
    {
        var reader = new FontDataReader(bytes);

        Assert.IsNotNull(CompactTables.ReadPushValues(ref reader, new int[count]));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void WritePushes_UsesTheShortAndLongPushInstructions()
    {
        int[] nine = [.. Enumerable.Range(0, 9)];
        int[] words = [-1, 256, -32768];
        int[] many = [.. Enumerable.Range(0, 256).Select(static i => i % 200)];

        Assert.AreEqual("4009000102030405060708", Push(nine));
        Assert.AreEqual("BAFFFF01008000", Push(words));
        string expected = "40FF" + Convert.ToHexString(many.Take(255).Select(static v => (byte)v).ToArray()) + "B0" + ((byte)many[255]).ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual(expected, Push(many), "At most 255 values per NPUSHB.");
        Assert.AreEqual("B8FFFFB0FF", Push([-1, 255]));
        Assert.AreEqual(string.Empty, Push([]));
    }

    /// <summary>The tree of the test encoder follows the sample code step by step; long codes, equal weights and swaps all come up.</summary>
    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(8)]
    [DataRow(267)]
    [DataRow(323)]
    public void AdaptiveHuffmanTree_StaysTheTreeOfTheSampleCode(int range)
    {
        var random = new Random(range);
        for (int spread = 1; spread <= 4; spread++)
        {
            // A higher power prefers low symbols, so that the codes of the others get long; a run of one symbol follows now and then.
            var symbols = new List<int>();
            while (symbols.Count < 20_000)
            {
                int symbol = (int)(range * Math.Pow(random.NextDouble(), spread * spread));
                symbols.AddRange(Enumerable.Repeat(symbol, random.Next(50) == 0 ? 300 : 1));
            }

            var writer = new MtxTestEncoder.BitWriter();
            var expected = new MtxTestEncoder.TestHuffmanTree(range);
            foreach (int symbol in symbols)
            {
                expected.Write(writer, symbol);
            }

            var bits = new Lzcomp.BitInput(writer.ToArray());
            var tree = new Lzcomp.AdaptiveHuffmanTree(range);
            for (int i = 0; i < symbols.Count; i++)
            {
                // Both ways to read share the tree; the one for small trees sees only the table.
                int actual = range <= Lzcomp.AdaptiveHuffmanTree.MaxChunkRange && (i & 1) == 0 ? tree.ReadChunk(ref bits) : tree.Read(ref bits);
                Assert.AreEqual(symbols[i], actual, $"spread {spread}, symbol {i}");
            }

            Assert.IsFalse(bits.IsFaulted);
        }
    }

    /// <summary>Every length of data and every way to read it gives the bits in order, then zeros and a fault at the first bit past the end.</summary>
    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void BitInput_ReadsEveryBitOnce_AndFaultsPastTheEnd()
    {
        var random = new Random(5);
        for (int round = 0; round < 500; round++)
        {
            byte[] data = new byte[random.Next(24)];
            random.NextBytes(data);
            string expected = string.Concat(data.Select(static b => Convert.ToString(b, 2).PadLeft(8, '0')));
            var bits = new Lzcomp.BitInput(data);
            int position = 0;
            while (position <= expected.Length)
            {
                int count = random.Next(1, 33);
                string part = expected[Math.Min(position, expected.Length)..Math.Min(position + count, expected.Length)].PadRight(count, '0');

                Assert.AreEqual(Convert.ToUInt32(part, 2), bits.ReadBits(count), $"round {round}, {count} bits at {position}");
                position += count;
                Assert.AreEqual(position > expected.Length, bits.IsFaulted, $"round {round}, {position} of {expected.Length} bits");
            }

            Assert.AreEqual(0u, bits.ReadBits(32));
            Assert.IsTrue(bits.IsFaulted);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void Lzcomp_PreloadIsThePairsThenEveryByteFourTimes()
    {
        byte[] window = new byte[Lzcomp.PreloadLength];

        Lzcomp.Preload(window);

        Assert.AreEqual(7168, window.Length);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 1, 0, 2 }, window[..6]);
        CollectionAssert.AreEqual(new byte[] { 0, 95, 1, 0 }, window[190..194]);
        CollectionAssert.AreEqual(new byte[] { 31, 95, 0, 0, 0, 0, 1, 1 }, window[6142..6150]);
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255 }, window[^4..]);
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(new byte[] { 0b1010_0000 }, 5)]
    [DataRow(new byte[] { 0b0000_0000 }, 0)]
    [DataRow(new byte[] { 0b1110_0000 }, 7)]
    public void AdaptiveHuffmanTree_OfEightSymbols_StartsAsAPerfectTree(byte[] bits, int expected)
    {
        // After the two initial passes every leaf weighs 3 and no node was swapped: leaf 8 + s is reached by the three bits of s.
        var tree = new Lzcomp.AdaptiveHuffmanTree(8);
        var input = new Lzcomp.BitInput(bits);

        Assert.AreEqual(expected, tree.Read(ref input));
        Assert.IsFalse(input.IsFaulted);
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(new byte[] { 0x00, 0x00, 0x00, 0x00 }, true, DisplayName = "no run-length coding")]
    [DataRow(new byte[] { 0x80, 0x00, 0x00, 0x00 }, true, DisplayName = "run-length coding of nothing")]
    [DataRow(new byte[] { 0x00, 0x00, 0x00 }, false, DisplayName = "version 1 without the flag")]
    [DataRow(new byte[0], true, DisplayName = "empty block")]
    public void Lzcomp_BlockOfLengthZero_DecompressesToNothing(byte[] block, bool hasRunLengthFlag)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        ReadOnlyMemory<byte> output = Lzcomp.Decompress(block, hasRunLengthFlag, new MtxContext(reporter, null, 1000), 10);

        Assert.AreEqual(0, output.Length);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [DataRow(true, false, true)]
    [DataRow(false, true, true)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    public void Lzcomp_RoundTripsLiteralsDuplicatesCopiesAndRuns(bool copies, bool duplicates, bool runLength)
    {
        var random = new Random(1234);
        var data = new List<byte>();
        for (int i = 0; i < 4000; i++)
        {
            switch (random.Next(5))
            {
                case 0:
                    data.Add((byte)random.Next(256));
                    break;
                case 1:
                    data.AddRange(Enumerable.Repeat((byte)random.Next(256), random.Next(1, 300)));
                    break;
                case 2 when data.Count > 10:
                    int start = random.Next(data.Count - 5);
                    data.AddRange(data.Skip(start).Take(random.Next(2, 600)).ToArray());
                    break;
                default:
                    data.AddRange(Encoding.ASCII.GetBytes("glyf loca push "));
                    break;
            }
        }

        byte[] input = [.. data];
        byte[] block = MtxTestEncoder.Compress(input, new MtxTestOptions { Copies = copies, Duplicates = duplicates, RunLength = runLength });
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        ReadOnlyMemory<byte> output = Lzcomp.Decompress(block, true, new MtxContext(reporter, null, block.Length), 10);

        CollectionAssert.AreEqual(input, output.ToArray());
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ------------------------------------------------------------------ the EOT hand-off

    [TestMethod]
    [Requirement("FR-LYT-029")]
    [Requirement("FR-LYT-355")]
    public void FontFaceLoad_MtxDataOfTheBundledFont_LoadsTheSameFace()
    {
        byte[] original = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] decoded = MtxDecoder.Decode(MtxTestEncoder.Encode(original));

        FontFace before = FontFace.Load(original)[0];
        FontFace after = FontFace.Load(decoded)[0];

        Assert.AreEqual(before.FamilyName, after.FamilyName);
        Assert.AreEqual(before.GlyphCount, after.GlyphCount);
        Assert.IsTrue(after.TryGetGlyph(0x05D0, out ushort alef));
        Assert.AreEqual(before.GetOutline(alef).Path, after.GetOutline(alef).Path);
    }

    // ------------------------------------------------------------------ malformed data and limits (FR-LYT-430, TR-LYT-002)

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [Requirement("FR-LYT-430")]
    [DataRow((byte)0)]
    [DataRow((byte)4)]
    [DataRow((byte)255)]
    public void Decode_UnknownVersion_IsUnsupportedWithOnePs1201(byte version)
    {
        byte[] mtx = MtxTestEncoder.Encode(HintedFont.Build());
        mtx[0] = version;
        var sink = new CollectingDiagnosticsSink();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => MtxDecoder.Decode(mtx, sink));

        Assert.Contains("MicroType Express", exception.Message);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    public void Decode_FontCollectionInTheFirstBlock_IsUnsupported()
    {
        byte[] collection = SfntTestFonts.Collection(1, [[("head", HintedFont.Head(0)), ("maxp", HintedFont.Maxp(0))]]);
        byte[] mtx = MtxTestEncoder.Assemble(3, MtxTestEncoder.Compress(collection, new MtxTestOptions()), [], []);
        var sink = new CollectingDiagnosticsSink();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => MtxDecoder.Decode(mtx, sink));
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [Requirement("FR-LYT-430")]
    [DataRow("short header")]
    [DataRow("second block before the header end")]
    [DataRow("third block before the second")]
    [DataRow("third block past the end")]
    [DataRow("first block not an sfnt")]
    [DataRow("table outside the block")]
    [DataRow("glyph data cut")]
    [DataRow("push data cut")]
    [DataRow("code cut")]
    [DataRow("cvt cut")]
    public void Decode_MalformedData_IsRejectedWithOnePs1201(string fault)
    {
        byte[] original = HintedFont.Build();
        var options = new MtxTestOptions();
        (byte[] font, byte[] push, byte[] code) = MtxTestEncoder.ToCompactTables(original, options);
        byte[] mtx;
        switch (fault)
        {
            case "short header":
                mtx = [3, 0, 0, 0, 0, 0, 10, 0, 0];
                break;
            case "first block not an sfnt":
                mtx = Encode(With(font, static f => f[0] = 0x42), push, code);
                break;
            case "table outside the block":
                mtx = Encode(With(font, static f => BinaryPrimitives.WriteUInt32BigEndian(f.AsSpan(12 + 12), (uint)f.Length)), push, code);
                break;
            case "glyph data cut":
                mtx = Encode(CutTable(font, "glyf", 7), push, code);
                break;
            case "push data cut":
                mtx = Encode(font, push[..^3], code);
                break;
            case "code cut":
                mtx = Encode(font, push, code[..^1]);
                break;
            case "cvt cut":
                mtx = Encode(CutTable(font, "cvt ", 1), push, code);
                break;
            default:
                mtx = Encode(font, push, code);
                int second = (mtx[4] << 16) | (mtx[5] << 8) | mtx[6];
                int value = fault switch
                {
                    "second block before the header end" => 9,
                    "third block before the second" => second - 1,
                    _ => mtx.Length + 1,
                };
                int field = fault == "second block before the header end" ? 4 : 7;
                mtx[field] = (byte)(value >> 16);
                mtx[field + 1] = (byte)(value >> 8);
                mtx[field + 2] = (byte)value;
                break;
        }

        var sink = new CollectingDiagnosticsSink();

        Assert.ThrowsExactly<CorruptDocumentException>(() => MtxDecoder.Decode(mtx, sink));
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [Requirement("FR-LYT-430")]
    public void Decode_StreamsLeftOverAfterTheLastGlyph_AreIgnoredWithPs1202()
    {
        byte[] original = HintedFont.Build();
        var options = new MtxTestOptions();
        (byte[] font, byte[] push, byte[] code) = MtxTestEncoder.ToCompactTables(original, options);
        var sink = new CollectingDiagnosticsSink();

        byte[] decoded = MtxDecoder.Decode(Encode(font, push, [.. code, 1, 2, 3]), sink);

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
        Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count);
        AssertGlyphsEqual(Woff2TestEncoder.ReadTables(original), Woff2TestEncoder.ReadTables(decoded));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [Requirement("FR-LYT-430")]
    [DataRow("hdmx")]
    [DataRow("VDMX")]
    public void Decode_DamagedDeviceMetrics_AreLeftOutWithPs1202(string tag)
    {
        byte[] original = HintedFont.Build();
        (byte[] font, byte[] push, byte[] code) = MtxTestEncoder.ToCompactTables(original, new MtxTestOptions());
        int keep = tag == "hdmx" ? 8 + (2 * 2) : 6 + 12 + 6 + 6;
        var sink = new CollectingDiagnosticsSink();

        byte[] decoded = MtxDecoder.Decode(Encode(CutTable(font, tag, TableLength(font, tag) - keep), push, code), sink);

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(decoded);
        Assert.IsFalse(tables.Any(t => t.Tag == tag));
        CollectionAssert.AreEqual(Table(Woff2TestEncoder.ReadTables(original), "cvt "), Table(tables, "cvt "));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [Requirement("FR-LYT-430")]
    public void Decode_StatedLengthBeyondTheLimit_IsRejectedBeforeItIsAllocated()
    {
        // The run-length flag 0, then the 24-bit length 0xFFFFFF: 16 MiB from 14 bytes of data, far more than 100 times its size.
        byte[] mtx = MtxTestEncoder.Assemble(3, [0x7F, 0xFF, 0xFF, 0x80], [], []);
        var sink = new CollectingDiagnosticsSink();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => MtxDecoder.Decode(mtx, sink));

        Assert.Contains("MaxDecompressedSize", exception.Message);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [Requirement("FR-LYT-430")]
    public void Decode_TruncatedData_NeverFailsOtherwiseThanWithPs1201()
    {
        byte[] mtx = MtxTestEncoder.Encode(HintedFont.Build(), new MtxTestOptions { RunLength = true });
        for (int length = 0; length < mtx.Length; length++)
        {
            AssertFailsCleanly(mtx[..length], "length " + length);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-355")]
    [Requirement("FR-LYT-430")]
    public void Decode_RandomlyDamagedData_NeverFailsOtherwiseThanWithPs1201()
    {
        byte[] mtx = MtxTestEncoder.Encode(HintedFont.Build());
        var random = new Random(20261211);
        for (int round = 0; round < 400; round++)
        {
            byte[] damaged = (byte[])mtx.Clone();
            int changes = random.Next(1, 4);
            for (int i = 0; i < changes; i++)
            {
                damaged[random.Next(10, damaged.Length)] = (byte)random.Next(256);
            }

            AssertFailsCleanly(damaged, "round " + round);
        }
    }

    // ------------------------------------------------------------------ helpers

    private static MtxTestOptions Options(string variant)
    {
        return variant switch
        {
            "default" => new MtxTestOptions(),
            "run-length" => new MtxTestOptions { RunLength = true },
            "version-1" => new MtxTestOptions { Version = 1 },
            "empty-glyph-counts" => new MtxTestOptions { EmptyGlyphCounts = true },
            "explicit-boxes" => new MtxTestOptions { ExplicitBoxes = true },
            "no-hop-codes" => new MtxTestOptions { HopCodes = false },
            "literals-only" => new MtxTestOptions { Copies = false, Duplicates = false },
            "stored-device-metrics" => new MtxTestOptions { StoreHdmx = true, StoreVdmx = true },
            _ => throw new ArgumentOutOfRangeException(nameof(variant)),
        };
    }

    private static byte[] Encode(byte[] font, byte[] push, byte[] code)
    {
        var options = new MtxTestOptions();
        return MtxTestEncoder.Assemble(3, MtxTestEncoder.Compress(font, options), MtxTestEncoder.Compress(push, options), MtxTestEncoder.Compress(code, options));
    }

    private static void AssertFailsCleanly(byte[] mtx, string what)
    {
        var sink = new CollectingDiagnosticsSink();
        try
        {
            byte[] decoded = MtxDecoder.Decode(mtx, sink);
            Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count, what);
            Assert.IsGreaterThanOrEqualTo(12, decoded.Length, what);
        }
        catch (PowerSharpException exception) when (exception is CorruptDocumentException or UnsupportedFormatException)
        {
            Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"), what);
        }
    }

    private static byte[] With(byte[] data, Action<byte[]> change)
    {
        byte[] copy = (byte[])data.Clone();
        change(copy);
        return copy;
    }

    private static int TableLength(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            }
        }

        throw new InvalidOperationException(tag);
    }

    // Shortens the stated length of a table in the directory.
    private static byte[] CutTable(byte[] font, string tag, int bytes)
    {
        byte[] copy = (byte[])font.Clone();
        int count = BinaryPrimitives.ReadUInt16BigEndian(copy.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(copy, record, 4) == tag)
            {
                uint length = BinaryPrimitives.ReadUInt32BigEndian(copy.AsSpan(record + 12));
                BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(record + 12), length - (uint)bytes);
            }
        }

        return copy;
    }

    private static string Push(int[] values)
    {
        byte[] output = new byte[CompactTables.PushLength(values)];
        int written = CompactTables.WritePushes(values, output);
        Assert.AreEqual(output.Length, written);
        return Convert.ToHexString(output);
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message));
    }

    private static byte[] Table(List<(string Tag, byte[] Data)> tables, string tag)
    {
        return tables.Single(t => t.Tag == tag).Data;
    }

    // Every table but the rebuilt glyph tables and the signature is unchanged; head differs only in checkSumAdjustment.
    private static void AssertTablesEqual(List<(string Tag, byte[] Data)> expected, List<(string Tag, byte[] Data)> actual)
    {
        string[] expectedTags = [.. expected.Select(static t => t.Tag).Where(static t => t != "DSIG").Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expectedTags, actual.Select(static t => t.Tag).ToArray());
        foreach ((string tag, byte[] data) in expected)
        {
            if (tag is "glyf" or "loca" or "DSIG")
            {
                continue;
            }

            byte[] after = Table(actual, tag);
            if (tag == "head")
            {
                CollectionAssert.AreEqual(data[..8], after[..8], tag);
                CollectionAssert.AreEqual(data[12..], after[12..], tag);
                continue;
            }

            CollectionAssert.AreEqual(data, after, tag);
        }
    }

    private static void AssertGlyphsEqual(List<(string Tag, byte[] Data)> expected, List<(string Tag, byte[] Data)> actual)
    {
        int glyphCount = BinaryPrimitives.ReadUInt16BigEndian(Table(expected, "maxp").AsSpan(4));
        string[] before = Glyphs(expected, glyphCount);
        string[] after = Glyphs(actual, glyphCount);
        for (int g = 0; g < glyphCount; g++)
        {
            Assert.AreEqual(before[g], after[g], "glyph " + g);
        }
    }

    // Everything about each glyph except the overlap flag, which the Compact Table Format does not carry; programs by their push
    // values and the rest, since the pushes are rebuilt in their own form.
    private static string[] Glyphs(List<(string Tag, byte[] Data)> tables, int glyphCount)
    {
        byte[] glyf = Table(tables, "glyf");
        byte[] loca = Table(tables, "loca");
        int indexFormat = BinaryPrimitives.ReadInt16BigEndian(Table(tables, "head").AsSpan(50));
        Assert.AreEqual((glyphCount + 1) * (indexFormat == 0 ? 2 : 4), loca.Length, "The loca table matches indexToLocFormat.");
        string[] glyphs = new string[glyphCount];
        for (int g = 0; g < glyphCount; g++)
        {
            int start = Offset(loca, indexFormat, g);
            int end = Offset(loca, indexFormat, g + 1);
            var glyph = TestGlyph.Parse(glyf.AsSpan(start, end - start));
            if (glyph.IsEmpty)
            {
                glyphs[g] = "empty";
                continue;
            }

            (List<int> values, byte[] rest) = MtxTestEncoder.SplitPushes(glyph.Instructions);
            glyphs[g] = string.Join(
                "|",
                glyph.Contours,
                $"{glyph.XMin},{glyph.YMin},{glyph.XMax},{glyph.YMax}",
                string.Join(",", glyph.EndPoints),
                string.Join(",", values) + "/" + Convert.ToHexString(rest),
                string.Join(" ", glyph.Points.Select(static p => $"{p.X},{p.Y}{(p.OnCurve ? "" : "'")}")),
                Convert.ToHexString(glyph.Components),
                glyph.HasInstructions);
        }

        return glyphs;
    }

    private static byte[][] Programs(List<(string Tag, byte[] Data)> tables)
    {
        byte[] glyf = Table(tables, "glyf");
        byte[] loca = Table(tables, "loca");
        int indexFormat = BinaryPrimitives.ReadInt16BigEndian(Table(tables, "head").AsSpan(50));
        int glyphCount = BinaryPrimitives.ReadUInt16BigEndian(Table(tables, "maxp").AsSpan(4));
        byte[][] programs = new byte[glyphCount][];
        for (int g = 0; g < glyphCount; g++)
        {
            int start = Offset(loca, indexFormat, g);
            int end = Offset(loca, indexFormat, g + 1);
            ReadOnlySpan<byte> data = glyf.AsSpan(start, end - start);
            if (data.Length >= 12 && BinaryPrimitives.ReadInt16BigEndian(data) == 0)
            {
                programs[g] = data.Slice(12, BinaryPrimitives.ReadUInt16BigEndian(data[10..])).ToArray();
                continue;
            }

            programs[g] = data.IsEmpty ? [] : TestGlyph.Parse(data).Instructions;
        }

        return programs;
    }

    private static int Offset(byte[] loca, int indexFormat, int index)
    {
        return indexFormat == 0 ? 2 * BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(2 * index)) : (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * index));
    }

    private static void AssertWellFormedSfnt(byte[] sfnt)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(sfnt.AsSpan(4));
        string previous = string.Empty;
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(sfnt, record, 4);
            uint checksum = BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(record + 4));
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(record + 12));
            Assert.IsLessThan(0, string.CompareOrdinal(previous, tag), "Records are sorted by tag.");
            Assert.AreEqual(0, offset % 4, tag);
            Assert.AreEqual(SfntTestFonts.Checksum(sfnt.AsSpan(offset, length).ToArray(), tag == "head"), checksum, tag);
            previous = tag;
        }

        Assert.AreEqual(0xB1B0AFBAu, SfntTestFonts.Checksum(sfnt), "The checksum of the whole font with checkSumAdjustment is the magic number.");
    }

    private static void AssertOutlinesEqual(byte[] original, byte[] decoded)
    {
        FontFace before = FontFace.Load(original)[0];
        FontFace after = FontFace.Load(decoded)[0];
        Assert.AreEqual(before.GlyphCount, after.GlyphCount);
        for (int g = 0; g < before.GlyphCount; g++)
        {
            Assert.AreEqual(before.GetOutline((ushort)g).Path, after.GetOutline((ushort)g).Path, "glyph " + g);
            Assert.AreEqual(before.GetGlyphMetrics((ushort)g), after.GetGlyphMetrics((ushort)g), "glyph " + g);
        }
    }

    /// <summary>A small hinted TrueType font built byte by byte: glyph programs, composites, a stored box, cvt, fpgm, hdmx, VDMX and DSIG.</summary>
    private static class HintedFont
    {
        /// <summary>The length of the rebuilt program of glyph 1, worked out by hand: the push runs b, w, b, w, b, w, b, 4w, b, 8w, 8b take 2+3+2+3+2+3+2+9+2+17+9 = 54 bytes, plus 3 code bytes.</summary>
        public const int Glyph1ProgramLength = 57;

        private const int MetricCount = 4;

        public static byte[] Build(byte[]? extraGlyph = null)
        {
            short[] glyph1Values = [5, 300, 5, 600, 5, 1000, 5, -3, -400, -32768, 32767, 250, 505, 506, 755, 756, -249, -250, -755, -756, 0, 7, 9, 7, 11, 7, 13, 7];
            var glyph1Program = new List<byte> { 0x41, (byte)glyph1Values.Length };
            foreach (short value in glyph1Values)
            {
                glyph1Program.Add((byte)(value >> 8));
                glyph1Program.Add((byte)value);
            }

            glyph1Program.AddRange([0x2B, 0x10, 0x20]);
            List<byte[]> glyphs =
            [
                [],
                Simple([3, 6], [(0, 0, true), (500, 0, true), (500, 700, true), (0, 700, true), (100, 100, false), (400, 100, true), (250, 600, false)], [.. glyph1Program], null),
                Simple([2], [(10, 10, true), (60, 10, true), (35, 90, true)], [0xB2, 1, 2, 3, 0x2C], (0, -20, 80, 120)),
                Composite(),
                [],
                Simple([9], [(0, 0, true), (10, 0, true), (20, 0, true), (30, 0, true), (40, 0, true), (5000, 5000, false), (-3000, 100, false), (-3000, 1400, true), (300, -2000, true), (301, -2001, false)], [0xB0, 1, 0xB8, 0x01, 0x2C], null),
            ];
            if (extraGlyph is not null)
            {
                glyphs.Add(extraGlyph);
            }

            int glyphCount = glyphs.Count;
            var glyf = new List<byte>();
            var loca = new List<byte>();
            foreach (byte[] glyph in glyphs)
            {
                AddU16(loca, (ushort)(glyf.Count / 2));
                glyf.AddRange(glyph);
                if (glyf.Count % 2 != 0)
                {
                    glyf.Add(0);
                }
            }

            AddU16(loca, (ushort)(glyf.Count / 2));
            var hmtx = new List<byte>();
            ushort[] advances = [500, 600, 1000, 700];
            for (int i = 0; i < MetricCount; i++)
            {
                AddU16(hmtx, advances[i]);
                AddU16(hmtx, (ushort)(10 * i));
            }

            for (int i = MetricCount; i < glyphCount; i++)
            {
                AddU16(hmtx, 5);
            }

            short[] cvtValues = [0, 237, 475, 476, 2635, 476, -1683, -1684, 30000, -30000, 32767, -32768, 12, 12];
            var cvt = new List<byte>();
            foreach (short value in cvtValues)
            {
                AddU16(cvt, unchecked((ushort)value));
            }

            return SfntTestFonts.Font(
                SfntTestFonts.TrueType,
                [
                    ("DSIG", [0, 0, 0, 1, 0, 0, 0, 0]),
                    ("VDMX", Vdmx()),
                    ("cvt ", [.. cvt]),
                    ("fpgm", [0xB0, 0x00, 0x2C, 0x2D]),
                    ("glyf", [.. glyf]),
                    ("hdmx", Hdmx(glyphCount)),
                    ("head", Head(indexFormat: 0)),
                    ("hhea", Hhea(MetricCount)),
                    ("hmtx", [.. hmtx]),
                    ("loca", [.. loca]),
                    ("maxp", Maxp(glyphCount)),
                ]);
        }

        public static byte[] Head(int indexFormat)
        {
            byte[] head = new byte[54];
            BinaryPrimitives.WriteUInt32BigEndian(head, 0x00010000);
            BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(12), 0x5F0F3CF5);
            BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(18), 1000);
            BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), (short)indexFormat);
            return head;
        }

        public static byte[] Maxp(int glyphCount)
        {
            byte[] maxp = new byte[32];
            BinaryPrimitives.WriteUInt32BigEndian(maxp, 0x00010000);
            BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), (ushort)glyphCount);
            return maxp;
        }

        public static byte[] Hhea(int metricCount)
        {
            byte[] hhea = new byte[36];
            BinaryPrimitives.WriteUInt32BigEndian(hhea, 0x00010000);
            BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), (ushort)metricCount);
            return hhea;
        }

        // Two device records at 12 and 20 ppem; the widths are near the scaled advances, with a few far from them.
        private static byte[] Hdmx(int glyphCount)
        {
            int recordSize = (2 + glyphCount + 3) & ~3;
            var hdmx = new List<byte>();
            AddU16(hdmx, 0);
            AddU16(hdmx, 2);
            hdmx.AddRange([0, 0, 0, (byte)recordSize]);
            byte[][] widths = [[6, 7, 12, 9, 0, 0, 0], [10, 12, 21, 14, 255, 1, 3]];
            for (int r = 0; r < 2; r++)
            {
                hdmx.Add(r == 0 ? (byte)12 : (byte)20);
                hdmx.Add(r == 0 ? (byte)12 : (byte)255);
                hdmx.AddRange(widths[r].Take(glyphCount));
                hdmx.AddRange(new byte[recordSize - 2 - glyphCount]);
            }

            return [.. hdmx];
        }

        // Three ratios over two groups; the last ratio shares the first group.
        private static byte[] Vdmx()
        {
            (int Ppem, int YMax, int YMin)[][] groups =
            [
                [(8, 8, -2), (9, 9, -3), (10, 10, -3), (12, 11, -3), (13, 13, -4), (40, 38, -10)],
                [(10, 12, -1), (11, 12, -2)],
            ];
            var vdmx = new List<byte>();
            AddU16(vdmx, 1);
            AddU16(vdmx, (ushort)groups.Length);
            AddU16(vdmx, 3);
            vdmx.AddRange([1, 1, 1, 1, 1, 1, 2, 2, 0, 0, 0, 0]);
            int first = 6 + 12 + 6;
            int second = first + 4 + (6 * groups[0].Length);
            AddU16(vdmx, (ushort)first);
            AddU16(vdmx, (ushort)second);
            AddU16(vdmx, (ushort)first);
            foreach ((int Ppem, int YMax, int YMin)[] group in groups)
            {
                AddU16(vdmx, (ushort)group.Length);
                vdmx.Add((byte)group[0].Ppem);
                vdmx.Add((byte)group[^1].Ppem);
                foreach ((int ppem, int yMax, int yMin) in group)
                {
                    AddU16(vdmx, (ushort)ppem);
                    AddU16(vdmx, unchecked((ushort)(short)yMax));
                    AddU16(vdmx, unchecked((ushort)(short)yMin));
                }
            }

            return [.. vdmx];
        }

        // A simple glyph with every coordinate as a word and no repeated flags; box null means the box of the points.
        private static byte[] Simple(ushort[] ends, (int X, int Y, bool On)[] points, byte[] program, (short XMin, short YMin, short XMax, short YMax)? box)
        {
            var glyph = new List<byte>();
            AddU16(glyph, (ushort)ends.Length);
            (short xMin, short yMin, short xMax, short yMax) = box ?? ((short)points.Min(static p => p.X), (short)points.Min(static p => p.Y), (short)points.Max(static p => p.X), (short)points.Max(static p => p.Y));
            AddU16(glyph, unchecked((ushort)xMin));
            AddU16(glyph, unchecked((ushort)yMin));
            AddU16(glyph, unchecked((ushort)xMax));
            AddU16(glyph, unchecked((ushort)yMax));
            foreach (ushort end in ends)
            {
                AddU16(glyph, end);
            }

            AddU16(glyph, (ushort)program.Length);
            glyph.AddRange(program);
            foreach ((int X, int Y, bool On) point in points)
            {
                glyph.Add(point.On ? (byte)1 : (byte)0);
            }

            int previous = 0;
            foreach ((int X, int Y, bool On) point in points)
            {
                AddU16(glyph, unchecked((ushort)(short)(point.X - previous)));
                previous = point.X;
            }

            previous = 0;
            foreach ((int X, int Y, bool On) point in points)
            {
                AddU16(glyph, unchecked((ushort)(short)(point.Y - previous)));
                previous = point.Y;
            }

            return [.. glyph];
        }

        // Three components: words with a scale, bytes with x and y scales, bytes with a 2x2 matrix and the program flag.
        private static byte[] Composite()
        {
            var glyph = new List<byte>();
            AddU16(glyph, 0xFFFF);
            AddU16(glyph, unchecked((ushort)-50));
            AddU16(glyph, unchecked((ushort)-60));
            AddU16(glyph, 900);
            AddU16(glyph, 800);
            AddU16(glyph, 0x0001 | 0x0002 | 0x0008 | 0x0020);
            AddU16(glyph, 1);
            AddU16(glyph, unchecked((ushort)-50));
            AddU16(glyph, 300);
            AddU16(glyph, 0x2000);
            AddU16(glyph, 0x0002 | 0x0040 | 0x0020);
            AddU16(glyph, 2);
            glyph.AddRange([10, 0xF6]);
            AddU16(glyph, 0x4000);
            AddU16(glyph, 0x3000);
            AddU16(glyph, 0x0002 | 0x0080 | 0x0100);
            AddU16(glyph, 5);
            glyph.AddRange([0, 0]);
            AddU16(glyph, 0x4000);
            AddU16(glyph, 0x0100);
            AddU16(glyph, 0xFF00);
            AddU16(glyph, 0x4000);
            AddU16(glyph, 3);
            glyph.AddRange([0xB0, 4, 0x2B]);
            return [.. glyph];
        }

        private static void AddU16(List<byte> output, ushort value)
        {
            output.Add((byte)(value >> 8));
            output.Add((byte)value);
        }
    }
}
