// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.ComponentModel;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The public <see cref="FontFace"/> API (T12.01.08): its members against values read independently from the raw tables of the bundled
/// test fonts (spec 36 FR-TST-005, never system fonts), every tolerant repair, standalone extraction of collection faces, bitmap-only
/// faces, ignored tables and unsupported formats.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontFaceTests
{
    private const string NotoSans = "Noto Sans";
    private const string Hebrew = "Noto Sans Hebrew";
    private const string Thai = "Noto Sans Thai";
    private const string Cjk = "Noto Sans CJK SC";
    private const string Emoji = "Noto Color Emoji";

    [TestMethod]
    [Requirement("FR-LYT-022")]
    [Requirement("FR-LYT-001")]
    public void Load_NotoSans_ExposesNamesStyleAndCounts()
    {
        byte[] bytes = TestFontFiles.Get(NotoSans).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = ReadTables(bytes);
        byte[] head = Table(tables, "head");
        byte[] os2 = Table(tables, "OS/2");
        byte[] name = Table(tables, "name");

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(bytes, "NotoSans-Regular.ttf");

        Assert.AreEqual(NotoSans, face.FamilyName);
        Assert.AreEqual(ReadName(name, 2), face.SubfamilyName);
        Assert.AreEqual(ReadName(name, 4), face.FullName);
        Assert.AreEqual(ReadName(name, 6), face.PostScriptName);
        Assert.AreEqual(ReadName(name, 16), face.TypographicFamilyName);
        Assert.IsTrue(face.Names.Any(static n => n is { NameId: 1, PlatformId: 3, EncodingId: 1, LanguageId: 0x409 } && n.Value == NotoSans));
        Assert.AreEqual(BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(18)), face.UnitsPerEm);
        Assert.AreEqual(BinaryPrimitives.ReadUInt16BigEndian(Table(tables, "maxp").AsSpan(4)), face.GlyphCount);
        Assert.AreEqual(BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(4)), face.Weight);
        Assert.AreEqual((FontFaceStretch)BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(6)), face.Stretch);
        Assert.AreEqual((FontEmbeddingPermissions)(BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(8)) & 0x030E), face.EmbeddingPermissions);
        Assert.AreEqual(FontFaceStyle.Normal, face.Slope);
        Assert.IsFalse(face.IsBold);
        Assert.IsFalse(face.IsItalic);
        Assert.IsFalse(face.IsSymbolFont);
        Assert.AreEqual(FontOutlineFormat.TrueType, face.OutlineFormat);
        Assert.AreEqual(tables.Any(static t => t.Tag == "MATH"), face.HasMathTable);
        Assert.AreEqual(ColorGlyphFormats.None, face.ColorFormats);
        Assert.AreEqual(0, face.Id.FaceIndex);
        Assert.AreEqual("NotoSans-Regular.ttf", face.Id.Source);
        CollectionAssert.AreEqual(SHA256.HashData(bytes), face.Id.ContentHash.ToArray());
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-022")]
    [Requirement("FR-LYT-004")]
    public void Metrics_NotoSans_MatchTheRawTables()
    {
        byte[] bytes = TestFontFiles.Get(NotoSans).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = ReadTables(bytes);
        byte[] hhea = Table(tables, "hhea");
        byte[] os2 = Table(tables, "OS/2");
        byte[] post = Table(tables, "post");
        Assert.IsGreaterThanOrEqualTo(2, (int)BinaryPrimitives.ReadUInt16BigEndian(os2), "The test needs OS/2 version 2 or later.");

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(bytes);
        FontMetrics metrics = face.Metrics;

        Assert.AreEqual(face.UnitsPerEm, metrics.UnitsPerEm);
        Assert.AreEqual(S16(hhea, 4), metrics.Ascender);
        Assert.AreEqual(S16(hhea, 6), metrics.Descender);
        Assert.AreEqual(S16(hhea, 8), metrics.LineGap);
        Assert.AreEqual(S16(os2, 68), metrics.TypoAscender);
        Assert.AreEqual(S16(os2, 70), metrics.TypoDescender);
        Assert.AreEqual(S16(os2, 72), metrics.TypoLineGap);
        Assert.AreEqual((U16(os2, 62) & 0x80) != 0, metrics.UseTypoMetrics);
        Assert.AreEqual(U16(os2, 74), metrics.WinAscent);
        Assert.AreEqual(U16(os2, 76), metrics.WinDescent);
        Assert.AreEqual(S16(os2, 86), metrics.XHeight);
        Assert.AreEqual(S16(os2, 88), metrics.CapHeight);
        Assert.AreEqual(S16(os2, 26), metrics.StrikeoutSize);
        Assert.AreEqual(S16(os2, 28), metrics.StrikeoutPosition);
        Assert.AreEqual(S16(os2, 10), metrics.SubscriptXSize);
        Assert.AreEqual(S16(os2, 12), metrics.SubscriptYSize);
        Assert.AreEqual(S16(os2, 14), metrics.SubscriptXOffset);
        Assert.AreEqual(S16(os2, 16), metrics.SubscriptYOffset);
        Assert.AreEqual(S16(os2, 18), metrics.SuperscriptXSize);
        Assert.AreEqual(S16(os2, 20), metrics.SuperscriptYSize);
        Assert.AreEqual(S16(os2, 22), metrics.SuperscriptXOffset);
        Assert.AreEqual(S16(os2, 24), metrics.SuperscriptYOffset);
        Assert.AreEqual(S16(post, 8), metrics.UnderlinePosition);
        Assert.AreEqual(S16(post, 10), metrics.UnderlineThickness);
        Assert.AreEqual(Angle.FromDegrees(BinaryPrimitives.ReadInt32BigEndian(post.AsSpan(4)) / 65536.0), metrics.ItalicAngle);
        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(post.AsSpan(12)) != 0, metrics.IsFixedPitch);
        Assert.AreEqual(tables.Any(static t => t.Tag == "vhea"), metrics.HasVerticalMetrics);
        Assert.AreSame(metrics, face.Metrics, "The metrics are computed once.");
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-022")]
    [Requirement("FR-LYT-005")]
    [Requirement("FR-LYT-023")]
    public void GlyphMappingMetricsAndOutline_NotoSans_MatchTheRawTables()
    {
        byte[] bytes = TestFontFiles.Get(NotoSans).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = ReadTables(bytes);
        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(bytes);

        foreach (int codePoint in new[] { 'A', 'H', 'g', 0x0416 })
        {
            int expectedGlyph = CmapFormat4Lookup(Table(tables, "cmap"), codePoint);
            Assert.IsGreaterThan(0, expectedGlyph, "The test needs U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            Assert.IsTrue(face.TryGetGlyph(codePoint, out ushort glyph));
            Assert.AreEqual(expectedGlyph, glyph);

            (int advance, int sideBearing) = RawHorizontalMetrics(tables, glyph);
            (int xMin, int yMin, int xMax, int yMax) = RawGlyfBox(tables, glyph);
            GlyphMetrics metrics = face.GetGlyphMetrics(glyph);
            Assert.AreEqual(advance, metrics.Advance);
            Assert.AreEqual(sideBearing, metrics.SideBearing);
            Assert.AreEqual(RectangleF.FromEdges(xMin, yMin, xMax, yMax), metrics.Bounds);
            Assert.IsFalse(metrics.IsVertical);
            Assert.AreEqual(0, metrics.OriginY);
        }

        Assert.IsTrue(face.TryGetGlyph('H', out ushort h));
        (int left, int bottom, int right, int top) = RawGlyfBox(tables, h);
        RectangleF bounds = face.GetOutline(h).Bounds;
        Assert.AreEqual(left, bounds.Left, 0.01f);
        Assert.AreEqual(right, bounds.Right, 0.01f);
        Assert.AreEqual(bottom, Math.Min(bounds.Top, bounds.Bottom), 0.01f);
        Assert.AreEqual(top, Math.Max(bounds.Top, bounds.Bottom), 0.01f);
        Assert.IsTrue(face.GetOutline(0).IsEmpty || face.GetOutline(0).Bounds.Width > 0);
        Assert.IsFalse(face.TryGetGlyph(0x10FFFF, out ushort none));
        Assert.AreEqual(0, none);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => face.GetOutline((ushort)face.GlyphCount));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => face.GetGlyphMetrics((ushort)face.GlyphCount));
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-022")]
    [Requirement("FR-LYT-016")]
    [Requirement("FR-LYT-032")]
    public void CffFace_NotoSansCjk_OutlinesVerticalMetricsAndCid()
    {
        byte[] bytes = TestFontFiles.Get(Cjk).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = ReadTables(bytes);
        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(bytes);

        Assert.AreEqual(FontOutlineFormat.Cff, face.OutlineFormat);
        Assert.AreEqual(Cjk, face.TypographicFamilyName ?? face.FamilyName);
        Assert.IsNotNull(face.PostScriptName);
        Assert.IsTrue(face.TryGetGlyph(0x4E2D, out ushort glyph));
        Assert.AreEqual(CmapFormat4Lookup(Table(tables, "cmap"), 0x4E2D), glyph);

        GlyphOutline outline = face.GetOutline(glyph);
        Assert.IsFalse(outline.IsEmpty);
        GlyphMetrics horizontal = face.GetGlyphMetrics(glyph);
        Assert.AreEqual(RawHorizontalMetrics(tables, glyph).Advance, horizontal.Advance);
        Assert.IsTrue(horizontal.Bounds.Left <= outline.Bounds.Left + 0.01f && horizontal.Bounds.Right >= outline.Bounds.Right - 0.01f && horizontal.Bounds.Top <= outline.Bounds.Top + 0.01f && horizontal.Bounds.Bottom >= outline.Bounds.Bottom - 0.01f, "The control box contains the outline.");

        Assert.IsTrue(face.Metrics.HasVerticalMetrics);
        byte[] vhea = Table(tables, "vhea");
        byte[] vmtx = Table(tables, "vmtx");
        int longMetrics = U16(vhea, 34);
        int record = Math.Min(glyph, longMetrics - 1);
        GlyphMetrics vertical = face.GetGlyphMetrics(glyph, vertical: true);
        Assert.IsTrue(vertical.IsVertical);
        Assert.AreEqual(U16(vmtx, 4 * record), vertical.Advance);
        Assert.AreEqual(S16(vhea, 4), face.Metrics.VerticalAscender);
        if (tables.Any(static t => t.Tag == "VORG"))
        {
            Assert.AreEqual(RawVerticalOrigin(Table(tables, "VORG"), glyph), vertical.OriginY);
        }

        Assert.IsTrue(face.TryGetGlyphByCid(0, out ushort notdef), "CID 0 is .notdef, glyph 0, in every CID-keyed font.");
        Assert.AreEqual(0, notdef);
        Assert.IsFalse(face.TryGetGlyphByCid(-1, out _));
        Assert.AreEqual(Angle.Zero, face.Metrics.ItalicAngle);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-032")]
    public void TryGetGlyphByName_PostGlyphNames_AgreeWithCmap()
    {
        byte[] bytes = TestFontFiles.Get(NotoSans).ReadAllBytes();
        byte[] post = Table(ReadTables(bytes), "post");
        (FontFace face, _) = LoadSingle(bytes);
        Assert.IsTrue(face.TryGetGlyph('A', out ushort a));

        bool found = face.TryGetGlyphByName("A", out ushort byName);

        if (BinaryPrimitives.ReadUInt32BigEndian(post) == 0x00020000)
        {
            Assert.IsTrue(found);
            Assert.AreEqual(a, byName);
        }
        else
        {
            Assert.IsFalse(found, "Without post version 2 a TrueType font has no glyph names.");
        }

        Assert.IsFalse(face.TryGetGlyphByName("no-such-glyph-name", out ushort missing));
        Assert.AreEqual(0, missing);
        Assert.ThrowsExactly<ArgumentNullException>(() => face.TryGetGlyphByName(null!, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-011")]
    [Requirement("FR-LYT-032")]
    public void TryGetGlyphByCode_SymbolAndMacSubtables_MapOneByteCodes()
    {
        List<(string Tag, byte[] Data)> baseTables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] symbolCmap = TableBytes.Cmap((3, 0, TableBytes.CmapFormat4([new TableBytes.Segment(0xF041, 0xF043, 1 - 0xF041), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])));
        byte[] symbol = SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(baseTables, "cmap", symbolCmap));
        byte[] macCmap = TableBytes.Cmap((1, 0, TableBytes.CmapFormat0(new Dictionary<int, int> { [0x41] = 2, [0x8A] = 3 })));
        byte[] mac = SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(baseTables, "cmap", macCmap));

        (FontFace symbolFace, CollectingDiagnosticsSink symbolSink) = LoadSingle(symbol);
        (FontFace macFace, CollectingDiagnosticsSink macSink) = LoadSingle(mac);

        Assert.IsTrue(symbolFace.IsSymbolFont);
        Assert.IsTrue(symbolFace.TryGetGlyphByCode(0x42, out ushort b));
        Assert.AreEqual(2, b, "Code 0x42 is looked up as U+F042, the second glyph of the segment from glyph 1.");
        Assert.IsTrue(symbolFace.TryGetGlyph('C', out ushort c));
        Assert.AreEqual(3, c);
        Assert.IsFalse(symbolFace.TryGetGlyphByCode(0x44, out _));
        Assert.IsFalse(macFace.IsSymbolFont);
        Assert.IsTrue(macFace.TryGetGlyphByCode(0x41, out ushort macA));
        Assert.AreEqual(2, macA);
        Assert.IsTrue(macFace.TryGetGlyphByCode(0x8A, out ushort macAuml));
        Assert.AreEqual(3, macAuml);
        Assert.IsTrue(macFace.TryGetGlyph(0x00E4, out ushort auml), "U+00E4 is Mac OS Roman 0x8A.");
        Assert.AreEqual(3, auml);
        Assert.AreEqual(0, symbolSink.Diagnostics.Count + macSink.Diagnostics.Count, Describe(symbolSink) + Describe(macSink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Repair_RebuiltFontWithoutFaults_ReportsNothing()
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes()));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(font);
        ReadEverything(face);

        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    [Requirement("IR-LYT-001")]
    public void Repair_WrongTableChecksum_IsReportedWhenTheTableIsReadAndTheTableIsUsed()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, tables);
        BreakChecksum(font, "hhea");
        BreakChecksum(font, "glyf");

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(font);

        IReadOnlyList<Diagnostic> atOpen = SfntTestFonts.Of(sink, "PS1202");
        Assert.HasCount(1, atOpen, Describe(sink));
        Assert.Contains("hhea", atOpen[0].Location?.RecordPath ?? string.Empty);
        Assert.Contains("checksum", atOpen[0].Message + string.Join(" ", atOpen[0].Arguments.Select(static a => a.Value)));
        Assert.AreEqual(S16(Table(tables, "hhea"), 4), face.Metrics.Ascender, "The table is used despite its checksum.");

        Assert.IsTrue(face.TryGetGlyph(0x05D0, out ushort alef));
        Assert.IsFalse(face.GetOutline(alef).IsEmpty);
        face.GetOutline(alef);

        IReadOnlyList<Diagnostic> afterOutline = SfntTestFonts.Of(sink, "PS1202");
        Assert.HasCount(2, afterOutline, "glyf is checked once, when it is first read: " + Describe(sink));
        Assert.Contains("glyf", afterOutline[1].Location?.RecordPath ?? string.Empty);
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Repair_UnorderedLoca_ReportsPs1202AndKeepsTheOtherGlyphs()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        (FontFace original, _) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, tables));
        byte[] loca = (byte[])Table(tables, "loca").Clone();
        int glyphCount = original.GlyphCount;
        bool longLoca = S16(Table(tables, "head"), 50) == 1;
        if (longLoca)
        {
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(4 * glyphCount), 0);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(2 * glyphCount), 0);
        }

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(tables, "loca", loca)));
        for (int glyph = 0; glyph < glyphCount; glyph++)
        {
            Assert.AreEqual(original.GetOutline((ushort)glyph).Path, face.GetOutline((ushort)glyph).Path, "glyph " + glyph.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
        Assert.Contains("loca", Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Repair_TruncatedHmtx_ReportsPs1202AndRepeatsTheLastAdvance()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] hmtx = Table(tables, "hmtx");
        Assert.IsGreaterThan(3, U16(Table(tables, "hhea"), 34), "The test needs more than three metric records.");
        byte[] truncated = hmtx[..12];

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(tables, "hmtx", truncated)));

        Assert.AreEqual(U16(hmtx, 0), face.GetGlyphMetrics(0).Advance);
        Assert.AreEqual(U16(hmtx, 8), face.GetGlyphMetrics(2).Advance);
        Assert.AreEqual(U16(hmtx, 8), face.GetGlyphMetrics(3).Advance, "Glyphs after the last record take its advance (OpenType hmtx).");
        Assert.AreEqual(U16(hmtx, 8), face.GetGlyphMetrics((ushort)(face.GlyphCount - 1)).Advance);
        Assert.IsGreaterThanOrEqualTo(1, SfntTestFonts.Of(sink, "PS1202").Count, Describe(sink));
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Repair_MalformedCmapSegment_IsSkippedAndTheOthersMap()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] subtable = TableBytes.CmapFormat4(
        [
            new TableBytes.Segment(0x41, 0x43, 1 - 0x41),
            new TableBytes.Segment(0x60, 0x50, 0),
            new TableBytes.Segment(0xFFFF, 0xFFFF, 1),
        ]);
        byte[] cmap = TableBytes.Cmap((3, 1, subtable));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(tables, "cmap", cmap)));

        Assert.IsTrue(face.TryGetGlyph('B', out ushort b));
        Assert.AreEqual(2, b);
        Assert.IsFalse(face.TryGetGlyph(0x55, out _));
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Repair_UndecodableNameRecord_IsSkippedAndTheOthersAreUsed()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] name = NameTable(
            (3, 1, 0x409, 1, Encoding.BigEndianUnicode.GetBytes("Repaired Family")),
            (3, 2, 0x411, 4, [0x82, 0xA0, 0x82, 0xA2]));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(tables, "name", name)));

        Assert.AreEqual("Repaired Family", face.FamilyName);
        Assert.AreEqual("Repaired Family", face.FullName, "Name ID 4 was skipped: the family and the subfamily Regular make the full name.");
        Assert.AreEqual("Regular", face.SubfamilyName);
        Assert.HasCount(1, face.Names);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Repair_NoFamilyName_UsesUnnamedWithPs1202()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, [.. tables.Where(static t => t.Tag != "name")]));

        Assert.AreEqual("Unnamed", face.FamilyName);
        Assert.IsNull(face.PostScriptName);
        Assert.IsEmpty(face.Names);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Load_FaceWithoutCmapOrHead_IsSkippedWithPs1201()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());

        foreach (string missing in new[] { "cmap", "head", "maxp" })
        {
            var sink = new CollectingDiagnosticsSink();
            IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, [.. tables.Where(t => t.Tag != missing)]), new FontLoadOptions { Diagnostics = sink });

            Assert.IsEmpty(faces, missing);
            Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"), missing + ": " + Describe(sink));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-025")]
    [Requirement("FR-LYT-002")]
    public void Collection_FacesExtractToStandaloneFontsThatParseCleanly()
    {
        List<(string Tag, byte[] Data)> hebrew = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        List<(string Tag, byte[] Data)> thai = ReadTables(TestFontFiles.Get(Thai).ReadAllBytes());
        byte[] collection = SfntTestFonts.Collection(2, [hebrew, thai], signature: true);
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(collection, new FontLoadOptions { Diagnostics = sink, SourceName = "pair.ttc" });

        Assert.HasCount(2, faces);
        Assert.AreEqual(Hebrew, faces[0].FamilyName);
        Assert.AreEqual(Thai, faces[1].FamilyName);
        Assert.AreEqual(1, faces[1].Id.FaceIndex);
        CollectionAssert.AreEqual(SHA256.HashData(collection), faces[1].Id.ContentHash.ToArray());
        Assert.AreNotEqual(faces[0].Id, faces[1].Id);

        for (int index = 0; index < 2; index++)
        {
            List<(string Tag, byte[] Data)> expected = index == 0 ? hebrew : thai;
            byte[] program = faces[index].GetFontProgram().ToArray();
            VerifyStandaloneFont(program, expected);

            var programSink = new CollectingDiagnosticsSink();
            IReadOnlyList<FontFace> reloaded = FontFace.Load(program, new FontLoadOptions { Diagnostics = programSink });
            Assert.HasCount(1, reloaded);
            ReadEverything(reloaded[0]);
            Assert.AreEqual(0, programSink.Diagnostics.Count, Describe(programSink));
            Assert.AreEqual(faces[index].FamilyName, reloaded[0].FamilyName);
            Assert.AreEqual(faces[index].GlyphCount, reloaded[0].GlyphCount);
            Assert.AreEqual(faces[index].Metrics.Ascender, reloaded[0].Metrics.Ascender);
            for (int glyph = 0; glyph < faces[index].GlyphCount; glyph++)
            {
                Assert.AreEqual(faces[index].GetOutline((ushort)glyph).Path, reloaded[0].GetOutline((ushort)glyph).Path);
                Assert.AreEqual(faces[index].GetGlyphMetrics((ushort)glyph), reloaded[0].GetGlyphMetrics((ushort)glyph));
            }

            Assert.IsTrue(faces[index].GetFontProgram().Span.SequenceEqual(program), "The program is built once.");
        }

        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Load_FaceIndexOption_SelectsOneFaceOrNone()
    {
        byte[] collection = SfntTestFonts.Collection(1, [ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes()), ReadTables(TestFontFiles.Get(Thai).ReadAllBytes())]);
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> second = FontFace.Load(collection, new FontLoadOptions { FaceIndex = 1 });
        IReadOnlyList<FontFace> missing = FontFace.Load(collection, new FontLoadOptions { FaceIndex = 2, Diagnostics = sink });

        Assert.HasCount(1, second);
        Assert.AreEqual(Thai, second[0].FamilyName);
        Assert.AreEqual(1, second[0].Id.FaceIndex);
        Assert.IsEmpty(missing);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontLoadOptions { FaceIndex = -1 });
    }

    [TestMethod]
    [Requirement("FR-LYT-025")]
    public void GetFontProgram_SingleFont_IsTheFontData()
    {
        byte[] bytes = TestFontFiles.Get(Hebrew).ReadAllBytes();
        (FontFace face, _) = LoadSingle(bytes);

        Assert.IsTrue(face.GetFontProgram().Span.SequenceEqual(bytes));
    }

    [TestMethod]
    [Requirement("FR-LYT-026")]
    public void BitmapOnlyFace_IsFlaggedAndHasEmptyOutlines()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        List<(string Tag, byte[] Data)> bitmapOnly = [.. tables.Where(static t => t.Tag is not "glyf" and not "loca"), ("EBLC", SfntTestFonts.Pattern(16, 3)), ("EBDT", SfntTestFonts.Pattern(8, 5))];

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, bitmapOnly));

        Assert.AreEqual(FontOutlineFormat.BitmapOnly, face.OutlineFormat);
        Assert.IsTrue(face.TryGetGlyph(0x05D0, out ushort alef));
        Assert.IsTrue(face.GetOutline(alef).IsEmpty);
        Assert.AreEqual(RawHorizontalMetrics(tables, alef).Advance, face.GetGlyphMetrics(alef).Advance);
        Assert.AreEqual(ColorGlyphFormats.None, face.ColorFormats);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));

        List<(string Tag, byte[] Data)> colorBitmaps = [.. tables.Where(static t => t.Tag is not "glyf" and not "loca"), ("CBLC", SfntTestFonts.Pattern(16, 7)), ("CBDT", SfntTestFonts.Pattern(8, 9)), ("sbix", SfntTestFonts.Pattern(12, 11))];
        (FontFace colorFace, _) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, colorBitmaps));
        Assert.AreEqual(FontOutlineFormat.BitmapOnly, colorFace.OutlineFormat);
        Assert.AreEqual(ColorGlyphFormats.Cbdt | ColorGlyphFormats.Sbix, colorFace.ColorFormats);

        var noGlyphsSink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> none = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, [.. tables.Where(static t => t.Tag is not "glyf" and not "loca")]), new FontLoadOptions { Diagnostics = noGlyphsSink });
        Assert.IsEmpty(none, "A face with neither outlines nor bitmaps is unusable.");
        Assert.HasCount(1, SfntTestFonts.Of(noGlyphsSink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-026")]
    [Requirement("FR-LYT-022")]
    public void ColorEmojiFont_ReportsItsColorTablesAndOutlineKind()
    {
        TestFontFile font = TestFontFiles.Get(Emoji);
        byte[] bytes = font.ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = ReadTables(bytes);
        ColorGlyphFormats expected = ColorGlyphFormats.None;
        if (tables.Any(static t => t.Tag == "COLR"))
        {
            byte[] colr = Table(tables, "COLR");
            expected |= U16(colr, 0) >= 1 ? ColorGlyphFormats.ColrV1 : ColorGlyphFormats.None;
            expected |= U16(colr, 0) == 0 || U16(colr, 2) > 0 ? ColorGlyphFormats.ColrV0 : ColorGlyphFormats.None;
        }

        expected |= tables.Any(static t => t.Tag == "SVG ") ? ColorGlyphFormats.Svg : ColorGlyphFormats.None;
        expected |= tables.Any(static t => t.Tag == "sbix") ? ColorGlyphFormats.Sbix : ColorGlyphFormats.None;
        expected |= tables.Any(static t => t.Tag == "CBDT") ? ColorGlyphFormats.Cbdt : ColorGlyphFormats.None;

        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(bytes);

        Assert.AreNotEqual(ColorGlyphFormats.None, expected, "The test font has colour tables: " + string.Join(",", font.ColorTables));
        Assert.AreEqual(expected, face.ColorFormats);
        Assert.AreEqual(tables.Any(static t => t.Tag == "glyf") ? FontOutlineFormat.TrueType : FontOutlineFormat.BitmapOnly, face.OutlineFormat);
        Assert.IsTrue(face.TryGetGlyph(0x1F600, out ushort grinning));
        Assert.IsGreaterThan(0, face.GetGlyphMetrics(grinning).Advance);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-027")]
    public void IgnoredTables_WithGarbageAndWrongChecksums_NeverInfluenceTheFace()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        string[] ignored = ["gasp", "hdmx", "VDMX", "cvt ", "fpgm", "prep", "DSIG", "LTSH", "PCLT"];
        List<(string Tag, byte[] Data)> withJunk = [.. tables];
        for (int i = 0; i < ignored.Length; i++)
        {
            withJunk.Add((ignored[i], SfntTestFonts.Pattern(13 + i, (byte)(0xA0 + i))));
        }

        byte[] junkFont = SfntTestFonts.Font(SfntTestFonts.TrueType, withJunk);
        foreach (string tag in ignored)
        {
            BreakChecksum(junkFont, tag);
        }

        (FontFace clean, _) = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, tables));
        (FontFace face, CollectingDiagnosticsSink sink) = LoadSingle(junkFont);
        ReadEverything(face);

        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
        Assert.AreEqual(clean.Metrics.Ascender, face.Metrics.Ascender);
        Assert.AreEqual(clean.Metrics.XHeight, face.Metrics.XHeight);
        Assert.AreEqual(clean.Metrics.UnderlinePosition, face.Metrics.UnderlinePosition);
        for (int glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            Assert.AreEqual(clean.GetGlyphMetrics((ushort)glyph), face.GetGlyphMetrics((ushort)glyph));
            Assert.AreEqual(clean.GetGlyphMetrics((ushort)glyph, vertical: true), face.GetGlyphMetrics((ushort)glyph, vertical: true));
            Assert.AreEqual(clean.GetOutline((ushort)glyph).Path, face.GetOutline((ushort)glyph).Path);
        }

        CollectionAssert.AreEqual(SfntTestFonts.Pattern(13, 0xA0), face.GetTable(OpenTypeTag.Create("gasp")).ToArray(), "GetTable still returns the raw bytes.");
        Assert.IsTrue(face.GetTable(OpenTypeTag.Create("MATH")).IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-LYT-028")]
    [Requirement("FR-LYT-029")]
    [DataRow(new byte[] { 0x80, 0x01, 0x10, 0x00, 0x00, 0x00, 0x25, 0x21 }, DisplayName = "Type 1 PFB")]
    [DataRow(new byte[] { 0x25, 0x21, 0x50, 0x53, 0x2D, 0x41, 0x64, 0x6F, 0x62, 0x65, 0x46, 0x6F, 0x6E, 0x74, 0x2D, 0x31, 0x2E, 0x30 }, DisplayName = "Type 1 PFA")]
    [DataRow(new byte[] { 0x53, 0x54, 0x41, 0x52, 0x54, 0x46, 0x4F, 0x4E, 0x54, 0x20, 0x32, 0x2E, 0x31, 0x0A }, DisplayName = "BDF")]
    [DataRow(new byte[] { 0x01, 0x66, 0x63, 0x70, 0x08, 0x00, 0x00, 0x00 }, DisplayName = "PCF")]
    [DataRow(new byte[] { 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00, 0x00, 0x30, 0x00 }, DisplayName = "Mac resource fork (dfont)")]
    [DataRow(new byte[] { 0x00, 0x05, 0x16, 0x07, 0x00, 0x02, 0x00, 0x00 }, DisplayName = "AppleDouble")]
    [DataRow(new byte[] { 0x77, 0x4F, 0x46, 0x46, 0x00, 0x01, 0x00, 0x00 }, DisplayName = "WOFF")]
    [DataRow(new byte[] { 0x77, 0x4F, 0x46, 0x32, 0x00, 0x01, 0x00, 0x00 }, DisplayName = "WOFF2")]
    [DataRow(new byte[] { 0x68, 0x65, 0x6C, 0x6C, 0x6F, 0x20, 0x77, 0x6F, 0x72, 0x6C, 0x64 }, DisplayName = "Not a font")]
    public void Load_UnsupportedFormat_IsSkippedWithPs1201(byte[] start)
    {
        byte[] data = new byte[256];
        start.CopyTo(data, 0);
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(data, new FontLoadOptions { Diagnostics = sink, SourceName = "font.bin" });

        Assert.IsEmpty(faces);
        Assert.HasCount(1, sink.Diagnostics, Describe(sink));
        Assert.AreEqual("PS1201", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-LYT-029")]
    public void Load_EmbeddedOpenType_IsSkippedWithPs1201()
    {
        byte[] data = new byte[256];
        BinaryPrimitives.WriteUInt32LittleEndian(data, 256);
        data[34] = 0x4C;
        data[35] = 0x50;
        var sink = new CollectingDiagnosticsSink();

        Assert.IsEmpty(FontFace.Load(data, new FontLoadOptions { Diagnostics = sink }));
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"), Describe(sink));
        Assert.IsEmpty(FontFace.Load(ReadOnlyMemory<byte>.Empty));

        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes()));
        font[34] = 0x4C;
        font[35] = 0x50;
        Assert.HasCount(1, FontFace.Load(font), "An sfnt font whose bytes 34 and 35 happen to read 'LP' is not taken for EOT.");
    }

    [TestMethod]
    [Requirement("FR-LYT-022")]
    public void Id_EqualityUsesFaceIndexAndContentOnly()
    {
        byte[] bytes = TestFontFiles.Get(Thai).ReadAllBytes();
        FontFace first = FontFace.Load(bytes, new FontLoadOptions { SourceName = "a.ttf" })[0];
        FontFace second = FontFace.Load((byte[])bytes.Clone(), new FontLoadOptions { SourceName = "b.ttf" })[0];
        byte[] changed = (byte[])bytes.Clone();
        changed[^1] ^= 0xFF;
        FontFace third = FontFace.Load(changed)[0];

        Assert.AreEqual(first.Id, second.Id);
        Assert.IsTrue(first.Id == second.Id);
        Assert.AreEqual(first.Id.GetHashCode(), second.Id.GetHashCode());
        Assert.AreNotEqual(first.Id, third.Id);
        Assert.IsNull(third.Id.Source);
        Assert.AreEqual(FontFaceId.ContentHashLength, first.Id.ContentHash.Length);
        Assert.StartsWith("a.ttf #0 sha256:", first.Id.ToString());
        FontFaceId id = first.Id;
        Assert.AreSame(id, first.Id, "The identity is computed once.");
    }

    [TestMethod]
    [Requirement("IR-LYT-002")]
    public void FontFaceRef_GivesLengthsInEmUnits()
    {
        byte[] bytes = TestFontFiles.Get(NotoSans).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = ReadTables(bytes);
        (FontFace face, _) = LoadSingle(bytes);
        IFontFaceRef reference = face;
        Assert.IsTrue(face.TryGetGlyph('H', out ushort h));
        float em = face.UnitsPerEm;

        Assert.AreEqual(face.UnitsPerEm, reference.UnitsPerEm);
        Assert.AreEqual(face.GlyphCount, reference.GlyphCount);
        Assert.AreEqual(NotoSans, reference.Identity.Family);
        Assert.AreEqual(face.Weight, reference.Identity.Weight);
        Assert.AreEqual(0, reference.Identity.FaceIndex);
        Assert.IsTrue(reference.Identity.ContentHash.SequenceEqual(SHA256.HashData(bytes)));
        Assert.AreEqual(FontProgramFormat.TrueType, reference.Program.Format);
        Assert.IsTrue(reference.Program.Bytes.Span.SequenceEqual(bytes));
        Assert.AreEqual(S16(Table(tables, "hhea"), 4) / em, reference.Metrics.Ascender, 1e-6f);
        Assert.AreEqual(S16(Table(tables, "hhea"), 6) / em, reference.Metrics.Descender, 1e-6f);
        Assert.AreEqual(RawHorizontalMetrics(tables, h).Advance / em, reference.GetHorizontalAdvance(h), 1e-6f);
        Assert.IsGreaterThan(0f, reference.GetVerticalAdvance(h));
        RectangleF scaled = reference.GetOutline(h).Bounds;
        RectangleF units = face.GetOutline(h).Bounds;
        Assert.AreEqual(units.Left / em, scaled.Left, 1e-5f);
        Assert.AreEqual(units.Width / em, scaled.Width, 1e-5f);
        Assert.AreEqual(units.Height / em, scaled.Height, 1e-5f);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reference.GetOutline((uint)face.GlyphCount));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reference.GetHorizontalAdvance(uint.MaxValue));
    }

    [TestMethod]
    [Requirement("FR-LYT-022")]
    public void Face_IsThreadSafe_ParallelReadsMatchSequentialReads()
    {
        byte[] bytes = TestFontFiles.Get(Thai).ReadAllBytes();
        FontFace sequential = FontFace.Load(bytes)[0];
        FontFace parallel = FontFace.Load(bytes)[0];
        int count = sequential.GlyphCount;
        var outlines = new GlyphOutline[count];
        var metrics = new GlyphMetrics[count];

        Parallel.For(0, count, glyph =>
        {
            outlines[glyph] = parallel.GetOutline((ushort)glyph);
            metrics[glyph] = parallel.GetGlyphMetrics((ushort)glyph, vertical: (glyph & 1) == 1);
        });

        for (int glyph = 0; glyph < count; glyph++)
        {
            Assert.AreEqual(sequential.GetOutline((ushort)glyph).Path, outlines[glyph].Path);
            Assert.AreEqual(sequential.GetGlyphMetrics((ushort)glyph, vertical: (glyph & 1) == 1), metrics[glyph]);
        }
    }

    [TestMethod]
    [Requirement("IR-LYT-004")]
    public void LowLevelApis_AreMarkedAdvanced()
    {
        Assert.AreEqual(EditorBrowsableState.Advanced, typeof(OpenTypeTag).GetCustomAttribute<EditorBrowsableAttribute>()?.State);
        foreach (string member in new[] { nameof(FontFace.GetTable), nameof(FontFace.TryGetGlyphByName), nameof(FontFace.TryGetGlyphByCid), nameof(FontFace.TryGetGlyphByCode) })
        {
            MethodInfo method = typeof(FontFace).GetMethod(member)!;
            Assert.AreEqual(EditorBrowsableState.Advanced, method.GetCustomAttribute<EditorBrowsableAttribute>()?.State, member);
        }
    }

    [TestMethod]
    [Requirement("IR-LYT-004")]
    public void OpenTypeTag_CreatesPaddedTagsAndRejectsInvalidText()
    {
        Assert.AreEqual(SfntTestFonts.Tag("GSUB"), OpenTypeTag.Create("GSUB").Value);
        Assert.AreEqual(SfntTestFonts.Tag("cvt "), OpenTypeTag.Create("cvt").Value);
        Assert.AreEqual("OS/2", OpenTypeTag.Create("OS/2").ToString());
        Assert.AreEqual(new OpenTypeTag(SfntTestFonts.Tag("kern")), OpenTypeTag.Create("kern"));
        Assert.ThrowsExactly<ArgumentException>(() => OpenTypeTag.Create(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => OpenTypeTag.Create("TOOLONG"));
        Assert.ThrowsExactly<ArgumentException>(() => OpenTypeTag.Create("é"));
        Assert.ThrowsExactly<ArgumentNullException>(() => OpenTypeTag.Create(null!));
    }

    private static (FontFace Face, CollectingDiagnosticsSink Sink) LoadSingle(byte[] data, string? sourceName = null)
    {
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(data, new FontLoadOptions { Diagnostics = sink, SourceName = sourceName });
        Assert.HasCount(1, faces, Describe(sink));
        return (faces[0], sink);
    }

    private static void ReadEverything(FontFace face)
    {
        _ = face.Metrics;
        _ = face.Id;
        for (int glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            face.GetOutline((ushort)glyph);
            face.GetGlyphMetrics((ushort)glyph);
            face.GetGlyphMetrics((ushort)glyph, vertical: true);
        }
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Location?.RecordPath + " " + d.Message + " " + string.Join(",", d.Arguments.Select(static a => a.Value))));
    }

    /// <summary>Reads the tables of an sfnt font independently of the code under test.</summary>
    private static List<(string Tag, byte[] Data)> ReadTables(byte[] font, int directoryOffset = 0)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(directoryOffset + 4));
        var tables = new List<(string Tag, byte[] Data)>(count);
        for (int i = 0; i < count; i++)
        {
            int record = directoryOffset + 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            tables.Add((tag, font.AsSpan(offset, length).ToArray()));
        }

        return tables;
    }

    private static byte[] Table(List<(string Tag, byte[] Data)> tables, string tag)
    {
        return tables.Single(t => t.Tag == tag).Data;
    }

    private static List<(string Tag, byte[] Data)> Replace(List<(string Tag, byte[] Data)> tables, string tag, byte[] data)
    {
        return [.. tables.Select(t => t.Tag == tag ? (t.Tag, data) : t)];
    }

    private static void BreakChecksum(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                font[record + 7] ^= 0x01;
                return;
            }
        }

        Assert.Fail("No table " + tag);
    }

    private static int U16(byte[] data, int offset)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset));
    }

    private static int S16(byte[] data, int offset)
    {
        return BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(offset));
    }

    private static string? ReadName(byte[] name, int nameId)
    {
        int count = U16(name, 2);
        int storage = U16(name, 4);
        for (int i = 0; i < count; i++)
        {
            int record = 6 + (12 * i);
            if (U16(name, record) == 3 && U16(name, record + 2) == 1 && U16(name, record + 4) == 0x409 && U16(name, record + 6) == nameId)
            {
                return Encoding.BigEndianUnicode.GetString(name, storage + U16(name, record + 10), U16(name, record + 8));
            }
        }

        return null;
    }

    private static byte[] NameTable(params (int Platform, int Encoding, int Language, int NameId, byte[] Value)[] records)
    {
        FontTableWriter writer = new FontTableWriter().U16(0).U16(records.Length).U16(6 + (12 * records.Length));
        int offset = 0;
        foreach ((int platform, int encoding, int language, int nameId, byte[] value) in records)
        {
            writer.U16(platform).U16(encoding).U16(language).U16(nameId).U16(value.Length).U16(offset);
            offset += value.Length;
        }

        foreach ((_, _, _, _, byte[] value) in records)
        {
            writer.Bytes(value);
        }

        return writer.ToArray();
    }

    /// <summary>Looks a code point up in the (3, 1) format 4 subtable, as the OpenType specification describes it.</summary>
    private static int CmapFormat4Lookup(byte[] cmap, int codePoint)
    {
        int count = U16(cmap, 2);
        for (int i = 0; i < count; i++)
        {
            int record = 4 + (8 * i);
            int subtable = (int)BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(record + 4));
            if (U16(cmap, record) != 3 || U16(cmap, record + 2) != 1 || U16(cmap, subtable) != 4)
            {
                continue;
            }

            int segCountX2 = U16(cmap, subtable + 6);
            int ends = subtable + 14;
            int starts = ends + segCountX2 + 2;
            int deltas = starts + segCountX2;
            int ranges = deltas + segCountX2;
            for (int s = 0; s < segCountX2; s += 2)
            {
                if (codePoint > U16(cmap, ends + s))
                {
                    continue;
                }

                int start = U16(cmap, starts + s);
                if (codePoint < start)
                {
                    return 0;
                }

                int delta = S16(cmap, deltas + s);
                int range = U16(cmap, ranges + s);
                if (range == 0)
                {
                    return (codePoint + delta) & 0xFFFF;
                }

                int glyph = U16(cmap, ranges + s + range + (2 * (codePoint - start)));
                return glyph == 0 ? 0 : (glyph + delta) & 0xFFFF;
            }
        }

        return 0;
    }

    private static (int Advance, int SideBearing) RawHorizontalMetrics(List<(string Tag, byte[] Data)> tables, int glyph)
    {
        int longMetrics = U16(Table(tables, "hhea"), 34);
        byte[] hmtx = Table(tables, "hmtx");
        int advance = U16(hmtx, 4 * Math.Min(glyph, longMetrics - 1));
        int sideBearing = glyph < longMetrics ? S16(hmtx, (4 * glyph) + 2) : S16(hmtx, (4 * longMetrics) + (2 * (glyph - longMetrics)));
        return (advance, sideBearing);
    }

    private static (int XMin, int YMin, int XMax, int YMax) RawGlyfBox(List<(string Tag, byte[] Data)> tables, int glyph)
    {
        byte[] loca = Table(tables, "loca");
        int offset = S16(Table(tables, "head"), 50) == 1 ? (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * glyph)) : 2 * U16(loca, 2 * glyph);
        byte[] glyf = Table(tables, "glyf");
        return (S16(glyf, offset + 2), S16(glyf, offset + 4), S16(glyf, offset + 6), S16(glyf, offset + 8));
    }

    private static int RawVerticalOrigin(byte[] vorg, int glyph)
    {
        int count = U16(vorg, 6);
        for (int i = 0; i < count; i++)
        {
            if (U16(vorg, 8 + (4 * i)) == glyph)
            {
                return S16(vorg, 10 + (4 * i));
            }
        }

        return S16(vorg, 4);
    }

    /// <summary>Checks a standalone font against the OpenType rules for the directory, padding and checksums.</summary>
    private static void VerifyStandaloneFont(byte[] program, List<(string Tag, byte[] Data)> expected)
    {
        Assert.AreEqual(0x00010000u, BinaryPrimitives.ReadUInt32BigEndian(program));
        int count = U16(program, 4);
        Assert.AreEqual(expected.Count(static t => t.Tag != "DSIG"), count);
        int power = 1;
        int log = 0;
        while (power * 2 <= count)
        {
            power *= 2;
            log++;
        }

        Assert.AreEqual(power * 16, U16(program, 6), "searchRange");
        Assert.AreEqual(log, U16(program, 8), "entrySelector");
        Assert.AreEqual((count * 16) - (power * 16), U16(program, 10), "rangeShift");
        List<(string Tag, byte[] Data)> actual = ReadTables(program);
        string? previous = null;
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            (string tag, byte[] data) = actual[i];
            Assert.IsTrue(previous is null || string.CompareOrdinal(previous, tag) < 0, "Records are sorted by tag.");
            previous = tag;
            Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32BigEndian(program.AsSpan(record + 8)) % 4, tag + " is 4-byte aligned.");
            Assert.AreEqual(SfntTestFonts.Checksum(data, tag == "head"), BinaryPrimitives.ReadUInt32BigEndian(program.AsSpan(record + 4)), tag + " checksum");
            if (tag != "head")
            {
                CollectionAssert.AreEqual(Table(expected, tag), data, tag);
            }
            else
            {
                CollectionAssert.AreEqual(Table(expected, tag)[12..], data[12..], "head after checkSumAdjustment");
            }
        }

        Assert.AreEqual(0, program.Length % 4, "The font is padded to 4 bytes.");
        Assert.AreEqual(0xB1B0AFBAu, SfntTestFonts.Checksum(program), "The whole-font checksum with checkSumAdjustment is the magic number.");
    }
}
