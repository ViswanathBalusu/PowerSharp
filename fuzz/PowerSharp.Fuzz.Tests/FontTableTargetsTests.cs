// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz targets of the font tables (T12.21.03, FR-LYT-435, TR-LYT-002): sfnt directories and the tables behind them, bare
/// CFF fonts and Type 2 charstrings, and the application of <c>GSUB</c>, <c>GPOS</c> and <c>GDEF</c>. The seed fonts are checked against the
/// glyphs, mappings and layout results that their tables were written to give, so that a campaign starts from fonts that really exercise
/// the readers, and every target is run for a short seeded campaign. The four-hour campaigns of TR-LYT-002 are not part of the tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-435")]
[Requirement("TR-LYT-002")]
public sealed class FontTableTargetsTests
{
    private static readonly string[] s_names = ["cff", "cff-charstrings", "sfnt", "shaping", "shaping-layout"];

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target;
    }

    private static FontFace Face(byte[] font, int index = 0)
    {
        IReadOnlyList<FontFace> faces = FontFace.Load(font);
        Assert.IsGreaterThan(index, faces.Count, "The seed font was refused.");
        return faces[index];
    }

    // Shapes a text with the first face of a font as one left-to-right item with the plain settings of a Latin run.
    private static ShapedText Shape(FontFace face, string text, TextDirection direction = TextDirection.LeftToRight, string script = "latn")
    {
        var request = new ShapingRequest(face, 12f, direction, ScriptTag.Parse(script), LanguageSystemTag.Default, false);
        return TextShaper.Shared.Shape(text, 0, text.Length, request);
    }

    [TestMethod]
    public void CreateDefault_RegistersTheFontTableTargets()
    {
        string[] registered = [.. TargetRegistry.CreateDefault().Targets.Select(static t => t.Name).Where(static n => s_names.Contains(n))];

        CollectionAssert.AreEqual(s_names, registered);
        foreach (string name in s_names)
        {
            IFuzzTarget target = Target(name);
            Assert.AreEqual(name is "sfnt" or "shaping" ? FuzzInputFormat.Font : FuzzInputFormat.Bytes, target.InputFormat, name);
            Assert.IsTrue(target.CheckDeterminism, name);
            Assert.IsNotEmpty(target.Dictionary, name);
        }
    }

    [TestMethod]
    public void Seeds_AreNotEmptyAndShorterThanTheDefaultInputLength()
    {
        foreach (string name in s_names)
        {
            IFuzzTarget target = Target(name);
            Assert.IsGreaterThanOrEqualTo(4, target.Seeds.Count, name);
            for (int i = 0; i < target.Seeds.Count; i++)
            {
                Assert.IsNotEmpty(target.Seeds[i].ToArray(), $"{name} seed {i} is empty.");
                Assert.IsLessThanOrEqualTo(FontContainers.SeedLimit, target.Seeds[i].Length, $"{name} seed {i} would be cut by the engine.");
            }
        }
    }

    // ------------------------------------------------------------------ the seed fonts

    [TestMethod]
    public void FullFont_HasTheGlyphsMappingsAndOutlinesItWasWrittenWith()
    {
        FontFace face = Face(FontFuzzFonts.Full);

        Assert.AreEqual(FontOutlineFormat.TrueType, face.OutlineFormat);
        Assert.AreEqual(14, face.GlyphCount);
        Assert.AreEqual(1000, face.UnitsPerEm);
        Assert.AreEqual("FuzzSans", face.FamilyName);
        Assert.AreEqual(400, face.Weight);
        (int CodePoint, int Glyph)[] mapping = [(0x20, 7), (0x41, 1), (0x42, 2), (0x43, 3), (0x61, 1), (0x63, 3), (0x66, 4), (0x69, 5), (0xC1, 9), (0x301, 8), (0x628, 10), (0xFB01, 6), (0x1F600, 3)];
        foreach ((int codePoint, int glyph) in mapping)
        {
            Assert.IsTrue(face.TryGetGlyph(codePoint, out ushort found), $"U+{codePoint:X4}");
            Assert.AreEqual(glyph, found, $"U+{codePoint:X4}");
        }

        Assert.IsFalse(face.TryGetGlyph(0x44, out _));
        Assert.IsTrue(face.TryGetGlyph(0x42, 0xFE0F, out ushort variant), "The format 14 mapping of U+0042 U+FE0F.");
        Assert.AreEqual(3, variant);
        Assert.IsTrue(face.TryGetGlyphByName("f_i", out ushort ligature), "post version 2 names glyph 6 f_i.");
        Assert.AreEqual(6, ligature);

        // The triangle of A, then the composite of A and the acute at (250, 700) whose points reach y = 850.
        GlyphOutline a = face.GetOutline(1);
        Assert.AreEqual(3, a.Path.PointCount);
        Assert.AreEqual(100f, a.Bounds.Left);
        Assert.AreEqual(500f, a.Bounds.Right);
        Assert.AreEqual(0f, a.Bounds.Top);
        Assert.AreEqual(700f, a.Bounds.Bottom);
        GlyphOutline composite = face.GetOutline(9);
        Assert.AreEqual(2, composite.Path.SubpathCount);
        Assert.AreEqual(850f, composite.Bounds.Bottom);
        Assert.AreEqual(700, face.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(600, face.GetGlyphMetrics(12).Advance, "Glyphs after the last long metric repeat its advance.");
        Assert.AreEqual(1000, face.GetGlyphMetrics(1, vertical: true).Advance);
    }

    [TestMethod]
    public void CffFont_DrawsTheSameTriangleForAAsTheTrueTypeFont()
    {
        FontFace cff = Face(FontFuzzFonts.Cff);
        FontFace truetype = Face(FontFuzzFonts.Full);

        Assert.AreEqual(FontOutlineFormat.Cff, cff.OutlineFormat);
        Assert.AreEqual(14, cff.GlyphCount);
        Assert.AreEqual(truetype.GetOutline(1).Bounds, cff.GetOutline(1).Bounds);
        Assert.AreEqual(3, cff.GetOutline(1).Path.PointCount);
        Assert.IsTrue(cff.TryGetGlyphByName("Aacute", out ushort accented));
        Assert.AreEqual(9, accented);
        Assert.IsTrue(cff.TryGetGlyphByCode(102, out ushort f));
        Assert.AreEqual(4, f);

        // Every glyph of the CFF seed has a charstring that the interpreter accepts: the hints, curves, subroutines, flex and arithmetic.
        // Glyphs 0 and 7 are empty.
        foreach (ushort glyph in FontProbe.SampleGlyphs(cff).Where(static g => g is not (0 or 7)))
        {
            Assert.IsFalse(cff.GetOutline(glyph).IsEmpty, $"glyph {glyph}");
        }
    }

    [TestMethod]
    public void OtherSeedFonts_HaveTheKindOfFaceTheyWereWrittenAs()
    {
        FontFace color = Face(FontFuzzFonts.Color);
        Assert.AreEqual(ColorGlyphFormats.ColrV0 | ColorGlyphFormats.ColrV1, color.ColorFormats);
        Assert.AreEqual(FontOutlineFormat.Cff2, Face(FontFuzzFonts.Cff2).OutlineFormat);
        FontFace bitmaps = Face(FontFuzzFonts.BitmapOnly);
        Assert.AreEqual(FontOutlineFormat.BitmapOnly, bitmaps.OutlineFormat);
        Assert.AreEqual(ColorGlyphFormats.Cbdt, bitmaps.ColorFormats);
        Assert.AreEqual(14, Face(FontFuzzFonts.Minimal).GlyphCount);
        Assert.AreEqual(14, Face(FontFuzzFonts.LegacyKern).GlyphCount);
    }

    [TestMethod]
    public void SeedFonts_AreWithoutFaults()
    {
        // A seed that is already damaged would make every campaign start from a font that the library repairs; only the fonts that are
        // damaged on purpose may report (none are). The CFF2, bitmap and colour seeds have tables that nothing reads yet.
        (string Name, byte[] Font)[] fonts =
        [
            ("Full", FontFuzzFonts.Full),
            ("LegacyKern", FontFuzzFonts.LegacyKern),
            ("Minimal", FontFuzzFonts.Minimal),
            ("Cff", FontFuzzFonts.Cff),
            ("Collection", FontFuzzFonts.Collection),
            ("Layout", ShapingLayoutInput.Build(ShapingLayoutInput.Pack(FontFuzzFonts.Gsub(), FontFuzzFonts.Gpos(), FontFuzzFonts.Gdef()))),
        ];
        foreach ((string name, byte[] font) in fonts)
        {
            Collector faults = new();
            foreach (FontFace face in FontFace.Load(font, new FontLoadOptions { Diagnostics = faults }))
            {
                StringBuilder log = new();
                FontProbe.Read(face, log);
                FontProbe.Shape(face, log);
            }

            Assert.IsEmpty(faults.Codes, name);
        }

        byte[][] bareCff = [CffSeeds.NameKeyed(), CffSeeds.NameKeyedWithRanges(), CffSeeds.NameKeyedWithSupplement(), CffSeeds.CidKeyed()];
        foreach (byte[] program in bareCff)
        {
            Collector faults = new();
            var face = FontFace.LoadCff(program, new FontLoadOptions { Diagnostics = faults });
            StringBuilder log = new();
            FontProbe.Read(face, log);
            Assert.IsEmpty(faults.Codes, "bare CFF seed");
        }
    }

    private sealed class Collector : IDiagnosticsSink
    {
        public List<string> Codes { get; } = [];

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            Codes.Add(diagnostic.Code.Value);
            return DiagnosticAction.Continue;
        }
    }
    [TestMethod]
    public void Collection_HasTwoFacesThatShareTheirOutlines()
    {
        IReadOnlyList<FontFace> faces = FontFace.Load(FontFuzzFonts.Collection);

        Assert.HasCount(2, faces);
        Assert.AreEqual(400, faces[0].Weight);
        Assert.AreEqual(700, faces[1].Weight);
        Assert.AreEqual(faces[0].GetOutline(9).Bounds, faces[1].GetOutline(9).Bounds);
        CollectionAssert.AreEqual(faces[0].GetTable(OpenTypeTag.Create("glyf")).ToArray(), faces[1].GetTable(OpenTypeTag.Create("glyf")).ToArray());
    }

    // ------------------------------------------------------------------ what the layout tables do

    [TestMethod]
    public void FullFont_ShapesWithEveryKindOfLookup()
    {
        FontFace face = Face(FontFuzzFonts.Full);

        // liga: f and i become glyph 6, which GDEF classes as a ligature.
        ShapedText ligature = Shape(face, "fi");
        CollectionAssert.AreEqual(new ushort[] { 6 }, ligature.GlyphIds.ToArray());
        Assert.IsTrue(ligature.Flags[0].HasFlag(GlyphFlags.Ligature));

        // ccmp: the composite becomes A and the acute; the acute is a mark that mark-to-base places 700 units above the baseline.
        ShapedText composed = Shape(face, "\u00C1");
        CollectionAssert.AreEqual(new ushort[] { 1, 8 }, composed.GlyphIds.ToArray());
        Assert.AreEqual(0, composed.Positions[1].XAdvance);
        Assert.AreEqual(-480, composed.Positions[1].XOffset);
        Assert.AreEqual(700, composed.Positions[1].YOffset);

        // kern: the pair of A and B is moved by -40 (the advance of A is 700).
        ShapedText kerned = Shape(face, "AB");
        CollectionAssert.AreEqual(new ushort[] { 1, 2 }, kerned.GlyphIds.ToArray());
        Assert.AreEqual(660, kerned.Positions[0].XAdvance);
        Assert.AreEqual(650, kerned.Positions[1].XAdvance);

        // calt: A B before C is a chained context whose lookup turns A into C; rclt then turns the B before a C into A (reverse chaining).
        CollectionAssert.AreEqual(new ushort[] { 3, 1, 3 }, Shape(face, "ABC").GlyphIds.ToArray());

        // Arabic joining (UAX #9 and ArabicShaping.txt: BEH joins on both sides): init, medi and fina turn three letters into glyphs 11, 12 and
        // 13 of the font, and a right-to-left item comes back in visual order, so the last letter comes first.
        ShapedText joined = Shape(face, "\u0628\u0628\u0628", TextDirection.RightToLeft, "arab");
        CollectionAssert.AreEqual(new ushort[] { 13, 12, 11 }, joined.GlyphIds.ToArray());
        CollectionAssert.AreEqual(new[] { 2, 1, 0 }, joined.Clusters.ToArray().Select(static c => (int)c).ToArray());

        // The cursive lookup of the seed gives glyph g of 10 to 13 the entry anchor (0, 100 * (g - 10)) and the exit anchor (600, 100 * (g - 10)).
        // Whatever the advances are, the exit anchor of a letter meets the entry anchor of the next letter in logical order, which is the
        // previous glyph in visual order: with the origin of a glyph at the sum of the advances before it plus its offset, the points coincide.
        int pen = 0;
        int[] originX = new int[joined.GlyphCount];
        for (int i = 0; i < joined.GlyphCount; i++)
        {
            originX[i] = pen + joined.Positions[i].XOffset;
            pen += joined.Positions[i].XAdvance;
        }

        for (int visual = 0; visual < joined.GlyphCount - 1; visual++)
        {
            int next = visual;
            int previous = visual + 1;
            int entryY = 100 * (joined.GlyphIds[next] - 10);
            int exitY = 100 * (joined.GlyphIds[previous] - 10);
            Assert.AreEqual(originX[previous] + 600, originX[next] + 0, $"x of the joint between glyphs {previous} and {next}");
            Assert.AreEqual(joined.Positions[previous].YOffset + exitY, joined.Positions[next].YOffset + entryY, $"y of the joint between glyphs {previous} and {next}");
        }

        // Two letters are an initial and a final form; a letter alone, or beside a space, is isolated.
        CollectionAssert.AreEqual(new ushort[] { 13, 11 }, Shape(face, "\u0628\u0628", TextDirection.RightToLeft, "arab").GlyphIds.ToArray());
        CollectionAssert.AreEqual(new ushort[] { 10 }, Shape(face, "\u0628", TextDirection.RightToLeft, "arab").GlyphIds.ToArray());
        CollectionAssert.AreEqual(new ushort[] { 10, 7, 10 }, Shape(face, "\u0628 \u0628", TextDirection.RightToLeft, "arab").GlyphIds.ToArray());
    }

    [TestMethod]
    public void LegacyKernFont_KernsThroughTheKernTable()
    {
        ShapedText kerned = Shape(Face(FontFuzzFonts.LegacyKern), "AB");

        Assert.AreEqual(650, kerned.Positions[0].XAdvance, "700 less the -50 of the kern table.");
    }

    [TestMethod]
    public void LayoutInput_BuildsTheFontOfTheFullSeed()
    {
        byte[] input = ShapingLayoutInput.Pack(FontFuzzFonts.Gsub(), FontFuzzFonts.Gpos(), FontFuzzFonts.Gdef());

        FontFace face = Face(ShapingLayoutInput.Build(input));

        CollectionAssert.AreEqual(FontFuzzFonts.Gsub(), face.GetTable(OpenTypeTag.Create("GSUB")).ToArray());
        CollectionAssert.AreEqual(FontFuzzFonts.Gpos(), face.GetTable(OpenTypeTag.Create("GPOS")).ToArray());
        CollectionAssert.AreEqual(FontFuzzFonts.Gdef(), face.GetTable(OpenTypeTag.Create("GDEF")).ToArray());
        CollectionAssert.AreEqual(new ushort[] { 6 }, Shape(face, "fi").GlyphIds.ToArray());
        Assert.AreEqual(660, Shape(face, "AB").Positions[0].XAdvance);
    }

    [TestMethod]
    [DataRow(new byte[0])]
    [DataRow(new byte[] { 0 })]
    [DataRow(new byte[] { 0xFF, 0xFF, 1, 2, 3 })]
    [DataRow(new byte[] { 0, 3, 1, 2, 3, 0, 9, 1, 2 })]
    public void LayoutInput_OfAnyLength_BuildsAFontThatLoadsWithoutLayoutTables(byte[] input)
    {
        byte[] font = ShapingLayoutInput.Build(input);

        FontFace face = Face(font);

        Assert.AreEqual(14, face.GlyphCount);
        Assert.IsNotEmpty(face.GetTable(OpenTypeTag.Create("kern")).ToArray(), "The legacy kern table stays in the font.");
    }

    // ------------------------------------------------------------------ bare CFF

    [TestMethod]
    public void CffSeeds_LoadWithTheCharsetsAndEncodingsTheyWereWrittenWith()
    {
        var nameKeyed = FontFace.LoadCff(CffSeeds.NameKeyed());
        Assert.AreEqual(7, nameKeyed.GlyphCount);
        Assert.IsTrue(nameKeyed.TryGetGlyphByName("A", out ushort a));
        Assert.AreEqual(1, a);
        Assert.IsTrue(nameKeyed.TryGetGlyphByCode(105, out ushort i));
        Assert.AreEqual(5, i);

        var ranges = FontFace.LoadCff(CffSeeds.NameKeyedWithRanges());
        Assert.IsTrue(ranges.TryGetGlyphByName("alpha", out ushort alpha));
        Assert.AreEqual(4, alpha);

        var supplemented = FontFace.LoadCff(CffSeeds.NameKeyedWithSupplement());
        Assert.IsTrue(supplemented.TryGetGlyphByCode(97, out ushort supplement));
        Assert.AreEqual(4, supplement, "The supplement maps code 97 to the glyph with the string 391.");

        var cid = FontFace.LoadCff(CffSeeds.CidKeyed());
        Assert.IsTrue(cid.TryGetGlyphByCid(3, out ushort glyph));
        Assert.AreEqual(3, glyph);
    }

    [TestMethod]
    public void CharstringLayout_PutsTheProgramsIntoGlyphsAndSubroutines()
    {
        byte[] input = CffCharstringsLayout.Pack(["50 100 0 rmoveto 200 700 rlineto 200 -700 rlineto endchar", "-107 callsubr endchar"], ["0 0 rmoveto 100 hlineto 100 vlineto return"], []);

        var face = FontFace.LoadCff(CffCharstringsLayout.Build(input));

        Assert.AreEqual(3, face.GlyphCount, ".notdef and the two glyphs.");
        Assert.AreEqual(new RectangleF(100, 0, 400, 700), face.GetOutline(1).Bounds);
        Assert.AreEqual(650, face.GetGlyphMetrics(1).Advance, "nominalWidthX 600 and the width operand 50.");
        Assert.IsFalse(face.GetOutline(2).IsEmpty, "The glyph that calls the local subroutine draws it.");
    }

    [TestMethod]
    [DataRow(new byte[0])]
    [DataRow(new byte[] { 7, 7, 7 })]
    [DataRow(new byte[] { 0, 0, 0, 200 })]
    [DataRow(new byte[] { 2, 1, 1, 255, 255, 255, 255, 255, 14 })]
    public void CharstringLayout_OfAnyLength_BuildsAFontThatLoads(byte[] input)
    {
        var face = FontFace.LoadCff(CffCharstringsLayout.Build(input));

        Assert.IsGreaterThanOrEqualTo(2, face.GlyphCount);
    }

    [TestMethod]
    public void Charstrings_Recursion_IsStoppedByTheLimits()
    {
        // A subroutine that calls itself: the interpreter must stop, and the glyph has no outline.
        byte[] input = CffCharstringsLayout.Pack(["-107 callsubr endchar"], ["-107 callsubr return"], []);

        var face = FontFace.LoadCff(CffCharstringsLayout.Build(input));

        Assert.IsTrue(face.GetOutline(1).IsEmpty);
    }

    // ------------------------------------------------------------------ the targets run

    [TestMethod]
    [DataRow("cff")]
    [DataRow("cff-charstrings")]
    [DataRow("sfnt")]
    [DataRow("shaping")]
    [DataRow("shaping-layout")]
    public void Seeds_AndTinyInputs_PassTheOracle(string name)
    {
        IFuzzTarget target = Target(name);
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[2], new byte[12], new byte[48], new byte[4096]];
        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{name}: {execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [DataRow("sfnt")]
    [DataRow("shaping")]
    public void FontTargets_AcceptTheirSeeds_AndReportNoFaceForGarbage(string name)
    {
        IFuzzTarget target = Target(name);

        foreach (ReadOnlyMemory<byte> seed in target.Seeds.Take(2))
        {
            FuzzExecution execution = Engine.RunInput(target, seed.Span);
            Assert.AreEqual(TextInput.Ok, execution.Result.Outcome, name);
            Assert.IsGreaterThan(0, execution.Result.Elements, name);
        }

        Assert.AreEqual(FontProbe.NoFace, Engine.RunInput(target, new byte[64]).Result.Outcome, name);
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [DataRow("cff")]
    [DataRow("cff-charstrings")]
    [DataRow("sfnt")]
    [DataRow("shaping")]
    [DataRow("shaping-layout")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        IFuzzTarget target = Target(name);

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261217, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, $"{name} found no new behaviour in 1,500 inputs.");
    }
}
