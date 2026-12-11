// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The WOFF 1.0 codec (T12.06.01, FR-LYT-350, FR-LYT-351): a literal file from the W3C layout, files written by an independent writer
/// in this class (from the W3C WOFF File Format 1.0 text, with the BCL zlib), encoder output read back by an independent reader,
/// malformed directories, repairable faults, the <c>Font.MaxDecompressedSize</c> limit and damaged data.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WoffCodecTests
{
    private const int HeaderLength = 44;
    private const int EntryLength = 20;
    private const string Hebrew = "Noto Sans Hebrew";
    private const string Thai = "Noto Sans Thai";
    private const string NotoSans = "Noto Sans";
    private const string Cjk = "Noto Sans CJK SC";

    private static readonly string[] s_sortedTags = ["aaaa", "bbbb", "head", "zero"];

    // ------------------------------------------------------------------ a literal file

    [TestMethod]
    [Requirement("FR-LYT-350")]
    public void Decode_HandWrittenFile_GivesTheSfntOfTheSpecificationLayout()
    {
        byte[] woff =
        [
            0x77, 0x4F, 0x46, 0x46, // wOFF
            0x00, 0x01, 0x00, 0x00, // flavor: TrueType
            0x00, 0x00, 0x00, 0x44, // length 68
            0x00, 0x01, 0x00, 0x00, // numTables 1, reserved 0
            0x00, 0x00, 0x00, 0x20, // totalSfntSize 12 + 16 + 4
            0x00, 0x01, 0x00, 0x00, // version 1.0
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // no metadata
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // no private data
            0x74, 0x65, 0x73, 0x74, // tag 'test'
            0x00, 0x00, 0x00, 0x40, // offset 64
            0x00, 0x00, 0x00, 0x04, // compLength 4
            0x00, 0x00, 0x00, 0x04, // origLength 4 (equal: stored as it is)
            0x01, 0x02, 0x03, 0x04, // origChecksum
            0x01, 0x02, 0x03, 0x04, // the table
        ];
        byte[] expected =
        [
            0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, // offset table: searchRange 16, entrySelector 0, rangeShift 0
            0x74, 0x65, 0x73, 0x74, 0x01, 0x02, 0x03, 0x04, 0x00, 0x00, 0x00, 0x1C, 0x00, 0x00, 0x00, 0x04, // record: offset 28, length 4
            0x01, 0x02, 0x03, 0x04,
        ];

        CollectionAssert.AreEqual(expected, WoffCodec.Decode(woff));
    }

    // ------------------------------------------------------------------ decoding files of the independent writer

    [TestMethod]
    [Requirement("FR-LYT-350")]
    [DataRow(Hebrew)]
    [DataRow(Thai)]
    [DataRow(NotoSans)]
    [DataRow(Cjk)]
    public void Decode_BundledFont_ReturnsEveryTableInATidySfnt(string family)
    {
        byte[] original = TestFontFiles.Get(family).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(original);
        byte[] woff = Woff(BinaryPrimitives.ReadUInt32BigEndian(original), [.. tables.Select(static t => new TableSpec(t.Tag, t.Data))], minor: 7);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        byte[] decoded = Inflate(woff, reporter);

        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(original), BinaryPrimitives.ReadUInt32BigEndian(decoded));
        AssertTablesEqual(tables, Woff2TestEncoder.ReadTables(decoded));
        AssertWellFormedSfnt(decoded);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
        Assert.IsLessThan(original.Length, woff.Length, "The fixture compresses the tables.");
        CollectionAssert.AreEqual(decoded, WoffCodec.Decode(woff));
    }

    [TestMethod]
    [Requirement("FR-LYT-350")]
    public void Decode_RawAndEmptyTables_AreKeptAndMetadataAndPrivateDataAreIgnored()
    {
        byte[] zeros = new byte[2000];
        TableSpec[] specs =
        [
            new("aaaa", zeros),
            new("bbbb", SfntTestFonts.Pattern(9, 3)),
            new("cccc", []),
            new("dddd", SfntTestFonts.Pattern(300, 5), Deflate: false),
            new("zzzz", SfntTestFonts.Pattern(1, 9)),
        ];
        byte[] woff = Woff(SfntTestFonts.TrueType, specs, metadata: [.. Enumerable.Range(0, 100).Select(static i => (byte)(i * 3))], privateData: [9, 8, 7]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        byte[] decoded = Inflate(woff, reporter);

        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(decoded);
        CollectionAssert.AreEqual(specs.Select(static s => s.Tag).ToArray(), tables.Select(static t => t.Tag).ToArray());
        for (int i = 0; i < specs.Length; i++)
        {
            CollectionAssert.AreEqual(specs[i].Original, tables[i].Data, specs[i].Tag);
        }

        AssertWellFormedSfnt(decoded);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-350")]
    public void Decode_TableDataInAnyOrder_IsRead()
    {
        // The directory is sorted by tag, but the data of the tables may be stored in another order.
        TableSpec[] specs = [new("aaaa", new byte[600]), new("bbbb", SfntTestFonts.Pattern(40, 1)), new("cccc", new byte[600])];
        byte[] woff = Woff(SfntTestFonts.TrueType, specs, dataOrder: [2, 0, 1]);

        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(WoffCodec.Decode(woff));

        for (int i = 0; i < specs.Length; i++)
        {
            CollectionAssert.AreEqual(specs[i].Original, tables[i].Data, specs[i].Tag);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-350")]
    public void Decode_IsDeterministic()
    {
        byte[] woff = Woff(SfntTestFonts.TrueType, [new TableSpec("aaaa", new byte[900]), new TableSpec("bbbb", SfntTestFonts.Pattern(33, 2))]);

        CollectionAssert.AreEqual(WoffCodec.Decode(woff), WoffCodec.Decode((byte[])woff.Clone()));
    }

    [TestMethod]
    [Requirement("FR-LYT-350")]
    public void Decode_DataThatIsNotWoff_IsUnsupported()
    {
        byte[] sfnt = TestFontFiles.Get(Hebrew).ReadAllBytes(); // read outside the lambda so a missing corpus stays inconclusive

        Assert.ThrowsExactly<UnsupportedFormatException>(() => WoffCodec.Decode(sfnt));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => WoffCodec.Decode("wOF2...."u8));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => WoffCodec.Decode([]));
    }

    // ------------------------------------------------------------------ malformed files

    [TestMethod]
    [Requirement("FR-LYT-350")]
    [DataRow("truncated header")]
    [DataRow("length")]
    [DataRow("no tables")]
    [DataRow("too many tables")]
    [DataRow("reserved")]
    [DataRow("collection flavor")]
    [DataRow("truncated directory")]
    [DataRow("compLength above origLength")]
    [DataRow("no data but a length")]
    [DataRow("duplicate tag")]
    [DataRow("table inside the directory")]
    [DataRow("table past the end")]
    [DataRow("table offset overflow")]
    [DataRow("tables overlap")]
    [DataRow("damaged zlib header")]
    [DataRow("damaged adler checksum")]
    [DataRow("inflates to less")]
    [DataRow("inflates to more")]
    public void Decode_MalformedFile_IsRejectedWithOnePs1201(string fault)
    {
        byte[] woff = Woff(SfntTestFonts.TrueType, SyntheticTables());
        uint compressedLength = ReadDirectory(woff)[0].CompressedLength;
        uint dataOffset = ReadDirectory(woff)[0].Offset;
        Assert.IsGreaterThan(4u, compressedLength);
        Assert.IsLessThan(1000u, compressedLength);
        switch (fault)
        {
            case "truncated header":
                woff = woff[..40];
                break;
            case "length":
                U32(woff, 8, (uint)woff.Length + 1);
                break;
            case "no tables":
                U16(woff, 12, 0);
                break;
            case "too many tables":
                U16(woff, 12, 513);
                break;
            case "reserved":
                woff[15] = 1;
                break;
            case "collection flavor":
                U32(woff, 4, 0x74746366);
                break;
            case "truncated directory":
                U16(woff, 12, 400);
                break;
            case "compLength above origLength":
                U32(woff, EntryAt(0) + 8, 1001);
                break;
            case "no data but a length":
                U32(woff, EntryAt(2) + 8, 0);
                break;
            case "duplicate tag":
                U32(woff, EntryAt(1), SfntTestFonts.Tag("aaaa"));
                break;
            case "table inside the directory":
                U32(woff, EntryAt(0) + 4, HeaderLength);
                break;
            case "table past the end":
                U32(woff, EntryAt(2) + 4, (uint)woff.Length - 3);
                break;
            case "table offset overflow":
                U32(woff, EntryAt(2) + 4, 0xFFFFFFFC);
                break;
            case "tables overlap":
                U32(woff, EntryAt(1) + 4, dataOffset + 4);
                break;
            case "damaged zlib header":
                woff[(int)dataOffset] ^= 0xFF;
                woff[(int)dataOffset + 1] ^= 0xFF;
                break;
            case "damaged adler checksum":
                woff[(int)(dataOffset + compressedLength - 1)] ^= 0x55;
                break;
            case "inflates to less":
                U32(woff, EntryAt(0) + 12, 1010);
                break;
            case "inflates to more":
                U32(woff, EntryAt(0) + 12, 990);
                break;
        }

        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => WoffCodec.DecodeIfWoff(TableSource.FromMemory(woff, reporter, "font.woff"), reporter));

        Assert.AreEqual("PS1201", exception.Code.Value);
        IReadOnlyList<Diagnostic> faults = SfntTestFonts.Of(sink, "PS1201");
        Assert.HasCount(1, faults, Describe(sink));
        Assert.AreEqual("font.woff", faults[0].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-LYT-350")]
    public void Decode_TruncatedData_NeverFailsOtherwiseThanWithPs1201()
    {
        byte[] original = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] woff = Woff(SfntTestFonts.TrueType, [.. Woff2TestEncoder.ReadTables(original).Select(static t => new TableSpec(t.Tag, t.Data))]);
        for (int length = 0; length < woff.Length; length += 1 + (length / 8))
        {
            byte[] truncated = woff[..length];
            if (length >= 12)
            {
                U32(truncated, 8, (uint)length);
            }

            try
            {
                WoffCodec.Decode(truncated);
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

    [TestMethod]
    [Requirement("FR-LYT-350")]
    public void Decode_DamagedBytes_NeverFailsOtherwiseThanWithPs1201()
    {
        byte[] original = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] woff = Woff(SfntTestFonts.TrueType, [.. Woff2TestEncoder.ReadTables(original).Select(static t => new TableSpec(t.Tag, t.Data))], metadata: [1, 2, 3, 4]);
        var random = new Random(20261211);
        int rejected = 0;
        for (int attempt = 0; attempt < 400; attempt++)
        {
            byte[] damaged = (byte[])woff.Clone();
            int position = attempt < 200 ? random.Next(HeaderLength + (EntryLength * 20)) : random.Next(damaged.Length);
            damaged[position] ^= (byte)(1 << random.Next(8));
            try
            {
                WoffCodec.Decode(damaged);
            }
            catch (CorruptDocumentException)
            {
                rejected++;
            }
            catch (UnsupportedFormatException) when (position < 4)
            {
                rejected++;
            }
        }

        Assert.IsGreaterThan(0, rejected, "Some damage is detected.");
    }

    // ------------------------------------------------------------------ faults that are repaired

    [TestMethod]
    [Requirement("FR-LYT-350")]
    [DataRow("unsorted directory")]
    [DataRow("unaligned tables")]
    [DataRow("totalSfntSize")]
    [DataRow("table checksum")]
    [DataRow("head checksum")]
    [DataRow("metadata outside")]
    [DataRow("private data overlaps the font")]
    public void Decode_RepairableFault_ReportsOnePs1202AndUsesTheFont(string fault)
    {
        byte[] original = TestFontFiles.Get(Hebrew).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(original);
        TableSpec[] specs = [.. tables.Select(static t => new TableSpec(t.Tag, t.Data))];
        byte[] woff = Woff(SfntTestFonts.TrueType, specs, alignment: fault == "unaligned tables" ? 1 : 4, metadata: fault.StartsWith("metadata", StringComparison.Ordinal) ? null : [1, 2, 3, 4]);
        switch (fault)
        {
            case "unsorted directory":
                byte[] first = woff.AsSpan(HeaderLength, EntryLength).ToArray();
                woff.AsSpan(HeaderLength + EntryLength, EntryLength).CopyTo(woff.AsSpan(HeaderLength));
                first.CopyTo(woff.AsSpan(HeaderLength + EntryLength));
                break;
            case "totalSfntSize":
                U32(woff, 16, BinaryPrimitives.ReadUInt32BigEndian(woff.AsSpan(16)) + 4);
                break;
            case "table checksum":
                U32(woff, EntryAt(2) + 16, BinaryPrimitives.ReadUInt32BigEndian(woff.AsSpan(EntryAt(2) + 16)) ^ 1);
                break;
            case "head checksum":
                // The sfnt checksum of head counts checkSumAdjustment as zero; a directory that kept it is wrong.
                int head = Array.FindIndex(specs, static s => s.Tag == "head");
                U32(woff, EntryAt(head) + 16, SfntTestFonts.Checksum(specs[head].Original));
                break;
            case "metadata outside":
                U32(woff, 24, (uint)woff.Length);
                U32(woff, 28, 16);
                U32(woff, 32, 16);
                break;
            case "private data overlaps the font":
                U32(woff, 36, HeaderLength);
                U32(woff, 40, 4);
                break;
        }

        Assert.AreNotEqual(SfntTestFonts.Checksum(specs.Single(static s => s.Tag == "head").Original), SfntTestFonts.Checksum(specs.Single(static s => s.Tag == "head").Original, zeroHeadAdjustment: true), "The head fixture has a checkSumAdjustment.");
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        byte[] decoded = Inflate(woff, reporter);

        AssertTablesEqual(tables, Woff2TestEncoder.ReadTables(decoded));
        AssertWellFormedSfnt(decoded);
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1201"), Describe(sink));
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
        Assert.HasCount(1, sink.Diagnostics, Describe(sink));
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    [Requirement("FR-LYT-350")]
    [Requirement("FR-LYT-430")]
    public void Decode_TableThatExpandsMoreThanOneHundredTimes_IsRejected()
    {
        // Two MiB of zeros deflate to a few KiB: far more than 100 times the size of the file.
        byte[] zeros = new byte[2 * 1024 * 1024];
        byte[] woff = Woff(SfntTestFonts.TrueType, [new TableSpec("zero", zeros)]);
        Assert.IsLessThan(zeros.Length / 100, woff.Length);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => WoffCodec.DecodeIfWoff(TableSource.FromMemory(woff, reporter), reporter));

        Assert.Contains("Font.MaxDecompressedSize", exception.Message);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS1201", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-LYT-350")]
    [Requirement("FR-LYT-430")]
    public void Decode_DeclaredSizeAboveTwoHundredFiftySixMebibytes_IsRejectedWithoutAllocatingIt()
    {
        // The directory declares 300 MiB behind 4 MiB of data (within the ratio); nothing that large may be allocated.
        byte[] woff = Woff(SfntTestFonts.TrueType, [new TableSpec("huge", new byte[4 * 1024 * 1024], Deflate: false)]);
        U32(woff, EntryAt(0) + 12, 300u * 1024 * 1024);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        long before = GC.GetAllocatedBytesForCurrentThread();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => WoffCodec.DecodeIfWoff(TableSource.FromMemory(woff, reporter), reporter));

        Assert.Contains("Font.MaxDecompressedSize", exception.Message);
        Assert.IsLessThan(16L * 1024 * 1024, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    // ------------------------------------------------------------------ FontFace.Load

    [TestMethod]
    [Requirement("FR-LYT-350")]
    [Requirement("FR-LYT-029")]
    public void FontFaceLoad_Woff_LoadsTheDecodedFaceUnderTheSourceName()
    {
        byte[] original = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] woff = WoffCodec.Encode(original);
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(woff, new FontLoadOptions { Diagnostics = sink, SourceName = "thai.woff" });

        Assert.HasCount(1, faces);
        FontFace reference = FontFace.Load(original)[0];
        Assert.AreEqual(reference.FullName, faces[0].FullName);
        Assert.AreEqual(reference.GlyphCount, faces[0].GlyphCount);
        Assert.AreEqual("thai.woff", faces[0].Id.Source);
        CollectionAssert.AreEqual(WoffCodec.Decode(woff), faces[0].GetFontProgram().ToArray(), "The font program is the decoded sfnt.");
        for (int g = 0; g < reference.GlyphCount; g++)
        {
            Assert.AreEqual(reference.GetOutline((ushort)g).Path, faces[0].GetOutline((ushort)g).Path, "glyph " + g);
        }

        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
        Assert.HasCount(1, FontFace.Load(woff, new FontLoadOptions { FaceIndex = 0 }));
    }

    [TestMethod]
    [Requirement("FR-LYT-350")]
    [Requirement("FR-LYT-430")]
    public void FontFaceLoad_MalformedWoff_IsSkippedWithOnePs1201()
    {
        byte[] woff = WoffCodec.Encode(TestFontFiles.Get(Hebrew).ReadAllBytes());
        woff[15] = 1;
        var sink = new CollectingDiagnosticsSink();

        Assert.IsEmpty(FontFace.Load(woff, new FontLoadOptions { Diagnostics = sink, SourceName = "bad.woff" }));
        Assert.HasCount(1, sink.Diagnostics, Describe(sink));
        Assert.AreEqual("PS1201", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual("bad.woff", sink.Diagnostics[0].Location?.PartName);
    }

    // ------------------------------------------------------------------ encoding

    [TestMethod]
    [Requirement("FR-LYT-351")]
    public void Encode_DeflatesATableOnlyWhenItGetsSmaller_AndWritesTheLayoutOfTheSpecification()
    {
        byte[] head = new byte[54];
        BinaryPrimitives.WriteUInt32BigEndian(head, 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(4), 0x00028000); // fontRevision 2.5
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(8), 0xDEADBEEF); // checkSumAdjustment
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(12), 0x5F0F3CF5);
        byte[] zeros = new byte[1000];
        byte[] small = SfntTestFonts.Pattern(5, 1);
        byte[] font = SfntTestFonts.Font(SfntTestFonts.OpenTypeCff, [("zero", []), ("head", head), ("bbbb", small), ("aaaa", zeros)]);

        byte[] woff = WoffCodec.Encode(font);

        Assert.AreEqual(0x774F4646u, BinaryPrimitives.ReadUInt32BigEndian(woff));
        Assert.AreEqual(SfntTestFonts.OpenTypeCff, BinaryPrimitives.ReadUInt32BigEndian(woff.AsSpan(4)), "flavor");
        Assert.AreEqual((uint)woff.Length, BinaryPrimitives.ReadUInt32BigEndian(woff.AsSpan(8)), "length");
        Assert.AreEqual(0, woff.Length % 4, "The file ends at a 4-byte boundary.");
        Assert.AreEqual(4, BinaryPrimitives.ReadUInt16BigEndian(woff.AsSpan(12)), "numTables");
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16BigEndian(woff.AsSpan(14)), "reserved");
        Assert.AreEqual((uint)(12 + (16 * 4) + 1000 + 8 + 56), BinaryPrimitives.ReadUInt32BigEndian(woff.AsSpan(16)), "totalSfntSize: 1000 + 5 (padded 8) + 54 (padded 56) + 0");
        Assert.AreEqual(2, BinaryPrimitives.ReadUInt16BigEndian(woff.AsSpan(20)), "majorVersion");
        Assert.AreEqual(0x8000, BinaryPrimitives.ReadUInt16BigEndian(woff.AsSpan(22)), "minorVersion");
        for (int i = 24; i < HeaderLength; i += 4)
        {
            Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32BigEndian(woff.AsSpan(i)), "no metadata or private data at " + i);
        }

        List<WoffEntry> directory = ReadDirectory(woff);
        CollectionAssert.AreEqual(s_sortedTags, directory.Select(static e => e.Tag).ToArray(), "sorted by tag");
        WoffEntry aaaa = directory[0];
        Assert.IsLessThan(1000u, aaaa.CompressedLength);
        Assert.AreEqual(1000u, aaaa.OriginalLength);
        CollectionAssert.AreEqual(zeros, Zlib(woff.AsSpan((int)aaaa.Offset, (int)aaaa.CompressedLength)), "deflated with zlib");
        WoffEntry bbbb = directory[1];
        Assert.AreEqual(5u, bbbb.CompressedLength, "Deflating five bytes does not make them smaller.");
        Assert.AreEqual(5u, bbbb.OriginalLength);
        CollectionAssert.AreEqual(small, woff.AsSpan((int)bbbb.Offset, 5).ToArray());
        WoffEntry headEntry = directory[2];
        Assert.AreEqual(54u, headEntry.OriginalLength);
        Assert.AreEqual(SfntTestFonts.Checksum(head, zeroHeadAdjustment: true), headEntry.Checksum, "The checksum of head counts checkSumAdjustment as zero.");
        Assert.AreEqual(SfntTestFonts.Checksum(zeros), aaaa.Checksum);
        Assert.AreEqual(SfntTestFonts.Checksum(small), bbbb.Checksum);
        WoffEntry zero = directory[3];
        Assert.AreEqual(0u, zero.CompressedLength);
        Assert.AreEqual(0u, zero.OriginalLength);
        Assert.AreEqual(0u, zero.Checksum);

        uint expectedOffset = HeaderLength + (4u * EntryLength);
        foreach (WoffEntry entry in directory.Where(static e => e.CompressedLength != 0))
        {
            Assert.AreEqual(expectedOffset, entry.Offset, entry.Tag);
            Assert.AreEqual(0u, entry.Offset % 4, entry.Tag + " is aligned");
            uint padded = (entry.CompressedLength + 3) & ~3u;
            Assert.IsTrue(woff.AsSpan((int)(entry.Offset + entry.CompressedLength), (int)(padded - entry.CompressedLength)).ToArray().All(static b => b == 0), entry.Tag + " is padded with zeros");
            expectedOffset += padded;
        }

        Assert.AreEqual(expectedOffset, (uint)woff.Length, "The data ends at the end of the file.");
    }

    [TestMethod]
    [Requirement("FR-LYT-351")]
    public void Encode_IsDeterministic()
    {
        byte[] font = TestFontFiles.Get(Hebrew).ReadAllBytes();

        CollectionAssert.AreEqual(WoffCodec.Encode(font), WoffCodec.Encode((byte[])font.Clone()));
    }

    [TestMethod]
    [Requirement("FR-LYT-351")]
    [Requirement("FR-LYT-350")]
    [Requirement("TR-LYT-010")]
    [DataRow(Hebrew)]
    [DataRow(Thai)]
    [DataRow(NotoSans)]
    [DataRow(Cjk)]
    public void EncodeThenDecode_BundledFont_ReturnsTheInputTables(string family)
    {
        byte[] original = TestFontFiles.Get(family).ReadAllBytes();

        byte[] woff = WoffCodec.Encode(original);
        byte[] decoded = WoffCodec.Decode(woff);

        Assert.IsLessThan(original.Length, woff.Length);
        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(original), BinaryPrimitives.ReadUInt32BigEndian(decoded));
        AssertTablesEqual(Woff2TestEncoder.ReadTables(original), Woff2TestEncoder.ReadTables(decoded));
        AssertWellFormedSfnt(decoded);
        foreach (WoffEntry entry in ReadDirectory(woff))
        {
            byte[] stored = woff.AsSpan((int)entry.Offset, (int)entry.CompressedLength).ToArray();
            byte[] table = entry.CompressedLength < entry.OriginalLength ? Zlib(stored) : stored;
            Assert.AreEqual(entry.OriginalLength, (uint)table.Length, entry.Tag);
            Assert.AreEqual(SfntTestFonts.Checksum(table, entry.Tag == "head"), entry.Checksum, entry.Tag);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-351")]
    public void EncodeThenDecode_CanonicalSfnt_ReturnsTheInputBytes()
    {
        // The head table of the fixture carries the right checkSumAdjustment, so the whole file comes back byte for byte.
        byte[] head = new byte[54];
        BinaryPrimitives.WriteUInt32BigEndian(head, 0x00010000);
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [("head", head), ("name", new byte[300]), ("zzzz", SfntTestFonts.Pattern(77, 4))]);

        // Records are sorted: head comes first, at offset 12 + 3 * 16 = 60. The offset table of the fixture has zero search fields;
        // for three tables they are searchRange 32, entrySelector 1 and rangeShift 16.
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(6), 32);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(10), 16);
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(60 + 8), unchecked(0xB1B0AFBAu - SfntTestFonts.Checksum(font)));

        byte[] decoded = WoffCodec.Decode(WoffCodec.Encode(font));

        CollectionAssert.AreEqual(font, decoded);
    }

    [TestMethod]
    [Requirement("FR-LYT-351")]
    public void Encode_Collection_WritesTheFirstFace()
    {
        byte[] first = SfntTestFonts.Pattern(60, 1);
        byte[] second = SfntTestFonts.Pattern(60, 2);
        byte[] collection = SfntTestFonts.Collection(1, [[("aaaa", first)], [("aaaa", second), ("bbbb", second)]]);

        byte[] decoded = WoffCodec.Decode(WoffCodec.Encode(collection));

        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(decoded);
        Assert.HasCount(1, tables);
        Assert.AreEqual("aaaa", tables[0].Tag);
        CollectionAssert.AreEqual(first, tables[0].Data);
    }

    [TestMethod]
    [Requirement("FR-LYT-351")]
    public void Encode_DataThatIsNotAnSfnt_Throws()
    {
        byte[] woff = new byte[64];
        "wOFF"u8.CopyTo(woff);

        Assert.ThrowsExactly<UnsupportedFormatException>(() => WoffCodec.Encode(woff));
        Assert.ThrowsExactly<CorruptDocumentException>(() => WoffCodec.Encode([1, 2, 3]));
        Assert.ThrowsExactly<CorruptDocumentException>(() => WoffCodec.Encode([]));
    }

    // ------------------------------------------------------------------ helpers

    private static TableSpec[] SyntheticTables()
    {
        // Pattern(1000) repeats every 256 bytes, so it deflates to a few hundred bytes; "cccc" is too small to deflate.
        return [new("aaaa", SfntTestFonts.Pattern(1000, 1)), new("bbbb", new byte[1000]), new("cccc", SfntTestFonts.Pattern(7, 9))];
    }

    private static int EntryAt(int index)
    {
        return HeaderLength + (EntryLength * index);
    }

    private static void U32(byte[] data, int position, uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(position), value);
    }

    private static void U16(byte[] data, int position, ushort value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(position), value);
    }

    private static byte[] Inflate(byte[] woff, DiagnosticsReporter reporter)
    {
        TableSource decoded = WoffCodec.DecodeIfWoff(TableSource.FromMemory(woff, reporter, "font.woff"), reporter);
        Assert.IsTrue(decoded.TryRead(0, decoded.Length, out ReadOnlyMemory<byte> data));
        return data.ToArray();
    }

    private static byte[] Zlib(ReadOnlySpan<byte> compressed)
    {
        using var input = new MemoryStream(compressed.ToArray());
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static List<WoffEntry> ReadDirectory(byte[] woff)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(woff.AsSpan(12));
        return
        [
            .. Enumerable.Range(0, count).Select(i =>
            {
                ReadOnlySpan<byte> entry = woff.AsSpan(EntryAt(i), EntryLength);
                return new WoffEntry(
                    System.Text.Encoding.ASCII.GetString(entry[..4]),
                    BinaryPrimitives.ReadUInt32BigEndian(entry[4..]),
                    BinaryPrimitives.ReadUInt32BigEndian(entry[8..]),
                    BinaryPrimitives.ReadUInt32BigEndian(entry[12..]),
                    BinaryPrimitives.ReadUInt32BigEndian(entry[16..]));
            }),
        ];
    }

    // Writes a WOFF 1.0 file from the specification: the directory sorted by tag, each table stored deflated when that is smaller (and
    // allowed), tables padded to the alignment, then the metadata and the private data at 4-byte boundaries.
    private static byte[] Woff(uint flavor, IReadOnlyList<TableSpec> tables, byte[]? metadata = null, byte[]? privateData = null, int alignment = 4, int[]? dataOrder = null, ushort minor = 0)
    {
        var sorted = tables.OrderBy(static t => SfntTestFonts.Tag(t.Tag)).ToList();
        int count = sorted.Count;
        byte[][] stored = [.. sorted.Select(static t =>
        {
            byte[] deflated = Deflate(t.Original);
            return t.Deflate && deflated.Length < t.Original.Length ? deflated : t.Original;
        })];
        var file = new List<byte>(new byte[HeaderLength + (EntryLength * count)]);
        uint[] offsets = new uint[count];
        foreach (int i in dataOrder ?? [.. Enumerable.Range(0, count)])
        {
            offsets[i] = (uint)file.Count;
            file.AddRange(stored[i]);
            while (file.Count % alignment != 0)
            {
                file.Add(0);
            }
        }

        uint metaOffset = 0;
        uint metaLength = 0;
        uint metaOriginalLength = 0;
        uint privateOffset = 0;
        if (metadata is not null)
        {
            byte[] packed = Deflate(metadata);
            while (file.Count % 4 != 0)
            {
                file.Add(0);
            }

            metaOffset = (uint)file.Count;
            metaLength = (uint)packed.Length;
            metaOriginalLength = (uint)metadata.Length;
            file.AddRange(packed);
        }

        if (privateData is not null)
        {
            while (file.Count % 4 != 0)
            {
                file.Add(0);
            }

            privateOffset = (uint)file.Count;
            file.AddRange(privateData);
        }

        byte[] bytes = [.. file];
        "wOFF"u8.CopyTo(bytes);
        U32(bytes, 4, flavor);
        U32(bytes, 8, (uint)bytes.Length);
        U16(bytes, 12, (ushort)count);
        U32(bytes, 16, (uint)(12 + (16 * count) + sorted.Sum(static t => (t.Original.Length + 3) & ~3)));
        U16(bytes, 20, 1);
        U16(bytes, 22, minor);
        U32(bytes, 24, metaOffset);
        U32(bytes, 28, metaLength);
        U32(bytes, 32, metaOriginalLength);
        U32(bytes, 36, privateOffset);
        U32(bytes, 40, privateData is null ? 0u : (uint)privateData.Length);
        for (int i = 0; i < count; i++)
        {
            U32(bytes, EntryAt(i), SfntTestFonts.Tag(sorted[i].Tag));
            U32(bytes, EntryAt(i) + 4, offsets[i]);
            U32(bytes, EntryAt(i) + 8, (uint)stored[i].Length);
            U32(bytes, EntryAt(i) + 12, (uint)sorted[i].Original.Length);
            U32(bytes, EntryAt(i) + 16, SfntTestFonts.Checksum(sorted[i].Original, sorted[i].Tag == "head"));
        }

        return bytes;
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message));
    }

    private static void AssertTablesEqual(List<(string Tag, byte[] Data)> expected, List<(string Tag, byte[] Data)> actual)
    {
        CollectionAssert.AreEquivalent(expected.Select(static t => t.Tag).ToArray(), actual.Select(static t => t.Tag).ToArray());
        foreach ((string tag, byte[] data) in expected)
        {
            byte[] other = actual.Single(t => t.Tag == tag).Data;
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
        int count = BinaryPrimitives.ReadUInt16BigEndian(sfnt.AsSpan(4));
        string[] tags = new string[count];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = sfnt.AsSpan(12 + (16 * i), 16);
            string tag = System.Text.Encoding.ASCII.GetString(record[..4]);
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            tags[i] = tag;
            Assert.AreEqual(0u, offset % 4, tag);
            Assert.AreEqual(SfntTestFonts.Checksum(sfnt.AsSpan((int)offset, (int)length).ToArray(), tag == "head"), BinaryPrimitives.ReadUInt32BigEndian(record[4..]), tag);
        }

        CollectionAssert.AreEqual(tags.Order(StringComparer.Ordinal).ToArray(), tags, "Records are sorted by tag.");
        if (tags.Contains("head"))
        {
            Assert.AreEqual(0xB1B0AFBAu, SfntTestFonts.Checksum(sfnt), "The checksum of the whole font with checkSumAdjustment is the magic number.");
        }
    }

    private sealed record TableSpec(string Tag, byte[] Original, bool Deflate = true);

    private sealed record WoffEntry(string Tag, uint Offset, uint CompressedLength, uint OriginalLength, uint Checksum);
}
