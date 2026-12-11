// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>
/// The CFF reader and the Type 2 charstring interpreter (T12.01.05, FR-LYT-013, FR-LYT-014): INDEXes, DICTs, charsets, encodings,
/// CID-keyed structures, every charstring operator, the limits and the fault handling, on CFF fonts built byte by byte.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CffTests
{
    // ---- INDEX ----

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void Index_EveryOffsetSize_ReadsItems(int offSize)
    {
        byte[] data = [0xAA, .. CffFontBuilder.Index([[1, 2], [], [3, 4, 5]], offSize), 0xBB];

        Assert.IsTrue(CffIndex.TryParse(data, 1, out CffIndex index, out string? fault), fault);

        Assert.AreEqual(3, index.Count);
        Assert.AreEqual(1, index.Start);
        Assert.AreEqual(data.Length - 1, index.End);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, index.GetItem(0).ToArray());
        Assert.AreEqual(0, index.GetItem(1).Length);
        CollectionAssert.AreEqual(new byte[] { 3, 4, 5 }, index.GetItem(2).ToArray());
        Assert.AreEqual(0, index.GetItem(3).Length);
        Assert.AreEqual(0, index.GetItem(-1).Length);
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void Index_Empty_IsTwoBytes()
    {
        Assert.IsTrue(CffIndex.TryParse(new byte[] { 0, 0 }, 0, out CffIndex index, out _));

        Assert.AreEqual(0, index.Count);
        Assert.AreEqual(2, index.End);
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(new byte[] { 0 }, DisplayName = "count cut off")]
    [DataRow(new byte[] { 0, 1 }, DisplayName = "offset size missing")]
    [DataRow(new byte[] { 0, 1, 0, 1, 1 }, DisplayName = "offset size 0")]
    [DataRow(new byte[] { 0, 1, 5, 1, 1 }, DisplayName = "offset size 5")]
    [DataRow(new byte[] { 0, 1, 1, 1 }, DisplayName = "offsets cut off")]
    [DataRow(new byte[] { 0, 1, 1, 0, 1 }, DisplayName = "first offset 0")]
    [DataRow(new byte[] { 0, 2, 1, 1, 3, 2, 9, 9 }, DisplayName = "offsets decrease")]
    [DataRow(new byte[] { 0, 1, 1, 1, 4, 9, 9 }, DisplayName = "data past the end")]
    [DataRow(new byte[] { 0xFF, 0xFF, 4, 0, 0, 0, 1 }, DisplayName = "huge count")]
    public void Index_Broken_IsRejected(byte[] data)
    {
        Assert.IsFalse(CffIndex.TryParse(data, 0, out CffIndex index, out string? fault));

        Assert.IsNotNull(fault);
        Assert.AreEqual(0, index.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void Index_OffsetOutsideData_IsRejected()
    {
        Assert.IsFalse(CffIndex.TryParse(new byte[] { 0, 0 }, 1, out _, out _));
        Assert.IsFalse(CffIndex.TryParse(new byte[] { 0, 0 }, -1, out _, out _));
    }

    // ---- DICT ----

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void Dict_EveryNumberEncoding_IsRead()
    {
        byte[] data =
        [
            139, 32, 246, 247, 0, 250, 255, 251, 0, 254, 255, 28, 0x80, 0x00, 29, 0x7F, 0xFF, 0xFF, 0xFF, 29, 0x80, 0, 0, 0, 5,
            30, 0xE1, 0x2A, 0x5F, 30, 0x1C, 0x3F, 30, 0x2B, 0x2F, 30, 0x0A, 0x5F, 12, 7,
        ];

        Assert.IsTrue(CffDict.TryParse(data, out CffDict dict, out string? fault, out _), fault);

        Assert.IsTrue(dict.TryGet(CffDict.FontBBox, out ReadOnlySpan<double> numbers));
        CollectionAssert.AreEqual(new double[] { 0, -107, 107, 108, 1131, -108, -1131, -32768, int.MaxValue, int.MinValue }, numbers.ToArray());
        Assert.IsTrue(dict.TryGet(CffDict.FontMatrix, out ReadOnlySpan<double> reals));
        CollectionAssert.AreEqual(new double[] { -12.5, 0.001, 200, 0.5 }, reals.ToArray());
        Assert.AreEqual(2, dict.EntryCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void Dict_RepeatedOperator_LastWins()
    {
        Assert.IsTrue(CffDict.TryParse(new byte[] { 140, 17, 141, 17, 13 }, out CffDict dict, out _, out _));

        Assert.AreEqual(2, dict.GetInteger(CffDict.CharStrings, -1));
        Assert.AreEqual(0, dict.TryGet(CffDict.UniqueId, out ReadOnlySpan<double> none) ? none.Length : -1);
        Assert.AreEqual(-5, dict.GetInteger(CffDict.Version, -5));
        Assert.IsFalse(dict.Contains(CffDict.Version));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void Dict_FortyEightOperands_AreAccepted_FortyNineAreNot()
    {
        byte[] ok = [.. Enumerable.Repeat((byte)139, 48), 5];
        byte[] tooMany = [.. Enumerable.Repeat((byte)139, 49), 5];

        Assert.IsTrue(CffDict.TryParse(ok, out _, out _, out _));
        Assert.IsFalse(CffDict.TryParse(tooMany, out _, out string? fault, out int offset));
        Assert.IsNotNull(fault);
        Assert.AreEqual(48, offset);
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(new byte[] { 139, 22 }, DisplayName = "reserved operator byte 22")]
    [DataRow(new byte[] { 31 }, DisplayName = "reserved byte 31")]
    [DataRow(new byte[] { 255 }, DisplayName = "reserved byte 255")]
    [DataRow(new byte[] { 139 }, DisplayName = "operand without operator")]
    [DataRow(new byte[] { 12 }, DisplayName = "escape cut off")]
    [DataRow(new byte[] { 28, 1 }, DisplayName = "int16 cut off")]
    [DataRow(new byte[] { 29, 1, 2, 3 }, DisplayName = "int32 cut off")]
    [DataRow(new byte[] { 247 }, DisplayName = "two-byte number cut off")]
    [DataRow(new byte[] { 30, 0x12 }, DisplayName = "real without end")]
    [DataRow(new byte[] { 30, 0xD1, 0xFF, 5 }, DisplayName = "real with reserved nibble")]
    [DataRow(new byte[] { 30, 0xFF, 5 }, DisplayName = "empty real")]
    [DataRow(new byte[] { 30, 0xAA, 0xFF, 5 }, DisplayName = "real that is not a number")]
    public void Dict_Malformed_IsRejected(byte[] data)
    {
        Assert.IsFalse(CffDict.TryParse(data, out CffDict dict, out string? fault, out _));

        Assert.IsNotNull(fault);
        Assert.AreSame(CffDict.Empty, dict);
    }

    // ---- Standard data ----

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void StandardStrings_AndPredefinedTables_HaveTheirSizes()
    {
        Assert.AreEqual(".notdef", CffStandardStrings.Get(0));
        Assert.AreEqual("A", CffStandardStrings.Get(34));
        Assert.AreEqual("zcaron", CffStandardStrings.Get(228));
        Assert.AreEqual("exclamsmall", CffStandardStrings.Get(229));
        Assert.AreEqual("Ydieresissmall", CffStandardStrings.Get(378));
        Assert.AreEqual("001.000", CffStandardStrings.Get(379));
        Assert.AreEqual("Semibold", CffStandardStrings.Get(390));
        Assert.IsNull(CffStandardStrings.Get(391));
        Assert.AreEqual(124, CffStandardStrings.IndexOf("grave"));
        Assert.AreEqual(34, CffStandardStrings.StandardEncoding[65]);
        Assert.AreEqual(138, CffStandardStrings.StandardEncoding[0xE1]);
        Assert.AreEqual(149, CffStandardStrings.StandardEncoding[0xFB]);
        Assert.AreEqual(0, CffStandardStrings.StandardEncoding[0x80]);
        Assert.AreEqual(229, CffStandardStrings.ExpertEncoding[33]);
        Assert.AreEqual(274, CffStandardStrings.ExpertEncoding[97]);
        Assert.AreEqual(378, CffStandardStrings.ExpertEncoding[255]);
        Assert.AreEqual(166, CffStandardStrings.ExpertCharset.Length);
        Assert.AreEqual(87, CffStandardStrings.ExpertSubsetCharset.Length);
        Assert.AreEqual(346, CffStandardStrings.ExpertSubsetCharset[86]);
        Assert.AreEqual(378, CffStandardStrings.ExpertCharset[165]);
    }

    // ---- Name-keyed fonts: Top DICT, strings, charsets, encodings ----

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void NameKeyedFont_TopDict_GivesItsValuesAndDefaults()
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build("endchar"));
        builder.Strings.Add("Test Full Name");
        builder.ExtraTopDict =
        [
            .. CffFontBuilder.Int(391), 2,
            .. CffFontBuilder.Int(388), 4,
            30, 0xE1, 0x2A, 0x5F, 12, 2,
            .. CffFontBuilder.Int(-10), .. CffFontBuilder.Int(-20), .. CffFontBuilder.Int(1000), .. CffFontBuilder.Int(900), 5,
            140, 12, 1,
        ];

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.AreEqual(1, table.MajorVersion);
        Assert.AreEqual("TestFont", table.FontName);
        Assert.IsFalse(table.IsCidKeyed);
        Assert.AreEqual(2, table.GlyphCount);
        Assert.AreEqual(1, table.FontDictCount);
        Assert.AreEqual("Test Full Name", table.GetTopDictString(CffDict.FullName));
        Assert.AreEqual("Regular", table.GetTopDictString(CffDict.Weight));
        Assert.IsNull(table.GetTopDictString(CffDict.Notice));
        Assert.AreEqual(-12.5, table.ItalicAngle);
        Assert.IsTrue(table.IsFixedPitch);
        Assert.AreEqual(-100, table.UnderlinePosition);
        Assert.AreEqual(50, table.UnderlineThickness);
        CollectionAssert.AreEqual(new double[] { 0.001, 0, 0, 0.001, 0, 0 }, table.FontMatrix.ToArray());
        CollectionAssert.AreEqual(new double[] { -10, -20, 1000, 900 }, table.FontBBox.ToArray());
        Assert.IsNull(table.Registry);
        Assert.AreEqual(0, table.CidCount);
        Assert.AreEqual(500, table.GetPrivateDict(0).DefaultWidthX);
        Assert.AreEqual(600, table.GetPrivateDict(0).NominalWidthX);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void NameKeyedFont_FontMatrixWithWrongCount_FallsBackWithFault()
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build("endchar"));
        builder.ExtraTopDict = [30, 0x1C, 0x3F, 12, 7];

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.AreEqual(0.001, table.FontMatrix[0]);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(new byte[] { 0, 0x01, 0x87, 0x01, 0x88 }, 0, DisplayName = "format 0")]
    [DataRow(new byte[] { 1, 0x01, 0x87, 1 }, 1, DisplayName = "format 1")]
    [DataRow(new byte[] { 2, 0x01, 0x87, 0, 5 }, 2, DisplayName = "format 2, range longer than the font")]
    [DataRow(new byte[] { 1, 0x01, 0x87, 0, 0x01, 0x88, 0 }, 1, DisplayName = "format 1, two ranges")]
    public void Charset_Formats_NameTheGlyphs(byte[] charset, int format)
    {
        CffFontBuilder builder = ThreeGlyphs();
        builder.Charset = charset;

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.AreEqual(format, table.Charset.Format);
        Assert.AreEqual(".notdef", table.GetGlyphName(0));
        Assert.AreEqual("alpha", table.GetGlyphName(1));
        Assert.AreEqual("beta", table.GetGlyphName(2));
        Assert.IsNull(table.GetGlyphName(3));
        Assert.IsTrue(table.TryGetGlyphByName("beta", out int beta));
        Assert.AreEqual(2, beta);
        Assert.IsFalse(table.TryGetGlyphByName("gamma", out _));
        Assert.IsFalse(table.TryGetGlyphByCid(1, out _));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(0, 1, "space")]
    [DataRow(0, 2, "exclam")]
    [DataRow(1, 2, "exclamsmall")]
    [DataRow(2, 2, "dollaroldstyle")]
    public void Charset_Predefined_NamesTheGlyphs(int charsetId, int glyphId, string name)
    {
        CffFontBuilder builder = ThreeGlyphs();
        builder.CharsetId = charsetId;

        (CffTable table, _) = CffTestFonts.Parse(builder.Build());

        Assert.IsTrue(table.Charset.IsPredefined);
        Assert.AreEqual(name, table.GetGlyphName(glyphId));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(new byte[] { 3, 0, 1 }, DisplayName = "unknown format")]
    public void Charset_Broken_FallsBackToIdentityWithFault(byte[] charset)
    {
        CffFontBuilder builder = ThreeGlyphs();
        builder.Charset = charset;

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.AreEqual(-1, table.Charset.Format);
        Assert.AreEqual(2, table.Charset.GetId(2));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void CutOffStructures_AtTheEndOfTheData_AreRejected()
    {
        Assert.IsFalse(CffCharset.TryParse(new byte[] { 0, 0x01 }, 0, 3, out _, out _));
        Assert.IsFalse(CffCharset.TryParse(new byte[] { 2, 0x01 }, 0, 3, out _, out _));
        Assert.IsFalse(CffCharset.TryParse(new byte[] { 0 }, 1, 3, out _, out _));
        Assert.IsTrue(CffCharset.TryParse(new byte[] { 0, 0, 5, 0, 6 }, 0, 3, out CffCharset? charset, out _));
        Assert.AreEqual(6, charset!.GetId(2));
        Assert.AreEqual(-1, charset.GetId(3));

        var identity = CffCharset.Identity(3);
        Assert.IsFalse(CffEncoding.TryParse(new byte[] { 0, 5, 65 }, 0, 3, identity, out _, out _));
        Assert.IsFalse(CffEncoding.TryParse(new byte[] { 0x80, 0, 3, 65 }, 0, 3, identity, out _, out _));
        Assert.IsFalse(CffEncoding.TryParse(new byte[] { 1, 2, 65 }, 0, 3, identity, out _, out _));
        Assert.IsFalse(CffEncoding.TryParse(new byte[] { 0 }, 5, 3, identity, out _, out _));

        Assert.IsFalse(CffFdSelect.TryParse(new byte[] { 0, 0 }, 0, 3, 1, out _, out _));
        Assert.IsFalse(CffFdSelect.TryParse(new byte[] { 3, 0, 1, 0, 0, 0 }, 0, 3, 1, out _, out _));
        Assert.IsFalse(CffFdSelect.TryParse(new byte[] { 3, 0, 2, 0, 0, 0, 0, 0, 0, 0, 3 }, 0, 3, 1, out _, out _));
        Assert.IsFalse(CffFdSelect.TryParse(new byte[] { 0 }, 1, 3, 1, out _, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [Requirement("FR-LYT-032")]
    [DataRow(new byte[] { 0, 2, 65, 66 }, DisplayName = "format 0")]
    [DataRow(new byte[] { 1, 1, 65, 1 }, DisplayName = "format 1")]
    [DataRow(new byte[] { 0x80, 1, 65, 1, 66, 0x01, 0x88 }, DisplayName = "format 0 with a supplement")]
    public void Encoding_Formats_MapCodesToGlyphs(byte[] encoding)
    {
        CffFontBuilder builder = ThreeGlyphs();
        builder.Charset = [0, 0x01, 0x87, 0x01, 0x88];
        builder.Encoding = encoding;

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.IsNotNull(table.Encoding);
        Assert.IsFalse(table.Encoding.IsPredefined);
        Assert.IsTrue(table.TryGetGlyphByCode(65, out int a));
        Assert.AreEqual(1, a);
        Assert.IsTrue(table.TryGetGlyphByCode(66, out int b));
        Assert.AreEqual(2, b);
        Assert.IsFalse(table.TryGetGlyphByCode(67, out _));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(0, 34, (byte)65, DisplayName = "Standard: A")]
    [DataRow(1, 229, (byte)33, DisplayName = "Expert: exclamsmall")]
    public void Encoding_Predefined_GoesThroughTheCharset(int encodingId, int sid, byte code)
    {
        CffFontBuilder builder = ThreeGlyphs();
        builder.Charset = [0, (byte)(sid >> 8), (byte)sid, 0x01, 0x88];
        builder.EncodingId = encodingId;

        (CffTable table, _) = CffTestFonts.Parse(builder.Build());

        Assert.IsTrue(table.Encoding!.IsPredefined);
        Assert.IsTrue(table.TryGetGlyphByCode(code, out int glyph));
        Assert.AreEqual(1, glyph);
        Assert.IsFalse(table.TryGetGlyphByCode(66, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(new byte[] { 2 }, DisplayName = "unknown format")]
    public void Encoding_Broken_IsDroppedWithFault(byte[] encoding)
    {
        CffFontBuilder builder = ThreeGlyphs();
        builder.Charset = [0, 0x01, 0x87, 0x01, 0x88];
        builder.Encoding = encoding;

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.IsNull(table.Encoding);
        Assert.IsFalse(table.TryGetGlyphByCode(65, out _));
        Assert.IsGreaterThanOrEqualTo(1, TableBytes.Faults(sink));
    }

    // ---- Unusable and faulty structures ----

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void Unusable_HeaderOrRequiredStructures_ThrowPS1201()
    {
        CffFontBuilder cff2 = CffTestFonts.WithGlyph(Cs.Build("endchar"));
        cff2.Major = 2;
        CffFontBuilder noCharStrings = CffTestFonts.WithGlyph(Cs.Build("endchar"));
        noCharStrings.OmitCharStrings = true;
        CffFontBuilder type1 = CffTestFonts.WithGlyph(Cs.Build("endchar"));
        type1.ExtraTopDict = [140, 12, 6];
        var empty = new CffFontBuilder();
        byte[] badHeaderSize = CffTestFonts.WithGlyph(Cs.Build("endchar")).Build();
        badHeaderSize[2] = 3;
        byte[] brokenName = CffTestFonts.WithGlyph(Cs.Build("endchar")).Build();
        brokenName[6] = 0;

        foreach (byte[] data in new[] { new byte[] { 1, 0, 4 }, cff2.Build(), noCharStrings.Build(), type1.Build(), empty.Build(), badHeaderSize, brokenName })
        {
            (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("CFF ");
            Assert.ThrowsExactly<CorruptDocumentException>(() => CffTable.Parse(data, diagnostics));
            Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void PrivateDict_Malformed_UsesDefaultsWithFault()
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build("endchar"));
        builder.ExtraPrivateDict = [255];

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.AreEqual(0, table.GetPrivateDict(0).DefaultWidthX);
        Assert.AreEqual(0, table.GetPrivateDict(0).LocalSubrs.Count);
        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.IsTrue(table.TryDrawGlyph(1, new RecordingPathSink(), out float width));
        Assert.AreEqual(0f, width);
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void LocalSubrs_OutsideData_AreDroppedWithFault()
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(0, 0, "rmoveto", -107, "callsubr", "endchar"));
        builder.ExtraPrivateDict = [.. CffFontBuilder.Int32(100_000), 19];

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.AreEqual(CharstringError.SubroutineIndex, table.Interpret(1, new CharstringPath(), out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void Load_FromAnOpenTypeFont_ReadsTheCffTable()
    {
        byte[] cff = CffTestFonts.WithGlyph(Cs.Build("endchar")).Build();
        byte[] font = SfntTestFonts.Font(SfntTestFonts.OpenTypeCff, [("CFF ", cff), ("head", TableBytes.Head())]);
        byte[] trueType = SfntTestFonts.Font(SfntTestFonts.TrueType, [("head", TableBytes.Head())]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var table = CffTable.Load(SfntDirectory.Open(TableSource.FromMemory(font, reporter), 0, reporter), reporter);
        var none = CffTable.Load(SfntDirectory.Open(TableSource.FromMemory(trueType, reporter), 0, reporter), reporter);

        Assert.IsNotNull(table);
        Assert.AreEqual(2, table.GlyphCount);
        Assert.IsNull(none);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- CID-keyed fonts ----

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [Requirement("FR-LYT-014")]
    [DataRow(new byte[] { 3, 0, 2, 0, 0, 0, 0, 2, 1, 0, 3 }, 0, DisplayName = "FDSelect format 3")]
    [DataRow(new byte[] { 0, 0, 0, 1 }, 0, DisplayName = "FDSelect format 0")]
    [DataRow(new byte[] { 0, 0, 1, 0 }, 1, DisplayName = "FDSelect format 0, swapped")]
    public void CidKeyedFont_FontDictsSelectPrivateDictsAndSubroutines(byte[] fdSelect, int fontDictOfGlyph1)
    {
        CffFontBuilder builder = CidFont(fdSelect);

        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.IsTrue(table.IsCidKeyed);
        Assert.AreEqual("Adobe", table.Registry);
        Assert.AreEqual("Identity", table.Ordering);
        Assert.AreEqual(0, table.Supplement);
        Assert.AreEqual(8720, table.CidCount);
        Assert.AreEqual(2, table.FontDictCount);
        Assert.IsNull(table.Encoding);
        Assert.IsNull(table.GetGlyphName(1));
        Assert.IsFalse(table.TryGetGlyphByName(".notdef", out _));
        Assert.IsFalse(table.TryGetGlyphByCode(65, out _));
        Assert.IsTrue(table.TryGetGlyphByCid(101, out int glyph));
        Assert.AreEqual(2, glyph);
        Assert.IsFalse(table.TryGetGlyphByCid(102, out _));
        Assert.AreEqual(fontDictOfGlyph1, table.GetFontDictIndex(1));
        Assert.AreEqual(1 - fontDictOfGlyph1, table.GetFontDictIndex(2));
        Assert.AreEqual(0, TableBytes.Faults(sink));

        string[] outlines = ["M 0 0 L 10 0 Z", "M 0 0 L 0 20 Z"];
        float[] widths = [100, 300];
        for (int gid = 1; gid <= 2; gid++)
        {
            var recorder = new RecordingPathSink();
            Assert.IsTrue(table.TryDrawGlyph(gid, recorder, out float width));
            Assert.AreEqual(outlines[table.GetFontDictIndex(gid)], recorder.Text);
            Assert.AreEqual(widths[table.GetFontDictIndex(gid)], width);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    [DataRow(new byte[] { 0, 0, 5, 0 }, DisplayName = "Font DICT out of range")]
    [DataRow(new byte[] { 3, 0, 1, 0, 0, 0, 0, 2 }, DisplayName = "sentinel before the last glyph")]
    [DataRow(new byte[] { 3, 0, 1, 0, 1, 0, 0, 3 }, DisplayName = "first range not at 0")]
    [DataRow(new byte[] { 3, 0, 0 }, DisplayName = "no ranges")]
    [DataRow(new byte[] { 4, 0, 0 }, DisplayName = "format 4")]
    public void CidKeyedFont_BrokenFdSelect_UsesFontDict0WithFault(byte[] fdSelect)
    {
        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(CidFont(fdSelect).Build());

        Assert.AreEqual(0, table.GetFontDictIndex(1));
        Assert.AreEqual(0, table.GetFontDictIndex(2));
        Assert.IsGreaterThanOrEqualTo(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-013")]
    public void CidKeyedFont_WithoutFontDicts_IsUnusable()
    {
        CffFontBuilder builder = CidFont([0, 0, 0, 0]);
        builder.FontDicts!.Clear();
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("CFF ");

        Assert.ThrowsExactly<CorruptDocumentException>(() => CffTable.Parse(builder.Build(), diagnostics));
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void CidKeyedFont_AccentedCharacter_IsInvalid()
    {
        CffFontBuilder builder = CidFont([0, 0, 0, 0]);
        builder.Glyphs[1] = Cs.Build(0, 0, 65, 66, "endchar");

        Assert.AreEqual(CharstringError.InvalidSeac, CffTestFonts.Error(builder));
    }

    // ---- Charstrings: paths ----

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_RMoveToAndRLineTo_DrawLines()
    {
        Assert.AreEqual("M 10 20 L 40 60 L 45 66 L 52 74 Z", CffTestFonts.Draw(10, 20, "rmoveto", 30, 40, "rlineto", 5, 6, 7, 8, "rlineto", "endchar"));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_HLineToAndVLineTo_Alternate()
    {
        Assert.AreEqual("M 0 0 L 10 0 L 10 20 L 40 20 Z", CffTestFonts.Draw(0, 0, "rmoveto", 10, 20, 30, "hlineto", "endchar"));
        Assert.AreEqual("M 0 0 L 0 10 L 20 10 L 20 40 L 20 80 Z", CffTestFonts.Draw(0, 0, "rmoveto", 10, 20, 30, "vlineto", 40, "vlineto", "endchar"));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_MoveTo_ClosesTheContour_AndEmptyContoursAreDropped()
    {
        Assert.AreEqual("M 0 0 L 10 0 Z M 10 5 L 10 15 Z", CffTestFonts.Draw(0, 0, "rmoveto", 10, "hlineto", 5, "vmoveto", 10, "vlineto", "endchar"));
        Assert.AreEqual("M 7 0 L 7 1 Z", CffTestFonts.Draw(5, "hmoveto", 2, "hmoveto", 1, "vlineto", 3, 3, "rmoveto", "endchar"));
        Assert.AreEqual(string.Empty, CffTestFonts.Draw(0, 0, "rmoveto", 5, 5, "rmoveto", "endchar"));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_RRCurveTo_DrawsCubics()
    {
        Assert.AreEqual(
            "M 0 0 C 1 2 4 6 9 12 C 10 13 11 14 12 15 Z",
            CffTestFonts.Draw(0, 0, "rmoveto", 1, 2, 3, 4, 5, 6, 1, 1, 1, 1, 1, 1, "rrcurveto", "endchar"));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(new object[] { 10, 20, 30, 40, "hhcurveto" }, "C 10 0 30 30 70 30", DisplayName = "hhcurveto")]
    [DataRow(new object[] { 5, 10, 20, 30, 40, "hhcurveto" }, "C 10 5 30 35 70 35", DisplayName = "hhcurveto with dy1")]
    [DataRow(new object[] { 5, 10, 20, 30, 40, 1, 2, 3, 4, "hhcurveto" }, "C 10 5 30 35 70 35 C 71 35 73 38 77 38", DisplayName = "hhcurveto, two curves")]
    [DataRow(new object[] { 10, 20, 30, 40, "vvcurveto" }, "C 0 10 20 40 20 80", DisplayName = "vvcurveto")]
    [DataRow(new object[] { 5, 10, 20, 30, 40, "vvcurveto" }, "C 5 10 25 40 25 80", DisplayName = "vvcurveto with dx1")]
    [DataRow(new object[] { 10, 20, 30, 40, "hvcurveto" }, "C 10 0 30 30 30 70", DisplayName = "hvcurveto, 4")]
    [DataRow(new object[] { 10, 20, 30, 40, 50, "hvcurveto" }, "C 10 0 30 30 80 70", DisplayName = "hvcurveto, 5")]
    [DataRow(new object[] { 10, 20, 30, 40, 1, 2, 3, 4, "hvcurveto" }, "C 10 0 30 30 30 70 C 30 71 32 74 36 74", DisplayName = "hvcurveto, 8")]
    [DataRow(new object[] { 10, 20, 30, 40, 1, 2, 3, 4, 5, "hvcurveto" }, "C 10 0 30 30 30 70 C 30 71 32 74 36 79", DisplayName = "hvcurveto, 9")]
    [DataRow(new object[] { 10, 20, 30, 40, "vhcurveto" }, "C 0 10 20 40 60 40", DisplayName = "vhcurveto, 4")]
    [DataRow(new object[] { 10, 20, 30, 40, 50, "vhcurveto" }, "C 0 10 20 40 60 90", DisplayName = "vhcurveto, 5")]
    [DataRow(new object[] { 10, 20, 30, 40, 1, 2, 3, 4, 5, "vhcurveto" }, "C 0 10 20 40 60 40 C 61 40 63 43 68 47", DisplayName = "vhcurveto, 9")]
    [DataRow(new object[] { 1, 2, 3, 4, 5, 6, 10, 20, "rcurveline" }, "C 1 2 4 6 9 12 L 19 32", DisplayName = "rcurveline")]
    [DataRow(new object[] { 10, 20, 1, 2, 3, 4, 5, 6, "rlinecurve" }, "L 10 20 C 11 22 14 26 19 32", DisplayName = "rlinecurve")]
    [DataRow(new object[] { 10, 0, 10, 5, 10, 5, 10, -5, 10, -5, 10, 0, 50, "flex" }, "C 10 0 20 5 30 10 C 40 5 50 0 60 0", DisplayName = "flex")]
    [DataRow(new object[] { 10, 20, 5, 30, 40, 50, 60, "hflex" }, "C 10 0 30 5 60 5 C 100 5 150 0 210 0", DisplayName = "hflex")]
    [DataRow(new object[] { 10, 1, 20, 2, 30, 40, 50, 3, 60, "hflex1" }, "C 10 1 30 3 60 3 C 100 3 150 6 210 0", DisplayName = "hflex1")]
    [DataRow(new object[] { 10, 1, 10, 1, 10, 1, 10, -1, 10, -1, 7, "flex1" }, "C 10 1 20 2 30 3 C 40 2 50 1 57 0", DisplayName = "flex1, horizontal")]
    [DataRow(new object[] { 1, 10, 1, 10, 1, 10, -1, 10, -1, 10, 7, "flex1" }, "C 1 10 2 20 3 30 C 2 40 1 50 0 57", DisplayName = "flex1, vertical")]
    public void Charstring_CurveOperators_DrawTheirCurves(object[] operation, string expected)
    {
        Assert.AreEqual("M 0 0 " + expected + " Z", CffTestFonts.Draw([0, 0, "rmoveto", .. operation, "endchar"]));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_FixedNumbers_GiveFractionalCoordinates()
    {
        Assert.AreEqual("M 0.5 -0.25 L 1.75 -0.25 Z", CffTestFonts.Draw(0.5, -0.25, "rmoveto", 1.25, "hlineto", "endchar"));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_WithoutMoveToOrEndchar_StartsAtOriginAndEnds()
    {
        Assert.AreEqual("M 0 0 L 10 0 Z", CffTestFonts.Draw(10, "hlineto"));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_ExcessOperands_BeyondTheLastGroupAreIgnored()
    {
        Assert.AreEqual("M 0 0 L 1 2 Z", CffTestFonts.Draw(0, 0, "rmoveto", 1, 2, 3, "rlineto", "endchar"));
    }

    // ---- Charstrings: widths and hints ----

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(new object[] { "endchar" }, 500f, DisplayName = "no width")]
    [DataRow(new object[] { 30, "endchar" }, 630f, DisplayName = "endchar")]
    [DataRow(new object[] { 70, 10, 20, "rmoveto", "endchar" }, 670f, DisplayName = "rmoveto")]
    [DataRow(new object[] { 10, 20, "rmoveto", "endchar" }, 500f, DisplayName = "rmoveto without width")]
    [DataRow(new object[] { -50, 10, "hmoveto", "endchar" }, 550f, DisplayName = "hmoveto")]
    [DataRow(new object[] { 1, 10, "vmoveto", "endchar" }, 601f, DisplayName = "vmoveto")]
    [DataRow(new object[] { 40, 0, 10, "hstem", "endchar" }, 640f, DisplayName = "hstem")]
    [DataRow(new object[] { 40, 0, 10, "vstem", "endchar" }, 640f, DisplayName = "vstem")]
    [DataRow(new object[] { 40, 0, 10, "hstemhm", "endchar" }, 640f, DisplayName = "hstemhm")]
    [DataRow(new object[] { 40, 0, 10, "vstemhm", "endchar" }, 640f, DisplayName = "vstemhm")]
    [DataRow(new object[] { 0, 10, "hstem", 40, 0, 10, "hintmask", new byte[] { 0xC0 }, "endchar" }, 500f, DisplayName = "width only on the first operator")]
    [DataRow(new object[] { 40, 0, 10, "hintmask", new byte[] { 0x80 }, "endchar" }, 640f, DisplayName = "hintmask")]
    [DataRow(new object[] { 40, 0, 10, "cntrmask", new byte[] { 0x80 }, "endchar" }, 640f, DisplayName = "cntrmask")]
    [DataRow(new object[] { 40, 0, 10, 65, 66, "endchar" }, 640f, DisplayName = "endchar with accent arguments")]
    [DataRow(new object[] { 2.5, "endchar" }, 602.5f, DisplayName = "fractional width")]
    public void Charstring_Width_ComesFromTheFirstStackClearingOperator(object[] tokens, float expected)
    {
        CffFontBuilder builder = SeacFont();
        builder.Glyphs[1] = Cs.Build(tokens);
        (CffTable table, _) = CffTestFonts.Parse(builder.Build());

        Assert.IsTrue(table.TryDrawGlyph(1, new RecordingPathSink(), out float width));

        Assert.AreEqual(expected, width);
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(8, 1)]
    [DataRow(9, 2)]
    [DataRow(16, 2)]
    [DataRow(17, 3)]
    public void Charstring_HintMask_SkipsOneBitPerStem(int stems, int maskBytes)
    {
        // Half the stems are declared by hstemhm, the rest implicitly as vstem operands of hintmask; then cntrmask with no operands.
        int horizontal = stems / 2;
        var tokens = new List<object>();
        for (int i = 0; i < horizontal; i++)
        {
            tokens.AddRange([10, 5]);
        }

        tokens.Add("hstemhm");
        for (int i = horizontal; i < stems; i++)
        {
            tokens.AddRange([10, 5]);
        }

        // 0xFF bytes would read as a five-byte number if the mask were one byte shorter, so a wrong length breaks the outline.
        tokens.AddRange(["hintmask", Enumerable.Repeat((byte)0xFF, maskBytes).ToArray(), "cntrmask", Enumerable.Repeat((byte)0xFF, maskBytes).ToArray()]);
        tokens.AddRange([0, 0, "rmoveto", 10, "hlineto", "endchar"]);

        Assert.AreEqual("M 0 0 L 10 0 Z", CffTestFonts.Draw([.. tokens]));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_StemsInASubroutine_CountForHintMasks()
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(-107, "callsubr", "hintmask", new byte[] { 0xFF, 0xFF }, 0, 0, "rmoveto", 10, "hlineto", "endchar"));
        builder.LocalSubrs.Add(Cs.Build(0, 1, 2, 1, 4, 1, 6, 1, 8, 1, "vstem", 10, 1, 12, 1, 14, 1, 16, 1, "hstem", "return"));
        (CffTable table, _) = CffTestFonts.Parse(builder.Build());
        var recorder = new RecordingPathSink();

        Assert.IsTrue(table.TryDrawGlyph(1, recorder, out _));

        Assert.AreEqual("M 0 0 L 10 0 Z", recorder.Text);
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_DotSection_IsIgnored()
    {
        Assert.AreEqual("M 0 0 L 10 0 Z", CffTestFonts.Draw(0, 0, "rmoveto", "dotsection", 10, "hlineto", "endchar"));
    }

    // ---- Charstrings: subroutines ----

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(1)]
    [DataRow(1239)]
    [DataRow(1240)]
    [DataRow(33899)]
    [DataRow(33900)]
    public void Charstring_Subroutines_UseTheBiasOfTheirCount(int count)
    {
        int bias = count < 1240 ? 107 : count < 33900 ? 1131 : 32768;
        Assert.AreEqual(bias, Type2Interpreter.Bias(count));

        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(0, 0, "rmoveto", count - 1 - bias, "callsubr", -bias, "callgsubr", "endchar"));
        byte[] empty = Cs.Build("return");
        builder.LocalSubrs.AddRange(Enumerable.Repeat(empty, count - 1));
        builder.LocalSubrs.Add(Cs.Build(10, "hlineto", "return"));
        builder.GlobalSubrs.Add(Cs.Build(20, "vlineto", "return"));
        builder.GlobalSubrs.AddRange(Enumerable.Repeat(empty, count - 1));
        (CffTable table, _) = CffTestFonts.Parse(builder.Build());
        var recorder = new RecordingPathSink();

        Assert.IsTrue(table.TryDrawGlyph(1, recorder, out _));

        Assert.AreEqual("M 0 0 L 10 0 L 10 20 Z", recorder.Text);
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_SubroutineWithoutReturn_ReturnsAtItsEnd_AndEndcharInASubroutineEndsTheGlyph()
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(0, 0, "rmoveto", -107, "callsubr", -106, "callsubr", 99, "hlineto", "endchar"));
        builder.LocalSubrs.Add(Cs.Build(10, "hlineto"));
        builder.LocalSubrs.Add(Cs.Build(20, "vlineto", "endchar"));
        (CffTable table, _) = CffTestFonts.Parse(builder.Build());
        var recorder = new RecordingPathSink();

        Assert.IsTrue(table.TryDrawGlyph(1, recorder, out _));

        Assert.AreEqual("M 0 0 L 10 0 L 10 20 Z", recorder.Text);
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(10, (int)CharstringError.None)]
    [DataRow(11, (int)CharstringError.SubroutineDepth)]
    public void Charstring_SubroutineNesting_IsLimitedTo10(int chain, int expected)
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(0, 0, "rmoveto", -107, "callsubr", "endchar"));
        for (int i = 0; i < chain - 1; i++)
        {
            builder.LocalSubrs.Add(Cs.Build(i + 1 - 107, "callsubr", "return"));
        }

        builder.LocalSubrs.Add(Cs.Build(10, "hlineto", "return"));

        Assert.AreEqual((CharstringError)expected, CffTestFonts.Error(builder));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_RunawayRecursion_StopsAtTheDepthLimit()
    {
        CffFontBuilder local = CffTestFonts.WithGlyph(Cs.Build(-107, "callsubr", "endchar"));
        local.LocalSubrs.Add(Cs.Build(-107, "callsubr", "return"));
        CffFontBuilder global = CffTestFonts.WithGlyph(Cs.Build(-107, "callgsubr", "endchar"));
        global.GlobalSubrs.Add(Cs.Build(-107, "callgsubr", "return"));
        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(local.Build());
        var recorder = new RecordingPathSink();

        Assert.AreEqual(CharstringError.SubroutineDepth, CffTestFonts.Error(local));
        Assert.AreEqual(CharstringError.SubroutineDepth, CffTestFonts.Error(global));
        Assert.IsFalse(table.TryDrawGlyph(1, recorder, out float width));
        Assert.AreEqual(0, recorder.Commands.Count);
        Assert.AreEqual(0f, width);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(-108, DisplayName = "below the INDEX")]
    [DataRow(-106, DisplayName = "above the INDEX")]
    public void Charstring_SubroutineNumberOutsideIndex_IsAnError(int number)
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(number, "callsubr", "endchar"));
        builder.LocalSubrs.Add(Cs.Build("return"));

        Assert.AreEqual(CharstringError.SubroutineIndex, CffTestFonts.Error(builder));
        Assert.AreEqual(CharstringError.SubroutineIndex, CffTestFonts.Error(CffTestFonts.WithGlyph(Cs.Build(-107, "callgsubr", "endchar"))));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [Requirement("FR-LYT-430")]
    public void Charstring_OperationLimit_MakesTheFaceUnusable()
    {
        // Ten nested subroutines that each call the next four times: 4^9 leaf calls are far more than 65,536 operations.
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(0, 0, "rmoveto", -107, "callsubr", "endchar"));
        for (int i = 0; i < 9; i++)
        {
            int next = i + 1 - 107;
            builder.LocalSubrs.Add(Cs.Build(next, "callsubr", next, "callsubr", next, "callsubr", next, "callsubr", "return"));
        }

        builder.LocalSubrs.Add(Cs.Build(1, "hlineto", "return"));
        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());

        Assert.AreEqual(CharstringError.OperationLimit, table.Interpret(1, new CharstringPath(), out _));
        Assert.ThrowsExactly<CorruptDocumentException>(() => table.TryDrawGlyph(1, new RecordingPathSink(), out _));
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count);
    }

    // ---- Charstrings: stack and errors ----

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_FortyEightOperands_FitTheStack_FortyNineOverflow()
    {
        object[] ones = [.. Enumerable.Repeat<object>(1, 48)];
        string fits = CffTestFonts.Draw([0, 0, "rmoveto", .. ones, "rlineto", "endchar"]);

        Assert.AreEqual(26, fits.Split(' ').Count(static part => part is "L" or "M" or "Z"));
        Assert.AreEqual(CharstringError.StackOverflow, CffTestFonts.Error(CffTestFonts.WithGlyph(Cs.Build([.. Enumerable.Repeat<object>(1, 49), "rlineto"]))));
        Assert.AreEqual(CharstringError.StackOverflow, CffTestFonts.Error(CffTestFonts.WithGlyph(Cs.Build([.. ones, "dup"]))));
        Assert.AreEqual(CharstringError.StackOverflow, CffTestFonts.Error(CffTestFonts.WithGlyph(Cs.Build([.. ones, "random"]))));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow("1 rlineto")]
    [DataRow("hlineto")]
    [DataRow("1 2 3 4 5 rrcurveto")]
    [DataRow("1 2 3 hhcurveto")]
    [DataRow("1 2 3 vvcurveto")]
    [DataRow("1 2 3 hvcurveto")]
    [DataRow("1 2 3 4 5 6 7 rcurveline")]
    [DataRow("1 2 3 4 5 6 7 rlinecurve")]
    [DataRow("1 2 3 4 5 6 hflex")]
    [DataRow("1 2 3 4 5 6 7 8 9 10 11 12 flex")]
    [DataRow("1 2 3 4 5 6 7 8 hflex1")]
    [DataRow("1 2 3 4 5 6 7 8 9 10 flex1")]
    [DataRow("1 rmoveto")]
    [DataRow("hmoveto")]
    [DataRow("callsubr")]
    [DataRow("callgsubr")]
    [DataRow("1 add")]
    [DataRow("abs")]
    [DataRow("not")]
    [DataRow("1 div")]
    [DataRow("neg")]
    [DataRow("drop")]
    [DataRow("1 put")]
    [DataRow("get")]
    [DataRow("1 2 3 ifelse")]
    [DataRow("sqrt")]
    [DataRow("dup")]
    [DataRow("1 exch")]
    [DataRow("1 index")]
    [DataRow("1 roll")]
    public void Charstring_TooFewOperands_IsAnUnderflow(string program)
    {
        Assert.AreEqual(CharstringError.StackUnderflow, CffTestFonts.Error(CffTestFonts.WithGlyph(Cs.Build([.. Cs.Parse(program), "endchar"]))));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(new byte[] { 2 }, (int)CharstringError.ReservedOperator, DisplayName = "operator 2")]
    [DataRow(new byte[] { 9 }, (int)CharstringError.ReservedOperator, DisplayName = "operator 9")]
    [DataRow(new byte[] { 15 }, (int)CharstringError.ReservedOperator, DisplayName = "vsindex is CFF2 only")]
    [DataRow(new byte[] { 16 }, (int)CharstringError.ReservedOperator, DisplayName = "blend is CFF2 only")]
    [DataRow(new byte[] { 12, 1 }, (int)CharstringError.ReservedOperator, DisplayName = "escape 1")]
    [DataRow(new byte[] { 12, 38 }, (int)CharstringError.ReservedOperator, DisplayName = "escape 38")]
    [DataRow(new byte[] { 11 }, (int)CharstringError.ReservedOperator, DisplayName = "return outside a subroutine")]
    [DataRow(new byte[] { 28, 0 }, (int)CharstringError.Truncated, DisplayName = "int16 cut off")]
    [DataRow(new byte[] { 247 }, (int)CharstringError.Truncated, DisplayName = "two-byte number cut off")]
    [DataRow(new byte[] { 255, 0, 0 }, (int)CharstringError.Truncated, DisplayName = "fixed cut off")]
    [DataRow(new byte[] { 12 }, (int)CharstringError.Truncated, DisplayName = "escape cut off")]
    [DataRow(new byte[] { 139, 139, 1, 19 }, (int)CharstringError.Truncated, DisplayName = "hint mask cut off")]
    public void Charstring_MalformedBytes_AreErrors(byte[] charstring, int expected)
    {
        Assert.AreEqual((CharstringError)expected, CffTestFonts.Error(CffTestFonts.WithGlyph(charstring)));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void TryDrawGlyph_DamagedOrMissingGlyph_SendsNothing()
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(0, 0, "rmoveto", 10, "hlineto", 1, "rlineto", "endchar"));
        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());
        var recorder = new RecordingPathSink();

        Assert.IsFalse(table.TryDrawGlyph(1, recorder, out _));
        Assert.IsFalse(table.TryDrawGlyph(2, recorder, out _));
        Assert.IsFalse(table.TryDrawGlyph(-1, recorder, out _));

        Assert.AreEqual(0, recorder.Commands.Count);
        Assert.AreEqual(1, TableBytes.Faults(sink));
        Diagnostic fault = SfntTestFonts.Of(sink, "PS1202")[0];
        Assert.Contains("glyph 1", Convert.ToString(fault.Arguments.Single(static pair => pair.Key == "fault").Value, CultureInfo.InvariantCulture)!);
        Assert.AreEqual(1000L + builder.Build().AsSpan().IndexOf(table.GetCharstring(1).Span), fault.Location?.ByteOffset);
        Assert.IsTrue(table.TryDrawGlyph(0, recorder, out _));
    }

    // ---- Charstrings: arithmetic, storage and conditionals ----

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(new object[] { 3, 4, "add" }, 7.0)]
    [DataRow(new object[] { 3, 4, "sub" }, -1.0)]
    [DataRow(new object[] { 3, 4, "mul" }, 12.0)]
    [DataRow(new object[] { 1.5, -2, "mul" }, -3.0)]
    [DataRow(new object[] { 7, 2, "div" }, 3.5)]
    [DataRow(new object[] { -7, 2, "div" }, -3.5)]
    [DataRow(new object[] { 5, "neg" }, -5.0)]
    [DataRow(new object[] { -5, "abs" }, 5.0)]
    [DataRow(new object[] { 16, "sqrt" }, 4.0)]
    [DataRow(new object[] { 2.25, "sqrt" }, 1.5)]
    [DataRow(new object[] { 2, 3, "and" }, 1.0)]
    [DataRow(new object[] { 1, 0, "and" }, 0.0)]
    [DataRow(new object[] { 0, 0, "or" }, 0.0)]
    [DataRow(new object[] { 0, 5, "or" }, 1.0)]
    [DataRow(new object[] { 0, "not" }, 1.0)]
    [DataRow(new object[] { 3, "not" }, 0.0)]
    [DataRow(new object[] { 3, 3, "eq" }, 1.0)]
    [DataRow(new object[] { 3, 4, "eq" }, 0.0)]
    [DataRow(new object[] { 10, 20, 1, 2, "ifelse" }, 10.0)]
    [DataRow(new object[] { 10, 20, 2, 2, "ifelse" }, 10.0)]
    [DataRow(new object[] { 10, 20, 3, 2, "ifelse" }, 20.0)]
    [DataRow(new object[] { 9, 8, "drop" }, 9.0)]
    [DataRow(new object[] { 6, "dup", "add" }, 12.0)]
    [DataRow(new object[] { 1, 2, "exch", "sub" }, 1.0)]
    [DataRow(new object[] { 5, 0, "put", 7, 1, "put", 0, "get", 1, "get", "sub" }, -2.0)]
    [DataRow(new object[] { 31, "get" }, 0.0)]
    [DataRow(new object[] { 1000, 1000, "mul", 1000, "mul" }, 32767.99998474121)]
    [DataRow(new object[] { -1000, 1000, "mul", 1000, "mul" }, -32768.0)]
    public void Charstring_Arithmetic_ComputesInFixedPoint(object[] expression, double expected)
    {
        string path = CffTestFonts.Draw([0, 0, "rmoveto", .. expression, 0, "rlineto", "endchar"]);

        Assert.AreEqual("M 0 0 L " + ((float)expected).ToString("R", CultureInfo.InvariantCulture) + " 0 Z", path);
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_StackOperators_IndexAndRoll()
    {
        Assert.AreEqual("M 0 0 L 10 20 L 40 30 Z", CffTestFonts.Draw(0, 0, "rmoveto", 10, 20, 30, 2, "index", "rlineto", "endchar"));
        Assert.AreEqual("M 0 0 L 10 20 L 40 50 Z", CffTestFonts.Draw(0, 0, "rmoveto", 10, 20, 30, -1, "index", "rlineto", "endchar"));
        Assert.AreEqual("M 0 0 L 3 1 L 5 1 Z", CffTestFonts.Draw(0, 0, "rmoveto", 1, 2, 3, 3, 1, "roll", 0, "rlineto", "endchar"));
        Assert.AreEqual("M 0 0 L 2 3 L 3 3 Z", CffTestFonts.Draw(0, 0, "rmoveto", 1, 2, 3, 3, -1, "roll", 0, "rlineto", "endchar"));
        Assert.AreEqual("M 0 0 L 1 2 L 4 6 Z", CffTestFonts.Draw(0, 0, "rmoveto", 1, 2, 3, 3, 3, "roll", 4, "rlineto", "endchar"));
        Assert.AreEqual("M 0 0 L 1 2 Z", CffTestFonts.Draw(0, 0, "rmoveto", 1, 2, 0, 5, "roll", "rlineto", "endchar"));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_Random_IsInTheUnitIntervalAndDeterministic()
    {
        string first = CffTestFonts.Draw(0, 0, "rmoveto", "random", 0, "rlineto", "random", 0, "rlineto", "endchar");
        string second = CffTestFonts.Draw(0, 0, "rmoveto", "random", 0, "rlineto", "random", 0, "rlineto", "endchar");

        Assert.AreEqual(first, second);
        string[] parts = first.Split(' ');
        float x1 = float.Parse(parts[4], CultureInfo.InvariantCulture);
        float x2 = float.Parse(parts[7], CultureInfo.InvariantCulture) - x1;
        Assert.IsTrue(x1 is > 0 and <= 1, first);
        Assert.IsTrue(x2 is > 0 and <= 1, first);
        Assert.AreNotEqual(x1, x2);
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(new object[] { 1, 0, "div" }, DisplayName = "division by zero")]
    [DataRow(new object[] { -1, "sqrt" }, DisplayName = "square root of a negative number")]
    [DataRow(new object[] { 1, 32, "put" }, DisplayName = "put past the transient array")]
    [DataRow(new object[] { 1, -1, "put" }, DisplayName = "put before the transient array")]
    [DataRow(new object[] { 32, "get" }, DisplayName = "get past the transient array")]
    [DataRow(new object[] { 1, 2, 2, "index" }, DisplayName = "index past the stack")]
    [DataRow(new object[] { 1, 2, 3, 1, "roll" }, DisplayName = "roll of more elements than the stack")]
    [DataRow(new object[] { 1, -1, 1, "roll" }, DisplayName = "roll of a negative count")]
    public void Charstring_OperandOutOfRange_IsAnError(object[] tokens)
    {
        Assert.AreEqual(CharstringError.InvalidOperand, CffTestFonts.Error(CffTestFonts.WithGlyph(Cs.Build([.. tokens, "endchar"]))));
    }

    // ---- Accented characters ----

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_EndcharWithFourArguments_ComposesBaseAndAccent()
    {
        CffFontBuilder builder = SeacFont();
        builder.Glyphs[1] = Cs.Build(50, 100, 20, 65, 193, "endchar");
        (CffTable table, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(builder.Build());
        var recorder = new RecordingPathSink();

        Assert.IsTrue(table.TryDrawGlyph(1, recorder, out float width));

        Assert.AreEqual("M 0 0 L 10 0 Z M 100 20 L 100 25 Z", recorder.Text);
        Assert.AreEqual(650f, width);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    [DataRow(0, 193, DisplayName = "base code not in the Standard encoding")]
    [DataRow(65, 194, DisplayName = "accent not in the font")]
    [DataRow(65, 256, DisplayName = "code above 255")]
    public void Charstring_AccentedCharacterWithUnknownComponent_IsAnError(int baseCode, int accentCode)
    {
        CffFontBuilder builder = SeacFont();
        builder.Glyphs[1] = Cs.Build(0, 0, baseCode, accentCode, "endchar");

        Assert.AreEqual(CharstringError.InvalidSeac, CffTestFonts.Error(builder));
    }

    [TestMethod]
    [Requirement("FR-LYT-014")]
    public void Charstring_NestedAccentedCharacter_IsAnError()
    {
        CffFontBuilder builder = SeacFont();
        builder.Glyphs[1] = Cs.Build(0, 0, 65, 193, "endchar");
        builder.Glyphs[34] = Cs.Build(0, 0, 66, 193, "endchar");

        Assert.AreEqual(CharstringError.InvalidSeac, CffTestFonts.Error(builder));
    }

    // ---- Helpers ----

    /// <summary>Three glyphs with the custom strings "alpha" (SID 391) and "beta" (SID 392).</summary>
    private static CffFontBuilder ThreeGlyphs()
    {
        var builder = new CffFontBuilder();
        builder.Strings.AddRange(["alpha", "beta"]);
        builder.Glyphs.AddRange([Cs.Build("endchar"), Cs.Build("endchar"), Cs.Build("endchar")]);
        return builder;
    }

    /// <summary>A name-keyed font with the ISOAdobe charset, so that glyph IDs are SIDs: glyph 34 is "A", glyph 124 "grave".</summary>
    private static CffFontBuilder SeacFont()
    {
        var builder = new CffFontBuilder { CharsetId = 0 };
        for (int gid = 0; gid < 125; gid++)
        {
            builder.Glyphs.Add(Cs.Build("endchar"));
        }

        builder.Glyphs[34] = Cs.Build(0, 0, "rmoveto", 10, "hlineto", "endchar");
        builder.Glyphs[124] = Cs.Build(0, 0, "rmoveto", 5, "vlineto", "endchar");
        return builder;
    }

    /// <summary>A CID-keyed font: glyphs 1 and 2 (CIDs 100 and 101) call local subroutine 0 of their Font DICT; Font DICT 0 draws a horizontal line and has width 100, Font DICT 1 a vertical line and width 300.</summary>
    private static CffFontBuilder CidFont(byte[] fdSelect)
    {
        var builder = new CffFontBuilder
        {
            FontDicts =
            [
                new CffTestFontDict(100, 200, [Cs.Build(10, "hlineto", "return")]),
                new CffTestFontDict(300, 400, [Cs.Build(20, "vlineto", "return")]),
            ],
            FdSelect = fdSelect,
            Charset = [2, 0, 100, 0, 1],
        };
        builder.Strings.AddRange(["Adobe", "Identity"]);
        byte[] glyph = Cs.Build(0, 0, "rmoveto", -107, "callsubr", "endchar");
        builder.Glyphs.AddRange([Cs.Build("endchar"), glyph, glyph]);
        return builder;
    }
}
