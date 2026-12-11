// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The WOFF 2.0 decoder (T12.06.02, FR-LYT-352): conformance-style fixtures built from the bundled test fonts (spec 36 FR-TST-023, never
/// system fonts) with the independent test encoder, hand-made transformed tables whose expected values come from the triplet table of
/// the W3C specification, malformed data, and the <c>Font.MaxDecompressedSize</c> limit.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class Woff2DecoderTests
{
    private const string NotoSans = "Noto Sans";
    private const string Hebrew = "Noto Sans Hebrew";
    private const string Thai = "Noto Sans Thai";
    private const string Cjk = "Noto Sans CJK SC";

    // ------------------------------------------------------------------ round trips of the bundled fonts

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow(Hebrew)]
    [DataRow(Thai)]
    [DataRow(NotoSans)]
    public void Decode_NullTransformedFont_ReturnsEveryTableUnchanged(string family)
    {
        byte[] original = TestFontFiles.Get(family).ReadAllBytes();
        byte[] woff2 = Woff2TestEncoder.Encode(original, new Woff2TestOptions { TransformGlyf = false, TransformHmtx = false, ArbitraryTags = family == Thai });

        byte[] decoded = Woff2Codec.Decode(woff2);

        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(original), BinaryPrimitives.ReadUInt32BigEndian(decoded));
        AssertTablesEqual(Woff2TestEncoder.ReadTables(original), Woff2TestEncoder.ReadTables(decoded), []);
        AssertWellFormedSfnt(decoded);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow(Hebrew, false)]
    [DataRow(Thai, false)]
    [DataRow(NotoSans, false)]
    [DataRow(NotoSans, true)]
    [DataRow("Noto Sans Arabic", false)]
    [DataRow("Noto Sans Devanagari", true)]
    public void Decode_TransformedGlyfLocaAndHmtx_RebuildEveryGlyph(string family, bool explicitBoxes)
    {
        byte[] original = TestFontFiles.Get(family).ReadAllBytes();
        byte[] woff2 = Woff2TestEncoder.Encode(original, new Woff2TestOptions { ExplicitBoxes = explicitBoxes }, out bool hmtxTransformed);
        Assert.IsTrue(hmtxTransformed, "The fixture uses the hmtx transform.");
        Assert.IsLessThan(original.Length, woff2.Length);

        byte[] decoded = Woff2Codec.Decode(woff2);

        List<(string Tag, byte[] Data)> before = Woff2TestEncoder.ReadTables(original);
        List<(string Tag, byte[] Data)> after = Woff2TestEncoder.ReadTables(decoded);
        AssertTablesEqual(before, after, ["glyf", "loca"]);
        AssertGlyphsEqual(before, after);
        AssertWellFormedSfnt(decoded);
        AssertFacesEqual(FontFace.Load(original), FontFace.Load(decoded));
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    public void Decode_CffFont_KeepsTheCffTableAndOutlines()
    {
        byte[] original = TestFontFiles.Get(Cjk).ReadAllBytes();
        byte[] woff2 = Woff2TestEncoder.Encode(original, new Woff2TestOptions { Quality = 1 });

        byte[] decoded = Woff2Codec.Decode(woff2);

        Assert.AreEqual(SfntTestFonts.OpenTypeCff, BinaryPrimitives.ReadUInt32BigEndian(decoded));
        AssertTablesEqual(Woff2TestEncoder.ReadTables(original), Woff2TestEncoder.ReadTables(decoded), []);
        FontFace before = FontFace.Load(original)[0];
        FontFace after = FontFace.Load(decoded)[0];
        Assert.AreEqual(FontOutlineFormat.Cff, after.OutlineFormat);
        foreach (int codePoint in new[] { 'A', 0x4E00, 0x53E3, 0x65E5 })
        {
            Assert.IsTrue(after.TryGetGlyph(codePoint, out ushort glyph));
            Assert.AreEqual(before.GetOutline(glyph).Path, after.GetOutline(glyph).Path);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow(0x00010000u)]
    [DataRow(0x00020000u)]
    public void Decode_Collection_SharesTablesAndRebuildsEveryFace(uint version)
    {
        byte[] hebrewFont = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] thaiFont = TestFontFiles.Get(Thai).ReadAllBytes();
        List<(string Tag, byte[] Data)> hebrew = Woff2TestEncoder.ReadTables(hebrewFont);
        List<(string Tag, byte[] Data)> thai = Woff2TestEncoder.ReadTables(thaiFont);
        byte[] woff2 = Woff2TestEncoder.EncodeCollection([hebrew, thai, hebrew], version: version);
        var sink = new CollectingDiagnosticsSink();

        byte[] decoded = Woff2Codec.Decode(woff2);
        IReadOnlyList<FontFace> faces = FontFace.Load(woff2, new FontLoadOptions { Diagnostics = sink });

        Assert.AreEqual(SfntTag.TrueTypeCollection, BinaryPrimitives.ReadUInt32BigEndian(decoded));
        Assert.AreEqual(version, BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(4)));
        Assert.AreEqual(3u, BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(8)));
        int[] directories = [.. Enumerable.Range(0, 3).Select(f => (int)BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(12 + (4 * f))))];
        CollectionAssert.AreEqual(
            Records(decoded, directories[0]).Select(static r => $"{r.Tag}@{r.Offset}").ToArray(),
            Records(decoded, directories[2]).Select(static r => $"{r.Tag}@{r.Offset}").ToArray(),
            "Faces 0 and 2 share every table.");
        foreach (int directory in directories)
        {
            foreach ((string tag, uint checksum, uint offset, uint length) in Records(decoded, directory))
            {
                Assert.AreEqual(SfntTestFonts.Checksum(decoded.AsSpan((int)offset, (int)length).ToArray(), tag == "head"), checksum, tag);
            }
        }

        AssertGlyphsEqual(hebrew, Woff2TestEncoder.ReadTables(decoded, directories[0]));
        AssertGlyphsEqual(thai, Woff2TestEncoder.ReadTables(decoded, directories[1]));
        Assert.HasCount(3, faces);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
        AssertFacesEqual(FontFace.Load(hebrewFont), [faces[0]]);
        AssertFacesEqual(FontFace.Load(thaiFont), [faces[1]]);
        AssertFacesEqual([faces[0]], [faces[2]]);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [Requirement("FR-LYT-029")]
    public void FontFaceLoad_Woff2_LoadsTheDecodedFaceUnderTheSourceName()
    {
        byte[] original = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] woff2 = Woff2TestEncoder.Encode(original, new Woff2TestOptions { Metadata = [1, 2, 3, 4, 5], PrivateData = [9, 8, 7] });
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(woff2, new FontLoadOptions { Diagnostics = sink, SourceName = "thai.woff2" });

        Assert.HasCount(1, faces);
        FontFace face = faces[0];
        FontFace reference = FontFace.Load(original)[0];
        Assert.AreEqual(reference.FullName, face.FullName);
        Assert.AreEqual(reference.GlyphCount, face.GlyphCount);
        Assert.AreEqual("thai.woff2", face.Id.Source);
        CollectionAssert.AreEqual(Woff2Codec.Decode(woff2), face.GetFontProgram().ToArray(), "The font program is the decoded sfnt.");
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
        Assert.HasCount(1, FontFace.Load(woff2, new FontLoadOptions { FaceIndex = 0 }));
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [Requirement("FR-LYT-430")]
    public void FontFaceLoad_MalformedWoff2_IsSkippedWithOnePs1201()
    {
        byte[] woff2 = Woff2TestEncoder.Encode(TestFontFiles.Get(Hebrew).ReadAllBytes());
        woff2[15] = 1;
        var sink = new CollectingDiagnosticsSink();

        Assert.IsEmpty(FontFace.Load(woff2, new FontLoadOptions { Diagnostics = sink, SourceName = "bad.woff2" }));
        Assert.HasCount(1, sink.Diagnostics, Describe(sink));
        Assert.AreEqual("PS1201", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual("bad.woff2", sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    public void Decode_IsDeterministic()
    {
        byte[] woff2 = Woff2TestEncoder.Encode(TestFontFiles.Get(Hebrew).ReadAllBytes());

        CollectionAssert.AreEqual(Woff2Codec.Decode(woff2), Woff2Codec.Decode((byte[])woff2.Clone()));
    }

    // ------------------------------------------------------------------ hand-made transformed tables

    [TestMethod]
    [Requirement("FR-LYT-352")]
    public void TransformedGlyf_TripletsCompositesAndBoxes_DecodeAsTheSpecificationSays()
    {
        byte[] decoded = Woff2Codec.Decode(HandMade(1));

        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(decoded);
        byte[] glyf = Table(tables, "glyf");
        byte[] loca = Table(tables, "loca");
        Assert.HasCount(16, loca);
        uint[] offsets = [.. Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * i)))];
        Assert.AreEqual(0u, offsets[0]);
        Assert.AreEqual(offsets[1], offsets[2], "Glyph 1 is empty.");
        Assert.AreEqual((uint)glyf.Length, offsets[3]);
        Assert.IsTrue(offsets.All(static o => o % 4 == 0), "Long offsets keep glyphs at 4-byte boundaries.");

        var simple = TestGlyph.Parse(glyf.AsSpan((int)offsets[0], (int)(offsets[1] - offsets[0])));

        // Flag codes 1, 12, 23, 104, 123 and 127 of the triplet table, with their data bytes, give the deltas
        // (0, +16), (-257, 0), (+3, +2), (-257, -513), (+291, +1110) and (+258, +772); bit 7 marks the off-curve points.
        CollectionAssert.AreEqual(
            new[] { (0, 16, true), (-257, 16, false), (-254, 18, true), (-511, -495, false), (-220, 615, true), (38, 1387, true) },
            simple.Points);
        Assert.AreEqual("-511,-495,38,1387", $"{simple.XMin},{simple.YMin},{simple.XMax},{simple.YMax}", "The box of the points.");
        CollectionAssert.AreEqual(new ushort[] { 2, 5 }, simple.EndPoints);
        Assert.HasCount(300, simple.Instructions);
        Assert.AreEqual(unchecked((byte)299), simple.Instructions[299]);
        Assert.IsTrue(simple.Overlap, "The overlap bitmap sets OVERLAP_SIMPLE on the first flag.");

        var composite = TestGlyph.Parse(glyf.AsSpan((int)offsets[2], (int)(offsets[3] - offsets[2])));
        Assert.AreEqual(-1, composite.Contours);
        Assert.AreEqual("-501,-515,48,1367", $"{composite.XMin},{composite.YMin},{composite.XMax},{composite.YMax}");
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x01, 0x00, 0x00, 0x00, 0x0A, 0xFF, 0xEC }, composite.Components);
        CollectionAssert.AreEqual(new byte[] { 0xB0, 0x01 }, composite.Instructions);

        // The hmtx transform drops both side bearing arrays: they are the xMin of the glyphs, 0 for the empty one.
        CollectionAssert.AreEqual(new byte[] { 0x01, 0xF4, 0xFE, 0x01, 0x02, 0x58, 0x00, 0x00, 0xFE, 0x0B }, Table(tables, "hmtx"));
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    public void TransformedGlyf_ShortLocaFormat_HalvesTheOffsets()
    {
        byte[] decoded = Woff2Codec.Decode(HandMade(0));

        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(decoded);
        byte[] glyf = Table(tables, "glyf");
        byte[] loca = Table(tables, "loca");
        Assert.HasCount(8, loca);
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16BigEndian(loca));
        Assert.AreEqual(glyf.Length, 2 * BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(6)));
        Assert.AreEqual(
            TestGlyph.Parse(Table(Woff2TestEncoder.ReadTables(Woff2Codec.Decode(HandMade(1))), "glyf")).Describe(),
            TestGlyph.Parse(glyf).Describe());
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow(new byte[] { 0x00 }, 0u, 1)]
    [DataRow(new byte[] { 0x3F }, 63u, 1)]
    [DataRow(new byte[] { 0x81, 0x00 }, 128u, 2)]
    [DataRow(new byte[] { 0x8F, 0xFF, 0xFF, 0xFF, 0x7F }, 0xFFFFFFFFu, 5)]
    public void UIntBase128_ReadsSevenBitGroups(byte[] bytes, uint expected, int consumed)
    {
        var reader = new FontDataReader(bytes);

        Assert.IsTrue(Woff2Decoder.TryReadUIntBase128(ref reader, out uint value));
        Assert.AreEqual(expected, value);
        Assert.AreEqual(consumed, reader.Position);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow(new byte[] { 0x80, 0x01 }, DisplayName = "leading zero")]
    [DataRow(new byte[] { 0x90, 0x80, 0x80, 0x80, 0x00 }, DisplayName = "more than 32 bits")]
    [DataRow(new byte[] { 0x81, 0x80, 0x80, 0x80, 0x80, 0x00 }, DisplayName = "more than five bytes")]
    [DataRow(new byte[] { 0x81, 0x80 }, DisplayName = "truncated")]
    public void UIntBase128_RejectsMalformedValues(byte[] bytes)
    {
        var reader = new FontDataReader(bytes);

        Assert.IsFalse(Woff2Decoder.TryReadUIntBase128(ref reader, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow(new byte[] { 0 }, 0)]
    [DataRow(new byte[] { 252 }, 252)]
    [DataRow(new byte[] { 255, 0 }, 253)]
    [DataRow(new byte[] { 255, 252 }, 505)]
    [DataRow(new byte[] { 254, 0 }, 506)]
    [DataRow(new byte[] { 254, 255 }, 761)]
    [DataRow(new byte[] { 253, 0x01, 0x2C }, 300)]
    [DataRow(new byte[] { 253, 0xFF, 0xFF }, 65535)]
    public void Read255UInt16_ReadsEveryForm(byte[] bytes, int expected)
    {
        var reader = new FontDataReader(bytes);

        Assert.AreEqual(expected, Woff2Decoder.Read255UInt16(ref reader));
        Assert.IsFalse(reader.IsFaulted);
        Assert.IsTrue(reader.IsAtEnd);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    public void KnownTags_AreTheSixtyThreeTagsOfTheSpecification()
    {
        CollectionAssert.AreEqual(Woff2TestEncoder.KnownTags.Select(SfntTestFonts.Tag).ToArray(), Woff2Decoder.KnownTags.ToArray());
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [Requirement("FR-LYT-430")]
    public void Decode_StreamThatExpandsMoreThanOneHundredTimes_IsRejected()
    {
        // Two MiB of zeros compress to a few bytes: far more than 100 times the compressed size.
        byte[] zeros = new byte[2 * 1024 * 1024];
        byte[] woff2 = Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, [new Woff2Entry("zero", (uint)zeros.Length, 0, zeros)], null);
        Assert.IsLessThan(zeros.Length / 100, woff2.Length);

        (CorruptDocumentException exception, CollectingDiagnosticsSink sink) = DecodeFails(woff2);

        Assert.Contains("Font.MaxDecompressedSize", exception.Message);
        Assert.HasCount(1, sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [Requirement("FR-LYT-430")]
    public void Decode_DeclaredSizeAboveTwoHundredFiftySixMebibytes_IsRejectedWithoutAllocatingIt()
    {
        // The directory declares 300 MiB behind a 4 MiB stream (within the ratio); nothing that large may be allocated.
        byte[] woff2 = Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, [new Woff2Entry("huge", 300u * 1024 * 1024, 0, [])], null, compressedOverride: new byte[4 * 1024 * 1024]);
        long before = GC.GetAllocatedBytesForCurrentThread();

        (CorruptDocumentException exception, _) = DecodeFails(woff2);

        Assert.Contains("Font.MaxDecompressedSize", exception.Message);
        Assert.IsLessThan(16L * 1024 * 1024, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    public void Decode_StreamLargerOrSmallerThanDeclared_IsRejected()
    {
        byte[] data = SfntTestFonts.Pattern(1000, 3);
        byte[] compressed = Woff2TestEncoder.Compress(data, 5);

        byte[] exact = Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, [new Woff2Entry("abcd", 1000, 0, data)], null, compressedOverride: compressed);
        byte[] larger = Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, [new Woff2Entry("abcd", 999, 0, data[..999])], null, compressedOverride: compressed);
        byte[] smaller = Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, [new Woff2Entry("abcd", 1001, 0, [.. data, 0])], null, compressedOverride: compressed);

        CollectionAssert.AreEqual(data, Table(Woff2TestEncoder.ReadTables(Woff2Codec.Decode(exact)), "abcd"));
        Assert.Contains("Brotli", DecodeFails(larger).Exception.Message);
        Assert.Contains("Brotli", DecodeFails(smaller).Exception.Message);
    }

    // ------------------------------------------------------------------ malformed data

    [TestMethod]
    [Requirement("FR-LYT-352")]
    public void Decode_DataThatIsNotWoff2_IsUnsupported()
    {
        byte[] sfnt = TestFontFiles.Get(Hebrew).ReadAllBytes();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => Woff2Codec.Decode(sfnt));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => Woff2Codec.Decode([]));
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow("truncated header")]
    [DataRow("length")]
    [DataRow("no tables")]
    [DataRow("reserved")]
    [DataRow("truncated directory")]
    [DataRow("leading zero length")]
    [DataRow("compressed past end")]
    [DataRow("no compressed data")]
    [DataRow("damaged brotli")]
    [DataRow("metadata overlaps")]
    [DataRow("private outside")]
    public void Decode_MalformedHeaderOrDirectory_IsRejectedWithOnePs1201(string fault)
    {
        byte[] woff2 = Woff2TestEncoder.Encode(TestFontFiles.Get(Hebrew).ReadAllBytes(), new Woff2TestOptions { Metadata = [1, 2, 3, 4] });
        int compressedOffset = DirectoryEnd(woff2);
        switch (fault)
        {
            case "truncated header":
                woff2 = woff2[..40];
                break;
            case "length":
                BinaryPrimitives.WriteUInt32BigEndian(woff2.AsSpan(8), (uint)woff2.Length + 1);
                break;
            case "no tables":
                BinaryPrimitives.WriteUInt16BigEndian(woff2.AsSpan(12), 0);
                break;
            case "reserved":
                woff2[15] = 1;
                break;
            case "truncated directory":
                BinaryPrimitives.WriteUInt16BigEndian(woff2.AsSpan(12), 60000);
                break;
            case "leading zero length":
                Assert.AreNotEqual(63, woff2[48] & 0x3F, "The first entry has a known tag, so its length follows the flags.");
                woff2[49] = 0x80;
                break;
            case "compressed past end":
                BinaryPrimitives.WriteUInt32BigEndian(woff2.AsSpan(20), (uint)(woff2.Length - compressedOffset + 1));
                break;
            case "no compressed data":
                BinaryPrimitives.WriteUInt32BigEndian(woff2.AsSpan(20), 0);
                break;
            case "damaged brotli":
                for (int i = 0; i < 16; i++)
                {
                    woff2[compressedOffset + i] ^= 0x5A;
                }

                break;
            case "metadata overlaps":
                BinaryPrimitives.WriteUInt32BigEndian(woff2.AsSpan(28), (uint)compressedOffset);
                break;
            case "private outside":
                BinaryPrimitives.WriteUInt32BigEndian(woff2.AsSpan(40), (uint)woff2.Length);
                BinaryPrimitives.WriteUInt32BigEndian(woff2.AsSpan(44), 8);
                break;
        }

        (_, CollectingDiagnosticsSink sink) = DecodeFails(woff2);

        Assert.HasCount(1, sink.Diagnostics, Describe(sink));
        Assert.AreEqual("PS1201", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow("glyf transform 1")]
    [DataRow("cmap transform 1")]
    [DataRow("hmtx transform 2")]
    [DataRow("loca with a transformLength")]
    [DataRow("glyf without transformed loca")]
    [DataRow("duplicate tag")]
    [DataRow("hmtx without transformed glyf")]
    [DataRow("hmtx without hhea")]
    [DataRow("hmtx reserved flags")]
    [DataRow("hmtx keeps both arrays")]
    [DataRow("hmtx truncated")]
    [DataRow("numberOfHMetrics above the glyph count")]
    [DataRow("head index format differs")]
    public void Decode_InconsistentTables_AreRejectedWithOnePs1201(string fault)
    {
        List<Woff2Entry> entries = HandMadeEntries(1);
        int Index(string tag)
        {
            return entries.FindIndex(e => e.Tag == tag);
        }

        switch (fault)
        {
            case "glyf transform 1":
                entries[Index("glyf")] = entries[Index("glyf")] with { TransformVersion = 1 };
                break;
            case "cmap transform 1":
                entries.Add(new Woff2Entry("cmap", 4, 1, [0, 0, 0, 0]));
                break;
            case "hmtx transform 2":
                entries[Index("hmtx")] = entries[Index("hmtx")] with { TransformVersion = 2 };
                break;
            case "loca with a transformLength":
                entries[Index("loca")] = entries[Index("loca")] with { Stored = [0, 0, 0, 0] };
                break;
            case "glyf without transformed loca":
                entries[Index("loca")] = new Woff2Entry("loca", 16, 3, new byte[16]);
                break;
            case "duplicate tag":
                entries.Add(entries[Index("maxp")]);
                break;
            case "hmtx without transformed glyf":
                entries[Index("glyf")] = new Woff2Entry("glyf", 0, 3, []);
                entries[Index("loca")] = new Woff2Entry("loca", 0, 3, []);
                break;
            case "hmtx without hhea":
                entries.RemoveAt(Index("hhea"));
                break;
            case "hmtx reserved flags":
                entries[Index("hmtx")].Stored[0] = 0x07;
                break;
            case "hmtx keeps both arrays":
                entries[Index("hmtx")] = entries[Index("hmtx")] with { Stored = [0x00, 0x01, 0xF4, 0x02, 0x58, 0, 0, 0, 0, 0, 0] };
                break;
            case "hmtx truncated":
                entries[Index("hmtx")] = entries[Index("hmtx")] with { Stored = [0x03, 0x01, 0xF4, 0x02] };
                break;
            case "numberOfHMetrics above the glyph count":
                BinaryPrimitives.WriteUInt16BigEndian(entries[Index("hhea")].Stored.AsSpan(34), 4);
                break;
            case "head index format differs":
                BinaryPrimitives.WriteInt16BigEndian(entries[Index("head")].Stored.AsSpan(50), 0);
                break;
        }

        (_, CollectingDiagnosticsSink sink) = DecodeFails(Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, entries, null));

        Assert.HasCount(1, sink.Diagnostics, Describe(sink));
        Assert.AreEqual("PS1201", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow("composite without box")]
    [DataRow("empty glyph with box")]
    [DataRow("contour count -2")]
    [DataRow("index format 2")]
    [DataRow("stream past the end")]
    [DataRow("contour without points")]
    [DataRow("glyph stream truncated")]
    [DataRow("instructions truncated")]
    [DataRow("composite stream truncated")]
    [DataRow("box values truncated")]
    [DataRow("header truncated")]
    [DataRow("coordinate overflow")]
    public void Decode_MalformedTransformedGlyf_IsRejectedWithOnePs1201(string fault)
    {
        List<Woff2Entry> entries = HandMadeEntries(1);
        int glyfIndex = entries.FindIndex(static e => e.Tag == "glyf");
        byte[] glyf = HandMadeGlyf(1, fault);
        entries[glyfIndex] = entries[glyfIndex] with { Stored = glyf };

        (CorruptDocumentException exception, CollectingDiagnosticsSink sink) = DecodeFails(Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, entries, null));

        Assert.Contains("glyf", exception.Message);
        Assert.HasCount(1, sink.Diagnostics, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [DataRow("version 3")]
    [DataRow("no fonts")]
    [DataRow("index out of range")]
    [DataRow("font without tables")]
    [DataRow("truncated")]
    [DataRow("loca shared by two glyf tables")]
    public void Decode_MalformedCollectionDirectory_IsRejectedWithOnePs1201(string fault)
    {
        List<Woff2Entry> entries = HandMadeEntries(1);
        var directory = new List<byte> { 0x00, 0x01, 0x00, 0x00 };
        switch (fault)
        {
            case "version 3":
                directory = [0x00, 0x03, 0x00, 0x00, 1, (byte)entries.Count, 0, 1, 0, 0, .. Enumerable.Range(0, entries.Count).Select(static i => (byte)i)];
                break;
            case "no fonts":
                directory.Add(0);
                break;
            case "index out of range":
                directory.AddRange([1, (byte)entries.Count, 0, 1, 0, 0, .. Enumerable.Range(1, entries.Count).Select(static i => (byte)i)]);
                break;
            case "font without tables":
                directory.AddRange([1, 0, 0, 1, 0, 0]);
                break;
            case "truncated":
                directory.AddRange([2, (byte)entries.Count, 0, 1, 0, 0, .. Enumerable.Range(0, entries.Count).Select(static i => (byte)i), (byte)entries.Count, 0, 1]);
                break;
            case "loca shared by two glyf tables":
                int glyf = entries.FindIndex(static e => e.Tag == "glyf");
                entries.Add(entries[glyf] with { Stored = (byte[])entries[glyf].Stored.Clone() });
                int[] first = [.. Enumerable.Range(0, entries.Count - 1)];
                int[] second = [.. first.Select(i => i == glyf ? entries.Count - 1 : i)];
                directory.Add(2);
                foreach (int[] font in new[] { first, second })
                {
                    directory.AddRange([(byte)font.Length, 0, 1, 0, 0, .. font.Select(static i => (byte)i)]);
                }

                break;
        }

        (_, CollectingDiagnosticsSink sink) = DecodeFails(Woff2TestEncoder.Assemble(SfntTag.TrueTypeCollection, entries, [.. directory]));

        Assert.HasCount(1, sink.Diagnostics, Describe(sink));
        Assert.AreEqual("PS1201", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    [Requirement("FR-LYT-430")]
    public void Decode_RandomlyDamagedTransformedTables_NeverFailOtherwiseThanWithPs1201()
    {
        byte[] original = TestFontFiles.Get(Hebrew).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(original);
        byte[] glyf = Table(tables, "glyf");
        byte[] loca = Table(tables, "loca");
        int glyphCount = BinaryPrimitives.ReadUInt16BigEndian(Table(tables, "maxp").AsSpan(4));
        int indexFormat = BinaryPrimitives.ReadInt16BigEndian(Table(tables, "head").AsSpan(50));
        byte[] transformed = Woff2TestEncoder.TransformGlyf(glyf, loca, indexFormat, glyphCount, explicitBoxes: false, out _);
        var random = new Random(1202);
        int decoded = 0;
        for (int round = 0; round < 300; round++)
        {
            byte[] damaged = (byte[])transformed.Clone();
            int changes = 1 + random.Next(4);
            for (int c = 0; c < changes; c++)
            {
                int position = round % 3 == 0 ? random.Next(Math.Min(damaged.Length, 64)) : random.Next(damaged.Length);
                damaged[position] = (byte)random.Next(256);
            }

            List<Woff2Entry> entries =
            [
                .. tables.Where(static t => t.Tag is not ("glyf" or "loca")).Select(static t => new Woff2Entry(t.Tag, (uint)t.Data.Length, 0, t.Data)),
                new Woff2Entry("glyf", (uint)glyf.Length, 0, damaged),
                new Woff2Entry("loca", (uint)loca.Length, 0, []),
            ];
            byte[] woff2 = Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, entries, null, new Woff2TestOptions { Quality = 1 });
            try
            {
                Woff2Codec.Decode(woff2);
                decoded++;
            }
            catch (CorruptDocumentException)
            {
            }
        }

        Assert.IsLessThan(300, decoded, "Some damage is detected.");
    }

    [TestMethod]
    [Requirement("FR-LYT-352")]
    public void Decode_TruncatedData_NeverFailsOtherwiseThanWithPs1201()
    {
        byte[] woff2 = Woff2TestEncoder.Encode(TestFontFiles.Get(Hebrew).ReadAllBytes());
        for (int length = 0; length < woff2.Length; length += 1 + (length / 8))
        {
            byte[] truncated = woff2[..length];
            if (length >= 12)
            {
                BinaryPrimitives.WriteUInt32BigEndian(truncated.AsSpan(8), (uint)length);
            }

            try
            {
                Woff2Codec.Decode(truncated);
                Assert.Fail("A truncated font decoded at length " + length);
            }
            catch (CorruptDocumentException)
            {
            }
            catch (UnsupportedFormatException) when (length < 4)
            {
            }
        }
    }

    // ------------------------------------------------------------------ helpers

    // A font of three glyphs: a simple glyph of two contours whose triplets use flag codes 1, 12, 23, 104, 123 and 127, an empty
    // glyph, and a composite glyph with instructions; with head, hhea (two metrics), maxp and a transformed hmtx.
    private static List<Woff2Entry> HandMadeEntries(int indexFormat)
    {
        byte[] head = new byte[54];
        BinaryPrimitives.WriteUInt32BigEndian(head, 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(12), 0x5F0F3CF5);
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(18), 1000);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), (short)indexFormat);
        byte[] hhea = new byte[36];
        BinaryPrimitives.WriteUInt32BigEndian(hhea, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), 2);
        byte[] maxp = [0x00, 0x00, 0x50, 0x00, 0x00, 0x03];
        byte[] hmtx = [0x03, 0x01, 0xF4, 0x02, 0x58];
        return
        [
            new Woff2Entry("glyf", 400, 0, HandMadeGlyf(indexFormat, null)),
            new Woff2Entry("head", 54, 0, head),
            new Woff2Entry("hhea", 36, 0, hhea),
            new Woff2Entry("hmtx", 10, 1, hmtx),
            new Woff2Entry("loca", (uint)(4 * (indexFormat == 0 ? 2 : 4)), 0, []),
            new Woff2Entry("maxp", 6, 0, maxp),
        ];
    }

    private static byte[] HandMade(int indexFormat)
    {
        return Woff2TestEncoder.Assemble(SfntTestFonts.TrueType, HandMadeEntries(indexFormat), null);
    }

    private static byte[] HandMadeGlyf(int indexFormat, string? fault)
    {
        byte[] contours = fault == "contour count -2" ? [0x00, 0x02, 0x00, 0x00, 0xFF, 0xFE] : [0x00, 0x02, 0x00, 0x00, 0xFF, 0xFF];
        byte[] points = fault == "contour without points" ? [0, 6] : [3, 3];
        byte[] flags = [0x01, 0x8C, 0x17, 0xE8, 0x7B, 0x7F];
        byte[] glyphs = fault switch
        {
            "glyph stream truncated" => [0x10, 0x01, 0x21, 0x00],
            "coordinate overflow" => [0x10, 0x01, 0x21, 0x00, 0x00, 0x12, 0x34, 0x56, 0x01, 0x02, 0x7F, 0xFF, 253, 0x01, 0x2C, 2],
            _ => [0x10, 0x01, 0x21, 0x00, 0x00, 0x12, 0x34, 0x56, 0x01, 0x02, 0x03, 0x04, 253, 0x01, 0x2C, 2],
        };
        byte[] composites = fault == "composite stream truncated" ? [0x01, 0x21, 0x00, 0x00, 0x00, 0x0A, 0xFF, 0xEC] : [0x01, 0x01, 0x00, 0x00, 0x00, 0x0A, 0xFF, 0xEC];
        byte bitmap = fault switch
        {
            "composite without box" => 0x00,
            "empty glyph with box" => 0x60,
            _ => 0x20,
        };
        byte[] boxes = fault == "box values truncated" ? [bitmap, 0, 0, 0, 0xFE, 0x0B, 0xFD, 0xFD] : [bitmap, 0, 0, 0, 0xFE, 0x0B, 0xFD, 0xFD, 0x00, 0x30, 0x05, 0x57];
        byte[] instructions = [.. Enumerable.Range(0, fault == "instructions truncated" ? 250 : 300).Select(static i => (byte)i), 0xB0, 0x01];
        byte[][] streams = [contours, points, flags, glyphs, composites, boxes, instructions];
        var output = new List<byte> { 0, 0, 0, 1, 0, 3, 0, (byte)(fault == "index format 2" ? 2 : indexFormat) };
        foreach (byte[] stream in streams)
        {
            uint size = (uint)stream.Length + (fault == "stream past the end" && stream == instructions ? 10u : 0u);
            output.AddRange([(byte)(size >> 24), (byte)(size >> 16), (byte)(size >> 8), (byte)size]);
        }

        foreach (byte[] stream in streams)
        {
            output.AddRange(stream);
        }

        output.Add(0x80); // the overlap bitmap: glyph 0
        return fault == "header truncated" ? [.. output.Take(30)] : [.. output];
    }

    private static int DirectoryEnd(byte[] woff2)
    {
        // Walks the table directory of a single font (the test encoder writes the Brotli stream right after it).
        int count = BinaryPrimitives.ReadUInt16BigEndian(woff2.AsSpan(12));
        var reader = new FontDataReader(woff2);
        reader.Seek(48);
        for (int i = 0; i < count; i++)
        {
            byte flags = reader.ReadByte();
            uint tag = (flags & 0x3F) == 63 ? reader.ReadUInt32() : SfntTestFonts.Tag(Woff2TestEncoder.KnownTags[flags & 0x3F]);
            Assert.IsTrue(Woff2Decoder.TryReadUIntBase128(ref reader, out _));
            bool transformed = tag == SfntTestFonts.Tag("glyf") || tag == SfntTestFonts.Tag("loca") ? (flags >> 6) != 3 : (flags >> 6) != 0;
            if (transformed)
            {
                Assert.IsTrue(Woff2Decoder.TryReadUIntBase128(ref reader, out _));
            }
        }

        return reader.Position;
    }

    private static (CorruptDocumentException Exception, CollectingDiagnosticsSink Sink) DecodeFails(byte[] woff2)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Woff2Decoder.Decode(woff2, reporter, "font.woff2"));
        Assert.AreEqual("PS1201", exception.Code.Value);
        return (exception, sink);
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message));
    }

    private static byte[] Table(List<(string Tag, byte[] Data)> tables, string tag)
    {
        return tables.Single(t => t.Tag == tag).Data;
    }

    private static List<(string Tag, uint Checksum, uint Offset, uint Length)> Records(byte[] file, int directoryOffset)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(directoryOffset + 4));
        return
        [
            .. Enumerable.Range(0, count).Select(i =>
            {
                ReadOnlySpan<byte> record = file.AsSpan(directoryOffset + 12 + (16 * i), 16);
                return (
                    System.Text.Encoding.ASCII.GetString(record[..4]),
                    BinaryPrimitives.ReadUInt32BigEndian(record[4..]),
                    BinaryPrimitives.ReadUInt32BigEndian(record[8..]),
                    BinaryPrimitives.ReadUInt32BigEndian(record[12..]));
            }),
        ];
    }

    private static void AssertTablesEqual(List<(string Tag, byte[] Data)> expected, List<(string Tag, byte[] Data)> actual, string[] except)
    {
        CollectionAssert.AreEquivalent(expected.Select(static t => t.Tag).ToArray(), actual.Select(static t => t.Tag).ToArray());
        foreach ((string tag, byte[] data) in expected)
        {
            if (except.Contains(tag))
            {
                continue;
            }

            byte[] other = Table(actual, tag);
            if (tag == "head")
            {
                // checkSumAdjustment is computed anew for the rebuilt font.
                CollectionAssert.AreEqual(data[..8], other[..8], tag);
                CollectionAssert.AreEqual(data[12..], other[12..], tag);
            }
            else
            {
                CollectionAssert.AreEqual(data, other, tag);
            }
        }
    }

    private static void AssertWellFormedSfnt(byte[] sfnt)
    {
        List<(string Tag, uint Checksum, uint Offset, uint Length)> records = Records(sfnt, 0);
        CollectionAssert.AreEqual(records.Select(static r => r.Tag).Order(StringComparer.Ordinal).ToArray(), records.Select(static r => r.Tag).ToArray(), "Records are sorted by tag.");
        foreach ((string tag, uint checksum, uint offset, uint length) in records)
        {
            Assert.AreEqual(0u, offset % 4, tag);
            Assert.AreEqual(SfntTestFonts.Checksum(sfnt.AsSpan((int)offset, (int)length).ToArray(), tag == "head"), checksum, tag);
        }

        Assert.AreEqual(0xB1B0AFBAu, SfntTestFonts.Checksum(sfnt), "The checksum of the whole font with checkSumAdjustment is the magic number.");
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

    private static string[] Glyphs(List<(string Tag, byte[] Data)> tables, int glyphCount)
    {
        byte[] glyf = Table(tables, "glyf");
        byte[] loca = Table(tables, "loca");
        int indexFormat = BinaryPrimitives.ReadInt16BigEndian(Table(tables, "head").AsSpan(50));
        Assert.AreEqual((glyphCount + 1) * (indexFormat == 0 ? 2 : 4), loca.Length, "The loca table matches indexToLocFormat.");
        int Offset(int i)
        {
            return indexFormat == 0 ? 2 * BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(2 * i)) : (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * i));
        }

        return [.. Enumerable.Range(0, glyphCount).Select(g => TestGlyph.Parse(glyf.AsSpan(Offset(g), Offset(g + 1) - Offset(g))).Describe())];
    }

    private static void AssertFacesEqual(IReadOnlyList<FontFace> expected, IReadOnlyList<FontFace> actual)
    {
        Assert.HasCount(expected.Count, actual);
        for (int f = 0; f < expected.Count; f++)
        {
            FontFace before = expected[f];
            FontFace after = actual[f];
            Assert.AreEqual(before.FullName, after.FullName);
            Assert.AreEqual(before.GlyphCount, after.GlyphCount);
            Assert.AreEqual($"{before.Metrics.Ascender} {before.Metrics.Descender} {before.Metrics.XHeight} {before.Metrics.CapHeight}", $"{after.Metrics.Ascender} {after.Metrics.Descender} {after.Metrics.XHeight} {after.Metrics.CapHeight}");
            for (int g = 0; g < before.GlyphCount; g++)
            {
                Assert.AreEqual(before.GetOutline((ushort)g).Path, after.GetOutline((ushort)g).Path, "glyph " + g);
                Assert.AreEqual(before.GetGlyphMetrics((ushort)g), after.GetGlyphMetrics((ushort)g), "glyph " + g);
            }
        }
    }
}
