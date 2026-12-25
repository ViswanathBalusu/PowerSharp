// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// The syllables and reordering of the Indic shaper (T12.08.03, FR-LYT-173): character classes, syllable identification, base consonant
/// and reph, pre-base matras, halants, pre-base forms and dotted circles, for Devanagari, Bengali, Tamil and Malayalam.
/// </summary>
/// <remarks>
/// <para>
/// Most tests run the reordering on a buffer whose glyph IDs are the code points, with a face stand-in that says which consonant forms
/// exist; the effect of a basic shaping feature is simulated by joining two glyphs into one, as a ligature substitution does. The
/// expected orders are worked out by hand from the rules of the Microsoft Indic script development specifications (initial reordering:
/// reph first, pre-base matras before the half forms; final reordering: pre-base matra after the last explicit halant, reph by its
/// class), not from the code.
/// </para>
/// <para>The real-font tests use the bundled Noto Sans Devanagari; their expected glyphs come from its <c>cmap</c>.</para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class IndicReorderingTests
{
    private static readonly IndicMasks s_masks = new(Rphf: 2, Half: 4, Pref: 8, Blwf: 16, Pstf: 32);

    private static readonly ScriptTag s_devanagari = ScriptTag.FromScript(UnicodeScript.Devanagari);

    private static readonly IndicSyllableType[] s_clusterSpaceVowel =
    [
        IndicSyllableType.Consonant, IndicSyllableType.Consonant, IndicSyllableType.Consonant, IndicSyllableType.Consonant,
        IndicSyllableType.NonIndic, IndicSyllableType.Vowel, IndicSyllableType.Vowel,
    ];

    #region Character classes

    [TestMethod]
    [Requirement("FR-LYT-173")]
    [DataRow(0x0915, (int)IndicCategory.Consonant, (int)IndicPosition.BaseConsonant)]
    [DataRow(0x0930, (int)IndicCategory.Ra, (int)IndicPosition.BeforePostscript)] // Devanagari reph: BeforePostscript
    [DataRow(0x093F, (int)IndicCategory.Matra, (int)IndicPosition.BeforeHalf)]
    [DataRow(0x094D, (int)IndicCategory.Halant, (int)IndicPosition.End)]
    [DataRow(0x093C, (int)IndicCategory.Nukta, (int)IndicPosition.End)]
    [DataRow(0x0902, (int)IndicCategory.SyllableModifier, (int)IndicPosition.End)]
    [DataRow(0x0905, (int)IndicCategory.Vowel, (int)IndicPosition.BaseConsonant)]
    [DataRow(0x0951, (int)IndicCategory.Vedic, (int)IndicPosition.End)]
    [DataRow(0x0952, (int)IndicCategory.Anudatta, (int)IndicPosition.End)]
    [DataRow(0x09B0, (int)IndicCategory.Ra, (int)IndicPosition.AfterSubscript)] // Bengali reph: AfterSubscript
    [DataRow(0x09F0, (int)IndicCategory.Ra, (int)IndicPosition.AfterSubscript)]
    [DataRow(0x09C7, (int)IndicCategory.Matra, (int)IndicPosition.BeforeHalf)]
    [DataRow(0x09BE, (int)IndicCategory.Matra, (int)IndicPosition.AfterPostscript)]
    [DataRow(0x0981, (int)IndicCategory.SyllableModifier, (int)IndicPosition.AfterPostscript)]
    [DataRow(0x0AC7, (int)IndicCategory.Matra, (int)IndicPosition.AfterSubscript)] // the "0AC" of the Gujarati table
    [DataRow(0x0BB0, (int)IndicCategory.Ra, (int)IndicPosition.AfterPostscript)] // Tamil reph: AfterPostscript
    [DataRow(0x0BC6, (int)IndicCategory.Matra, (int)IndicPosition.BeforeMain)]
    [DataRow(0x0D30, (int)IndicCategory.Ra, (int)IndicPosition.AfterMain)] // Malayalam reph: AfterMain
    [DataRow(0x0D46, (int)IndicCategory.Matra, (int)IndicPosition.BeforeMain)]
    [DataRow(0x0D4E, (int)IndicCategory.Repha, (int)IndicPosition.AfterMain)] // the dot reph takes the class of the Malayalam reph
    [DataRow(0x00A0, (int)IndicCategory.Placeholder, (int)IndicPosition.BaseConsonant)]
    [DataRow(0x25CC, (int)IndicCategory.DottedCircle, (int)IndicPosition.BaseConsonant)]
    [DataRow(0x200C, (int)IndicCategory.Zwnj, (int)IndicPosition.End)]
    [DataRow(0x200D, (int)IndicCategory.Zwj, (int)IndicPosition.End)]
    [DataRow(0x0964, (int)IndicCategory.Other, (int)IndicPosition.Start)] // danda: punctuation
    [DataRow(0x0041, (int)IndicCategory.Other, (int)IndicPosition.Start)]
    public void Categories_FollowTheUnicodePropertiesAndTheReorderingTables(int codePoint, int category, int position)
    {
        Assert.AreEqual((IndicCategory)category, IndicCategories.GetCategory(codePoint));
        Assert.AreEqual((IndicPosition)position, IndicCategories.GetPosition(codePoint));
    }

    #endregion

    #region Syllables

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Syllables_ConsonantClusterSpaceAndVowel_AreThreeSyllables()
    {
        ShapingBuffer buffer = Buffer("\u0915\u094D\u0937\u093F \u0905\u0902");
        IndicCategories.Assign(buffer.Info);

        bool broken = IndicSyllableMachine.FindSyllables(buffer.Info);

        Assert.IsFalse(broken);
        IndicSyllableType[] types = [.. buffer.Info.ToArray().Select(static i => i.Indic.SyllableType)];
        CollectionAssert.AreEqual(s_clusterSpaceVowel, types);
        byte[] serials = [.. buffer.Info.ToArray().Select(static i => i.Indic.Syllable)];
        Assert.AreEqual(serials[0], serials[3]);
        Assert.AreNotEqual(serials[3], serials[4]);
        Assert.AreNotEqual(serials[4], serials[5]);
        Assert.AreEqual(serials[5], serials[6]);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    [DataRow("\u09B0\u09CD\u0995\u09C1", DisplayName = "Bengali: Ra, virama, KA, U")]
    [DataRow("\u0B95\u0BCD\u0BB7\u0BC6", DisplayName = "Tamil: KA, pulli, SSA, E")]
    [DataRow("\u0D4E\u0D15\u0D3E", DisplayName = "Malayalam: dot reph, KA, AA")]
    [DataRow("\u0915\u094D\u200C\u0937", DisplayName = "Devanagari: KA, virama, ZWNJ, SSA")]
    [DataRow("\u0930\u094D\u0905", DisplayName = "Devanagari: Ra, virama, A (vowel-based syllable with reph)")]
    public void Syllables_OneSyllable(string text)
    {
        ShapingBuffer buffer = Buffer(text);
        IndicCategories.Assign(buffer.Info);

        IndicSyllableMachine.FindSyllables(buffer.Info);

        Assert.AreEqual(1, buffer.Info.ToArray().Select(static i => i.Indic.Syllable).Distinct().Count(), "one syllable");
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Prepare_MarkWithoutBase_GetsADottedCircle()
    {
        ShapingBuffer buffer = Buffer("\u093F");

        IndicReordering.Prepare(buffer, static _ => true);

        AssertCodePoints(buffer, string.Empty, 0x25CC, 0x093F);
        Assert.AreEqual(0, buffer.Info[0].Cluster, "the dotted circle takes the cluster of the mark");
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Prepare_SecondHalant_StartsABrokenSyllable()
    {
        ShapingBuffer buffer = Buffer("\u0915\u094D\u094D");

        IndicReordering.Prepare(buffer, static _ => true);

        AssertCodePoints(buffer, string.Empty, 0x0915, 0x094D, 0x25CC, 0x094D);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Prepare_LoneJoiner_IsNotBroken()
    {
        ShapingBuffer buffer = Buffer("\u200D");

        IndicReordering.Prepare(buffer, static _ => true);

        AssertCodePoints(buffer, string.Empty, 0x200D);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Prepare_SplitMatras_AreDecomposedWhenTheFaceHasTheParts()
    {
        ShapingBuffer bengali = Buffer("\u0995\u09CB");
        ShapingBuffer missing = Buffer("\u0995\u09CB");

        IndicReordering.Prepare(bengali, static _ => true);
        IndicReordering.Prepare(missing, static codePoint => codePoint != 0x09BE);

        AssertCodePoints(bengali, "O = E + AA", 0x0995, 0x09C7, 0x09BE);
        AssertCodePoints(missing, "kept whole when a part has no glyph", 0x0995, 0x09CB);
    }

    #endregion

    #region Devanagari

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_PreBaseMatra_MovesBeforeTheConsonantAndMergesTheCluster()
    {
        ShapingBuffer buffer = Initial("\u0915\u093F", new FakeForms());

        AssertCodePoints(buffer, string.Empty, 0x093F, 0x0915);
        buffer.MakeClustersMonotonic();
        AssertInts(buffer.Info.ToArray().Select(static i => i.Cluster).ToArray(), 0, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_Reph_StaysFirstThenGoesToTheEndOfTheSyllable()
    {
        FakeForms forms = new FakeForms().Add(IndicFeatureTags.Rphf, 0x0930, 0x094D);
        ShapingBuffer buffer = Initial("\u0930\u094D\u0915\u093F", forms);

        AssertCodePoints(buffer, "initial: reph, pre-base matra, base", 0x0930, 0x094D, 0x093F, 0x0915);
        Assert.AreEqual(s_masks.Rphf, buffer.Info[0].Mask & s_masks.All);
        Assert.AreEqual(s_masks.Rphf, buffer.Info[1].Mask & s_masks.All);
        Assert.AreEqual(0u, buffer.Info[3].Mask & s_masks.All, "the base takes no form feature");

        Ligate(buffer, 0); // rphf: Ra + virama -> reph
        IndicReordering.FinalReorder(buffer);

        AssertCodePoints(buffer, "final: the reph (BeforePostscript) goes after the base and its matras", 0x093F, 0x0915, 0x0930);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_RaWithoutRephForm_IsAHalfForm()
    {
        ShapingBuffer buffer = Initial("\u0930\u094D\u0915\u093F", new FakeForms());

        AssertCodePoints(buffer, string.Empty, 0x093F, 0x0930, 0x094D, 0x0915);
        Assert.AreEqual(s_masks.Half, buffer.Info[1].Mask & s_masks.All);
        Assert.AreEqual(s_masks.Half, buffer.Info[2].Mask & s_masks.All);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_RaHalantZwj_IsNoReph()
    {
        FakeForms forms = new FakeForms().Add(IndicFeatureTags.Rphf, 0x0930, 0x094D);
        ShapingBuffer buffer = Initial("\u0930\u094D\u200D\u0915", forms);

        AssertCodePoints(buffer, string.Empty, 0x0930, 0x094D, 0x200D, 0x0915);
        Assert.AreEqual(IndicPosition.PreBaseConsonant, buffer.Info[0].Indic.Position);
        Assert.AreEqual(s_masks.Half, buffer.Info[0].Mask & s_masks.All);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_BelowBaseRa_LeavesTheFirstConsonantAsBase()
    {
        FakeForms forms = new FakeForms().Add(IndicFeatureTags.Blwf, 0x094D, 0x0930);
        ShapingBuffer buffer = Initial("\u0915\u094D\u0930", forms);

        AssertCodePoints(buffer, string.Empty, 0x0915, 0x094D, 0x0930);
        Assert.AreEqual(IndicPosition.BaseConsonant, buffer.Info[0].Indic.Position);
        Assert.AreEqual(IndicPosition.BelowBaseConsonant, buffer.Info[2].Indic.Position);
        Assert.AreEqual(0u, buffer.Info[0].Mask & s_masks.All);
        Assert.AreEqual(s_masks.Blwf | s_masks.Pstf, buffer.Info[1].Mask & s_masks.All);
        Assert.AreEqual(s_masks.Blwf | s_masks.Pstf, buffer.Info[2].Mask & s_masks.All);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_OldSpecFace_PutsTheHalantAfterTheBelowBaseConsonant()
    {
        FakeForms forms = new FakeForms { IsOldSpec = true }.Add(IndicFeatureTags.Blwf, 0x0930, 0x094D);
        ShapingBuffer buffer = Initial("\u0915\u094D\u0930", forms);

        AssertCodePoints(buffer, string.Empty, 0x0915, 0x0930, 0x094D);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_ConsonantsWithoutForms_TheLastIsTheBase()
    {
        ShapingBuffer buffer = Initial("\u0915\u094D\u0937", new FakeForms());

        Assert.AreEqual(IndicPosition.PreBaseConsonant, buffer.Info[0].Indic.Position);
        Assert.AreEqual(IndicPosition.BaseConsonant, buffer.Info[2].Indic.Position);
        Assert.AreEqual(s_masks.Half, buffer.Info[0].Mask & s_masks.All);
        Assert.AreEqual(s_masks.Half, buffer.Info[1].Mask & s_masks.All);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_ZwnjAfterHalant_PreventsTheHalfForm()
    {
        ShapingBuffer buffer = Initial("\u0915\u094D\u200C\u0937", new FakeForms());

        Assert.AreEqual(0u, buffer.Info[0].Mask & s_masks.Half);
        Assert.AreEqual(0u, buffer.Info[1].Mask & s_masks.Half);
        Assert.AreEqual(IndicPosition.BaseConsonant, buffer.Info[3].Indic.Position);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_PreBaseMatra_GoesAfterAnExplicitHalant()
    {
        ShapingBuffer buffer = Initial("\u0915\u094D\u0937\u093F", new FakeForms());
        AssertCodePoints(buffer, string.Empty, 0x093F, 0x0915, 0x094D, 0x0937);

        IndicReordering.FinalReorder(buffer); // no half form formed: the virama stays visible

        AssertCodePoints(buffer, string.Empty, 0x0915, 0x094D, 0x093F, 0x0937);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_PreBaseMatra_StaysBeforeAHalfForm()
    {
        ShapingBuffer buffer = Initial("\u0915\u094D\u0937\u093F", new FakeForms());

        Ligate(buffer, 1); // half: KA + virama -> half KA
        IndicReordering.FinalReorder(buffer);

        AssertCodePoints(buffer, string.Empty, 0x093F, 0x0915, 0x0937);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_Reph_GoesAfterAnExplicitHalantBeforeTheBase()
    {
        FakeForms forms = new FakeForms().Add(IndicFeatureTags.Rphf, 0x0930, 0x094D);
        ShapingBuffer buffer = Initial("\u0930\u094D\u0915\u094D\u0937", forms);

        Ligate(buffer, 0);
        IndicReordering.FinalReorder(buffer);

        AssertCodePoints(buffer, string.Empty, 0x0915, 0x094D, 0x0930, 0x0937);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Devanagari_BrokenMatra_ReordersAroundTheDottedCircle()
    {
        ShapingBuffer buffer = Initial("\u093F", new FakeForms());

        AssertCodePoints(buffer, string.Empty, 0x093F, 0x25CC);
    }

    #endregion

    #region Bengali, Tamil, Malayalam

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Bengali_SplitMatra_PartsGoBeforeAndAfterTheBase()
    {
        ShapingBuffer buffer = Initial("\u0995\u09CB", new FakeForms());

        AssertCodePoints(buffer, string.Empty, 0x09C7, 0x0995, 0x09BE);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Bengali_Reph_GoesAfterTheBelowBaseMatra()
    {
        FakeForms forms = new FakeForms().Add(IndicFeatureTags.Rphf, 0x09B0, 0x09CD);
        ShapingBuffer buffer = Initial("\u09B0\u09CD\u0995\u09C1", forms);
        AssertCodePoints(buffer, string.Empty, 0x09B0, 0x09CD, 0x0995, 0x09C1);

        Ligate(buffer, 0);
        IndicReordering.FinalReorder(buffer);

        AssertCodePoints(buffer, "the Bengali reph (AfterSubscript) follows the U sign (AfterSubscript)", 0x0995, 0x09C1, 0x09B0);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Gujarati_Reph_GoesAfterThePostBaseMatra()
    {
        FakeForms forms = new FakeForms().Add(IndicFeatureTags.Rphf, 0x0AB0, 0x0ACD);
        ShapingBuffer buffer = Initial("\u0AB0\u0ACD\u0A95\u0AC0", forms);

        Ligate(buffer, 0);
        IndicReordering.FinalReorder(buffer);

        AssertCodePoints(buffer, "the reph stands on the last sign of the syllable", 0x0A95, 0x0AC0, 0x0AB0);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Tamil_SplitMatra_PartsGoBeforeAndAfterTheBase()
    {
        ShapingBuffer buffer = Initial("\u0B95\u0BCA", new FakeForms());

        AssertCodePoints(buffer, string.Empty, 0x0BC6, 0x0B95, 0x0BBE);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Tamil_PreBaseMatra_GoesAfterThePulli()
    {
        ShapingBuffer buffer = Initial("\u0B95\u0BCD\u0BB7\u0BC6", new FakeForms());
        AssertCodePoints(buffer, string.Empty, 0x0BC6, 0x0B95, 0x0BCD, 0x0BB7);

        IndicReordering.FinalReorder(buffer);

        AssertCodePoints(buffer, string.Empty, 0x0B95, 0x0BCD, 0x0BC6, 0x0BB7);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Malayalam_PreBaseMatra_MovesBeforeTheConsonant()
    {
        ShapingBuffer buffer = Initial("\u0D15\u0D46", new FakeForms());

        AssertCodePoints(buffer, string.Empty, 0x0D46, 0x0D15);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Malayalam_PreBaseRa_MovesBeforeTheBaseAfterTheMatra()
    {
        FakeForms forms = new FakeForms().Add(IndicFeatureTags.Pref, 0x0D4D, 0x0D30);
        ShapingBuffer buffer = Initial("\u0D15\u0D4D\u0D30\u0D46", forms);
        AssertCodePoints(buffer, string.Empty, 0x0D46, 0x0D15, 0x0D4D, 0x0D30);
        Assert.AreEqual(IndicPosition.BaseConsonant, buffer.Info[1].Indic.Position);
        Assert.AreEqual(s_masks.Pref, buffer.Info[2].Mask & s_masks.All);
        Assert.AreEqual(s_masks.Pref, buffer.Info[3].Mask & s_masks.All);

        Ligate(buffer, 2); // pref: virama + Ra -> Ra sign
        IndicReordering.FinalReorder(buffer);

        AssertCodePoints(buffer, string.Empty, 0x0D46, 0x0D4D, 0x0D15);
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void Malayalam_DotReph_GoesAfterTheMainConsonant()
    {
        ShapingBuffer buffer = Initial("\u0D4E\u0D15\u0D3E", new FakeForms());
        AssertCodePoints(buffer, string.Empty, 0x0D4E, 0x0D15, 0x0D3E);

        IndicReordering.FinalReorder(buffer);

        AssertCodePoints(buffer, "AfterMain: before the AA sign (AfterPostscript)", 0x0D15, 0x0D4E, 0x0D3E);
    }

    #endregion

    #region Real face

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void NotoSansDevanagari_HasTheFormsTheProbesFind()
    {
        FontFace face = Devanagari();
        var plan = FeaturePlan.CreateDefault(face, s_devanagari, LanguageSystemTag.Default, TextDirection.LeftToRight, false, IndicShaper.Instance.AddFeatures);
        var forms = new IndicFontForms(face, plan);

        Assert.IsFalse(forms.IsOldSpec, "Noto Sans Devanagari has dev2");
        Assert.IsTrue(forms.HasForm(IndicFeatureTags.Rphf, Glyph(face, 0x0930), Glyph(face, 0x094D)), "reph");
        Assert.IsTrue(forms.HasForm(IndicFeatureTags.Half, Glyph(face, 0x0915), Glyph(face, 0x094D)), "half KA");
        Assert.IsTrue(forms.HasForm(IndicFeatureTags.Blwf, Glyph(face, 0x094D), Glyph(face, 0x0930)), "below-base Ra");
        Assert.IsFalse(forms.HasForm(IndicFeatureTags.Blwf, Glyph(face, 0x094D), Glyph(face, 0x0915)), "KA has no below-base form");
    }

    [TestMethod]
    [Requirement("FR-LYT-173")]
    public void NotoSansDevanagari_PreBaseMatraAndReph_AreReordered()
    {
        FontFace face = Devanagari();
        ushort ka = Glyph(face, 0x0915);

        ushort[] ki = Shape(face, "\u0915\u093F", out int[] kiClusters);
        ushort[] rka = Shape(face, "\u0930\u094D\u0915", out int[] rkaClusters);

        Assert.HasCount(2, ki);
        Assert.AreEqual(ka, ki[1], "the I sign comes first, KA second");
        AssertInts(kiClusters, 0, 0);
        Assert.HasCount(2, rka, "Ra and virama form one reph glyph");
        Assert.AreEqual(ka, rka[0], "the reph follows KA");
        Assert.AreNotEqual(Glyph(face, 0x0930), rka[1]);
        AssertInts(rkaClusters, 0, 0);

    }

    #endregion

    private static FontFace Devanagari()
    {
        return FontFace.Load(TestFontFiles.Get("Noto Sans Devanagari").ReadAllBytes())[0];
    }

    private static ushort Glyph(FontFace face, int codePoint)
    {
        Assert.IsTrue(face.TryGetGlyph(codePoint, out ushort glyph), $"the face maps U+{codePoint:X4}");
        return glyph;
    }

    private static ushort[] Shape(FontFace face, string text, out int[] clusters)
    {
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, s_devanagari, LanguageSystemTag.Default, false);
        ShapedText shaped = TextShaper.Shared.Shape(text, 0, text.Length, request);
        clusters = shaped.Clusters.ToArray();
        return shaped.GlyphIds.ToArray();
    }

    private static ShapingBuffer Buffer(string text)
    {
        var buffer = new ShapingBuffer(0, text.Length, TextDirection.LeftToRight, false);
        int index = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            Assert.IsTrue(buffer.TryAdd(rune.Value, index));
            index += rune.Utf16SequenceLength;
        }

        return buffer;
    }

    /// <summary>Prepares and maps a buffer (glyph = code point) and runs the initial reordering.</summary>
    private static ShapingBuffer Initial(string text, FakeForms forms)
    {
        ShapingBuffer buffer = Buffer(text);
        IndicReordering.Prepare(buffer, static _ => true);
        for (int i = 0; i < buffer.Count; i++)
        {
            buffer.Info[i].GlyphId = (ushort)buffer.Info[i].CodePoint;
            buffer.Info[i].Mask = FeaturePlan.GlobalMask;
        }

        IndicReordering.InitialReorder(buffer, forms, s_masks);
        return buffer;
    }

    /// <summary>Joins a glyph and the next into one, as a ligature substitution does: the first keeps its data, the second goes.</summary>
    private static void Ligate(ShapingBuffer buffer, int index)
    {
        buffer.Info[index].Properties |= GlyphProperties.Ligature;
        bool[] removed = new bool[buffer.Count];
        removed[index + 1] = true;
        buffer.RemoveGlyphs(removed);
    }

    private static void AssertCodePoints(ShapingBuffer buffer, string message, params int[] expected)
    {
        AssertSequence(CodePoints(buffer), expected, message);
    }

    private static void AssertInts(int[] actual, params int[] expected)
    {
        AssertSequence(actual, expected, string.Empty);
    }

    private static void AssertSequence(int[] actual, int[] expected, string message)
    {
        CollectionAssert.AreEqual(expected, actual, message);
    }

    private static int[] CodePoints(ShapingBuffer buffer)
    {
        return [.. buffer.Info.ToArray().Select(static i => i.CodePoint)];
    }

    /// <summary>A face stand-in whose glyphs are the code points and whose forms are the pairs added.</summary>
    private sealed class FakeForms : IIndicFontForms
    {
        private readonly HashSet<(uint Feature, ushort First, ushort Second)> _forms = [];

        public bool IsOldSpec { get; init; }

        public FakeForms Add(uint feature, int first, int second)
        {
            _forms.Add((feature, (ushort)first, (ushort)second));
            return this;
        }

        public bool HasForm(uint feature, ushort first, ushort second)
        {
            return _forms.Contains((feature, first, second));
        }
    }
}
