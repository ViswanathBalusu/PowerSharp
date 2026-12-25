// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// The Hangul, Thai and Lao shapers and emoji sequences (T12.08.07; FR-LYT-176, FR-LYT-177, FR-LYT-178; chapter 12 sections 6.10.1 to
/// 6.10.3).
/// </summary>
/// <remarks>
/// <para>
/// The synthetic faces are the bundled Noto Sans Hebrew with a <c>cmap</c> and <c>GSUB</c> the test writes byte by byte, so every
/// character maps to a Hebrew letter or point with ink and the expected glyph is the one the test put in the table; the lookups are the
/// ones the shapers of the scripts must select, so a feature that applied to the wrong jamo or a decomposition that was not made changes
/// the glyph sequence. The real-font tests use the bundled Noto Sans CJK SC (Hangul) and Noto Color Emoji; their expected glyphs come
/// from the <c>cmap</c> of the face, never from the shaper.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HangulThaiEmojiTests
{
    private static readonly Lazy<FontFace> s_hebrew = new(static () => FontFace.Load(TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes())[0]);

    private static readonly ScriptTag s_hangul = ScriptTag.FromScript(UnicodeScript.Hangul);
    private static readonly ScriptTag s_thai = ScriptTag.FromScript(UnicodeScript.Thai);
    private static readonly ScriptTag s_lao = ScriptTag.FromScript(UnicodeScript.Lao);
    private static readonly ScriptTag s_latin = ScriptTag.FromScript(UnicodeScript.Latin);

    private static ushort Ka => ShapingTestFaces.A;

    private static ushort Kb => ShapingTestFaces.B;

    private static ushort Kc => ShapingTestFaces.C;

    private static ushort Ke => ShapingTestFaces.E;

    private static ushort Kx => ShapingTestFaces.X;

    private static ushort Kl => ShapingTestFaces.Lig;

    #region Hangul

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_Jamo_ComposeToThePrecomposedSyllablesOfTheFace()
    {
        FontFace face = FontFace.Load(TestFontFiles.Get("Noto Sans CJK SC").ReadAllBytes())[0];
        Assert.IsTrue(face.TryGetGlyph(0xAC00, out ushort ga), "the face has the LV syllable");
        Assert.IsTrue(face.TryGetGlyph(0xAC01, out ushort gag), "the face has the LVT syllable");

        ShapedText lv = Shape(face, "\u1100\u1161", s_hangul);
        ShapedText lvt = Shape(face, "\u1100\u1161\u11A8", ScriptTag.Unspecified);
        ShapedText precomposed = Shape(face, "\uAC01", s_hangul);

        CollectionAssert.AreEqual(new[] { ga }, lv.GlyphIds.ToArray());
        CollectionAssert.AreEqual(new[] { gag }, lvt.GlyphIds.ToArray());
        AssertClusters(lvt, 0);
        CollectionAssert.AreEqual(new[] { gag }, precomposed.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_FaceWithoutSyllables_AppliesEachFeatureToTheJamoOfItsClassOnly()
    {
        // The three jamo share one glyph; each feature's lookup turns that glyph into another, so a jamo that carried the mask of a
        // feature of another class would come out with that class's glyph. The lookups are in the order tjmo, vjmo, ljmo.
        FontFace face = JamoFace(new Dictionary<int, int> { [0x1100] = Ka, [0x1161] = Ka, [0x11A8] = Ka });

        ShapedText shaped = Shape(face, "\u1100\u1161\u11A8", s_hangul);

        CollectionAssert.AreEqual(new[] { Kx, Kl, Kb }, shaped.GlyphIds.ToArray(), "ljmo turns the leading jamo into X, vjmo the vowel into Lig, tjmo the trailing jamo into B");
        AssertClusters(shaped, 0, 0, 0); // one syllable block is one cluster
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_PrecomposedSyllableTheFaceLacks_DecomposesToJamoThatTheFeaturesShape()
    {
        FontFace face = JamoFace(new Dictionary<int, int> { [0x1100] = Ka, [0x1161] = Ka, [0x11A8] = Ka });

        ShapedText shaped = Shape(face, "\uAC01", s_hangul);

        CollectionAssert.AreEqual(new[] { Kx, Kl, Kb }, shaped.GlyphIds.ToArray());
        AssertClusters(shaped, 0, 0, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_TrailingJamoWithoutASyllable_IsShapedWithTheJamoOfTheLvSyllable()
    {
        // The face has the LV syllable and not the LVT one. The features make jamo forms that fit each other, not a syllable, so the block is shaped from its three jamo.
        FontFace face = JamoFace(new Dictionary<int, int> { [0x1100] = Ka, [0x1161] = Ka, [0x11A8] = Ka, [0xAC00] = Kc });

        ShapedText shaped = Shape(face, "\u1100\u1161\u11A8", s_hangul);
        ShapedText precomposed = Shape(face, "\uAC00\u11A8", s_hangul);
        ShapedText open = Shape(face, "\uAC00\uAC00", s_hangul);

        CollectionAssert.AreEqual(new[] { Kx, Kl, Kb }, shaped.GlyphIds.ToArray());
        AssertClusters(shaped, 0, 0, 0);
        CollectionAssert.AreEqual(new[] { Kx, Kl, Kb }, precomposed.GlyphIds.ToArray());
        CollectionAssert.AreEqual(new[] { Kc, Kc }, open.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_TrailingJamoAndAFaceWithoutTheOtherJamo_KeepsTheLvSyllable()
    {
        FontFace face = JamoFace(new Dictionary<int, int> { [0x11A8] = Ka, [0xAC00] = Kc });

        ShapedText shaped = Shape(face, "\uAC00\u11A8", s_hangul);

        CollectionAssert.AreEqual(new[] { Kc, Kb }, shaped.GlyphIds.ToArray(), "the LV syllable keeps its glyph; tjmo shapes the trailing jamo");
        AssertClusters(shaped, 0, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_JamoOutsideASyllable_GetNoFormForABlock()
    {
        FontFace face = JamoFace(new Dictionary<int, int> { [0x1100] = Ka, [0x1161] = Ka, [0x11A8] = Ka, [0xAC00] = Kb, [0xAC01] = Kc });

        // A vowel and a trailing jamo alone, and each after a complete syllable.
        CollectionAssert.AreEqual(new[] { Ka }, Shape(face, "\u1161", s_hangul).GlyphIds.ToArray());
        CollectionAssert.AreEqual(new[] { Ka }, Shape(face, "\u11A8", s_hangul).GlyphIds.ToArray());
        CollectionAssert.AreEqual(new[] { Kc, Ka }, Shape(face, "\uAC01\u11A8", s_hangul).GlyphIds.ToArray());
        CollectionAssert.AreEqual(new[] { Kc, Ka }, Shape(face, "\uAC01\u1161", s_hangul).GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_ToneMark_StandsInFrontOfItsSyllable()
    {
        FontFace face = JamoFace(new Dictionary<int, int> { [0x1100] = Ka, [0x1161] = Ka, [0xAC01] = Kc, [0x302E] = Ke });

        ShapedText precomposed = Shape(face, "\uAC01\u302E\uAC01", s_hangul);
        ShapedText jamo = Shape(face, "\u1100\u1161\u302E", s_hangul);
        ShapedText alone = Shape(face, "\u302E", s_hangul);

        CollectionAssert.AreEqual(new[] { Ke, Kc, Kc }, precomposed.GlyphIds.ToArray());
        AssertClusters(precomposed, 0, 0, 2);
        CollectionAssert.AreEqual(new[] { Ke, Kx, Kl }, jamo.GlyphIds.ToArray());
        AssertClusters(jamo, 0, 0, 0);
        CollectionAssert.AreEqual(new[] { Ke }, alone.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_FillerTheFaceMaps_KeepsItsWidth()
    {
        FontFace face = JamoFace(new Dictionary<int, int> { [0x115F] = Kc, [0x1161] = Ka, [' '] = Ke });
        FontFace without = JamoFace(new Dictionary<int, int> { [0x1161] = Ka, [' '] = Ke });

        ShapedText shaped = Shape(face, "\u115F\u1161", s_hangul);
        ShapedText hidden = Shape(without, "\u115F\u1161", s_hangul);

        CollectionAssert.AreEqual(new[] { Kc, Kl }, shaped.GlyphIds.ToArray());
        Assert.IsGreaterThan(0, shaped.Positions[0].XAdvance);
        CollectionAssert.AreEqual(new[] { Ke, Kl }, hidden.GlyphIds.ToArray());
        Assert.AreEqual(0, hidden.Positions[0].XAdvance);
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_OldHangulJamo_GetTheFeaturesOfTheirClass()
    {
        // U+A960 is a leading jamo, U+D7B0 a vowel jamo, U+D7CB a trailing jamo, and U+115F, U+1160 the fillers: none has a syllable.
        FontFace face = JamoFace(new Dictionary<int, int> { [0xA960] = Ka, [0xD7B0] = Ka, [0xD7CB] = Ka, [0x115F] = Ka, [0x1160] = Ka });

        ShapedText shaped = Shape(face, "\uA960\uD7B0\uD7CB\u115F\u1160", s_hangul);

        CollectionAssert.AreEqual(new[] { Kx, Kl, Kb, Kx, Kl }, shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_CharactersThatAreNotJamo_GetNoFeature()
    {
        FontFace face = JamoFace(new Dictionary<int, int> { [0x1100] = Ka, ['a'] = Ka, [0x3131] = Ka });

        ShapedText shaped = Shape(face, "a\u3131\u1100", s_hangul);

        // A Latin letter and a compatibility jamo (U+3131 has no Hangul_Syllable_Type) keep their glyph.
        CollectionAssert.AreEqual(new[] { Ka, Ka, Kx }, shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_OtherScripts_DoNotUseTheHangulFeatures()
    {
        FontFace face = JamoFace(new Dictionary<int, int> { [0x1100] = Ka, [0x1161] = Ka, [0x11A8] = Ka });

        ShapedText shaped = Shape(face, "\u1100\u1161\u11A8", s_latin);

        CollectionAssert.AreEqual(new[] { Ka, Ka, Ka }, shaped.GlyphIds.ToArray(), "the default shaper does not ask for ljmo, vjmo and tjmo");
    }

    [TestMethod]
    [Requirement("FR-LYT-176")]
    public void Hangul_FaceWithoutTheFeatures_KeepsTheJamoGlyphs()
    {
        FontFace face = ShapingTestFaces.Build(new Dictionary<int, int> { [0x1100] = Ka, [0x1161] = Kb }, gsub: LayoutTestData.LayoutTable([("liga", [0])], [LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(Kc, Kx))]));

        ShapedText shaped = Shape(face, "\u1100\u1161", s_hangul);

        CollectionAssert.AreEqual(new[] { Ka, Kb }, shaped.GlyphIds.ToArray());
    }

    #endregion

    #region Thai and Lao

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_SaraAmTheFaceLacks_DecomposesToNikhahitAndSaraAa()
    {
        FontFace face = ThaiFace();

        ShapedText shaped = Shape(face, "\u0E01\u0E33", s_thai);

        CollectionAssert.AreEqual(new[] { Ka, Kc, Kb }, shaped.GlyphIds.ToArray(), "consonant, nikhahit, sara aa");
        AssertClusters(shaped, 0, 0, 0);
        Assert.AreEqual(0, shaped.Positions[1].XAdvance, "the nikhahit is a mark");
        Assert.IsGreaterThan(0, shaped.Positions[2].XAdvance, "sara aa is a spacing vowel");
        Assert.IsTrue(shaped.Flags[1].HasFlag(GlyphFlags.Mark));
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_ToneMarkBeforeSaraAm_ComesAfterTheNikhahit()
    {
        FontFace face = ThaiFace();

        ShapedText shaped = Shape(face, "\u0E01\u0E48\u0E33", s_thai);

        CollectionAssert.AreEqual(new[] { Ka, Kc, Kx, Kb }, shaped.GlyphIds.ToArray(), "consonant, nikhahit, tone mark, sara aa");
        AssertClusters(shaped, 0, 0, 0, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_SeveralSaraAm_AreDecomposedEach_WithTheirOwnClusters()
    {
        FontFace face = ThaiFace();

        ShapedText shaped = Shape(face, "\u0E01\u0E33\u0E01\u0E48\u0E33", s_thai);

        CollectionAssert.AreEqual(new[] { Ka, Kc, Kb, Ka, Kc, Kx, Kb }, shaped.GlyphIds.ToArray());
        AssertClusters(shaped, 0, 0, 0, 2, 2, 2, 2);
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_SaraAmTheFaceHas_IsDecomposedToo()
    {
        // The nikhahit has to stand under the tone mark, which one glyph for SARA AM after the tone mark cannot do.
        FontFace face = ShapingTestFaces.Build(new Dictionary<int, int> { [0x0E01] = Ka, [0x0E32] = Kb, [0x0E4D] = Kc, [0x0E33] = Kl, [0x0E48] = Kx });

        ShapedText shaped = Shape(face, "\u0E01\u0E48\u0E33", s_thai);

        CollectionAssert.AreEqual(new[] { Ka, Kc, Kx, Kb }, shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_SaraAmOfAFaceWithoutTheComponents_StaysOneGlyph()
    {
        FontFace face = ShapingTestFaces.Build(new Dictionary<int, int> { [0x0E01] = Ka, [0x0E32] = Kb, [0x0E33] = Kl });

        ShapedText shaped = Shape(face, "\u0E01\u0E33", s_thai);

        CollectionAssert.AreEqual(new[] { Ka, Kl }, shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_FaceWithoutTheComponents_LeavesSaraAmUnmapped()
    {
        FontFace face = ShapingTestFaces.Build(new Dictionary<int, int> { [0x0E01] = Ka, [0x0E32] = Kb });

        ShapedText shaped = Shape(face, "\u0E01\u0E33", s_thai);

        // Without a nikhahit glyph the decomposition would give two missing glyphs for one.
        CollectionAssert.AreEqual(new ushort[] { Ka, 0 }, shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_ScriptDetectedFromTheText_SelectsTheShaper()
    {
        FontFace face = ThaiFace();

        ShapedText shaped = Shape(face, "\u0E01\u0E33", ScriptTag.Unspecified);

        CollectionAssert.AreEqual(new[] { Ka, Kc, Kb }, shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_SaraAmInAnotherScript_IsLeftAlone()
    {
        FontFace face = ThaiFace();

        ShapedText shaped = Shape(face, "\u0E01\u0E33", s_latin);

        CollectionAssert.AreEqual(new ushort[] { Ka, 0 }, shaped.GlyphIds.ToArray(), "the default shaper does not decompose");
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Lao_SaraAmTheFaceLacks_DecomposesToNiggahitaAndSaraAa()
    {
        FontFace face = ShapingTestFaces.Build(new Dictionary<int, int> { [0x0E81] = Ka, [0x0EB2] = Kb, [0x0ECD] = Kc, [0x0EC8] = Kx });

        ShapedText plain = Shape(face, "\u0E81\u0EB3", s_lao);
        ShapedText toned = Shape(face, "\u0E81\u0EC8\u0EB3", s_lao);

        CollectionAssert.AreEqual(new[] { Ka, Kc, Kb }, plain.GlyphIds.ToArray());
        CollectionAssert.AreEqual(new[] { Ka, Kc, Kx, Kb }, toned.GlyphIds.ToArray(), "the niggahita goes before the tone mark");
        AssertClusters(toned, 0, 0, 0, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-177")]
    public void Thai_RightToLeftItem_KeepsTheLogicalOrderBeforeTheVisualOne()
    {
        // Thai is not right to left, but the shaper must not depend on the direction: the glyphs come out reversed as for any item.
        FontFace face = ThaiFace();

        ShapedText shaped = Shape(face, "\u0E01\u0E48\u0E33", s_thai, TextDirection.RightToLeft);

        CollectionAssert.AreEqual(new[] { Kb, Kx, Kc, Ka }, shaped.GlyphIds.ToArray());
    }

    #endregion

    #region Emoji

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_ZwjSequence_ShapesAsOneGlyphThroughTheFacesLigature()
    {
        // WOMAN, ZWJ, PERSONAL COMPUTER: a ccmp ligature, as colour emoji fonts have.
        FontFace face = EmojiFace(Ligature(Hebrew(0x05D3), Lig(1), Hebrew(0x05D2), Hebrew(0x05D4)));

        ShapedText shaped = Shape(face, "\U0001F469\u200D\U0001F4BB\U0001F469\u200D\U0001F4BB", ScriptTag.Unspecified);

        CollectionAssert.AreEqual(new[] { Lig(1), Lig(1) }, shaped.GlyphIds.ToArray());
        AssertClusters(shaped, 0, 5); // each sequence is one cluster of five UTF-16 units
        Assert.IsTrue(shaped.Flags.ToArray().All(static f => f.HasFlag(GlyphFlags.Ligature)));
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_ZwjSequenceWithoutLigature_FallsBackToItsComponents()
    {
        FontFace face = EmojiFace();

        ShapedText shaped = Shape(face, "\U0001F469\u200D\U0001F4BB", ScriptTag.Unspecified);

        AssertVisible(shaped, Hebrew(0x05D3), Hebrew(0x05D4));
        AssertClusters(shaped, 0, 0, 0); // the joiner is an invisible glyph of the same cluster
        Assert.AreEqual(0, shaped.Positions[1].XAdvance);
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_ModifierSequence_LigatureOrComponents()
    {
        // THUMBS UP SIGN and EMOJI MODIFIER FITZPATRICK TYPE-4.
        string text = "\U0001F44D\U0001F3FD";
        FontFace withLigature = EmojiFace(Ligature(Hebrew(0x05D5), Lig(2), Hebrew(0x05D6)));
        FontFace without = EmojiFace();

        ShapedText ligated = Shape(withLigature, text, ScriptTag.Unspecified);
        ShapedText components = Shape(without, text, ScriptTag.Unspecified);

        CollectionAssert.AreEqual(new[] { Lig(2) }, ligated.GlyphIds.ToArray());
        AssertClusters(ligated, 0);
        CollectionAssert.AreEqual(new[] { Hebrew(0x05D5), Hebrew(0x05D6) }, components.GlyphIds.ToArray());
        AssertClusters(components, 0, 0); // both characters are one cluster
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_FlagSequence_LigatureOrRegionalIndicators()
    {
        string text = "\U0001F1FA\U0001F1F8\U0001F1FA\U0001F1F8";
        FontFace withLigature = EmojiFace(Ligature(Hebrew(0x05D7), Lig(3), Hebrew(0x05D8)));
        FontFace without = EmojiFace();

        ShapedText ligated = Shape(withLigature, text, ScriptTag.Unspecified);
        ShapedText components = Shape(without, text, ScriptTag.Unspecified);

        CollectionAssert.AreEqual(new[] { Lig(3), Lig(3) }, ligated.GlyphIds.ToArray());
        AssertClusters(ligated, 0, 4);
        CollectionAssert.AreEqual(new[] { Hebrew(0x05D7), Hebrew(0x05D8), Hebrew(0x05D7), Hebrew(0x05D8) }, components.GlyphIds.ToArray());
        AssertClusters(components, 0, 0, 4, 4); // a flag is one cluster of two regional indicators
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_TagSequence_LigatureOrBaseFlagWithInvisibleTags()
    {
        // WAVING BLACK FLAG, tag g, b, e, n, g and CANCEL TAG (the flag of England).
        string text = "\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F";
        ushort[] tags = [Hebrew(0x05DA), Hebrew(0x05DB), Hebrew(0x05DC), Hebrew(0x05DE), Hebrew(0x05DA), Hebrew(0x05E0)];
        FontFace withLigature = EmojiFace(Ligature(Hebrew(0x05D9), Lig(4), tags));
        FontFace without = EmojiFace();

        ShapedText ligated = Shape(withLigature, text, ScriptTag.Unspecified);
        ShapedText components = Shape(without, text, ScriptTag.Unspecified);

        CollectionAssert.AreEqual(new[] { Lig(4) }, ligated.GlyphIds.ToArray());
        AssertClusters(ligated, 0);
        AssertVisible(components, Hebrew(0x05D9));
        Assert.AreEqual(7, components.GlyphCount, "the six tag characters stay as invisible glyphs");
        Assert.IsTrue(components.Clusters.ToArray().All(static c => c == 0), "one cluster");
        Assert.IsTrue(components.Positions.ToArray().Skip(1).All(static p => p.XAdvance == 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_KeycapSequence_ShapesAsOneGlyphThroughTheFacesLigature()
    {
        // 1, VARIATION SELECTOR-16, COMBINING ENCLOSING KEYCAP: the ligature is written for the fully-qualified sequence.
        FontFace face = EmojiFace(Ligature(Hebrew(0x05D0), Lig(5), Hebrew(0x05D1), Hebrew(0x05E9)));

        ShapedText shaped = Shape(face, "1\uFE0F\u20E3", ScriptTag.Unspecified);

        CollectionAssert.AreEqual(new[] { Lig(5) }, shaped.GlyphIds.ToArray());
        AssertClusters(shaped, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_KeycapSequenceWithoutLigature_CentresTheEnclosingKeycapOnTheBase()
    {
        FontFace face = EmojiFace();

        ShapedText shaped = Shape(face, "1\uFE0F\u20E3", ScriptTag.Unspecified);

        AssertVisible(shaped, Hebrew(0x05D0));
        Assert.AreEqual(Hebrew(0x05E9), shaped.GlyphIds[2], "the base, the invisible variation selector, the keycap");
        AssertClusters(shaped, 0, 0, 0);
        Assert.AreEqual(0, shaped.Positions[2].XAdvance, "the enclosing mark has no advance");
        Assert.IsLessThan(0, shaped.Positions[2].XOffset, "the keycap moves back over the base it follows");
        AssertCentred(face, shaped, 0, 2);
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_KeycapWithoutLigature_RightToLeft_IsCentredToo()
    {
        FontFace face = EmojiFace();

        ShapedText shaped = Shape(face, "#\u20E3", ScriptTag.Unspecified, TextDirection.RightToLeft);

        // Visual order: the keycap, the base. '#' maps to the same glyph as '1' in this face.
        CollectionAssert.AreEqual(new[] { Hebrew(0x05E9), Hebrew(0x05D0) }, shaped.GlyphIds.ToArray());
        AssertCentred(face, shaped, 1, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_KeycapPlacedByTheFace_IsNotMoved()
    {
        // A GPOS lookup that places the keycap itself (a mark-to-base attachment) wins over the fallback: here a single adjustment gives
        // the keycap an x offset of its own, which the fallback must keep.
        byte[] gpos = LayoutTestData.LayoutTable([("mark", [0])], [LayoutTestData.Lookup(1, 0, SingleAdjustment(Hebrew(0x05E9), 77))]);
        FontFace face = EmojiFace(gpos: gpos);

        ShapedText shaped = Shape(face, "1\u20E3", ScriptTag.Unspecified);

        Assert.AreEqual(77, shaped.Positions[1].XOffset);
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_NoKeycap_PositionsAreUntouched()
    {
        FontFace face = EmojiFace();

        ShapedText shaped = Shape(face, "\U0001F469\u200D\U0001F4BB", ScriptTag.Unspecified);

        Assert.IsTrue(shaped.Positions.ToArray().All(static p => p.XOffset == 0 && p.YOffset == 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_NotoColorEmoji_ShapesEverySequenceKindAsOneCluster()
    {
        FontFace face = FontFace.Load(TestFontFiles.Get("Noto Color Emoji").ReadAllBytes())[0];
        string[] sequences =
        [
            "1\uFE0F\u20E3", // keycap
            "\U0001F1FA\U0001F1F8", // flag
            "\U0001F468\u200D\U0001F469\u200D\U0001F467", // ZWJ family
            "\U0001F44D\U0001F3FD", // modifier
            "\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", // tag: the flag of England
            "\u2764\uFE0F\u200D\U0001F525", // ZWJ with a variation selector
        ];

        foreach (string sequence in sequences)
        {
            ShapedText shaped = Shape(face, sequence, ScriptTag.Unspecified);

            int[] visible = [.. Enumerable.Range(0, shaped.GlyphCount).Where(i => shaped.Positions[i].XAdvance > 0)];
            Assert.HasCount(1, visible, "one visible glyph for " + Describe(sequence));
            Assert.IsTrue(shaped.Clusters.ToArray().All(static c => c == 0), "one cluster for " + Describe(sequence));
            Assert.IsTrue(shaped.Flags[visible[0]].HasFlag(GlyphFlags.Ligature), "a ligature of the face for " + Describe(sequence));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-178")]
    public void Emoji_NotoColorEmoji_FlagKeepsTheClusterOfItsPositionInTheText()
    {
        FontFace face = FontFace.Load(TestFontFiles.Get("Noto Color Emoji").ReadAllBytes())[0];
        string text = "\U0001F44D\U0001F1FA\U0001F1F8\U0001F44D";

        ShapedText shaped = Shape(face, text, ScriptTag.Unspecified);

        Assert.IsTrue(face.TryGetGlyph(0x1F44D, out ushort thumbs));
        AssertClusters(shaped, 0, 2, 6);
        Assert.AreEqual(thumbs, shaped.GlyphIds[0]);
        Assert.AreEqual(thumbs, shaped.GlyphIds[2]);
        Assert.AreNotEqual(thumbs, shaped.GlyphIds[1]);
    }

    #endregion

    private static ShapedText Shape(FontFace face, string text, ScriptTag script, TextDirection direction = TextDirection.LeftToRight)
    {
        var request = new ShapingRequest(face, 12, direction, script, LanguageSystemTag.Default, false);
        return TextShaper.Shared.Shape(text, 0, text.Length, request);
    }

    private static void AssertClusters(ShapedText shaped, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, shaped.Clusters.ToArray());
    }

    private static string Describe(string text)
    {
        return string.Join(' ', text.EnumerateRunes().Select(static r => "U+" + r.Value.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>A face whose GSUB has the three Hangul features, in the order tjmo, vjmo, ljmo, each turning the glyph A into another.</summary>
    private static FontFace JamoFace(Dictionary<int, int> map)
    {
        byte[] gsub = LayoutTestData.LayoutTable(
            [("ljmo", [2]), ("vjmo", [1]), ("tjmo", [0])],
            [
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(Ka, Kb)),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(Ka, Kl)),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(Ka, Kx)),
            ]);
        return ShapingTestFaces.Build(map, gsub: gsub);
    }

    /// <summary>A face with a Thai consonant, sara aa, nikhahit and a tone mark, and no sara am.</summary>
    private static FontFace ThaiFace()
    {
        return ShapingTestFaces.Build(new Dictionary<int, int> { [0x0E01] = Ka, [0x0E32] = Kb, [0x0E4D] = Kc, [0x0E48] = Kx });
    }

    /// <summary>The glyph of a Hebrew character of the bundled font, which the synthetic faces use for emoji and joiners.</summary>
    private static ushort Hebrew(int codePoint)
    {
        Assert.IsTrue(s_hebrew.Value.TryGetGlyph(codePoint, out ushort glyph), "Noto Sans Hebrew maps U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        return glyph;
    }

    /// <summary>The glyph a ligature produces: the letters of the Hebrew final forms, one per number.</summary>
    private static ushort Lig(int number)
    {
        return Hebrew(0x05E0 + number);
    }

    private static Action<TableWriter> Ligature(ushort first, ushort ligature, params ushort[] others)
    {
        return ShapingTestFaces.Ligature(first, ligature, [.. others.Select(static g => (int)g)]);
    }

    /// <summary>
    /// A face for emoji sequences: '1' and '#' map to alef; U+FE0F to bet; ZWJ to gimel; the emoji, modifiers, regional indicators and
    /// tag characters to other Hebrew letters; the combining enclosing keycap to shin; and the space for the hidden glyphs. The
    /// ligatures given are lookups of <c>ccmp</c>.
    /// </summary>
    private static FontFace EmojiFace(Action<TableWriter>[]? ligatures = null, byte[]? gpos = null)
    {
        Dictionary<int, int> map = ShapingTestFaces.LatinMap(space: true);
        map['1'] = Hebrew(0x05D0);
        map['#'] = Hebrew(0x05D0);
        map[0xFE0F] = Hebrew(0x05D1);
        map[0x200D] = Hebrew(0x05D2);
        map[0x1F469] = Hebrew(0x05D3);
        map[0x1F4BB] = Hebrew(0x05D4);
        map[0x1F44D] = Hebrew(0x05D5);
        map[0x1F3FD] = Hebrew(0x05D6);
        map[0x1F1FA] = Hebrew(0x05D7);
        map[0x1F1F8] = Hebrew(0x05D8);
        map[0x1F3F4] = Hebrew(0x05D9);
        map[0xE0067] = Hebrew(0x05DA);
        map[0xE0062] = Hebrew(0x05DB);
        map[0xE0065] = Hebrew(0x05DC);
        map[0xE006E] = Hebrew(0x05DE);
        map[0xE007F] = Hebrew(0x05E0);
        map[0x20E3] = Hebrew(0x05E9);
        byte[]? gsub = ligatures is null || ligatures.Length == 0
            ? null
            : LayoutTestData.LayoutTable([("ccmp", [0])], [LayoutTestData.Lookup(4, 0, ligatures)]);
        return ShapingTestFaces.Build(map, gsub: gsub, gpos: gpos);
    }

    private static FontFace EmojiFace(Action<TableWriter> ligature)
    {
        return EmojiFace([ligature]);
    }

    /// <summary>A single positioning subtable (format 1) that adds an x placement to one glyph.</summary>
    private static Action<TableWriter> SingleAdjustment(ushort glyph, int xPlacement)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x0001, xPlacement & 0xFFFF);
            w.Here16(coverage, subtable);
            w.Coverage1(glyph);
        };
    }

    /// <summary>Asserts that the visible glyphs (those with an advance) are exactly the given ones, in order.</summary>
    private static void AssertVisible(ShapedText shaped, params ushort[] expected)
    {
        ushort[] visible = [.. Enumerable.Range(0, shaped.GlyphCount).Where(i => shaped.Positions[i].XAdvance > 0).Select(i => shaped.GlyphIds[i])];
        CollectionAssert.AreEqual(expected, visible);
    }

    /// <summary>
    /// Asserts that the ink of the keycap glyph is centred on the ink of the base glyph, in both directions, within a font unit: the
    /// pens are the sums of the advances in visual order, and each ink centre is the pen, the offset and the middle of the glyph bounds.
    /// </summary>
    private static void AssertCentred(FontFace face, ShapedText shaped, int baseIndex, int keycapIndex)
    {
        double[] centreX = new double[shaped.GlyphCount];
        double[] centreY = new double[shaped.GlyphCount];
        long pen = 0;
        for (int i = 0; i < shaped.GlyphCount; i++)
        {
            RectangleF bounds = face.GetGlyphMetrics(shaped.GlyphIds[i]).Bounds;
            centreX[i] = pen + shaped.Positions[i].XOffset + ((bounds.Left + bounds.Right) / 2.0);
            centreY[i] = shaped.Positions[i].YOffset + ((bounds.Top + bounds.Bottom) / 2.0);
            pen += shaped.Positions[i].XAdvance;
        }

        Assert.AreEqual(centreX[baseIndex], centreX[keycapIndex], 1.0, "horizontal centres");
        Assert.AreEqual(centreY[baseIndex], centreY[keycapIndex], 1.0, "vertical centres");
    }
}
