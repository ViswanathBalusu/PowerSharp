// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping.Shapers;

/// <summary>
/// The features and script versions of the Indic shaper (T12.08.04, FR-LYT-173): the feature sequence of the Microsoft Indic script
/// development specifications for the nine scripts, applied to fonts with the new script tags (<c>dev2</c>, <c>bng2</c>, ...) and to
/// fonts with the old ones (<c>deva</c>, <c>beng</c>, ...).
/// </summary>
/// <remarks>
/// <para>
/// The tests use the tables of the bundled Noto Sans Hebrew with a <c>cmap</c> and a <c>GSUB</c> written by the test (one synthetic
/// font per script and script version): the characters of a script map to the glyphs of their role (<see cref="Ka"/>,
/// <see cref="Sa"/>, <see cref="Ya"/>, <see cref="Ra"/>, <see cref="Virama"/>, <see cref="PreMatra"/>), and each feature maps a
/// sequence to a glyph that names its result: <c>rphf</c> turns Ra and virama into <see cref="Reph"/>, <c>half</c> Ka and virama into
/// <see cref="HalfKa"/>, <c>blwf</c> Ra and the virama into <see cref="BelowRa"/>, <c>pstf</c> Ya and the virama into
/// <see cref="PostYa"/>, <c>pref</c> Ra and the virama into <see cref="PrefRa"/>, <c>init</c> Ka into <see cref="InitKa"/>. A font of
/// the new specification writes the below-base, post-base and pre-base forms as virama and consonant, one of the old specification as
/// consonant and virama.
/// </para>
/// <para>
/// The expected glyphs are worked out by hand from the specifications: reph after the base; a half form for a consonant before the
/// base; below-base and post-base forms for the consonants after it, their halant consumed; a pre-base matra before the half forms;
/// <c>init</c> on the first syllable of every word; and the same glyphs from the font of either version.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class IndicShaperTests
{
    private const string BaseFont = "Noto Sans Hebrew";

    private const int Ka = 1;
    private const int Sa = 2;
    private const int Ya = 3;
    private const int Ra = 4;
    private const int Virama = 5;
    private const int PreMatra = 6;
    private const int Space = 7;
    private const int DottedCircle = 8;

    private const int Reph = 10;
    private const int HalfKa = 11;
    private const int BelowRa = 12;
    private const int PostYa = 13;
    private const int InitKa = 14;
    private const int PrefRa = 15;

    /// <summary>The characters of the nine scripts: Ka, Sa, Ya, Ra, the virama, and a matra written before its consonant (0 when the script has none).</summary>
    private static readonly Dictionary<string, ScriptSpec> s_scripts = new()
    {
        ["Devanagari"] = new(UnicodeScript.Devanagari, "dev2", "deva", 0x0915, 0x0938, 0x092F, 0x0930, 0x094D, 0x093F),
        ["Bengali"] = new(UnicodeScript.Bengali, "bng2", "beng", 0x0995, 0x09B8, 0x09AF, 0x09B0, 0x09CD, 0x09BF),
        ["Gurmukhi"] = new(UnicodeScript.Gurmukhi, "gur2", "guru", 0x0A15, 0x0A38, 0x0A2F, 0x0A30, 0x0A4D, 0x0A3F),
        ["Gujarati"] = new(UnicodeScript.Gujarati, "gjr2", "gujr", 0x0A95, 0x0AB8, 0x0AAF, 0x0AB0, 0x0ACD, 0),
        ["Oriya"] = new(UnicodeScript.Oriya, "ory2", "orya", 0x0B15, 0x0B38, 0x0B2F, 0x0B30, 0x0B4D, 0x0B47),
        ["Tamil"] = new(UnicodeScript.Tamil, "tml2", "taml", 0x0B95, 0x0BB8, 0x0BAF, 0x0BB0, 0x0BCD, 0x0BC6),
        ["Telugu"] = new(UnicodeScript.Telugu, "tel2", "telu", 0x0C15, 0x0C38, 0x0C2F, 0x0C30, 0x0C4D, 0),
        ["Kannada"] = new(UnicodeScript.Kannada, "knd2", "knda", 0x0C95, 0x0CB8, 0x0CAF, 0x0CB0, 0x0CCD, 0),
        ["Malayalam"] = new(UnicodeScript.Malayalam, "mlm2", "mlym", 0x0D15, 0x0D38, 0x0D2F, 0x0D30, 0x0D4D, 0x0D46),
    };

    private static readonly Dictionary<(string Script, bool Old, FormSet Forms, bool NewOrder), FontFace> s_faces = [];

    private static readonly Lock s_gate = new();

    private static readonly string[] s_basicOrder = ["rphf", "blwf", "half", "pstf", "init"];

    /// <summary>The features a synthetic font has.</summary>
    private enum FormSet
    {
        /// <summary><c>rphf</c>, <c>half</c>, <c>blwf</c> (Ra) and <c>pstf</c> (Ya).</summary>
        Basic,

        /// <summary>The features of <see cref="Basic"/> and <c>init</c>.</summary>
        WithInit,

        /// <summary><c>rphf</c>, <c>half</c> and <c>pref</c> (Ra).</summary>
        PreBaseRa,

        /// <summary>Only <c>init</c>.</summary>
        InitOnly,
    }

    #region Script versions

    [TestMethod]
    [Requirement("FR-LYT-173")]
    [DataRow("Devanagari")]
    [DataRow("Bengali")]
    [DataRow("Gurmukhi")]
    [DataRow("Gujarati")]
    [DataRow("Oriya")]
    [DataRow("Tamil")]
    [DataRow("Telugu")]
    [DataRow("Kannada")]
    [DataRow("Malayalam")]
    public void ScriptTag_OfTheFont_DecidesTheVersion(string name)
    {
        ScriptSpec spec = s_scripts[name];
        FontFace modern = Face(name, old: false, FormSet.Basic);
        FontFace legacy = Face(name, old: true, FormSet.Basic);

        var modernForms = new IndicFontForms(modern, Plan(modern, spec));
        var legacyForms = new IndicFontForms(legacy, Plan(legacy, spec));

        Assert.IsFalse(modernForms.IsOldSpec, spec.NewTag);
        Assert.IsTrue(legacyForms.IsOldSpec, spec.OldTag);
        Assert.AreEqual(SfntTestFonts.Tag(spec.NewTag), Plan(modern, spec).Gsub.ScriptTag);
        Assert.AreEqual(SfntTestFonts.Tag(spec.OldTag), Plan(legacy, spec).Gsub.ScriptTag);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    [DataRow("Devanagari")]
    [DataRow("Bengali")]
    [DataRow("Gurmukhi")]
    [DataRow("Gujarati")]
    [DataRow("Oriya")]
    [DataRow("Tamil")]
    [DataRow("Telugu")]
    [DataRow("Kannada")]
    [DataRow("Malayalam")]
    public void FormsOfTheFont_BothVersions_GiveTheSameGlyphs(string name)
    {
        ScriptSpec spec = s_scripts[name];
        string ka = Chars(spec.Ka);

        foreach (bool old in new[] { false, true })
        {
            string version = old ? spec.OldTag : spec.NewTag;

            // Telugu writes the reph only where a ZWJ asks for it (Unicode Standard section 12.7); the joiner is an invisible glyph then.
            bool joiner = name == "Telugu";
            string reph = joiner ? Chars(spec.Ra, spec.Virama, 0x200D, spec.Ka) : Chars(spec.Ra, spec.Virama, spec.Ka);
            AssertShaped(name, old, FormSet.Basic, reph, joiner ? [Space, Ka, Reph] : [Ka, Reph], version + ": the reph goes after the base");
            AssertShaped(name, old, FormSet.Basic, Chars(spec.Ka, spec.Virama, spec.Sa), [HalfKa, Sa], version + ": a half form before the base");
            AssertShaped(name, old, FormSet.Basic, Chars(spec.Ka, spec.Virama, spec.Ra), [Ka, BelowRa], version + ": below-base Ra");
            AssertShaped(name, old, FormSet.Basic, Chars(spec.Ka, spec.Virama, spec.Ya), [Ka, PostYa], version + ": post-base Ya");
            AssertShaped(name, old, FormSet.InitOnly, ka + ka, [InitKa, Ka], version + ": init on the first syllable of a word only");
            AssertShaped(name, old, FormSet.PreBaseRa, Chars(spec.Ka, spec.Virama, spec.Ra), [PrefRa, Ka], version + ": the pre-base form of Ra goes before the base");
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    [DataRow("Devanagari")]
    [DataRow("Bengali")]
    [DataRow("Gurmukhi")]
    [DataRow("Gujarati")]
    [DataRow("Oriya")]
    [DataRow("Tamil")]
    [DataRow("Telugu")]
    [DataRow("Kannada")]
    [DataRow("Malayalam")]
    public void OldFont_WithTheOrderOfTheNewSpecification_FindsNoBelowBaseForm(string name)
    {
        // The old specification tests the below-base form of consonant and virama: a lookup written for virama and consonant is no form.
        ScriptSpec spec = s_scripts[name];
        FontFace face = Face(name, old: true, FormSet.Basic, newOrder: true);

        ShapedText shaped = Shape(face, spec, Chars(spec.Ka, spec.Virama, spec.Ra));

        CollectionAssert.AreEqual(new[] { HalfKa, Ra }, Glyphs(shaped), "Ra is the base: Ka takes its half form");
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Telugu_RaAndViramaWithoutAJoiner_FormNoReph()
    {
        ScriptSpec spec = s_scripts["Telugu"];

        ShapedText shaped = Shape(Face("Telugu", old: false, FormSet.Basic), spec, Chars(spec.Ra, spec.Virama, spec.Ka));

        CollectionAssert.DoesNotContain(Glyphs(shaped), Reph);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void ConsonantViramaAndJoiner_WithoutAConsonantAfterThem_IsAHalfForm()
    {
        // Unicode Standard section 12.1: a ZWJ after the virama asks for the half form, also of a consonant that stands alone.
        AssertShaped("Devanagari", false, FormSet.Basic, "\u0915\u094D\u200D", [HalfKa, Space], "with the joiner, an invisible glyph");
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    [DataRow("Devanagari")]
    [DataRow("Bengali")]
    [DataRow("Gurmukhi")]
    [DataRow("Oriya")]
    [DataRow("Tamil")]
    [DataRow("Malayalam")]
    public void PreBaseMatra_BothVersions_GoesBeforeTheCluster(string name)
    {
        ScriptSpec spec = s_scripts[name];

        foreach (bool old in new[] { false, true })
        {
            string version = old ? spec.OldTag : spec.NewTag;
            AssertShaped(name, old, FormSet.Basic, Chars(spec.Ka, spec.PreMatra), [PreMatra, Ka], version + ": matra and consonant");
            AssertShaped(name, old, FormSet.Basic, Chars(spec.Ka, spec.Virama, spec.Sa, spec.PreMatra), [PreMatra, HalfKa, Sa], version + ": the matra goes before the half form");
            AssertShaped(name, old, FormSet.Basic, Chars(spec.Ka, spec.Virama, spec.Ya, spec.PreMatra), [PreMatra, Ka, PostYa], version + ": the matra goes before the cluster, the post-base form stays");
            AssertShaped(name, old, FormSet.Basic, Chars(spec.PreMatra), [PreMatra, DottedCircle], version + ": a matra without a base gets a dotted circle");
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    [DataRow("Devanagari")]
    [DataRow("Malayalam")]
    public void Reph_BothVersions_StaysBeforeThePreBaseMatraOfItsCluster(string name)
    {
        // Ra virama Ka matra: the reph forms, then goes after the base; the matra goes before the base.
        ScriptSpec spec = s_scripts[name];

        foreach (bool old in new[] { false, true })
        {
            AssertShaped(name, old, FormSet.Basic, Chars(spec.Ra, spec.Virama, spec.Ka, spec.PreMatra), [PreMatra, Ka, Reph], old ? spec.OldTag : spec.NewTag);
        }
    }

    #endregion

    #region The feature sequence

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Features_AreInTheOrderOfTheSpecification()
    {
        ScriptSpec spec = s_scripts["Devanagari"];
        FontFace face = Face("Devanagari", old: false, FormSet.WithInit);
        FeaturePlan plan = Plan(face, spec);

        string[] order = [.. plan.SubstitutionStages.Select(static stage => string.Join('+', stage.Lookups.Select(static l => Text(l.FeatureTag)).Distinct()))];

        // ccmp and locl first (the font has neither), an empty stage for the initial reordering, then each basic feature in a stage of its own.
        Assert.AreEqual(string.Empty, order[0]);
        Assert.AreEqual(string.Empty, order[1]);
        Assert.AreEqual("rphf", order.First(static s => s.Length > 0));
        CollectionAssert.AreEqual(s_basicOrder, order.Where(static s => s.Length > 0).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Features_OfTheShaper_AreRequestedInTheOrderOfChapter12()
    {
        FontFace face = Face("Devanagari", old: false, FormSet.WithInit);
        var plan = FeaturePlan.CreateDefault(face, ScriptTag.FromScript(UnicodeScript.Devanagari), LanguageSystemTag.Default, TextDirection.LeftToRight, false, IndicShaper.Instance.AddFeatures);

        // init is mask-based: the plan knows its mask because the font has it; the form features that need glyph marks have masks too.
        Assert.AreNotEqual(0u, plan.GetMask(IndicFeatureTags.Init));
        Assert.AreNotEqual(0u, plan.GetMask(IndicFeatureTags.Rphf));
        Assert.AreNotEqual(0u, plan.GetMask(IndicFeatureTags.Half));
        Assert.AreNotEqual(0u, plan.GetMask(IndicFeatureTags.Blwf));
        Assert.AreNotEqual(0u, plan.GetMask(IndicFeatureTags.Pstf));
        Assert.AreEqual(0u, plan.GetMask(IndicFeatureTags.Pref), "the font has no pref");
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void InitialReordering_FollowsCcmp()
    {
        // ccmp makes one glyph of Ka and the matra I, which only works when the matra still follows Ka: ccmp comes before the reordering.
        ScriptSpec spec = s_scripts["Devanagari"];
        FontFace face = Face("Devanagari", old: false, FormSet.InitOnly, ccmpLigature: true);

        ShapedText shaped = Shape(face, spec, Chars(spec.Ka, spec.PreMatra));

        CollectionAssert.AreEqual(new[] { Sa }, Glyphs(shaped));
    }

    #endregion

    #region init

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Init_AppliesToTheFirstSyllableOfEachWord()
    {
        ScriptSpec spec = s_scripts["Bengali"];
        string ka = Chars(spec.Ka);

        ShapedText shaped = Shape(Face("Bengali", old: false, FormSet.InitOnly), spec, ka + ka + " " + ka + ka + ka);

        CollectionAssert.AreEqual(new[] { InitKa, Ka, Space, InitKa, Ka, Ka }, Glyphs(shaped));
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Init_AppliesToAllTheGlyphsOfTheSyllable()
    {
        // Ka virama Sa is one syllable: all its glyphs take the mask of init, of which the lookup matches Ka only.
        ScriptSpec spec = s_scripts["Bengali"];
        string ka = Chars(spec.Ka);

        ShapedText shaped = Shape(Face("Bengali", old: false, FormSet.InitOnly), spec, ka + Chars(spec.Virama, spec.Sa) + ka);

        CollectionAssert.AreEqual(new[] { InitKa, Virama, Sa, Ka }, Glyphs(shaped));
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Init_ItemInTheMiddleOfAWord_DoesNotStartAWord()
    {
        ScriptSpec spec = s_scripts["Devanagari"];
        FontFace face = Face("Devanagari", old: false, FormSet.InitOnly);
        string ka = Chars(spec.Ka);
        string text = ka + ka;
        var script = ScriptTag.FromScript(spec.Script);
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, script, LanguageSystemTag.Default, false);

        ShapedText second = TextShaper.Shared.Shape(text, ka.Length, ka.Length, request);
        ShapedText first = TextShaper.Shared.Shape(text, 0, ka.Length, request);

        CollectionAssert.AreEqual(new[] { Ka }, Glyphs(second), "the item continues a word");
        CollectionAssert.AreEqual(new[] { InitKa }, Glyphs(first), "the item starts a word");
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Init_AfterAPunctuationMark_StartsAWord()
    {
        ScriptSpec spec = s_scripts["Devanagari"];
        FontFace face = Face("Devanagari", old: false, FormSet.InitOnly);
        string ka = Chars(spec.Ka);
        string text = "\u0964" + ka;
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.FromScript(spec.Script), LanguageSystemTag.Default, false);

        ShapedText shaped = TextShaper.Shared.Shape(text, 1, ka.Length, request);

        CollectionAssert.AreEqual(new[] { InitKa }, Glyphs(shaped), "the danda ends the word before");
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Init_FontWithoutTheFeature_LeavesTheBufferAlone()
    {
        var buffer = new ShapingBuffer(0, 1, TextDirection.LeftToRight, false);
        Assert.IsTrue(buffer.TryAdd(0x0915, 0));
        buffer.Info[0].Mask = FeaturePlan.GlobalMask;

        IndicShaper.MarkWordInitialSyllables(buffer, 0, default);

        Assert.AreEqual(FeaturePlan.GlobalMask, buffer.Info[0].Mask);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Init_MasksTheSyllablesThatStartAWord()
    {
        // Ka Ka space Ka matra-I NBSP-less text: syllables 0, 1 | space | 3, 4.
        var buffer = new ShapingBuffer(0, 6, TextDirection.LeftToRight, false);
        int[] text = [0x0915, 0x0915, 0x20, 0x0915, 0x093F, 0x0964];
        for (int i = 0; i < text.Length; i++)
        {
            Assert.IsTrue(buffer.TryAdd(text[i], i));
            buffer.Info[i].Mask = FeaturePlan.GlobalMask;
        }

        IndicShaper.MarkWordInitialSyllables(buffer, 4, default);

        uint[] masks = [.. buffer.Info.ToArray().Select(static i => i.Mask & 4)];
        CollectionAssert.AreEqual(new uint[] { 4, 0, 0, 4, 4, 0 }, masks);
    }

    #endregion

    #region Real face

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void NotoSansDevanagari_IsOfTheNewSpecification_AndShapesTheBasicSyllables()
    {
        FontFace face = FontFace.Load(TestFontFiles.Get("Noto Sans Devanagari").ReadAllBytes())[0];
        var script = ScriptTag.FromScript(UnicodeScript.Devanagari);
        var plan = FeaturePlan.CreateDefault(face, script, LanguageSystemTag.Default, TextDirection.LeftToRight, false, IndicShaper.Instance.AddFeatures);
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, script, LanguageSystemTag.Default, false);

        ShapedText ki = TextShaper.Shared.Shape("\u0915\u093F", 0, 2, request);
        ShapedText rka = TextShaper.Shared.Shape("\u0930\u094D\u0915", 0, 3, request);

        Assert.IsFalse(new IndicFontForms(face, plan).IsOldSpec);
        Assert.AreEqual(SfntTestFonts.Tag("dev2"), plan.Gsub.ScriptTag);
        Assert.HasCount(2, ki.GlyphIds.ToArray());
        Assert.IsTrue(face.TryGetGlyph(0x0915, out ushort ka));
        Assert.AreEqual(ka, ki.GlyphIds[1], "the I sign comes first, Ka second");
        Assert.HasCount(2, rka.GlyphIds.ToArray(), "Ra and virama form the reph, which follows Ka");
        Assert.AreEqual(ka, rka.GlyphIds[0]);
    }

    #endregion

    private static void AssertShaped(string name, bool old, FormSet forms, string text, int[] expected, string message)
    {
        ScriptSpec spec = s_scripts[name];
        ShapedText shaped = Shape(Face(name, old, forms), spec, text);

        CollectionAssert.AreEqual(expected, Glyphs(shaped), $"{name} {message}");
    }

    private static ShapedText Shape(FontFace face, ScriptSpec spec, string text)
    {
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.FromScript(spec.Script), LanguageSystemTag.Default, false);
        return TextShaper.Shared.Shape(text, 0, text.Length, request);
    }

    private static int[] Glyphs(ShapedText shaped)
    {
        return [.. shaped.GlyphIds.ToArray().Select(static g => (int)g)];
    }

    private static FeaturePlan Plan(FontFace face, ScriptSpec spec)
    {
        return FeaturePlan.CreateDefault(face, ScriptTag.FromScript(spec.Script), LanguageSystemTag.Default, TextDirection.LeftToRight, false, IndicShaper.Instance.AddFeatures);
    }

    private static string Chars(params int[] codePoints)
    {
        return string.Concat(codePoints.Select(static c => char.ConvertFromUtf32(c)));
    }

    private static string Text(uint tag)
    {
        return Encoding.ASCII.GetString([(byte)(tag >> 24), (byte)(tag >> 16), (byte)(tag >> 8), (byte)tag]);
    }

    #region Synthetic fonts

    private static FontFace Face(string name, bool old, FormSet forms, bool? newOrder = null, bool ccmpLigature = false)
    {
        bool modernOrder = newOrder ?? !old;
        lock (s_gate)
        {
            if (ccmpLigature)
            {
                return Build(name, old, forms, modernOrder, true);
            }

            if (!s_faces.TryGetValue((name, old, forms, modernOrder), out FontFace? face))
            {
                face = Build(name, old, forms, modernOrder, false);
                s_faces.Add((name, old, forms, modernOrder), face);
            }

            return face;
        }
    }

    private static FontFace Build(string name, bool old, FormSet forms, bool newOrder, bool ccmpLigature)
    {
        ScriptSpec spec = s_scripts[name];
        byte[] gsub = Gsub(old ? spec.OldTag : spec.NewTag, forms, newOrder, ccmpLigature);
        List<(string Tag, byte[] Data)> tables = [.. ReadTables(TestFontFiles.Get(BaseFont).ReadAllBytes()).Where(static t => t.Tag is not ("cmap" or "GSUB" or "GPOS" or "GDEF"))];
        List<(uint Start, uint End, uint Glyph)> groups =
        [
            .. new (int CodePoint, int Glyph)[]
            {
                (0x20, Space), (0x25CC, DottedCircle), (0x0964, 9), (spec.Ka, Ka), (spec.Sa, Sa), (spec.Ya, Ya), (spec.Ra, Ra), (spec.Virama, Virama),
                (spec.PreMatra, PreMatra),
            }
            .Where(static p => p.CodePoint != 0).OrderBy(static p => p.CodePoint).Select(static p => ((uint)p.CodePoint, (uint)p.CodePoint, (uint)p.Glyph)),
        ];
        tables.Add(("cmap", TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12, groups)))));
        tables.Add(("GSUB", gsub));
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        Assert.IsGreaterThan(40, faces[0].GlyphCount);
        return faces[0];
    }

    /// <summary>The GSUB of the class remarks: one script (<paramref name="scriptTag"/>) whose default language system has all the features.</summary>
    private static byte[] Gsub(string scriptTag, FormSet forms, bool newOrder, bool ccmpLigature)
    {
        var lookups = new List<Action<TableWriter, int>>();
        var features = new List<(string Tag, int[] Lookups)>();

        void Add(string feature, Action<TableWriter, int> lookup)
        {
            features.Add((feature, [lookups.Count]));
            lookups.Add(lookup);
        }

        if (ccmpLigature)
        {
            Add("ccmp", LayoutTestData.Lookup(4, 0, Ligature(Ka, PreMatra, Sa)));
        }

        switch (forms)
        {
            case FormSet.Basic:
                Add("rphf", LayoutTestData.Lookup(4, 0, Ligature(Ra, Virama, Reph)));
                Add("half", LayoutTestData.Lookup(4, 0, Ligature(Ka, Virama, HalfKa)));
                Add("blwf", LayoutTestData.Lookup(4, 0, newOrder ? Ligature(Virama, Ra, BelowRa) : Ligature(Ra, Virama, BelowRa)));
                Add("pstf", LayoutTestData.Lookup(4, 0, newOrder ? Ligature(Virama, Ya, PostYa) : Ligature(Ya, Virama, PostYa)));
                break;
            case FormSet.WithInit:
                Add("rphf", LayoutTestData.Lookup(4, 0, Ligature(Ra, Virama, Reph)));
                Add("half", LayoutTestData.Lookup(4, 0, Ligature(Ka, Virama, HalfKa)));
                Add("blwf", LayoutTestData.Lookup(4, 0, newOrder ? Ligature(Virama, Ra, BelowRa) : Ligature(Ra, Virama, BelowRa)));
                Add("pstf", LayoutTestData.Lookup(4, 0, newOrder ? Ligature(Virama, Ya, PostYa) : Ligature(Ya, Virama, PostYa)));
                Add("init", LayoutTestData.Lookup(1, 0, Single((Ka, InitKa))));
                break;
            case FormSet.PreBaseRa:
                Add("rphf", LayoutTestData.Lookup(4, 0, Ligature(Ra, Virama, Reph)));
                Add("half", LayoutTestData.Lookup(4, 0, Ligature(Ka, Virama, HalfKa)));
                Add("pref", LayoutTestData.Lookup(4, 0, newOrder ? Ligature(Virama, Ra, PrefRa) : Ligature(Ra, Virama, PrefRa)));
                break;
            default:
                Add("init", LayoutTestData.Lookup(1, 0, Single((Ka, InitKa))));
                break;
        }

        return LayoutTable(scriptTag, features, lookups);
    }

    /// <summary>A GSUB table with one script, whose default language system has all the features, in the order given.</summary>
    private static byte[] LayoutTable(string scriptTag, List<(string Tag, int[] Lookups)> features, List<Action<TableWriter, int>> lookups)
    {
        var w = new TableWriter();
        w.U16(1, 0);
        int scriptListField = w.Offset16();
        int featureListField = w.Offset16();
        int lookupListField = w.Offset16();

        w.Here16(scriptListField, 0);
        int scriptList = w.Position;
        w.U16(1);
        w.Tag(scriptTag);
        int scriptField = w.Offset16();
        w.Here16(scriptField, scriptList);
        int script = w.Position;
        int defaultField = w.Offset16();
        w.U16(0);
        w.Here16(defaultField, script);
        w.U16(0, 0xFFFF, features.Count);
        w.U16([.. Enumerable.Range(0, features.Count)]);

        w.Here16(featureListField, 0);
        int featureList = w.Position;
        w.U16(features.Count);
        var featureFields = new List<int>();
        foreach ((string tag, int[] _) in features)
        {
            w.Tag(tag);
            featureFields.Add(w.Offset16());
        }

        for (int i = 0; i < features.Count; i++)
        {
            w.Here16(featureFields[i], featureList);
            w.U16(0, features[i].Lookups.Length);
            w.U16(features[i].Lookups);
        }

        w.Here16(lookupListField, 0);
        int lookupList = w.Position;
        w.U16(lookups.Count);
        var lookupFields = new List<int>();
        for (int i = 0; i < lookups.Count; i++)
        {
            lookupFields.Add(w.Offset16());
        }

        for (int i = 0; i < lookups.Count; i++)
        {
            w.Here16(lookupFields[i], lookupList);
            lookups[i](w, w.Position);
        }

        return w.ToArray();
    }

    /// <summary>A single substitution subtable of format 2 with one glyph.</summary>
    private static Action<TableWriter> Single((int Glyph, int Substitute) pair)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(1, pair.Substitute);
            w.Here16(coverage, subtable);
            w.Coverage1(pair.Glyph);
        };
    }

    /// <summary>A ligature substitution subtable of one two-glyph ligature.</summary>
    private static Action<TableWriter> Ligature(int first, int second, int ligature)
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
            w.U16(ligature, 2, second);
        };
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

    #endregion

    /// <summary>The characters of a script for the synthetic fonts.</summary>
    private sealed record ScriptSpec(UnicodeScript Script, string NewTag, string OldTag, int Ka, int Sa, int Ya, int Ra, int Virama, int PreMatra);
}
