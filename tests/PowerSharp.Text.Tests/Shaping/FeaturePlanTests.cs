// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// Script, language system and feature selection (T12.04.02, FR-LYT-144, FR-LYT-145): the language system chosen per table with the
/// <c>DFLT</c> and default-language fallbacks, required features, and the lookups collected per stage of the default feature plan.
/// </summary>
/// <remarks>
/// The expected script, language system and lookup indexes of the bundled Noto Sans and Noto Sans Devanagari were read from their
/// <c>GSUB</c> and <c>GPOS</c> script and feature lists with a separate dump tool and are written here as literals; the synthetic tables
/// are written by the test, so their expected lookups are the ones the test put into them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FeaturePlanTests
{
    private static readonly uint s_dflt = Tag("DFLT");
    private static readonly uint s_dfltLanguage = Tag("dflt");

    [TestMethod]
    [Requirement("FR-LYT-144")]
    [Requirement("FR-LYT-145")]
    public void Turkish_SelectsTrk_AndAppliesItsRequiredFeature()
    {
        // The 'latn' script of the table has only 'TRK ', whose required feature is feature 0 ('abcd', lookup 2), which no stage asks for.
        FontFace face = SyntheticFace(LayoutTestData.LayoutTable([("abcd", [2]), ("liga", [0]), ("ccmp", [1])], [Single(), Single(), Single()]));

        FeaturePlan plan = Plan(face, "Latn", LanguageSystemTag.FromLanguage("tr-TR"));

        Assert.AreEqual(new LanguageSystemSelection(Tag("latn"), Tag("TRK")), plan.Gsub);
        AssertLookups(plan.SubstitutionStages[0], 1, 2); // ccmp and the required feature
        AssertLookups(plan.SubstitutionStages[1]);
        AssertLookups(plan.SubstitutionStages[2], 0); // liga
        Assert.IsTrue(plan.SubstitutionStages.SelectMany(static s => s.Lookups).All(static l => l.Mask == FeaturePlan.GlobalMask));
        Assert.AreEqual(Tag("abcd"), plan.SubstitutionStages[0].Lookups[1].FeatureTag);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void Turkish_ByOpenTypeTag_SelectsTrk()
    {
        FontFace face = SyntheticFace(LayoutTestData.LayoutTable([("ccmp", [0])], [Single()]));

        FeaturePlan plan = Plan(face, "Latn", LanguageSystemTag.FromOpenTypeTag(OpenTypeTag.Create("TRK ")));

        Assert.AreEqual(new LanguageSystemSelection(Tag("latn"), Tag("TRK")), plan.Gsub);
        AssertLookups(plan.SubstitutionStages[0], 0); // ccmp and the required feature, which is ccmp too, merged
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void RequiredFeature_JoinsTheStageOfItsFeature_AndCannotBeDisabled()
    {
        // In 'TRK ' feature 0 ('liga', lookup 1) is required; in 'DFLT' it is an ordinary feature.
        FontFace face = SyntheticFace(LayoutTestData.LayoutTable([("liga", [1]), ("ccmp", [0])], [Single(), Single()]));

        FeaturePlan turkish = PlanWithout(face, "Latn", LanguageSystemTag.FromLanguage("tr"), "liga");
        FeaturePlan common = PlanWithout(face, string.Empty, LanguageSystemTag.Default, "liga");

        AssertLookups(turkish.SubstitutionStages[0], 0);
        AssertLookups(turkish.SubstitutionStages[2], 1); // the required liga stays in the stage of liga
        Assert.AreEqual(new LanguageSystemSelection(s_dflt, s_dfltLanguage), common.Gsub);
        AssertLookups(common.SubstitutionStages[0], 0);
        AssertLookups(common.SubstitutionStages[2]); // a disabled ordinary feature is left out
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void ScriptWithoutTheLanguage_AndWithoutDefaultLanguageSystem_ContributesNothing()
    {
        // 'latn' has only 'TRK '; a Latin item in German finds neither 'DEU ' nor a default language system there, and does not fall
        // back to 'DFLT' because the script itself was found.
        FontFace face = SyntheticFace(LayoutTestData.LayoutTable([("ccmp", [0])], [Single()]));

        FeaturePlan plan = Plan(face, "Latn", LanguageSystemTag.FromLanguage("de"));

        Assert.AreEqual(new LanguageSystemSelection(Tag("latn"), 0), plan.Gsub);
        Assert.IsFalse(plan.Gsub.Found);
        Assert.IsTrue(plan.SubstitutionStages.All(static s => s.Lookups.Count == 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void Serbian_SelectsSrb_InNotoSans()
    {
        FontFace face = Font("Noto Sans");

        FeaturePlan serbian = Plan(face, "Cyrl", LanguageSystemTag.FromLanguage("sr-Cyrl-RS"));
        FeaturePlan russian = Plan(face, "Cyrl", LanguageSystemTag.FromLanguage("ru"));

        // cyrl/SRB: ccmp [2,3,5,6] and locl [18,19]; cyrl/dflt: locl [18]; liga [41] in both.
        Assert.AreEqual(new LanguageSystemSelection(Tag("cyrl"), Tag("SRB")), serbian.Gsub);
        Assert.AreEqual(new LanguageSystemSelection(Tag("cyrl"), Tag("SRB")), serbian.Gpos);
        AssertLookups(serbian.SubstitutionStages[0], 2, 3, 5, 6, 18, 19);
        AssertLookups(serbian.SubstitutionStages[2], 41);
        Assert.AreEqual(new LanguageSystemSelection(Tag("cyrl"), s_dfltLanguage), russian.Gsub);
        AssertLookups(russian.SubstitutionStages[0], 2, 3, 5, 6, 18);
        Assert.HasCount(3, serbian.SubstitutionStages);

        // GPOS, one stage: kern [0,3,2], mark [4..11], mkmk [12..15].
        Assert.HasCount(1, serbian.PositioningStages);
        AssertLookups(serbian.PositioningStages[0], 0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void FontWithoutTheRequestedLanguageSystem_UsesTheDefaultLanguageSystem()
    {
        // Noto Sans has no 'TRK ' (its 'latn' has APPH, CAT, IPPH, MAH, MOL, NAV and ROM).
        FontFace face = Font("Noto Sans");

        FeaturePlan plan = Plan(face, "Latn", LanguageSystemTag.FromLanguage("tr"));

        Assert.AreEqual(new LanguageSystemSelection(Tag("latn"), s_dfltLanguage), plan.Gsub);
        Assert.AreEqual(new LanguageSystemSelection(Tag("latn"), s_dfltLanguage), plan.Gpos);
        AssertLookups(plan.SubstitutionStages[0], 2, 3, 5, 6); // ccmp; latn/dflt has no locl
        AssertLookups(plan.SubstitutionStages[2], 41);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void FontWithoutTheScript_UsesDflt()
    {
        FontFace face = Font("Noto Sans");

        FeaturePlan plan = Plan(face, "Deva", LanguageSystemTag.FromLanguage("hi"));

        Assert.AreEqual(new LanguageSystemSelection(s_dflt, s_dfltLanguage), plan.Gsub);
        Assert.AreEqual(new LanguageSystemSelection(s_dflt, s_dfltLanguage), plan.Gpos);
        AssertLookups(plan.SubstitutionStages[0], 2, 3, 5, 6);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void Devanagari_PrefersDev2_OverDeva()
    {
        FontFace face = Font("Noto Sans Devanagari");

        var plan = FeaturePlan.CreateDefault(face, ScriptTag.Parse("Deva"), LanguageSystemTag.Default, TextDirection.LeftToRight, false, IndicFeatures);
        var marathi = FeaturePlan.CreateDefault(face, ScriptTag.Parse("Deva"), LanguageSystemTag.FromLanguage("mr"), TextDirection.LeftToRight, false, IndicFeatures);

        // dev2/dflt: blwf [112] (deva/dflt has [111]), rkrf [104,105] (deva has none); dev2/MAR: locl [96], rkrf [104..107].
        Assert.AreEqual(new LanguageSystemSelection(Tag("dev2"), s_dfltLanguage), plan.Gsub);
        Assert.AreEqual(new LanguageSystemSelection(Tag("dev2"), s_dfltLanguage), plan.Gpos);
        AssertLookups(plan.SubstitutionStages[0]);
        AssertLookups(plan.SubstitutionStages[1], 104, 105, 112);
        Assert.AreEqual(new LanguageSystemSelection(Tag("dev2"), Tag("MAR")), marathi.Gsub);
        AssertLookups(marathi.SubstitutionStages[0], 96);
        AssertLookups(marathi.SubstitutionStages[1], 104, 105, 106, 107, 112);

        // GPOS dev2/dflt: dist [2,3,4,5] and mark [20..27]; abvm and blwm are not default features.
        AssertLookups(plan.PositioningStages[0], 2, 3, 4, 5, 20, 21, 22, 23, 24, 25, 26, 27);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void Devanagari_FontWithOnlyDeva_UsesDeva()
    {
        FontFace face = SyntheticFace(Layout(
            [("deva", [0], [])],
            [("blwf", [0])],
            1));

        var plan = FeaturePlan.CreateDefault(face, ScriptTag.Parse("deva"), LanguageSystemTag.Default, TextDirection.LeftToRight, false, IndicFeatures);

        Assert.AreEqual(new LanguageSystemSelection(Tag("deva"), s_dfltLanguage), plan.Gsub);
        AssertLookups(plan.SubstitutionStages[1], 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void FontWithNeitherTheScriptNorDflt_ContributesNothing()
    {
        FontFace face = SyntheticFace(Layout([("cyrl", [0], [])], [("ccmp", [0])], 1));

        FeaturePlan plan = Plan(face, "Latn", LanguageSystemTag.Default);

        Assert.AreEqual(default, plan.Gsub);
        Assert.AreEqual(default, plan.Gpos, "the face has no GPOS");
        Assert.IsTrue(plan.SubstitutionStages.All(static s => s.Lookups.Count == 0));
        Assert.HasCount(1, plan.PositioningStages);
        Assert.IsEmpty(plan.PositioningStages[0].Lookups);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void LanguageSystems_AreTriedInOrder()
    {
        // 'MAR ' is not in this table but 'SAN ' is: the second tag of the item is used.
        FontFace face = SyntheticFace(Layout(
            [("dev2", [0], [("NEP ", -1, [0, 1]), ("SAN ", 1, [0])])],
            [("ccmp", [0]), ("locl", [1])],
            2));

        var plan = FeaturePlan.CreateDefault(face, ScriptTag.Parse("Deva"), LanguageSystemTag.FromOpenTypeTag(OpenTypeTag.Create("MAR ")), TextDirection.LeftToRight, false);
        var sanskrit = FeaturePlan.CreateDefault(face, ScriptTag.Parse("Deva"), LanguageSystemTag.FromLanguage("sa"), TextDirection.LeftToRight, false);

        Assert.AreEqual(new LanguageSystemSelection(Tag("dev2"), s_dfltLanguage), plan.Gsub);
        AssertLookups(plan.SubstitutionStages[0], 0);
        Assert.AreEqual(new LanguageSystemSelection(Tag("dev2"), Tag("SAN")), sanskrit.Gsub);
        AssertLookups(sanskrit.SubstitutionStages[0], 0, 1); // ccmp and the required locl
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void RightToLeft_AddsRtlm_WithItsOwnMask()
    {
        FontFace face = Font("Noto Sans");

        var rtl = FeaturePlan.CreateDefault(face, ScriptTag.Parse("Latn"), LanguageSystemTag.Default, TextDirection.RightToLeft, false);
        FeaturePlan ltr = Plan(face, "Latn", LanguageSystemTag.Default);

        // rtlm [42] joins stage 0 with a mask of its own; the left-to-right plan has no rtlm.
        uint mask = rtl.GetMask(Tag("rtlm"));
        Assert.AreNotEqual(0u, mask);
        Assert.AreNotEqual(FeaturePlan.GlobalMask, mask);
        AssertLookups(rtl.SubstitutionStages[0], 2, 3, 5, 6, 42);
        Assert.AreEqual(mask, rtl.SubstitutionStages[0].Lookups.Single(static l => l.LookupIndex == 42).Mask);
        Assert.AreEqual(0u, ltr.GetMask(Tag("rtlm")));
        AssertLookups(ltr.SubstitutionStages[0], 2, 3, 5, 6);
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void Vertical_AddsVertAndVrt2()
    {
        FontFace face = Font("Noto Sans CJK SC");

        var vertical = FeaturePlan.CreateDefault(face, ScriptTag.Parse("Hani"), LanguageSystemTag.Default, TextDirection.LeftToRight, true);
        FeaturePlan horizontal = Plan(face, "Hani", LanguageSystemTag.Default);

        // hani/dflt: ccmp [2,3,4,5]; calt [30], liga [32]; vert [45,47,48], vrt2 [45].
        Assert.AreEqual(new LanguageSystemSelection(Tag("hani"), s_dfltLanguage), vertical.Gsub);
        AssertLookups(vertical.SubstitutionStages[0], 2, 3, 4, 5);
        AssertLookups(vertical.SubstitutionStages[2], 30, 32, 45, 47, 48);
        AssertLookups(horizontal.SubstitutionStages[2], 30, 32);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    [DataRow("zh-TW", "ZHT ")]
    [DataRow("zh-HK", "ZHH ")]
    [DataRow("zh", "ZHS ")]
    [DataRow("ja", "JAN ")]
    [DataRow("ko", "KOR ")]
    public void Chinese_Japanese_Korean_SelectTheirLanguageSystems(string language, string expected)
    {
        FontFace face = Font("Noto Sans CJK SC");

        FeaturePlan plan = Plan(face, "Hani", LanguageSystemTag.FromLanguage(language));

        Assert.AreEqual(new LanguageSystemSelection(Tag("hani"), Tag(expected)), plan.Gsub);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void Shaper_DetectsTheScriptOfTheItem()
    {
        Assert.AreEqual(ScriptTag.Parse("Cyrl"), TextShaper.DetectScript("(1 Жж)"));
        Assert.AreEqual(ScriptTag.Parse("Deva"), TextShaper.DetectScript("ँक"), "a leading Inherited mark is skipped");
        Assert.AreEqual(ScriptTag.Parse("Zyyy"), TextShaper.DetectScript("123 ()"));
        Assert.AreEqual(ScriptTag.Parse("Zyyy"), TextShaper.DetectScript(string.Empty));
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void Builder_StagesFollowThePauses()
    {
        FontFace face = SyntheticFace(Layout(
            [("latn", [0, 1, 2, 3], [])],
            [("aaaa", [3]), ("bbbb", [2, 0]), ("cccc", [1]), ("dddd", [0])],
            4));
        var builder = new FeaturePlanBuilder();
        builder.AddFeature(Tag("bbbb"));
        builder.AddFeature(Tag("dddd"), FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(Tag("aaaa"));
        builder.AddGsubPause();
        builder.AddGsubPause();
        builder.AddFeature(Tag("cccc"));
        builder.AddFeature(Tag("eeee"));

        FeaturePlan plan = builder.Build(face, ScriptTag.Parse("Latn"), LanguageSystemTag.Default);

        Assert.HasCount(4, plan.SubstitutionStages);
        uint dddd = plan.GetMask(Tag("dddd"));
        Assert.AreEqual(2u, dddd, "the first bit after the global one");

        // Lookup 0 comes from bbbb (global) and dddd (its own bit): one entry with both bits.
        AssertLookups(plan.SubstitutionStages[0], 0, 2);
        Assert.AreEqual(FeaturePlan.GlobalMask | dddd, plan.SubstitutionStages[0].Lookups[0].Mask);
        Assert.AreEqual(Tag("bbbb"), plan.SubstitutionStages[0].Lookups[0].FeatureTag);
        AssertLookups(plan.SubstitutionStages[1], 3);
        Assert.IsEmpty(plan.SubstitutionStages[2].Lookups);
        AssertLookups(plan.SubstitutionStages[3], 1);
        Assert.AreEqual(0u, plan.GetMask(Tag("eeee")), "a feature the face lacks has no mask");
    }

    [TestMethod]
    [Requirement("FR-LYT-145")]
    public void Builder_InvalidLookupsAreLeftOut()
    {
        // Feature 'ccmp' names lookup 0 (valid) and lookup 1 (an unknown lookup type 0, reported and dropped).
        FontFace face = SyntheticFace(Layout([("latn", [0], [])], [("ccmp", [0, 1])], 1, invalidLookups: 1));

        FeaturePlan plan = Plan(face, "Latn", LanguageSystemTag.Default);

        AssertLookups(plan.SubstitutionStages[0], 0);
    }

    private static void IndicFeatures(FeaturePlanBuilder builder)
    {
        builder.AddFeature(Tag("rkrf"));
        builder.AddFeature(Tag("blwf"), FeatureFlags.None);
    }

    private static FeaturePlan Plan(FontFace face, string script, LanguageSystemTag language)
    {
        ScriptTag tag = script.Length == 0 ? ScriptTag.Unspecified : ScriptTag.Parse(script);
        return FeaturePlan.CreateDefault(face, tag, language, TextDirection.LeftToRight, false);
    }

    private static FeaturePlan PlanWithout(FontFace face, string script, LanguageSystemTag language, string disabled)
    {
        var builder = new FeaturePlanBuilder();
        FeaturePlan.AddDefaultFeatures(builder, TextDirection.LeftToRight, false, null);
        builder.DisableFeature(Tag(disabled));
        return builder.Build(face, script.Length == 0 ? ScriptTag.Unspecified : ScriptTag.Parse(script), language);
    }

    private static void AssertLookups(FeatureStage stage, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, stage.Lookups.Select(static l => (int)l.LookupIndex).ToArray(), "stage " + stage.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static uint Tag(string text)
    {
        return SfntTestFonts.Tag(text.PadRight(4));
    }

    /// <summary>A single substitution lookup (type 1, format 1) of glyph 1.</summary>
    private static Action<TableWriter, int> Single()
    {
        return LayoutTestData.Lookup(1, 0, static w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            w.Here16(coverage, subtable);
            w.Coverage1(1);
        });
    }

    /// <summary>
    /// Writes a GSUB with the given scripts (sorted by the caller), each with a default language system (feature indexes, or none) and
    /// language systems (tag, required feature index or -1, feature indexes); the features; and <paramref name="lookupCount"/> single
    /// substitutions followed by <paramref name="invalidLookups"/> lookups of the undefined type 0.
    /// </summary>
    private static byte[] Layout(
        (string Tag, int[]? Default, (string Tag, int Required, int[] Features)[] Languages)[] scripts,
        (string Tag, int[] Lookups)[] features,
        int lookupCount,
        int invalidLookups = 0)
    {
        var w = new TableWriter();
        w.U16(1, 0);
        int scriptListField = w.Offset16();
        int featureListField = w.Offset16();
        int lookupListField = w.Offset16();

        w.Here16(scriptListField, 0);
        int scriptList = w.Position;
        w.U16(scripts.Length);
        var scriptFields = new List<int>();
        foreach ((string tag, _, _) in scripts)
        {
            w.Tag(tag);
            scriptFields.Add(w.Offset16());
        }

        for (int i = 0; i < scripts.Length; i++)
        {
            w.Here16(scriptFields[i], scriptList);
            int script = w.Position;
            int defaultField = w.Offset16();
            w.U16(scripts[i].Languages.Length);
            var languageFields = new List<int>();
            foreach ((string tag, _, _) in scripts[i].Languages)
            {
                w.Tag(tag);
                languageFields.Add(w.Offset16());
            }

            if (scripts[i].Default is { } defaults)
            {
                w.Here16(defaultField, script);
                w.U16(0, 0xFFFF, defaults.Length).U16(defaults);
            }

            for (int j = 0; j < scripts[i].Languages.Length; j++)
            {
                (_, int required, int[] indexes) = scripts[i].Languages[j];
                w.Here16(languageFields[j], script);
                w.U16(0, required < 0 ? 0xFFFF : required, indexes.Length).U16(indexes);
            }
        }

        w.Here16(featureListField, 0);
        int featureList = w.Position;
        w.U16(features.Length);
        var featureFields = new List<int>();
        foreach ((string tag, _) in features)
        {
            w.Tag(tag);
            featureFields.Add(w.Offset16());
        }

        for (int i = 0; i < features.Length; i++)
        {
            w.Here16(featureFields[i], featureList);
            w.U16(0, features[i].Lookups.Length).U16(features[i].Lookups);
        }

        w.Here16(lookupListField, 0);
        int lookupList = w.Position;
        int total = lookupCount + invalidLookups;
        w.U16(total);
        var lookupFields = new List<int>();
        for (int i = 0; i < total; i++)
        {
            lookupFields.Add(w.Offset16());
        }

        for (int i = 0; i < total; i++)
        {
            w.Here16(lookupFields[i], lookupList);
            if (i < lookupCount)
            {
                Single()(w, w.Position);
            }
            else
            {
                w.U16(0, 0, 0);
            }
        }

        return w.ToArray();
    }

    private static FontFace Font(string family)
    {
        return Load(TestFontFiles.Get(family).ReadAllBytes());
    }

    /// <summary>A face with the tables of the bundled Noto Sans Hebrew but its layout tables, and the given GSUB.</summary>
    private static FontFace SyntheticFace(byte[] gsub)
    {
        byte[] font = TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes();
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new List<(string Tag, byte[] Data)>(count + 1);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            if (tag is not ("GSUB" or "GPOS" or "GDEF"))
            {
                tables.Add((tag, font.AsSpan(offset, length).ToArray()));
            }
        }

        tables.Add(("GSUB", gsub));
        return Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables));
    }

    private static FontFace Load(byte[] data)
    {
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(data, new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        return faces[0];
    }
}
