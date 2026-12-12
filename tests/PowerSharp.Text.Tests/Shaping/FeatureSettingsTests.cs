// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// The feature settings of a run (T12.04.06): optional ligatures off for <c>DisableLigatures</c> and non-zero character spacing
/// (FR-LYT-148), <c>smcp</c> for small caps (FR-LYT-152), <c>kern</c> under the kerning threshold and <c>vert</c> and <c>vrt2</c> in vertical
/// runs (FR-LYT-145).
/// </summary>
/// <remarks>
/// The face has the tables of the bundled Noto Sans Hebrew with a <c>cmap</c>, a <c>GSUB</c> and a <c>GPOS</c> written by the test, so every
/// expected glyph ID is the one the test put into a lookup. Characters: a = 1, b = 2, c = 3, d = 4, e = 5. GSUB lookups: 0 <c>liga</c> a b = 10;
/// 1 <c>clig</c> b c = 11; 2 <c>dlig</c> a c = 12; 3 <c>hlig</c> c b = 13; 4 <c>smcp</c> a, b, c = 20, 21, 22; 5 <c>vert</c> a = 30;
/// 6 <c>vrt2</c> b = 31; 7 <c>rlig</c> c d = 14; 8 <c>ccmp</c> e = 15. GPOS lookups: 0 <c>kern</c> and 1 <c>dist</c>, each adjusting the advance
/// of a. The script is Common (<c>DFLT</c>) unless a test says otherwise, because the test layout tables give <c>latn</c> only the language
/// system <c>TRK </c>.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FeatureSettingsTests
{
    private const string BaseFont = "Noto Sans Hebrew";

    private static readonly Dictionary<int, int> s_map = new() { ['a'] = 1, ['b'] = 2, ['c'] = 3, ['d'] = 4, ['e'] = 5 };
    private static readonly ScriptTag s_common = ScriptTag.Parse("Zyyy");
    private static readonly ScriptTag s_latin = ScriptTag.Parse("Latn");

    private static readonly (string Tag, int[] Lookups)[] s_gsubFeatures =
    [
        ("liga", [0]),
        ("clig", [1]),
        ("dlig", [2]),
        ("hlig", [3]),
        ("smcp", [4]),
        ("vert", [5]),
        ("vrt2", [6]),
        ("rlig", [7]),
        ("ccmp", [8]),
    ];

    private static readonly Lazy<FontFace> s_face = new(static () => Face(Gsub(s_gsubFeatures), Gpos()));

    [TestMethod]
    [Requirement("FR-LYT-148")]
    public void PlainRun_HasTheStandardLigatures()
    {
        ShapedText ab = Shape("ab", default);
        ShapedText bc = Shape("bc", default);

        AssertGlyphs(ab, 10);
        AssertGlyphs(bc, 11);
    }

    [TestMethod]
    [Requirement("FR-LYT-148")]
    public void DisableLigatures_SwitchesOffLigaAndClig_ButNotRligOrCcmp()
    {
        var settings = new FeatureSettings { DisableLigatures = true };

        AssertGlyphs(Shape("ab", settings), 1, 2);
        AssertGlyphs(Shape("bc", settings), 2, 3);
        AssertGlyphs(Shape("cd", settings), 14); // rlig c d
        AssertGlyphs(Shape("e", settings), 15); // ccmp e
    }

    [TestMethod]
    [Requirement("FR-LYT-148")]
    [DataRow(0.5f)]
    [DataRow(-1.0f)]
    [DataRow(0.01f)]
    public void NonZeroCharacterSpacing_SwitchesOffTheOptionalLigatures(float spacing)
    {
        var settings = new FeatureSettings { CharacterSpacing = Length.FromPoints(spacing) };

        Assert.IsFalse(settings.AreLigaturesEnabled);
        AssertGlyphs(Shape("ab", settings), 1, 2);
        AssertGlyphs(Shape("bc", settings), 2, 3);
        AssertGlyphs(Shape("cd", settings), 14);
        AssertGlyphs(Shape("e", settings), 15);
    }

    [TestMethod]
    [Requirement("FR-LYT-148")]
    public void ZeroCharacterSpacing_KeepsTheLigatures()
    {
        var settings = new FeatureSettings { CharacterSpacing = Length.Zero };

        Assert.IsTrue(settings.AreLigaturesEnabled);
        Assert.IsTrue(default(FeatureSettings).AreLigaturesEnabled);
        AssertGlyphs(Shape("ab", settings), 10);
        AssertGlyphs(Shape("ab", new FeatureSettings { CharacterSpacing = Length.FromPoints(-0.0) }), 10);
    }

    [TestMethod]
    [Requirement("FR-LYT-148")]
    public void DisableLigatures_LeavesDligAndHligOff_AndTurnsThemOffWhenAShaperAsksForThem()
    {
        // The default plan has neither dlig nor hlig; a script shaper (or a later feature request) that adds them gets them off too.
        var settings = new FeatureSettings { DisableLigatures = true };
        FeaturePlanBuilder on = DefaultBuilder();
        on.AddFeature(Tag("dlig"));
        on.AddFeature(Tag("hlig"));
        FeaturePlanBuilder off = DefaultBuilder();
        off.AddFeature(Tag("dlig"));
        off.AddFeature(Tag("hlig"));
        settings.Apply(off, 12);

        FeaturePlan withLigatures = on.Build(s_face.Value, s_common, LanguageSystemTag.Default);
        FeaturePlan withoutLigatures = off.Build(s_face.Value, s_common, LanguageSystemTag.Default);

        AssertLookups(withLigatures.SubstitutionStages[2], 0, 1, 2, 3, 7);
        AssertLookups(withoutLigatures.SubstitutionStages[2], 7);
        AssertLookups(withoutLigatures.SubstitutionStages[0], 8);
    }

    [TestMethod]
    [Requirement("FR-LYT-148")]
    public void RequiredFeatureOfTheLanguageSystem_SurvivesDisableLigatures()
    {
        // In latn/TRK the first feature of the table, liga, is the required feature of the language system, so it is not optional there.
        var settings = new FeatureSettings { DisableLigatures = true };

        ShapedText turkish = Shape("ab", settings, s_latin, LanguageSystemTag.FromLanguage("tr"));

        AssertGlyphs(turkish, 10);
    }

    [TestMethod]
    [Requirement("FR-LYT-152")]
    public void SmallCaps_TurnsSmcpOn_OnlyWhenAsked()
    {
        AssertGlyphs(Shape("ca", default), 3, 1);
        AssertGlyphs(Shape("ca", new FeatureSettings { SmallCaps = true }), 22, 20);
        AssertGlyphs(Shape("ca", new FeatureSettings { SmallCaps = false }), 3, 1);
    }

    [TestMethod]
    [Requirement("FR-LYT-152")]
    public void SmallCaps_JoinTheStageOfTheStandardLigatures_InLookupOrder()
    {
        FeaturePlan plan = new FeatureSettings { SmallCaps = true }.CreatePlan(s_face.Value, s_common, LanguageSystemTag.Default, TextDirection.LeftToRight, false, 12);

        AssertLookups(plan.SubstitutionStages[2], 0, 1, 4, 7);
        Assert.AreEqual(Tag("smcp"), plan.SubstitutionStages[2].Lookups.Single(static l => l.LookupIndex == 4).FeatureTag);
        Assert.AreEqual(FeaturePlan.GlobalMask, plan.SubstitutionStages[2].Lookups.Single(static l => l.LookupIndex == 4).Mask);

        // The ligature lookup comes first, so a ligature of letters keeps them from becoming small capitals; a run alone of ab is one glyph.
        AssertGlyphs(Shape("ab", new FeatureSettings { SmallCaps = true }), 10);
    }

    [TestMethod]
    [Requirement("FR-LYT-152")]
    public void SmallCaps_InAFaceWithoutSmcp_ChangesNothing()
    {
        FontFace face = Face(Gsub([("liga", [0]), ("clig", [1])]), null);

        ShapedText shaped = Shape("ca", new FeatureSettings { SmallCaps = true }, face: face);

        AssertGlyphs(shaped, 3, 1);
        Assert.IsFalse(FeatureSettings.SupportsSmallCaps(face, s_common, LanguageSystemTag.Default));
    }

    [TestMethod]
    [Requirement("FR-LYT-152")]
    public void SupportsSmallCaps_TellsWhetherTheFaceHasSmcpForTheScriptAndLanguage()
    {
        FontFace withoutSmcp = Face(Gsub([("liga", [0]), ("ccmp", [1])]), null);
        FontFace withoutGsub = Face(null, null);

        Assert.IsTrue(FeatureSettings.SupportsSmallCaps(s_face.Value, s_common, LanguageSystemTag.Default));
        Assert.IsTrue(FeatureSettings.SupportsSmallCaps(s_face.Value, ScriptTag.Unspecified, LanguageSystemTag.Default));
        Assert.IsTrue(FeatureSettings.SupportsSmallCaps(s_face.Value, s_latin, LanguageSystemTag.FromLanguage("tr")), "latn/TRK has smcp");
        Assert.IsFalse(FeatureSettings.SupportsSmallCaps(s_face.Value, s_latin, LanguageSystemTag.Default), "latn has no default language system");
        Assert.IsFalse(FeatureSettings.SupportsSmallCaps(withoutSmcp, s_common, LanguageSystemTag.Default));
        Assert.IsFalse(FeatureSettings.SupportsSmallCaps(withoutSmcp, s_latin, LanguageSystemTag.FromLanguage("tr")), "liga is required there, smcp is absent");
        Assert.IsFalse(FeatureSettings.SupportsSmallCaps(withoutGsub, s_common, LanguageSystemTag.Default));
        Assert.ThrowsExactly<ArgumentNullException>(() => FeatureSettings.SupportsSmallCaps(null!, s_common, LanguageSystemTag.Default));
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    [DataRow(null, 12f, true)]
    [DataRow(null, 0.5f, true)]
    [DataRow(0f, 12f, false)]
    [DataRow(12f, 12f, true)]
    [DataRow(12f, 12.01f, true)]
    [DataRow(12f, 11.99f, false)]
    [DataRow(4000f, 72f, false)]
    [DataRow(-1f, 12f, false)]
    [DataRow(13.37f, 13.37f, true)]
    [DataRow(13.38f, 13.37f, false)]
    public void KerningThreshold_AppliesFromTheThresholdSizeUp(float? threshold, float emSize, bool expected)
    {
        var settings = new FeatureSettings { KerningMinSize = threshold is { } points ? Length.FromPoints(points) : null };

        Assert.AreEqual(expected, settings.IsKerningEnabled(emSize));
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void Kern_FollowsTheThresholdInTheGposStage_AndLeavesTheOtherPositioningFeatures()
    {
        FeaturePlan plain = default(FeatureSettings).CreatePlan(s_face.Value, s_common, LanguageSystemTag.Default, TextDirection.LeftToRight, false, 11);
        FeaturePlan below = new FeatureSettings { KerningMinSize = Length.FromPoints(12) }.CreatePlan(s_face.Value, s_common, LanguageSystemTag.Default, TextDirection.LeftToRight, false, 11);
        FeaturePlan at = new FeatureSettings { KerningMinSize = Length.FromPoints(12) }.CreatePlan(s_face.Value, s_common, LanguageSystemTag.Default, TextDirection.LeftToRight, false, 12);
        FeaturePlan off = new FeatureSettings { KerningMinSize = Length.Zero }.CreatePlan(s_face.Value, s_common, LanguageSystemTag.Default, TextDirection.LeftToRight, false, 40);

        AssertLookups(plain.PositioningStages[0], 0, 1);
        AssertLookups(below.PositioningStages[0], 1); // dist stays
        AssertLookups(at.PositioningStages[0], 0, 1);
        AssertLookups(off.PositioningStages[0], 1);
        Assert.AreEqual(Tag("kern"), plain.PositioningStages[0].Lookups[0].FeatureTag);

        // Substitution is not touched by the kerning threshold.
        AssertLookups(off.SubstitutionStages[2], 0, 1, 7);
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void Shape_UsesTheEmSizeOfTheRequestForTheKerningThreshold()
    {
        // The shaped glyphs do not depend on kerning (positioning joins with GPOS); the request must still shape with every threshold.
        var settings = new FeatureSettings { KerningMinSize = Length.FromPoints(12) };

        AssertGlyphs(Shape("ab", settings, emSize: 11), 10);
        AssertGlyphs(Shape("ab", settings, emSize: 12), 10);
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void VerticalRuns_ApplyVertAndVrt2_AndHorizontalRunsDoNot()
    {
        ShapedText horizontal = Shape("acb", default);
        ShapedText vertical = Shape("acb", default, vertical: true);

        AssertGlyphs(horizontal, 1, 3, 2);
        AssertGlyphs(vertical, 30, 3, 31); // vert a, vrt2 b
        Assert.IsTrue(vertical.IsVertical);
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    [Requirement("FR-LYT-148")]
    public void VerticalRuns_KeepTheirAlternates_WhenLigaturesAreOff_AndWithSmallCaps()
    {
        // Lookup order inside the stage: smcp (4) acts on a before vert (5) can, so the small capital stays.
        ShapedText noLigatures = Shape("acb", new FeatureSettings { DisableLigatures = true }, vertical: true);
        ShapedText smallCaps = Shape("acb", new FeatureSettings { SmallCaps = true }, vertical: true);

        AssertGlyphs(noLigatures, 30, 3, 31);
        AssertGlyphs(smallCaps, 20, 22, 21);
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void Request_DefaultFeatures_AreThePlainRun()
    {
        var withDefault = new ShapingRequest(s_face.Value, 12, TextDirection.LeftToRight, s_common, LanguageSystemTag.Default, false);
        var explicitDefault = new ShapingRequest(s_face.Value, 12, TextDirection.LeftToRight, s_common, LanguageSystemTag.Default, false, default);

        Assert.AreEqual(withDefault, explicitDefault);
        Assert.AreEqual(default, withDefault.Features);
        Assert.AreNotEqual(withDefault, withDefault with { Features = new FeatureSettings { SmallCaps = true } });
        Assert.IsNull(default(FeatureSettings).KerningMinSize);
    }

    private static ShapedText Shape(string text, FeatureSettings settings, ScriptTag? script = null, LanguageSystemTag language = default, bool vertical = false, float emSize = 12, FontFace? face = null)
    {
        var request = new ShapingRequest(face ?? s_face.Value, emSize, TextDirection.LeftToRight, script ?? s_common, language, vertical, settings);
        return TextShaper.Shared.Shape(text, 0, text.Length, request);
    }

    private static FeaturePlanBuilder DefaultBuilder()
    {
        var builder = new FeaturePlanBuilder();
        FeaturePlan.AddDefaultFeatures(builder, TextDirection.LeftToRight, false, null);
        return builder;
    }

    private static void AssertGlyphs(ShapedText shaped, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, shaped.GlyphIds.ToArray().Select(static glyph => (int)glyph).ToArray());
    }

    private static void AssertLookups(FeatureStage stage, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, stage.Lookups.Select(static l => (int)l.LookupIndex).ToArray(), "stage " + stage.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static uint Tag(string text)
    {
        return SfntTestFonts.Tag(text.PadRight(4));
    }

    /// <summary>A GSUB with the lookups 0 to 8 of the class remarks, under the given features.</summary>
    private static byte[] Gsub((string Tag, int[] Lookups)[] features)
    {
        Action<TableWriter, int>[] lookups =
        [
            LayoutTestData.Lookup(4, 0, Ligature(1, [2], 10)),
            LayoutTestData.Lookup(4, 0, Ligature(2, [3], 11)),
            LayoutTestData.Lookup(4, 0, Ligature(1, [3], 12)),
            LayoutTestData.Lookup(4, 0, Ligature(3, [2], 13)),
            LayoutTestData.Lookup(1, 0, Single([1, 2, 3], [20, 21, 22])),
            LayoutTestData.Lookup(1, 0, Single([1], [30])),
            LayoutTestData.Lookup(1, 0, Single([2], [31])),
            LayoutTestData.Lookup(4, 0, Ligature(3, [4], 14)),
            LayoutTestData.Lookup(1, 0, Single([5], [15])),
        ];
        return LayoutTestData.LayoutTable(features, lookups);
    }

    private static byte[] Gpos()
    {
        return LayoutTestData.LayoutTable(
            [("kern", [0]), ("dist", [1])],
            [LayoutTestData.Lookup(1, 0, SinglePosition(1, -50)), LayoutTestData.Lookup(1, 0, SinglePosition(1, 30))]);
    }

    /// <summary>A single substitution subtable of format 2: each glyph of the coverage to the substitute at its index.</summary>
    private static Action<TableWriter> Single(int[] glyphs, int[] substitutes)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(substitutes.Length).U16(substitutes);
            w.Here16(coverage, subtable);
            w.Coverage1(glyphs);
        };
    }

    /// <summary>A ligature substitution subtable of one ligature: <paramref name="first"/> followed by <paramref name="rest"/> becomes <paramref name="ligature"/>.</summary>
    private static Action<TableWriter> Ligature(int first, int[] rest, int ligature)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int setField = w.Offset16();
            w.Here16(coverage, subtable);
            w.Coverage1(first);
            w.Here16(setField, subtable);
            int set = w.Position;
            w.U16(1);
            int ligatureField = w.Offset16();
            w.Here16(ligatureField, set);
            w.U16(ligature, rest.Length + 1).U16(rest);
        };
    }

    /// <summary>A single positioning subtable of format 1 that adds an x advance to one glyph.</summary>
    private static Action<TableWriter> SinglePosition(int glyph, int xAdvance)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x0004, xAdvance & 0xFFFF);
            w.Here16(coverage, subtable);
            w.Coverage1(glyph);
        };
    }

    private static FontFace Face(byte[]? gsub, byte[]? gpos)
    {
        List<(string Tag, byte[] Data)> tables = [.. ReadTables(TestFontFiles.Get(BaseFont).ReadAllBytes()).Where(static t => t.Tag is not ("cmap" or "GSUB" or "GPOS" or "GDEF"))];
        List<(uint Start, uint End, uint Glyph)> groups = [.. s_map.OrderBy(static p => p.Key).Select(static p => ((uint)p.Key, (uint)p.Key, (uint)p.Value))];
        tables.Add(("cmap", TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12, groups)))));
        if (gsub is not null)
        {
            tables.Add(("GSUB", gsub));
        }

        if (gpos is not null)
        {
            tables.Add(("GPOS", gpos));
        }

        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        Assert.IsGreaterThan(31, faces[0].GlyphCount);
        return faces[0];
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
}
