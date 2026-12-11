// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// Embedded-program tolerance and metric overrides (T12.28.02, FR-LYT-031, FR-LYT-032): a small TrueType font built byte by byte, and a
/// font of the bundled test set, lose or break each table in turn; the face still loads, with one PS1202 per fault that names the table,
/// and only a font without a usable <c>head</c> and without usable outlines is unusable (PS1201). Expected values are computed from
/// the bytes the fixture is built from, never from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EmbeddedProgramToleranceTests
{
    private static readonly FontLoadOptions s_embedded = new() { Tolerance = FontTolerance.Embedded };

    // The fixture: glyph 0 empty, glyph 1 a triangle, glyph 2 a square, glyph 3 a bar; 1000 units per em.
    private static readonly int[] s_advances = [300, 520, 610, 700];
    private static readonly (int X, int Y)[][] s_contours =
    [
        [],
        [(0, 0), (250, 700), (500, 0)],
        [(0, 0), (0, 100), (100, 100), (100, 0)],
        [(50, 0), (50, 200), (150, 200), (150, 0)],
    ];

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_CompleteFont_LoadsCleanAndKeepsTheData()
    {
        byte[] font = Fixture();

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);

        Assert.AreEqual("Fixture", face.FamilyName);
        Assert.AreEqual(4, face.GlyphCount);
        Assert.AreEqual(1000, face.UnitsPerEm);
        Assert.AreEqual(520, face.GetGlyphMetrics(1).Advance);
        Assert.IsFalse(face.GetOutline(1).Path.IsEmpty);
        Assert.IsTrue(face.TryGetGlyph('B', out ushort glyph));
        Assert.AreEqual(2, glyph);
        Assert.IsTrue(face.GetFontProgram().Span.SequenceEqual(font), "A font without faults is not rewritten.");
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Tolerant_ThisSameFault_IsNotDefaultedByTheDefaultMode()
    {
        List<(string Tag, byte[] Data)> tables = FixtureTables();
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Without(tables, "hhea", "OS/2"));

        IReadOnlyList<FontFace> faces = FontFace.Load(font, new FontLoadOptions { Diagnostics = new CollectingDiagnosticsSink() });
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> embedded = FontFace.Load(font, new FontLoadOptions { Tolerance = FontTolerance.Embedded, Diagnostics = sink });

        Assert.HasCount(1, faces);
        Assert.HasCount(1, embedded);
        Assert.AreEqual(2, Faults(sink).Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    [DataRow("cmap")]
    [DataRow("OS/2")]
    [DataRow("post")]
    [DataRow("name")]
    [DataRow("hhea")]
    [DataRow("hmtx")]
    public void Embedded_MissingTable_LoadsWithOneFaultNamingTheTable(string tag)
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), tag));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);
        ReadEverything(face);

        string structure = "face 0/" + tag;
        List<Diagnostic> faults = [.. Faults(sink).Where(d => d.Location?.RecordPath == structure && FaultText(d).Contains("is missing", StringComparison.Ordinal))];
        Assert.HasCount(1, faults, Describe(sink));
        Assert.AreEqual(4, face.GlyphCount);
        Assert.AreEqual(FontOutlineFormat.TrueType, face.OutlineFormat);
        Assert.AreEqual(OutlinePath(1), face.GetOutline(1).Path);
        Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    [Requirement("FR-LYT-032")]
    public void Embedded_MissingCmap_StillFindsGlyphsByIdAndCid()
    {
        (FontFace face, _) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "cmap")), s_embedded);

        Assert.IsFalse(face.TryGetGlyph('A', out _));
        Assert.IsTrue(face.TryGetGlyphByCid(3, out ushort glyph));
        Assert.AreEqual(3, glyph);
        Assert.IsFalse(face.TryGetGlyphByCid(4, out _));
        Assert.AreEqual(OutlinePath(3), face.GetOutline(3).Path);
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingOs2_DefaultsTheWeightAndKeepsHheaMetrics()
    {
        (FontFace face, _) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "OS/2")), s_embedded);

        Assert.AreEqual(400, face.Weight);
        Assert.AreEqual(800, face.Metrics.Ascender);
        Assert.AreEqual(-200, face.Metrics.Descender);
        Assert.AreEqual("Fixture", face.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingName_IsNamedUnnamed()
    {
        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "name")), s_embedded);

        Assert.AreEqual("Unnamed", face.FamilyName);
        Assert.IsNull(face.PostScriptName);
        Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/name" && FaultText(d).Contains("is missing", StringComparison.Ordinal)), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingPost_HasNoGlyphNamesAndDefaultUnderline()
    {
        (FontFace face, _) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "post")), s_embedded);

        Assert.IsFalse(face.TryGetGlyphByName("A", out _));
        Assert.AreEqual(-100, face.Metrics.UnderlinePosition);
        Assert.AreEqual(50, face.Metrics.UnderlineThickness);
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingHhea_TakesLineMetricsFromOs2AndStillReadsHmtx()
    {
        List<(string Tag, byte[] Data)> tables = FixtureTables();
        byte[] os2 = Table(tables, "OS/2");
        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, Without(tables, "hhea")), s_embedded);

        Assert.AreEqual(BinaryPrimitives.ReadInt16BigEndian(os2.AsSpan(68)), face.Metrics.Ascender);
        Assert.AreEqual(BinaryPrimitives.ReadInt16BigEndian(os2.AsSpan(70)), face.Metrics.Descender);
        for (int glyph = 0; glyph < 4; glyph++)
        {
            Assert.AreEqual(s_advances[glyph], face.GetGlyphMetrics((ushort)glyph).Advance, "glyph " + glyph);
        }

        Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/hhea"), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingHheaAndOs2_TakesLineMetricsFromTheBounds()
    {
        (FontFace face, _) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "hhea", "OS/2")), s_embedded);

        // The head table of the fixture has yMax 700 and yMin 0: the ascender is the top of the glyphs, the descender a fifth of the em.
        Assert.AreEqual(700, face.Metrics.Ascender);
        Assert.AreEqual(-200, face.Metrics.Descender);
        Assert.AreEqual(520, face.GetGlyphMetrics(1).Advance);
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingHmtx_TakesAdvancesFromTheGlyphBounds()
    {
        (FontFace face, _) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "hmtx")), s_embedded);

        Assert.AreEqual(500, face.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(100, face.GetGlyphMetrics(2).Advance);
        Assert.AreEqual(150, face.GetGlyphMetrics(3).Advance);
        Assert.AreEqual(0, face.GetGlyphMetrics(0).Advance);
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    [DataRow(true)]
    [DataRow(false)]
    public void Embedded_MissingHead_IsMadeFromTheFontWithTheLocaFormatItNeeds(bool longLoca)
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(longLoca), "head"));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);
        ReadEverything(face);

        Assert.AreEqual(2048, face.UnitsPerEm);
        Assert.AreEqual(4, face.GlyphCount);
        for (int glyph = 1; glyph < 4; glyph++)
        {
            Assert.AreEqual(OutlinePath(glyph), face.GetOutline((ushort)glyph).Path, "glyph " + glyph);
            Assert.AreEqual(s_advances[glyph], face.GetGlyphMetrics((ushort)glyph).Advance, "glyph " + glyph);
        }

        Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/head"), Describe(sink));
        Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
        Assert.AreEqual(0f, face.GetGlyphMetrics(1).Bounds.Left);
        Assert.AreEqual(500f, face.GetGlyphMetrics(1).Bounds.Right);
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_UnusableHead_IsReplacedLikeAMissingOne()
    {
        // A head table of 20 bytes is too short to read.
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(FixtureTables(), "head", Table(FixtureTables(), "head")[..20]));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);

        Assert.AreEqual(2048, face.UnitsPerEm);
        Assert.AreEqual(OutlinePath(2), face.GetOutline(2).Path);
        Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/head"), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingMaxp_TakesTheGlyphCountFromLoca()
    {
        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "maxp")), s_embedded);

        Assert.AreEqual(4, face.GlyphCount);
        Assert.AreEqual(OutlinePath(3), face.GetOutline(3).Path);
        Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/maxp"), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingHeadMaxpCmapAndHhea_RebuildsAFontThatTheDefaultModeLoadsWithoutFaults()
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "head", "maxp", "cmap", "hhea"));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);

        Assert.HasCount(4, Faults(sink), Describe(sink));
        byte[] program = face.GetFontProgram().ToArray();
        VerifyChecksums(program);
        var plain = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> reloaded = FontFace.Load(program, new FontLoadOptions { Diagnostics = plain });
        Assert.HasCount(1, reloaded);
        ReadEverything(reloaded[0]);
        Assert.AreEqual(0, plain.Diagnostics.Count, Describe(plain));
        Assert.AreEqual(face.GlyphCount, reloaded[0].GlyphCount);
        Assert.AreEqual(face.UnitsPerEm, reloaded[0].UnitsPerEm);
        Assert.AreEqual(face.Metrics.Ascender, reloaded[0].Metrics.Ascender);

        // The repair is deterministic.
        (FontFace again, _) = LoadOne(font, s_embedded);
        Assert.IsTrue(again.GetFontProgram().Span.SequenceEqual(program));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    [DataRow("head")]
    [DataRow("glyf")]
    [DataRow("loca")]
    public void Embedded_WithoutUsableHeadAndOutlines_IsSkippedWithPs1201(string kept)
    {
        // No head, and the outlines are gone: glyf and loca (a font that has glyf without loca has no outlines either).
        List<(string Tag, byte[] Data)> tables = FixtureTables();
        List<(string Tag, byte[] Data)> broken = kept == "head"
            ? Without(tables, "glyf", "loca")
            : Without(tables, "head", kept == "glyf" ? "loca" : "glyf");
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, broken), new FontLoadOptions { Tolerance = FontTolerance.Embedded, Diagnostics = sink });

        Assert.IsEmpty(faces);
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_MissingHeadAndBrokenCff_IsSkippedWithPs1201()
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.OpenTypeCff, [("CFF ", SfntTestFonts.Pattern(40, 3))]);
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(font, new FontLoadOptions { Tolerance = FontTolerance.Embedded, Diagnostics = sink });

        Assert.IsEmpty(faces);
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_BadChecksums_AreReportedWhileLoadingAndOncePerTable()
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, FixtureTables());
        foreach (string tag in new[] { "head", "hmtx", "cmap", "glyf", "name" })
        {
            BreakChecksum(font, tag);
        }

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);
        int atLoad = Faults(sink).Count;
        ReadEverything(face);

        Assert.AreEqual(5, atLoad, Describe(sink));
        Assert.AreEqual(5, Faults(sink).Count, "The tables are checked once: " + Describe(sink));
        foreach (string tag in new[] { "head", "hmtx", "cmap", "glyf", "name" })
        {
            Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/" + tag && FaultText(d).Contains("checksum", StringComparison.Ordinal)), tag + ": " + Describe(sink));
        }

        Assert.AreEqual(OutlinePath(1), face.GetOutline(1).Path);
        Assert.AreEqual(520, face.GetGlyphMetrics(1).Advance);
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_LocaPastTheEndOfGlyf_IsReportedWhileLoadingAndTheGlyphIsEmpty()
    {
        List<(string Tag, byte[] Data)> tables = FixtureTables();
        int[] offsets = GlyphOffsets(Table(tables, "glyf"), Table(tables, "loca"));
        int[] broken = [offsets[0], offsets[1], offsets[2], offsets[3], Table(tables, "glyf").Length + 1000];
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(tables, "loca", GlyfTestData.Loca(broken, longFormat: true)));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);

        List<Diagnostic> faults = [.. Faults(sink).Where(d => d.Location?.RecordPath == "face 0/loca")];
        Assert.HasCount(1, faults, Describe(sink));
        Assert.Contains("past the end", FaultText(faults[0]), StringComparison.Ordinal);
        Assert.AreEqual(OutlinePath(1), face.GetOutline(1).Path);
        Assert.AreEqual(OutlinePath(3), face.GetOutline(3).Path);
        Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/loca"), "Reading the glyphs reports nothing new.");
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_LocaOutOfOrder_IsReportedWhileLoading()
    {
        List<(string Tag, byte[] Data)> tables = FixtureTables();
        int[] offsets = GlyphOffsets(Table(tables, "glyf"), Table(tables, "loca"));
        int[] broken = [offsets[0], offsets[1], offsets[2], offsets[1], offsets[4]];
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(tables, "loca", GlyfTestData.Loca(broken, longFormat: true)));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);

        List<Diagnostic> faults = [.. Faults(sink).Where(d => d.Location?.RecordPath == "face 0/loca")];
        Assert.HasCount(1, faults, Describe(sink));
        Assert.Contains("smaller", FaultText(faults[0]), StringComparison.Ordinal);
        Assert.AreEqual(OutlinePath(1), face.GetOutline(1).Path);
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_TruncatedGlyph_IsReportedWhileLoadingAndIsEmpty()
    {
        var glyphs = new List<byte[]>();
        for (int glyph = 0; glyph < 4; glyph++)
        {
            byte[] data = GlyphData(glyph);
            glyphs.Add(glyph == 2 ? data[..14] : data);
        }

        (byte[] glyf, byte[] loca) = GlyfTestData.Tables(glyphs);
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Replace(Replace(FixtureTables(), "glyf", glyf), "loca", loca));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);

        List<Diagnostic> faults = [.. Faults(sink).Where(d => d.Location?.RecordPath == "face 0/glyf")];
        Assert.HasCount(1, faults, Describe(sink));
        Assert.Contains("Glyph 2", FaultText(faults[0]), StringComparison.Ordinal);
        Assert.IsTrue(face.GetOutline(2).Path.IsEmpty);
        Assert.AreEqual(OutlinePath(3), face.GetOutline(3).Path);
        Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/glyf"), "Reading the glyphs reports nothing new.");
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_DamagedHeadAndGlyfTogether_EveryFaultCountsOnce()
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "head", "OS/2", "post"));
        BreakChecksum(font, "glyf");

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);
        ReadEverything(face);

        string[] expected = ["face 0/OS/2", "face 0/glyf", "face 0/head", "face 0/post"];
        CollectionAssert.AreEqual(expected, Faults(sink).Select(static d => d.Location!.RecordPath!).Order(StringComparer.Ordinal).ToArray(), Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_CffProgramWithoutTables_GetsEveryDefault()
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(40, 100, 0, "rmoveto", 300, "hlineto", 200, "vlineto", "endchar"));
        byte[] font = SfntTestFonts.Font(SfntTestFonts.OpenTypeCff, [("CFF ", builder.Build())]);

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);

        Assert.AreEqual(FontOutlineFormat.Cff, face.OutlineFormat);
        Assert.AreEqual(2, face.GlyphCount);
        Assert.AreEqual(1000, face.UnitsPerEm);
        Assert.IsFalse(face.GetOutline(1).Path.IsEmpty);
        Assert.AreEqual(640, face.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(500, face.GetGlyphMetrics(0).Advance);
        Assert.AreEqual(800, face.Metrics.Ascender, "No bounds are known, so the ascender is four fifths of the em.");
        Assert.AreEqual(-200, face.Metrics.Descender);
        Assert.IsTrue(face.TryGetGlyphByCid(1, out ushort glyph));
        Assert.AreEqual(1, glyph);
        string[] tables = ["CFF ", "OS/2", "cmap", "head", "hhea", "hmtx", "maxp", "name", "post"];
        foreach (string tag in tables.Where(static t => t != "CFF "))
        {
            Assert.IsTrue(Faults(sink).Any(d => d.Location?.RecordPath == "face 0/" + tag), tag + ": " + Describe(sink));
        }

        Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_Collection_IsLoadedLikeTheDefaultMode()
    {
        byte[] collection = SfntTestFonts.Collection(1, [Without(FixtureTables(), "cmap")]);
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(collection, new FontLoadOptions { Tolerance = FontTolerance.Embedded, Diagnostics = sink });

        Assert.IsEmpty(faces);
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    [DataRow("cmap")]
    [DataRow("OS/2")]
    [DataRow("post")]
    [DataRow("name")]
    [DataRow("hhea")]
    [DataRow("hmtx")]
    [DataRow("head")]
    [DataRow("maxp")]
    public void Embedded_RealFontMissingATable_KeepsEveryGlyph(string tag)
    {
        byte[] bytes = TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = ReadTables(bytes);
        (FontFace original, _) = LoadOne(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), s_embedded);
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Without(tables, tag));

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(font, s_embedded);

        Assert.AreEqual(original.GlyphCount, face.GlyphCount);
        Assert.AreEqual(1, Faults(sink).Count(d => d.Location?.RecordPath == "face 0/" + tag && FaultText(d).Contains("missing", StringComparison.Ordinal)), Describe(sink));
        Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count, Describe(sink));
        for (int glyph = 0; glyph < original.GlyphCount; glyph += 7)
        {
            Assert.AreEqual(original.GetOutline((ushort)glyph).Path, face.GetOutline((ushort)glyph).Path, "glyph " + glyph);
        }

        if (tag is not ("hmtx" or "hhea" or "head"))
        {
            for (int glyph = 0; glyph < original.GlyphCount; glyph += 7)
            {
                Assert.AreEqual(original.GetGlyphMetrics((ushort)glyph).Advance, face.GetGlyphMetrics((ushort)glyph).Advance, "glyph " + glyph);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-031")]
    public void Embedded_DamagedBytes_NeverThrowAndEveryLoadedFaceCanBeRead()
    {
        byte[] original = Fixture();
        var random = new Random(12031);
        int loaded = 0;
        for (int round = 0; round < 1500; round++)
        {
            byte[] font = (byte[])original.Clone();
            int changes = 1 + random.Next(4);
            for (int i = 0; i < changes; i++)
            {
                font[random.Next(font.Length)] = (byte)random.Next(256);
            }

            if (round % 5 == 0)
            {
                font = font[..random.Next(font.Length)];
            }

            IReadOnlyList<FontFace> faces = FontFace.Load(font, new FontLoadOptions { Tolerance = FontTolerance.Embedded, Diagnostics = new CollectingDiagnosticsSink() });
            foreach (FontFace face in faces)
            {
                ReadEverything(face);
                _ = face.GetFontProgram();
                loaded++;
            }
        }

        Assert.IsGreaterThan(500, loaded, "Most damaged fonts still load.");
    }

    [TestMethod]
    [Requirement("FR-LYT-032")]
    public void MetricOverrides_ReplaceAdvancesAscentDescentAndFamilyName()
    {
        var overrides = new FontMetricOverrides
        {
            Advances = new Dictionary<ushort, int> { [1] = 640, [3] = 0 },
            Ascent = 900,
            Descent = -250,
            FamilyName = "Arial",
        };

        (FontFace face, CollectingDiagnosticsSink sink) = LoadOne(Fixture(), new FontLoadOptions { Metrics = overrides });

        Assert.AreEqual(640, face.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(610, face.GetGlyphMetrics(2).Advance, "A glyph that is not listed keeps its advance.");
        Assert.AreEqual(0, face.GetGlyphMetrics(3).Advance);
        Assert.AreEqual(0f, face.GetGlyphMetrics(1).Bounds.Left);
        Assert.AreEqual(500f, face.GetGlyphMetrics(1).Bounds.Right, "The bounds are the glyph's own.");
        Assert.AreEqual(900, face.Metrics.Ascender);
        Assert.AreEqual(900, face.Metrics.TypoAscender);
        Assert.AreEqual(900, face.Metrics.WinAscent);
        Assert.AreEqual(-250, face.Metrics.Descender);
        Assert.AreEqual(-250, face.Metrics.TypoDescender);
        Assert.AreEqual(250, face.Metrics.WinDescent);
        Assert.AreEqual("Arial", face.FamilyName);
        Assert.AreEqual("Arial", face.FullName);
        Assert.AreEqual(0.64f, ((IFontFaceRef)face).GetHorizontalAdvance(1), 1e-6f);
        Assert.AreEqual(0.9f, ((IFontFaceRef)face).Metrics.Ascender, 1e-6f);
        Assert.AreEqual(0, sink.Diagnostics.Count, Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-032")]
    public void MetricOverrides_NotSet_LeaveTheFontAlone()
    {
        (FontFace plain, _) = LoadOne(Fixture(), null);
        (FontFace face, _) = LoadOne(Fixture(), new FontLoadOptions { Metrics = new FontMetricOverrides() });
        (FontFace partial, _) = LoadOne(Fixture(), new FontLoadOptions { Metrics = new FontMetricOverrides { Ascent = 1234 } });

        Assert.IsTrue(new FontMetricOverrides().IsEmpty);
        Assert.AreEqual(plain.Metrics.Ascender, face.Metrics.Ascender);
        Assert.AreEqual(plain.Metrics.Descender, face.Metrics.Descender);
        Assert.AreEqual(plain.FamilyName, face.FamilyName);
        Assert.AreEqual(plain.GetGlyphMetrics(1), face.GetGlyphMetrics(1));
        Assert.AreEqual(1234, partial.Metrics.Ascender);
        Assert.AreEqual(plain.Metrics.Descender, partial.Metrics.Descender);
        Assert.AreEqual(plain.GetGlyphMetrics(2), partial.GetGlyphMetrics(2));
    }

    [TestMethod]
    [Requirement("FR-LYT-032")]
    public void MetricOverrides_ApplyToEmbeddedProgramsThatWereRepaired()
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, Without(FixtureTables(), "hhea", "hmtx", "OS/2", "name", "cmap"));
        var options = new FontLoadOptions
        {
            Tolerance = FontTolerance.Embedded,
            Metrics = new FontMetricOverrides { Advances = new Dictionary<ushort, int> { [1] = 555, [2] = 666 }, Ascent = 760, Descent = -240, FamilyName = "Subset Font" },
        };

        (FontFace face, _) = LoadOne(font, options);

        Assert.AreEqual(555, face.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(666, face.GetGlyphMetrics(2).Advance);
        Assert.AreEqual(150, face.GetGlyphMetrics(3).Advance, "A glyph without an override and without hmtx takes its bounds.");
        Assert.AreEqual(760, face.Metrics.Ascender);
        Assert.AreEqual(-240, face.Metrics.Descender);
        Assert.AreEqual("Subset Font", face.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-032")]
    public void MetricOverrides_CopyTheAdvancesAndRejectBadValues()
    {
        var advances = new Dictionary<ushort, int> { [1] = 640 };
        var overrides = new FontMetricOverrides { Advances = advances };
        advances[1] = 1;
        advances[2] = 2;

        (FontFace face, _) = LoadOne(Fixture(), new FontLoadOptions { Metrics = overrides });

        Assert.AreEqual(640, face.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(610, face.GetGlyphMetrics(2).Advance);
        Assert.AreEqual(1, overrides.Advances!.Count);
        Assert.AreEqual(640, overrides.Advances[1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontMetricOverrides { Advances = new Dictionary<ushort, int> { [1] = -1 } });
        Assert.ThrowsExactly<ArgumentException>(() => new FontMetricOverrides { FamilyName = " " });
        Assert.ThrowsExactly<ArgumentException>(() => new FontMetricOverrides { FamilyName = string.Empty });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontLoadOptions { Tolerance = (FontTolerance)7 });
        Assert.AreEqual(FontTolerance.Tolerant, FontLoadOptions.Default.Tolerance);
        Assert.IsNull(FontLoadOptions.Default.Metrics);
    }

    private static (FontFace Face, CollectingDiagnosticsSink Sink) LoadOne(byte[] font, FontLoadOptions? options)
    {
        var sink = new CollectingDiagnosticsSink();
        FontLoadOptions effective = (options ?? new FontLoadOptions()) with { Diagnostics = sink };
        IReadOnlyList<FontFace> faces = FontFace.Load(font, effective);
        Assert.HasCount(1, faces, Describe(sink));
        return (faces[0], sink);
    }

    private static void ReadEverything(FontFace face)
    {
        _ = face.Metrics;
        for (int glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            face.GetOutline((ushort)glyph);
            face.GetGlyphMetrics((ushort)glyph);
        }
    }

    private static List<Diagnostic> Faults(CollectingDiagnosticsSink sink)
    {
        return [.. SfntTestFonts.Of(sink, "PS1202")];
    }

    private static string FaultText(Diagnostic diagnostic)
    {
        return string.Join(" ", diagnostic.Arguments.Select(static a => a.Value));
    }

    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Location?.RecordPath + " " + FaultText(d)));
    }

    private static byte[] Fixture(bool longLoca = true)
    {
        return SfntTestFonts.Font(SfntTestFonts.TrueType, FixtureTables(longLoca));
    }

    private static byte[] GlyphData(int glyph)
    {
        return s_contours[glyph].Length == 0 ? [] : GlyfTestData.Simple(GlyfTestData.On(s_contours[glyph]));
    }

    // The outline of a glyph of the unharmed fixture in the default mode: a repaired font must draw what the unharmed one draws.
    private static PowerSharp.Graphics.Paths.Path OutlinePath(int glyph)
    {
        IReadOnlyList<FontFace> faces = FontFace.Load(Fixture());
        Assert.HasCount(1, faces);
        PowerSharp.Graphics.Paths.Path path = faces[0].GetOutline((ushort)glyph).Path;
        Assert.IsFalse(path.IsEmpty, "The fixture glyph " + glyph + " has a contour.");
        return path;
    }

    private static List<(string Tag, byte[] Data)> FixtureTables(bool longLoca = true)
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables([.. Enumerable.Range(0, 4).Select(GlyphData)], longLoca);
        byte[] hmtx = new FontTableWriter().U16(s_advances[0]).S16(0).U16(s_advances[1]).S16(0).U16(s_advances[2]).S16(0).U16(s_advances[3]).S16(50).ToArray();
        byte[] cmap = TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment(65, 67, -64), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])));
        return
        [
            ("head", TableBytes.Head(unitsPerEm: 1000, indexToLocFormat: (short)(longLoca ? 1 : 0), xMin: 0, yMin: 0, xMax: 500, yMax: 700)),
            ("hhea", TableBytes.Hhea(ascender: 800, descender: -200, lineGap: 0, numberOfMetrics: 4)),
            ("maxp", TableBytes.Maxp10(4)),
            ("hmtx", hmtx),
            ("cmap", cmap),
            ("loca", loca),
            ("glyf", glyf),
            ("OS/2", TableBytes.Os2(4, weight: 400, width: 5, selection: 0x40)),
            ("post", TableBytes.PostHeader(0x00030000).ToArray()),
            ("name", NameTable((1, "Fixture"), (2, "Regular"), (4, "Fixture"), (6, "Fixture-Regular"))),
        ];
    }

    private static byte[] NameTable(params (int NameId, string Value)[] records)
    {
        FontTableWriter writer = new FontTableWriter().U16(0).U16(records.Length).U16(6 + (12 * records.Length));
        int offset = 0;
        foreach ((int nameId, string value) in records)
        {
            int length = Encoding.BigEndianUnicode.GetByteCount(value);
            writer.U16(3).U16(1).U16(0x409).U16(nameId).U16(length).U16(offset);
            offset += length;
        }

        foreach ((int _, string value) in records)
        {
            writer.Bytes(Encoding.BigEndianUnicode.GetBytes(value));
        }

        return writer.ToArray();
    }

    private static List<(string Tag, byte[] Data)> Without(List<(string Tag, byte[] Data)> tables, params string[] tags)
    {
        return [.. tables.Where(t => !tags.Contains(t.Tag))];
    }

    private static List<(string Tag, byte[] Data)> Replace(List<(string Tag, byte[] Data)> tables, string tag, byte[] data)
    {
        return [.. tables.Select(t => t.Tag == tag ? (t.Tag, data) : t)];
    }

    private static byte[] Table(List<(string Tag, byte[] Data)> tables, string tag)
    {
        return tables.Single(t => t.Tag == tag).Data;
    }

    private static int[] GlyphOffsets(byte[] glyf, byte[] loca)
    {
        _ = glyf;
        int[] offsets = new int[loca.Length / 4];
        for (int i = 0; i < offsets.Length; i++)
        {
            offsets[i] = (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(i * 4));
        }

        return offsets;
    }

    private static List<(string Tag, byte[] Data)> ReadTables(byte[] font)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new List<(string Tag, byte[] Data)>(count);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            tables.Add((tag, font.AsSpan(offset, length).ToArray()));
        }

        return tables;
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

    // Every table checksum of a program against an independent computation, and the checksum of the whole font against head.
    private static void VerifyChecksums(byte[] font)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            uint expected = SfntTestFonts.Checksum(font.AsSpan(offset, length).ToArray(), zeroHeadAdjustment: tag == "head");
            Assert.AreEqual(expected, BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 4)), tag);
        }

        Assert.AreEqual(0xB1B0AFBAu, SfntTestFonts.Checksum(font));
    }
}
