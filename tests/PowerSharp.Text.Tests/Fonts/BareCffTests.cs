// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// <see cref="FontFace.LoadCff"/> (T12.28.01, FR-LYT-030, FR-LYT-032): bare CFF font programs as a PDF embeds them, name-keyed
/// (<c>Type1C</c>) and CID-keyed (<c>CIDFontType0C</c>). Programs are built byte by byte with expected values computed from the build
/// inputs, or are the <c>CFF </c> table of an openly licensed OpenType font of the bundled test font set, which is compared with the
/// face of the whole font.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BareCffTests
{
    // SIDs of the standard strings "A", "H" and "x": a printable ASCII character has the SID of its code minus 31 (Adobe Technical Note #5176, Appendix A).
    private const int SidA = 34;
    private const int SidH = 41;
    private const int SidX = 89;

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void NameKeyed_OutlinesAndAdvances_ComeFromTheCharstrings()
    {
        (FontFace face, CollectingDiagnosticsSink sink) = Load(NameKeyedFont().Build(), "type1c.cff");

        Assert.AreEqual(FontOutlineFormat.Cff, face.OutlineFormat);
        Assert.AreEqual(4, face.GlyphCount);
        Assert.AreEqual(1000, face.UnitsPerEm);
        Assert.AreEqual("type1c.cff", face.Id.Source);

        // "A": a width operand of 100 over nominalWidthX 600; the box is 300 by 700 from (50, 0).
        GlyphMetrics a = face.GetGlyphMetrics(1);
        Assert.AreEqual(700, a.Advance);
        Assert.AreEqual(50, a.SideBearing);
        Assert.AreEqual(RectangleF.FromEdges(50, 0, 350, 700), a.Bounds);
        GlyphOutline outline = face.GetOutline(1);
        Assert.AreEqual(1, outline.Path.SubpathCount);
        Assert.AreEqual(RectangleF.FromEdges(50, 0, 350, 700), outline.Bounds);

        // "x": no width operand, so defaultWidthX 500.
        Assert.AreEqual(500, face.GetGlyphMetrics(2).Advance);
        Assert.AreEqual(RectangleF.FromEdges(20, 0, 480, 500), face.GetOutline(2).Bounds);

        // "H": 200 over 600.
        Assert.AreEqual(800, face.GetGlyphMetrics(3).Advance);
        Assert.AreEqual(500, face.GetGlyphMetrics(0).Advance, ".notdef takes defaultWidthX");
        Assert.IsTrue(face.GetOutline(0).IsEmpty);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    [DataRow("0.001", 1000, DisplayName = "0.001")]
    [DataRow("0.0005", 2000, DisplayName = "0.0005")]
    [DataRow("0.00048828125", 2048, DisplayName = "0.00048828125")]
    [DataRow("0.01", 100, DisplayName = "0.01")]
    public void FontMatrix_GivesTheUnitsPerEm(string scale, int unitsPerEm)
    {
        CffFontBuilder builder = NameKeyedFont();
        builder.ExtraTopDict = [.. builder.ExtraTopDict, .. Matrix(scale), 12, 7];

        (FontFace face, CollectingDiagnosticsSink sink) = Load(builder.Build());

        Assert.AreEqual(unitsPerEm, face.UnitsPerEm);
        Assert.AreEqual(unitsPerEm, face.Metrics.UnitsPerEm);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void FontMatrix_ThatIsNotAPlainScale_IsReportedAndTheHorizontalScaleIsUsed()
    {
        CffFontBuilder builder = NameKeyedFont();
        builder.ExtraTopDict =
        [
            .. builder.ExtraTopDict,
            .. Real("0.002"), 139, .. Real("0.0006"), .. Real("0.002"), 139, 139, 12, 7,
        ];

        (FontFace face, CollectingDiagnosticsSink sink) = Load(builder.Build());

        Assert.AreEqual(500, face.UnitsPerEm);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
        StringAssert.Contains(Describe(sink), "FontMatrix");
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void FontBBox_GivesAscentAndDescent()
    {
        (FontFace face, CollectingDiagnosticsSink sink) = Load(NameKeyedFont().Build());

        FontMetrics metrics = face.Metrics;
        Assert.AreEqual(950, metrics.Ascender);
        Assert.AreEqual(-250, metrics.Descender);
        Assert.AreEqual(0, metrics.LineGap);
        Assert.AreEqual(950, metrics.TypoAscender);
        Assert.AreEqual(-250, metrics.TypoDescender);
        Assert.AreEqual(950, metrics.WinAscent);
        Assert.AreEqual(250, metrics.WinDescent);
        Assert.IsTrue(metrics.UseTypoMetrics);
        Assert.AreEqual(500, metrics.XHeight, "the top of the glyph x");
        Assert.AreEqual(700, metrics.CapHeight, "the top of the glyph H");
        Assert.AreEqual(250, metrics.StrikeoutPosition);
        Assert.AreEqual(-100, metrics.UnderlinePosition, "Top DICT default");
        Assert.AreEqual(50, metrics.UnderlineThickness, "Top DICT default");
        Assert.AreEqual(50, metrics.StrikeoutSize);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void FontBBox_Missing_IsReportedOnceAndTheEmFractionsAreUsed()
    {
        CffFontBuilder builder = NameKeyedFont();
        builder.ExtraTopDict = [];

        (FontFace face, CollectingDiagnosticsSink sink) = Load(builder.Build());

        Assert.AreEqual(800, face.Metrics.Ascender);
        Assert.AreEqual(-200, face.Metrics.Descender);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
        StringAssert.Contains(Describe(sink), "FontBBox");
        _ = face.GetOutline(1);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), "using the face adds no report: " + Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-032")]
    public void NameKeyed_GlyphsAreFoundByNameCodeAndCid()
    {
        (FontFace face, _) = Load(NameKeyedFont().Build());

        Assert.IsTrue(face.TryGetGlyphByName("A", out ushort a));
        Assert.AreEqual(1, a);
        Assert.IsTrue(face.TryGetGlyphByName("H", out ushort h));
        Assert.AreEqual(3, h);
        Assert.IsFalse(face.TryGetGlyphByName("B", out ushort missing));
        Assert.AreEqual(0, missing);

        // The encoding of the font maps 65 to glyph 1, 120 to glyph 2 and 72 to glyph 3.
        Assert.IsTrue(face.TryGetGlyphByCode(65, out ushort byCode));
        Assert.AreEqual(1, byCode);
        Assert.IsTrue(face.TryGetGlyphByCode(120, out ushort x));
        Assert.AreEqual(2, x);
        Assert.IsFalse(face.TryGetGlyphByCode(66, out ushort none));
        Assert.AreEqual(0, none);

        // A name-keyed font has no CIDs: the identity mapping, inside the glyph count.
        Assert.IsTrue(face.TryGetGlyphByCid(2, out ushort byCid));
        Assert.AreEqual(2, byCid);
        Assert.IsFalse(face.TryGetGlyphByCid(4, out _));
        Assert.IsFalse(face.TryGetGlyph('A', out _), "a bare program has no cmap");
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    [Requirement("FR-LYT-032")]
    public void CidKeyed_GlyphsAreFoundByCid_AndAdvancesFollowTheFontDicts()
    {
        (FontFace face, CollectingDiagnosticsSink sink) = Load(CidFont(null, null).Build());

        Assert.AreEqual(3, face.GlyphCount);
        Assert.AreEqual(1000, face.UnitsPerEm);

        // The charset maps CIDs 100 and 101 to glyphs 1 and 2.
        Assert.IsTrue(face.TryGetGlyphByCid(100, out ushort first));
        Assert.AreEqual(1, first);
        Assert.IsTrue(face.TryGetGlyphByCid(101, out ushort second));
        Assert.AreEqual(2, second);
        Assert.IsFalse(face.TryGetGlyphByCid(1, out _));
        Assert.IsFalse(face.TryGetGlyphByCid(102, out _));
        Assert.IsFalse(face.TryGetGlyphByName("A", out _), "a CID-keyed font has no glyph names");
        Assert.IsFalse(face.TryGetGlyphByCode(65, out _));

        // Font DICT 0: nominalWidthX 600 plus the operand 100; Font DICT 1: no operand, so defaultWidthX 1000.
        Assert.AreEqual(700, face.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(RectangleF.FromEdges(10, 0, 210, 700), face.GetOutline(1).Bounds);
        Assert.AreEqual(1000, face.GetGlyphMetrics(2).Advance);
        Assert.AreEqual(RectangleF.FromEdges(30, 0, 430, 600), face.GetOutline(2).Bounds);
        Assert.AreEqual(500, face.GetGlyphMetrics(0).Advance, ".notdef is in Font DICT 0 with defaultWidthX 500");
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void CidKeyed_FontDictMatrixesConcatenateWithTheTopDictMatrix()
    {
        // 0.01 of the Top DICT times 0.1 of the Font DICTs is 0.001.
        byte[] fontDictMatrix = [.. Matrix("0.1")];
        (FontFace both, CollectingDiagnosticsSink bothSink) = Load(CidFont(Matrix("0.01"), fontDictMatrix).Build());
        Assert.AreEqual(1000, both.UnitsPerEm);
        Assert.AreEqual(0, bothSink.Diagnostics.Count, Describe(bothSink));

        // Without a Top DICT matrix the Font DICT matrix alone applies.
        (FontFace alone, CollectingDiagnosticsSink aloneSink) = Load(CidFont(null, Matrix("0.01")).Build());
        Assert.AreEqual(100, alone.UnitsPerEm);
        Assert.AreEqual(0, aloneSink.Diagnostics.Count, Describe(aloneSink));

        // 0.5 is 2 units per em, below the minimum of 16: reported, 16 used.
        (FontFace tiny, CollectingDiagnosticsSink tinySink) = Load(CidFont(null, Matrix("0.5")).Build());
        Assert.AreEqual(16, tiny.UnitsPerEm);
        Assert.HasCount(1, SfntTestFonts.Of(tinySink, "PS1202"), Describe(tinySink));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void CidKeyed_FontDictsWithDifferentScales_AreReportedAndTheFirstIsUsed()
    {
        CffFontBuilder builder = CidFont(null, null);
        builder.FontDicts = [builder.FontDicts![0] with { FontMatrixOperands = Matrix("0.001") }, builder.FontDicts[1] with { FontMatrixOperands = Matrix("0.002") }];

        (FontFace face, CollectingDiagnosticsSink sink) = Load(builder.Build());

        Assert.AreEqual(1000, face.UnitsPerEm);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void Names_StyleAndWeight_ComeFromTheTopDictAndTheFontName()
    {
        CffFontBuilder builder = NameKeyedFont();
        builder.FontName = "ABCDEF+TestFont-Bold";
        builder.Strings.AddRange(["Test Family", "Bold"]);
        builder.ExtraTopDict = [.. builder.ExtraTopDict, .. CffFontBuilder.Int(391), 3, .. CffFontBuilder.Int(392), 4, .. CffFontBuilder.Int(-12), 12, 2];

        (FontFace face, CollectingDiagnosticsSink sink) = Load(builder.Build());

        Assert.AreEqual("Test Family", face.FamilyName);
        Assert.AreEqual("ABCDEF+TestFont-Bold", face.PostScriptName);
        Assert.AreEqual(700, face.Weight);
        Assert.IsTrue(face.IsBold);
        Assert.IsTrue(face.IsItalic);
        Assert.AreEqual(FontFaceStyle.Italic, face.Slope);
        Assert.AreEqual("Bold Italic", face.SubfamilyName);
        Assert.AreEqual(-12, face.Metrics.ItalicAngle.Degrees);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    [DataRow("ABCDEF+Helvetica-Light", "Helvetica", 300, false, DisplayName = "tag stripped, light")]
    [DataRow("Palatino-BoldItalic", "Palatino", 700, true, DisplayName = "bold italic from the font name")]
    [DataRow("QRSTUV+Plain", "Plain", 400, false, DisplayName = "no style")]
    [DataRow("abcdef+Lower-Regular", "abcdef+Lower", 400, false, DisplayName = "lower-case letters are no subset tag")]
    public void FamilyAndWeight_WithoutTopDictStrings_ComeFromTheFontName(string fontName, string family, int weight, bool italic)
    {
        CffFontBuilder builder = NameKeyedFont();
        builder.FontName = fontName;

        (FontFace face, CollectingDiagnosticsSink sink) = Load(builder.Build());

        Assert.AreEqual(family, face.FamilyName);
        Assert.AreEqual(fontName, face.PostScriptName);
        Assert.AreEqual(weight, face.Weight);
        Assert.AreEqual(italic, face.IsItalic);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void FaultsOfTheProgram_AreReportedOnceWhenTheFaceIsMade()
    {
        CffFontBuilder builder = NameKeyedFont();
        builder.Charset = [3, 0, 1];

        (FontFace face, CollectingDiagnosticsSink sink) = Load(builder.Build());

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
        StringAssert.Contains(Describe(sink), "charset");
        for (int glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            _ = face.GetOutline((ushort)glyph);
            _ = face.GetGlyphMetrics((ushort)glyph);
        }

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    [DataRow(new byte[0], DisplayName = "empty")]
    [DataRow(new byte[] { 1, 0, 4 }, DisplayName = "cut off header")]
    [DataRow(new byte[] { 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x10 }, DisplayName = "an sfnt header is no CFF program")]
    public void UnusableData_ReportsPs1201AndThrows(byte[] data)
    {
        var sink = new CollectingDiagnosticsSink();

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => FontFace.LoadCff(data, new FontLoadOptions { Diagnostics = sink, SourceName = "bad.cff" }));

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"), Describe(sink));
        Assert.AreEqual("PS1201", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void UnusableData_WithoutCharStringsOrOfType1_ReportsPs1201AndThrows()
    {
        CffFontBuilder noCharStrings = NameKeyedFont();
        noCharStrings.OmitCharStrings = true;
        CffFontBuilder cff2 = NameKeyedFont();
        cff2.Major = 2;
        CffFontBuilder type1 = NameKeyedFont();
        type1.ExtraTopDict = [.. type1.ExtraTopDict, 140, 12, 6];

        foreach (byte[] data in new[] { noCharStrings.Build(), cff2.Build(), type1.Build() })
        {
            var sink = new CollectingDiagnosticsSink();
            _ = Assert.Throws<CorruptDocumentException>(() => FontFace.LoadCff(data, new FontLoadOptions { Diagnostics = sink }));
            Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"), Describe(sink));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    public void TheFontProgram_IsDeterministicAndAnOpenTypeFontOfItsOwn()
    {
        byte[] cff = NameKeyedFont().Build();
        var first = FontFace.LoadCff(cff);
        var second = FontFace.LoadCff(cff);

        byte[] program = first.GetFontProgram().ToArray();
        CollectionAssert.AreEqual(program, second.GetFontProgram().ToArray());
        Assert.AreEqual(0x4F54544Fu, BinaryPrimitives.ReadUInt32BigEndian(program), "OTTO");
        CollectionAssert.AreEqual(cff, first.GetTable(OpenTypeTag.Create("CFF ")).ToArray(), "the CFF table is the program itself");

        IReadOnlyList<FontFace> reloaded = FontFace.Load(program);
        Assert.HasCount(1, reloaded);
        Assert.AreEqual(first.GlyphCount, reloaded[0].GlyphCount);
        for (int glyph = 0; glyph < first.GlyphCount; glyph++)
        {
            Assert.AreEqual(first.GetOutline((ushort)glyph).Path, reloaded[0].GetOutline((ushort)glyph).Path);
            Assert.AreEqual(first.GetGlyphMetrics((ushort)glyph).Advance, reloaded[0].GetGlyphMetrics((ushort)glyph).Advance);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-030")]
    [Requirement("FR-LYT-032")]
    public void NotoSansCjk_CidKeyedProgram_MatchesTheFaceOfTheWholeFont()
    {
        TestFontFile font = TestFontFiles.Get("Noto Sans CJK SC");
        byte[] otf = font.ReadAllBytes();
        byte[] cff = ReadTable(otf, "CFF ");
        FontFace whole = FontFace.Load(otf)[0];
        var sink = new CollectingDiagnosticsSink();

        var face = FontFace.LoadCff(cff, new FontLoadOptions { Diagnostics = sink, SourceName = "NotoSansCJKsc.cff" });

        Assert.AreEqual(FontOutlineFormat.Cff, face.OutlineFormat);
        Assert.AreEqual(whole.GlyphCount, face.GlyphCount);
        Assert.AreEqual(whole.UnitsPerEm, face.UnitsPerEm, "FontMatrix gives the units of head");
        Assert.IsTrue(face.PostScriptName?.StartsWith("NotoSansCJK", StringComparison.Ordinal) ?? false);

        // The independent expectation: the Top DICT box, read by the table reader of the CFF tests.
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var table = CffTable.Parse(cff, new TableDiagnostics(reporter, null, 0, SfntTag.Cff, 0));
        Assert.AreEqual((int)Math.Ceiling(table.FontBBox[3]), face.Metrics.Ascender);
        Assert.AreEqual((int)Math.Floor(table.FontBBox[1]), face.Metrics.Descender);

        foreach (int codePoint in new[] { 0x4E00, 0x53E3, 0x65E5, 0x4E2D, 'A', 0x3042 })
        {
            Assert.IsTrue(whole.TryGetGlyph(codePoint, out ushort glyph), "U+" + codePoint.ToString("X4", CultureInfo.InvariantCulture));
            Assert.AreEqual(whole.GetOutline(glyph).Path, face.GetOutline(glyph).Path, "outline of glyph " + glyph.ToString(CultureInfo.InvariantCulture));
            Assert.IsFalse(face.GetOutline(glyph).IsEmpty);
            Assert.AreEqual(whole.GetGlyphMetrics(glyph).Advance, face.GetGlyphMetrics(glyph).Advance, "advance of glyph " + glyph.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(whole.GetGlyphMetrics(glyph).Bounds, face.GetGlyphMetrics(glyph).Bounds);

            int cid = table.Charset.GetId(glyph);
            Assert.IsTrue(face.TryGetGlyphByCid(cid, out ushort byCid));
            Assert.AreEqual(glyph, byCid, "CID " + cid.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    // ---- Helpers ----

    /// <summary>
    /// A name-keyed font with the glyphs .notdef, "A", "x" and "H" (standard-string SIDs 34, 89 and 41) and the encoding 65, 120, 72.
    /// "A" is 300 by 700 from (50, 0) with width 600 + 100, "x" is 460 by 500 from (20, 0) with the default width 500, "H" is 600 by
    /// 700 from (10, 0) with width 600 + 200. FontBBox is -50 -250 900 950.
    /// </summary>
    private static CffFontBuilder NameKeyedFont()
    {
        var builder = new CffFontBuilder
        {
            DefaultWidth = 500,
            NominalWidth = 600,
            Charset = [0, 0, SidA, 0, SidX, 0, SidH],
            Encoding = [0, 3, 65, 120, 72],
            ExtraTopDict = [.. CffFontBuilder.Int(-50), .. CffFontBuilder.Int(-250), .. CffFontBuilder.Int(900), .. CffFontBuilder.Int(950), 5],
        };
        builder.Glyphs.AddRange(
        [
            Cs.Build("endchar"),
            Cs.Build(100, 50, 0, "rmoveto", 300, 700, -300, "hlineto", "endchar"),
            Cs.Build(20, 0, "rmoveto", 460, 500, -460, "hlineto", "endchar"),
            Cs.Build(200, 10, 0, "rmoveto", 600, 700, -600, "hlineto", "endchar"),
        ]);
        return builder;
    }

    /// <summary>
    /// A CID-keyed font: glyph 1 (CID 100, Font DICT 0, widths 500 and 600) is 200 by 700 from (10, 0) with the width operand 100;
    /// glyph 2 (CID 101, Font DICT 1, widths 1000 and 0) is 400 by 600 from (30, 0) without a width operand.
    /// </summary>
    private static CffFontBuilder CidFont(byte[]? topMatrix, byte[]? fontDictMatrix)
    {
        var builder = new CffFontBuilder
        {
            FontDicts =
            [
                new CffTestFontDict(500, 600, [], fontDictMatrix),
                new CffTestFontDict(1000, 0, [], fontDictMatrix),
            ],
            FdSelect = [0, 0, 0, 1],
            Charset = [2, 0, 100, 0, 1],
            ExtraTopDict = [.. CffFontBuilder.Int(-50), .. CffFontBuilder.Int(-250), .. CffFontBuilder.Int(900), .. CffFontBuilder.Int(950), 5, .. topMatrix ?? []],
        };
        if (topMatrix is not null)
        {
            builder.ExtraTopDict = [.. builder.ExtraTopDict, 12, 7];
        }

        builder.Strings.AddRange(["Adobe", "Identity"]);
        builder.Glyphs.AddRange(
        [
            Cs.Build("endchar"),
            Cs.Build(100, 10, 0, "rmoveto", 200, 700, -200, "hlineto", "endchar"),
            Cs.Build(30, 0, "rmoveto", 400, 600, -400, "hlineto", "endchar"),
        ]);
        return builder;
    }

    private static (FontFace Face, CollectingDiagnosticsSink Sink) Load(byte[] cff, string? sourceName = null)
    {
        var sink = new CollectingDiagnosticsSink();
        var face = FontFace.LoadCff(cff, new FontLoadOptions { Diagnostics = sink, SourceName = sourceName });
        return (face, sink);
    }

    /// <summary>The six operands of a uniform <c>FontMatrix</c> with the scale; the operator is not included.</summary>
    private static byte[] Matrix(string scale)
    {
        return [.. Real(scale), 139, 139, .. Real(scale), 139, 139];
    }

    /// <summary>Encodes a DICT real number (Adobe Technical Note #5176, Table 5): operator 30 and two decimal digits per byte, ended by a nibble of 15.</summary>
    private static byte[] Real(string text)
    {
        var nibbles = new List<int>();
        foreach (char c in text)
        {
            nibbles.Add(c switch
            {
                >= '0' and <= '9' => c - '0',
                '.' => 0xA,
                'E' => 0xB,
                '-' => 0xE,
                _ => throw new ArgumentException("Not a real number: " + text, nameof(text)),
            });
        }

        nibbles.Add(0xF);
        if (nibbles.Count % 2 != 0)
        {
            nibbles.Add(0xF);
        }

        var bytes = new List<byte> { 30 };
        for (int i = 0; i < nibbles.Count; i += 2)
        {
            bytes.Add((byte)((nibbles[i] << 4) | nibbles[i + 1]));
        }

        return [.. bytes];
    }

    private static byte[] ReadTable(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
                int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
                return font.AsSpan(offset, length).ToArray();
            }
        }

        throw new InvalidOperationException("The font has no " + tag + " table.");
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Location?.RecordPath + " " + d.Message + " " + string.Join(",", d.Arguments.Select(static a => a.Value))));
    }
}
