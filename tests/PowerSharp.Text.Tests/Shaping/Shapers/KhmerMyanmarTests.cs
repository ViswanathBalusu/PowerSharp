// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// The Khmer and Myanmar shapers (T12.08.05, FR-LYT-174; chapter 12 sections 6.10.2 and 6.10.3): character classes, syllables and
/// clusters, reordering, dotted circles, the masks of the Khmer features and the order of the features of both specifications.
/// </summary>
/// <remarks>
/// <para>
/// The synthetic faces are the bundled Noto Sans Hebrew with a <c>cmap</c> and <c>GSUB</c> the test writes byte by byte: each character
/// of a test maps to a Hebrew letter with ink, so the glyph sequence of the result tells the order of the characters, and the lookups
/// are single and ligature substitutions that only the glyphs a shaper marked, or only the order of the stages, can reach. The expected
/// sequences are worked out by hand from the two Microsoft specifications (the syllable rules and the reordering rules; the Myanmar
/// example is the "pathological reordering example" of its page), not from the code. Texts are written as hexadecimal code points
/// separated by spaces.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class KhmerMyanmarTests
{
    private static readonly Lazy<FontFace> s_hebrew = new(static () => FontFace.Load(TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes())[0]);

    private static readonly ScriptTag s_khmer = ScriptTag.FromScript(UnicodeScript.Khmer);
    private static readonly ScriptTag s_myanmar = ScriptTag.FromScript(UnicodeScript.Myanmar);

    #region Khmer character classes

    [TestMethod]
    [Requirement("FR-LYT-174")]
    [DataRow(0x1780, (int)KhmerCategory.Consonant)]
    [DataRow(0x1782, (int)KhmerCategory.Consonant)]
    [DataRow(0x1783, (int)KhmerCategory.ConsonantType3)]
    [DataRow(0x1788, (int)KhmerCategory.ConsonantType3)]
    [DataRow(0x178D, (int)KhmerCategory.ConsonantType3)]
    [DataRow(0x1794, (int)KhmerCategory.ConsonantType3)]
    [DataRow(0x1799, (int)KhmerCategory.ConsonantType3)]
    [DataRow(0x179A, (int)KhmerCategory.ConsonantRo)]
    [DataRow(0x179E, (int)KhmerCategory.ConsonantType3)]
    [DataRow(0x179F, (int)KhmerCategory.ConsonantType3)]
    [DataRow(0x17A1, (int)KhmerCategory.ConsonantType3)]
    [DataRow(0x17A2, (int)KhmerCategory.Consonant)]
    [DataRow(0x17A3, (int)KhmerCategory.IndependentVowel)]
    [DataRow(0x17B3, (int)KhmerCategory.IndependentVowel)]
    [DataRow(0x17B4, (int)KhmerCategory.IndependentVowelNoSubscript)]
    [DataRow(0x17B5, (int)KhmerCategory.IndependentVowelNoSubscript)]
    [DataRow(0x17B6, (int)KhmerCategory.PostVowel)]
    [DataRow(0x17B7, (int)KhmerCategory.AboveVowel)]
    [DataRow(0x17BA, (int)KhmerCategory.AboveVowel)]
    [DataRow(0x17BB, (int)KhmerCategory.BelowVowel)]
    [DataRow(0x17BD, (int)KhmerCategory.BelowVowel)]
    [DataRow(0x17BE, (int)KhmerCategory.AboveVowelSplit)]
    [DataRow(0x17BF, (int)KhmerCategory.PostVowelSplit)]
    [DataRow(0x17C0, (int)KhmerCategory.PostVowelSplit)]
    [DataRow(0x17C1, (int)KhmerCategory.PreVowel)]
    [DataRow(0x17C3, (int)KhmerCategory.PreVowel)]
    [DataRow(0x17C4, (int)KhmerCategory.PostVowelSplit)]
    [DataRow(0x17C5, (int)KhmerCategory.PostVowelSplit)]
    [DataRow(0x17C6, (int)KhmerCategory.AboveSign)]
    [DataRow(0x17C7, (int)KhmerCategory.PostSign)]
    [DataRow(0x17C8, (int)KhmerCategory.PostSign)]
    [DataRow(0x17C9, (int)KhmerCategory.RegisterShifter)]
    [DataRow(0x17CA, (int)KhmerCategory.RegisterShifter)]
    [DataRow(0x17CB, (int)KhmerCategory.AboveSign)]
    [DataRow(0x17CC, (int)KhmerCategory.Robat)]
    [DataRow(0x17CD, (int)KhmerCategory.AboveSign)]
    [DataRow(0x17D1, (int)KhmerCategory.AboveSign)]
    [DataRow(0x17D2, (int)KhmerCategory.Coeng)]
    [DataRow(0x17D3, (int)KhmerCategory.AboveSign)]
    [DataRow(0x17DD, (int)KhmerCategory.AboveSign)]
    [DataRow(0x17E0, (int)KhmerCategory.Number)]
    [DataRow(0x17E9, (int)KhmerCategory.Number)]
    [DataRow(0x17F0, (int)KhmerCategory.Number)]
    [DataRow(0x17F9, (int)KhmerCategory.Number)]
    [DataRow(0x17D4, (int)KhmerCategory.Other)] // punctuation
    [DataRow(0x17DB, (int)KhmerCategory.Other)] // currency
    [DataRow(0x17DE, (int)KhmerCategory.Other)] // reserved
    [DataRow(0x19E0, (int)KhmerCategory.Other)] // symbols
    [DataRow(0x200C, (int)KhmerCategory.NonJoiner)]
    [DataRow(0x200D, (int)KhmerCategory.Joiner)]
    [DataRow(0x25CC, (int)KhmerCategory.DottedCircle)]
    [DataRow(0x0041, (int)KhmerCategory.Other)]
    public void Khmer_Categories_FollowTheTableOfTheSpecification(int codePoint, int category)
    {
        Assert.AreEqual((KhmerCategory)category, KhmerShaper.GetCategory(codePoint));
    }

    #endregion

    #region Khmer syllables

    [TestMethod]
    [Requirement("FR-LYT-174")]
    [DataRow("1780 17D2 1781 17B6", "1780 17D2 1781 17B6", DisplayName = "a consonant, a subscript and a vowel are one syllable")]
    [DataRow("1780 1781", "1780|1781", DisplayName = "every consonant starts a syllable")]
    [DataRow("1780 17B6 17B7", "1780 17B6|!17B7", DisplayName = "a second vowel starts a syllable with a dotted circle")]
    [DataRow("1780 17D2 1781 17D2 1782 17D2 1783", "1780 17D2 1781 17D2 1782|!17D2 1783", DisplayName = "a third subscript starts a syllable")]
    [DataRow("1780 17D2 1783 17D2 1781", "1780 17D2 1783|!17D2 1781", DisplayName = "subscripts of type three before type one are out of order")]
    [DataRow("1780 17D2 179A 17D2 179A", "1780 17D2 179A|!17D2 179A", DisplayName = "subscript RO twice")]
    [DataRow("1780 17D2 179A 17D2 1794", "1780 17D2 179A 17D2 1794", DisplayName = "type two before type three is in order")]
    [DataRow("1780 17D2 1781 17D2 179A", "1780 17D2 1781 17D2 179A", DisplayName = "type one before type two is in order")]
    [DataRow("1780 17D2 1781 17D2 1782", "1780 17D2 1781 17D2 1782", DisplayName = "type one may repeat")]
    [DataRow("1783 17D2 1794 17D2 1799", "1783 17D2 1794 17D2 1799", DisplayName = "type three may repeat")]
    [DataRow("1780 17D2", "1780|!17D2", DisplayName = "a COENG without a letter is a syllable of its own")]
    [DataRow("1780 17D2 17B6", "1780|!17D2|!17B6", DisplayName = "a COENG before a vowel sign has no subscript")]
    [DataRow("17B6", "!17B6", DisplayName = "a vowel sign without a base")]
    [DataRow("17D2 1780", "!17D2 1780", DisplayName = "a COENG and a consonant without a base")]
    [DataRow("1794 17B6 17C6 1784", "1794 17B6 17C6|1784", DisplayName = "an above sign after the post-base vowel stays in the syllable")]
    [DataRow("1784 17C9 17B7 1780", "1784 17C9 17B7|1780", DisplayName = "a register shifter and an above vowel")]
    [DataRow("1780 17C9 200C 17B7", "1780 17C9 200C 17B7", DisplayName = "a ZWNJ between a register shifter and a vowel stays in the syllable")]
    [DataRow("17E1 17D3", "17E1 17D3", DisplayName = "a digit takes the sign for numbers")]
    [DataRow("17E1 17B6", "17E1|!17B6", DisplayName = "a digit takes no vowel")]
    [DataRow("0061 17B6", "0061|!17B6", DisplayName = "a vowel sign after another script has no base")]
    [DataRow("1780 17CC 17C7", "1780 17CC 17C7", DisplayName = "robat and a post-base sign")]
    public void Khmer_Syllables_FollowTheSyllableStructureOfTheSpecification(string text, string expected)
    {
        int[] codePoints = ParseText(text);
        KhmerCategory[] categories = [.. codePoints.Select(static c => KhmerShaper.GetCategory(c))];
        var parts = new List<string>();
        int start = 0;
        while (start < categories.Length)
        {
            int end = KhmerShaper.FindSyllableEnd(categories, start, out bool broken);
            Assert.IsGreaterThan(start, end, "a syllable has at least one character");
            parts.Add((broken ? "!" : string.Empty) + string.Join(' ', codePoints[start..end].Select(static c => c.ToString("X4", CultureInfo.InvariantCulture))));
            start = end;
        }

        Assert.AreEqual(expected, string.Join('|', parts));
    }

    #endregion

    #region Khmer reordering

    [TestMethod]
    [Requirement("FR-LYT-174")]
    [DataRow("1780 17C1", "17C1 1780", DisplayName = "a pre-base vowel moves before the base")]
    [DataRow("1780 17D2 179A", "17D2 179A 1780", DisplayName = "COENG RO moves immediately before the base")]
    [DataRow("1780 17D2 179A 17C1", "17C1 17D2 179A 1780", DisplayName = "the pre-base vowel goes before COENG RO")]
    [DataRow("1780 17D2 1781 17D2 179A 17C2", "17C2 17D2 179A 1780 17D2 1781", DisplayName = "a subscript of type one stays behind the base")]
    [DataRow("1780 17D2 1781", "1780 17D2 1781", DisplayName = "a subscript of type one stays")]
    [DataRow("1780 17D2 1794 17B6", "1780 17D2 1794 17B6", DisplayName = "a subscript of type three and a post-base vowel stay")]
    [DataRow("1780 17C4", "17C1 1780 17C4", DisplayName = "OO gets the pre-base part at the start")]
    [DataRow("1780 17C5", "17C1 1780 17C5", DisplayName = "AU gets the pre-base part at the start")]
    [DataRow("1780 17BE", "17C1 1780 17BE", DisplayName = "OE gets the pre-base part at the start")]
    [DataRow("1780 17BF", "17C1 1780 17BF", DisplayName = "YA gets the pre-base part at the start")]
    [DataRow("1780 17C0", "17C1 1780 17C0", DisplayName = "IE gets the pre-base part at the start")]
    [DataRow("1780 17D2 179A 17C4", "17C1 17D2 179A 1780 17C4", DisplayName = "a split vowel and COENG RO")]
    [DataRow("1780 17B6", "1780 17B6", DisplayName = "the post-base vowel AA is not split")]
    [DataRow("1780 17C1 1781 17C1", "17C1 1780 17C1 1781", DisplayName = "syllables are reordered one by one")]
    public void Khmer_Reordering_MovesTheElementsOfTheSyllableToTheirPlaces(string text, string expected)
    {
        FontFace face = Face(text + " " + expected + " 25CC");

        ShapedText shaped = Shape(face, Text(text), s_khmer);

        CollectionAssert.AreEqual(Glyphs(text + " " + expected + " 25CC", expected), shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Khmer_SplitVowelOfAFaceWithoutThePreBasePart_StaysOneGlyph()
    {
        const string Chars = "1780 17C4 25CC";
        FontFace face = Face(Chars);

        ShapedText shaped = Shape(face, Text("1780 17C4"), s_khmer);

        CollectionAssert.AreEqual(Glyphs(Chars, "1780 17C4"), shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    [DataRow("17B6", "25CC 17B6", DisplayName = "a vowel sign gets a dotted circle")]
    [DataRow("17C1", "17C1 25CC", DisplayName = "a pre-base vowel goes before the dotted circle")]
    [DataRow("17D2 179A", "17D2 179A 25CC", DisplayName = "COENG RO goes before the dotted circle")]
    [DataRow("17D2", "25CC 17D2", DisplayName = "a lone COENG gets a dotted circle")]
    [DataRow("17C9", "25CC 17C9", DisplayName = "a register shifter gets a dotted circle")]
    [DataRow("1780 17B6 17B7", "1780 17B6 25CC 17B7", DisplayName = "the second vowel is on a dotted circle")]
    [DataRow("1780 17D2 1781 17D2 1782 17D2 1783", "1780 17D2 1781 17D2 1782 25CC 17D2 1783", DisplayName = "the third subscript is on a dotted circle")]
    [DataRow("1780 17D2 1783 17D2 1781", "1780 17D2 1783 25CC 17D2 1781", DisplayName = "a subscript out of order is on a dotted circle")]
    [DataRow("17C4", "17C1 25CC 17C4", DisplayName = "a split vowel without a base has both parts on a dotted circle")]
    public void Khmer_SyllableWithoutBase_GetsADottedCircle(string text, string expected)
    {
        const string Extra = " 1780 1781 1782 1783 179A 17C1 17C4 17B6 17B7 17C9 17D2 25CC";
        FontFace face = Face(text + " " + expected + Extra);

        ShapedText shaped = Shape(face, Text(text), s_khmer);

        CollectionAssert.AreEqual(Glyphs(text + " " + expected + Extra, expected), shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Khmer_Reordering_MergesTheClustersOfTheSyllable()
    {
        const string Chars = "1780 17C1 1781 17C4 17B6 25CC";
        FontFace face = Face(Chars);

        ShapedText reordered = Shape(face, Text("1780 17C1 1781 17C1"), s_khmer);
        ShapedText split = Shape(face, Text("1780 17C4"), s_khmer);
        ShapedText circle = Shape(face, Text("17B6"), s_khmer);

        AssertClusters(reordered, 0, 0, 2, 2);
        AssertClusters(split, 0, 0, 0); // the added part belongs to the syllable
        AssertClusters(circle, 0, 0); // the dotted circle belongs to the vowel sign
    }

    #endregion

    #region Khmer features

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Khmer_Pref_AppliesToCoengRoOnly()
    {
        const string Chars = "1780 17D2 179A";
        Dictionary<int, int> map = Map(Chars);
        FontFace face = Gsub(map, [("pref", [0])], [LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(map[0x179A], Spare(1)))]);

        ShapedText shaped = Shape(face, Text("1780 17D2 179A 179A"), s_khmer);

        // The RO after the COENG has the form; the RO that is a base of its own does not.
        CollectionAssert.AreEqual(new int[] { map[0x17D2], Spare(1), map[0x1780], map[0x179A] }, Widen(shaped.GlyphIds));
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Khmer_Blwf_AppliesToSubscriptsOfTypeOneAndToARegisterShifterBeforeAnAboveVowel()
    {
        const string Chars = "1780 1781 17D2 17C9 17B7 200C";
        Dictionary<int, int> map = Map(Chars);
        FontFace face = Gsub(map, [("blwf", [0])], [LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(map[0x1781], Spare(2)), ShapingTestFaces.Single(map[0x17C9], Spare(3)))]);

        ShapedText subscript = Shape(face, Text("1780 17D2 1781 1781"), s_khmer);
        ShapedText aboveVowel = Shape(face, Text("1780 17C9 17B7"), s_khmer);
        ShapedText noVowel = Shape(face, Text("1780 17C9"), s_khmer);
        ShapedText escaped = Shape(face, Text("1780 17C9 200C 17B7"), s_khmer);

        CollectionAssert.AreEqual(new int[] { map[0x1780], map[0x17D2], Spare(2), map[0x1781] }, Widen(subscript.GlyphIds), "the letter after the COENG, not the base");
        CollectionAssert.AreEqual(new int[] { map[0x1780], Spare(3), map[0x17B7] }, Widen(aboveVowel.GlyphIds));
        CollectionAssert.AreEqual(new int[] { map[0x1780], map[0x17C9] }, Widen(noVowel.GlyphIds), "no above vowel follows");
        Assert.AreEqual(map[0x17C9], (int)escaped.GlyphIds[1], "a ZWNJ between the shifter and the vowel keeps the shifter above");
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Khmer_Abvf_AppliesToTheAboveVowelWithAPreBasePart()
    {
        const string Chars = "1780 1781 17BE 17B7 17C1";
        Dictionary<int, int> map = Map(Chars);
        FontFace face = Gsub(map, [("abvf", [0])], [LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(map[0x17BE], Spare(4)), ShapingTestFaces.Single(map[0x17B7], Spare(5)))]);

        ShapedText shaped = Shape(face, Text("1780 17BE 1781 17B7"), s_khmer);

        CollectionAssert.AreEqual(new int[] { map[0x17C1], map[0x1780], Spare(4), map[0x1781], map[0x17B7] }, Widen(shaped.GlyphIds), "OE has the above form, I keeps its glyph");
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Khmer_Pstf_AppliesToSubscriptsOfTypeThreeAndToVowelsWithAPostBasePart()
    {
        const string Chars = "1780 1781 1782 1783 17C4 17B6 17D2 17C1";
        Dictionary<int, int> map = Map(Chars);
        FontFace face = Gsub(
            map,
            [("pstf", [0])],
            [LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(map[0x17C4], Spare(6)), ShapingTestFaces.Single(map[0x17B6], Spare(7)), ShapingTestFaces.Single(map[0x1783], Spare(8)))]);

        ShapedText shaped = Shape(face, Text("1780 17C4 1781 17B6 1782 17D2 1783 1783"), s_khmer);

        CollectionAssert.AreEqual(
            new int[]
            {
                map[0x17C1], map[0x1780], Spare(6), map[0x1781], map[0x17B6], map[0x1782], map[0x17D2], Spare(8), map[0x1783],
            },
            Widen(shaped.GlyphIds),
            "OO and the subscript of type three have the form; AA and the base letter do not");
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Khmer_FeaturesApplyInTheOrderOfTheSpecification()
    {
        // Each lookup feeds the next stage: the pstf form of OO is changed by cfar, which is global; the base letter is changed by cfar
        // and then by pres. In one stage, with the lookups in this order, neither chain would complete.
        const string Chars = "1780 17C4 17C1";
        Dictionary<int, int> map = Map(Chars);
        FontFace face = Gsub(
            map,
            [("pres", [0]), ("cfar", [1, 2]), ("pstf", [3])],
            [
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(Spare(1), Spare(2))),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(map[0x1780], Spare(1))),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(Spare(6), Spare(7))),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(map[0x17C4], Spare(6))),
            ]);

        ShapedText shaped = Shape(face, Text("1780 17C4"), s_khmer);

        CollectionAssert.AreEqual(new int[] { map[0x17C1], Spare(2), Spare(7) }, Widen(shaped.GlyphIds));
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Khmer_Plan_HasTheStagesOfTheSpecification()
    {
        string[] tags = ["pref", "blwf", "abvf", "pstf", "cfar", "pres", "abvs", "blws", "psts", "clig"];
        FontFace face = FeatureFace(tags, ["abvm", "blwm", "dist", "mkmk"]);

        var plan = FeaturePlan.CreateDefault(face, s_khmer, LanguageSystemTag.Default, TextDirection.LeftToRight, false, KhmerShaper.Instance.AddFeatures);

        int[] stages = [.. tags.Select(tag => StageOf(plan, tag))];
        Assert.IsTrue(stages.All(static s => s >= 0), "every feature of the face is in the plan");
        Assert.IsTrue(stages[0] < stages[1] && stages[1] < stages[2] && stages[2] < stages[3] && stages[3] < stages[4] && stages[4] < stages[5], "pref, blwf, abvf, pstf, cfar, pres each a stage after the other");
        Assert.AreEqual(stages[5], stages[6], "abvs with pres");
        Assert.AreEqual(stages[5], stages[7], "blws with pres");
        Assert.AreEqual(stages[5], stages[8], "psts with pres");
        Assert.IsLessThan(stages[9], stages[8], "clig after the presentation features");
        foreach (string tag in new[] { "pref", "blwf", "abvf", "pstf" })
        {
            Assert.AreNotEqual(FeaturePlan.GlobalMask, plan.GetMask(SfntTag.Make(tag)), tag + " applies to the marked glyphs only");
            Assert.AreNotEqual(0u, plan.GetMask(SfntTag.Make(tag)), tag);
        }

        foreach (string tag in new[] { "abvm", "blwm", "dist", "mkmk" })
        {
            Assert.IsTrue(plan.PositioningStages.Any(s => s.Lookups.Any(l => l.FeatureTag == SfntTag.Make(tag))), tag + " is a positioning feature");
        }
    }

    #endregion

    #region Myanmar character classes

    [TestMethod]
    [Requirement("FR-LYT-174")]
    [DataRow(0x1032, (int)MyanmarCategory.Anusvara)]
    [DataRow(0x1036, (int)MyanmarCategory.Anusvara)]
    [DataRow(0x103A, (int)MyanmarCategory.Asat)]
    [DataRow(0x1000, (int)MyanmarCategory.Consonant)]
    [DataRow(0x1020, (int)MyanmarCategory.Consonant)]
    [DataRow(0x103F, (int)MyanmarCategory.Consonant)]
    [DataRow(0x104E, (int)MyanmarCategory.Consonant)]
    [DataRow(0x105A, (int)MyanmarCategory.Consonant)]
    [DataRow(0x1075, (int)MyanmarCategory.Consonant)]
    [DataRow(0x108E, (int)MyanmarCategory.Consonant)]
    [DataRow(0xAA60, (int)MyanmarCategory.Consonant)]
    [DataRow(0xAA7A, (int)MyanmarCategory.Consonant)]
    [DataRow(0x1041, (int)MyanmarCategory.Digit)]
    [DataRow(0x1099, (int)MyanmarCategory.Digit)]
    [DataRow(0x1040, (int)MyanmarCategory.DigitZero)]
    [DataRow(0x1037, (int)MyanmarCategory.DotBelow)]
    [DataRow(0x25CC, (int)MyanmarCategory.GenericBase)]
    [DataRow(0x2022, (int)MyanmarCategory.GenericBase)]
    [DataRow(0x00A0, (int)MyanmarCategory.GenericBase)]
    [DataRow(0x1039, (int)MyanmarCategory.Halant)]
    [DataRow(0x1021, (int)MyanmarCategory.IndependentVowel)]
    [DataRow(0x102A, (int)MyanmarCategory.IndependentVowel)]
    [DataRow(0x1055, (int)MyanmarCategory.IndependentVowel)]
    [DataRow(0x200C, (int)MyanmarCategory.Joiner)]
    [DataRow(0x200D, (int)MyanmarCategory.Joiner)]
    [DataRow(0x103E, (int)MyanmarCategory.MedialHa)]
    [DataRow(0x1060, (int)MyanmarCategory.MedialHa)]
    [DataRow(0x103C, (int)MyanmarCategory.MedialRa)]
    [DataRow(0x103D, (int)MyanmarCategory.MedialWa)]
    [DataRow(0x1082, (int)MyanmarCategory.MedialWa)]
    [DataRow(0x103B, (int)MyanmarCategory.MedialYa)]
    [DataRow(0x105F, (int)MyanmarCategory.MedialYa)]
    [DataRow(0x104A, (int)MyanmarCategory.Punctuation)]
    [DataRow(0x1063, (int)MyanmarCategory.PwoTone)]
    [DataRow(0xAA7B, (int)MyanmarCategory.PwoTone)]
    [DataRow(0xAA7C, (int)MyanmarCategory.Reserved)]
    [DataRow(0x104C, (int)MyanmarCategory.Symbol)]
    [DataRow(0xAA79, (int)MyanmarCategory.Symbol)]
    [DataRow(0x1038, (int)MyanmarCategory.Visarga)]
    [DataRow(0x109C, (int)MyanmarCategory.Visarga)]
    [DataRow(0x102D, (int)MyanmarCategory.VowelAbove)]
    [DataRow(0x1035, (int)MyanmarCategory.VowelAbove)]
    [DataRow(0x109D, (int)MyanmarCategory.VowelAbove)]
    [DataRow(0x102F, (int)MyanmarCategory.VowelBelow)]
    [DataRow(0x1059, (int)MyanmarCategory.VowelBelow)]
    [DataRow(0x1031, (int)MyanmarCategory.VowelPre)]
    [DataRow(0x1084, (int)MyanmarCategory.VowelPre)]
    [DataRow(0x102C, (int)MyanmarCategory.VowelPost)]
    [DataRow(0x1083, (int)MyanmarCategory.VowelPost)]
    [DataRow(0xFE0F, (int)MyanmarCategory.VariationSelector)]
    [DataRow(0x2060, (int)MyanmarCategory.WordJoiner)]
    [DataRow(0x0041, (int)MyanmarCategory.Other)]
    [DataRow(0x0020, (int)MyanmarCategory.Other)]
    public void Myanmar_Categories_FollowTheTableOfTheSpecification(int codePoint, int category)
    {
        Assert.AreEqual((MyanmarCategory)category, MyanmarShaper.GetCategory(codePoint));
    }

    #endregion

    #region Myanmar clusters

    [TestMethod]
    [Requirement("FR-LYT-174")]
    [DataRow("1000 1001", "1000|1001", DisplayName = "every consonant starts a cluster")]
    [DataRow("1000 1039 1001", "1000 1039 1001", DisplayName = "stacked consonants")]
    [DataRow("1000 1039", "1000 1039", DisplayName = "a cluster that ends in a halant")]
    [DataRow("1000 103B 103C 103D 103E", "1000 103B 103C 103D 103E", DisplayName = "the medials in order")]
    [DataRow("1000 103C 103B", "1000 103C|!103B", DisplayName = "a medial Ya after a medial Ra is out of order")]
    [DataRow("1000 1031 102C 103A", "1000 1031 102C 103A", DisplayName = "a pre-base vowel, a post-base vowel and an asat")]
    [DataRow("1000 102C 1031", "1000 102C|!1031", DisplayName = "a pre-base vowel after a post-base vowel starts a cluster")]
    [DataRow("1004 103A 1039 1000", "1004 103A 1039 1000", DisplayName = "a kinzi and its base")]
    [DataRow("1004 103A 1039", "1004 103A|!1039", DisplayName = "a kinzi without a base is a consonant and an asat")]
    [DataRow("103B", "!103B", DisplayName = "a medial without a base")]
    [DataRow("1039 1000", "!1039 1000", DisplayName = "a halant and a consonant without a base")]
    [DataRow("1031", "!1031", DisplayName = "a vowel sign without a base")]
    [DataRow("1040 1000", "1040|1000", DisplayName = "the digit zero is a cluster of its own")]
    [DataRow("1041 1042", "1041|1042", DisplayName = "a digit is a base")]
    [DataRow("104A 1000", "104A|1000", DisplayName = "punctuation is a cluster of its own")]
    [DataRow("1000 1038 1038", "1000 1038 1038", DisplayName = "visargas")]
    [DataRow("1000 200D", "1000 200D", DisplayName = "a joiner ends the cluster")]
    [DataRow("1000 102F 1036 1037 103A", "1000 102F 1036 1037 103A", DisplayName = "below vowel, anusvara, dot below and asat")]
    [DataRow("1000 FE00 102C", "1000 FE00 102C", DisplayName = "a variation selector after the base")]
    [DataRow("0061 1031", "0061|!1031", DisplayName = "a vowel sign after another script has no base")]
    public void Myanmar_Clusters_FollowTheWellFormedClustersOfTheSpecification(string text, string expected)
    {
        int[] codePoints = ParseText(text);
        MyanmarCategory[] categories = [.. codePoints.Select(static c => MyanmarShaper.GetCategory(c))];
        var parts = new List<string>();
        int start = 0;
        while (start < categories.Length)
        {
            int end = MyanmarShaper.FindClusterEnd(codePoints, categories, start, out bool broken, out _);
            Assert.IsGreaterThan(start, end, "a cluster has at least one character");
            parts.Add((broken ? "!" : string.Empty) + string.Join(' ', codePoints[start..end].Select(static c => c.ToString("X4", CultureInfo.InvariantCulture))));
            start = end;
        }

        Assert.AreEqual(expected, string.Join('|', parts));
    }

    #endregion

    #region Myanmar reordering

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Myanmar_PathologicalExampleOfTheSpecification_ReordersAsTheSpecificationShows()
    {
        // The input and the reordered sequence of the "Pathological Reordering Example" of the specification.
        const string Input = "1004 103A 1039 1000 1039 1000 103B 103C 103D 1031 1031 102D 102F 1036 102C 1036";
        const string Expected = "1031 1031 103C 1000 1004 103A 1039 1039 1000 103B 103D 102D 1036 102F 102C 1036";
        FontFace face = Face(Input);

        ShapedText shaped = Shape(face, Text(Input), s_myanmar);

        CollectionAssert.AreEqual(Glyphs(Input, Expected), shaped.GlyphIds.ToArray());
        Assert.IsTrue(shaped.Clusters.ToArray().All(static c => c == 0), "one cluster of 16 characters");
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    [DataRow("1000 1031", "1031 1000", DisplayName = "a pre-base vowel goes to the start")]
    [DataRow("1000 1031 1031", "1031 1031 1000", DisplayName = "pre-base vowels go as a block")]
    [DataRow("1000 103C", "103C 1000", DisplayName = "the medial Ra goes before the base")]
    [DataRow("1000 103C 1031", "1031 103C 1000", DisplayName = "the pre-base vowel goes before the medial Ra")]
    [DataRow("1000 103B 103C 103D", "103C 1000 103B 103D", DisplayName = "the other medials stay")]
    [DataRow("1004 103A 1039 1000", "1000 1004 103A 1039", DisplayName = "the kinzi goes after the base")]
    [DataRow("1004 103A 1039 1000 1031", "1031 1000 1004 103A 1039", DisplayName = "the pre-base vowel goes before the base and the kinzi after it")]
    [DataRow("1000 102F 1036", "1000 1036 102F", DisplayName = "an anusvara after a below-base vowel goes before it")]
    [DataRow("1000 102F 1030 1032", "1000 1032 102F 1030", DisplayName = "an anusvara goes before all below-base vowels")]
    [DataRow("1000 102D 1036", "1000 102D 1036", DisplayName = "an anusvara after an above-base vowel stays")]
    [DataRow("1000 1031 1001 1031", "1031 1000 1031 1001", DisplayName = "clusters are reordered one by one")]
    [DataRow("1000 1039 1001 1031", "1031 1000 1039 1001", DisplayName = "the vowel goes before stacked consonants")]
    public void Myanmar_Reordering_MovesTheElementsOfTheClusterToTheirPlaces(string text, string expected)
    {
        FontFace face = Face(text + " " + expected + " 25CC");

        ShapedText shaped = Shape(face, Text(text), s_myanmar);

        CollectionAssert.AreEqual(Glyphs(text + " " + expected + " 25CC", expected), shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    [DataRow("103A", "25CC 103A", DisplayName = "an asat gets a dotted circle")]
    [DataRow("1031", "1031 25CC", DisplayName = "a pre-base vowel goes before the dotted circle")]
    [DataRow("103C", "103C 25CC", DisplayName = "a medial Ra goes before the dotted circle")]
    [DataRow("1039 1000", "25CC 1039 1000", DisplayName = "a halant and a consonant get a dotted circle")]
    [DataRow("1000 102C 1031", "1000 102C 1031 25CC", DisplayName = "a pre-base vowel after a post-base vowel has a dotted circle")]
    [DataRow("1000 103C 103B", "103C 1000 25CC 103B", DisplayName = "a medial out of order has a dotted circle")]
    public void Myanmar_ClusterWithoutBase_GetsADottedCircle(string text, string expected)
    {
        FontFace face = Face(text + " " + expected + " 25CC");

        ShapedText shaped = Shape(face, Text(text), s_myanmar);

        CollectionAssert.AreEqual(Glyphs(text + " " + expected + " 25CC", expected), shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Myanmar_Reordering_MergesTheClustersOfTheCluster()
    {
        const string Chars = "1000 1001 1031 103C 25CC";
        FontFace face = Face(Chars);

        ShapedText reordered = Shape(face, Text("1000 1031 1001 1031"), s_myanmar);
        ShapedText circle = Shape(face, Text("1031"), s_myanmar);

        AssertClusters(reordered, 0, 0, 2, 2);
        AssertClusters(circle, 0, 0);
    }

    #endregion

    #region Myanmar features

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Myanmar_KinziFormedByRphf_MatchesTheGlyphsAfterReordering()
    {
        // The font writes the kinzi lookup for the sequence after reordering: the base, then NGA, asat and halant.
        const string Chars = "1000 1004 103A 1039";
        Dictionary<int, int> map = Map(Chars);
        FontFace face = Gsub(map, [("rphf", [0])], [LayoutTestData.Lookup(4, 0, ShapingTestFaces.Ligature(map[0x1004], Spare(0), map[0x103A], map[0x1039]))]);

        ShapedText shaped = Shape(face, Text("1004 103A 1039 1000"), s_myanmar);

        CollectionAssert.AreEqual(new int[] { map[0x1000], Spare(0) }, Widen(shaped.GlyphIds));
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Myanmar_FeaturesApplyInTheOrderOfTheSpecification()
    {
        // pref forms the glyph that blwf changes, though the lookup of blwf comes first in the lookup list; pstf forms the glyph that
        // pres changes.
        const string Chars = "1000 103C 102C";
        Dictionary<int, int> map = Map(Chars);
        FontFace face = Gsub(
            map,
            [("blwf", [0]), ("pref", [1]), ("pres", [2]), ("pstf", [3])],
            [
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(Spare(1), Spare(2))),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(map[0x103C], Spare(1))),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(Spare(3), Spare(4))),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(map[0x102C], Spare(3))),
            ]);

        ShapedText shaped = Shape(face, Text("1000 103C 102C"), s_myanmar);

        CollectionAssert.AreEqual(new int[] { Spare(2), map[0x1000], Spare(4) }, Widen(shaped.GlyphIds));
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void Myanmar_Plan_HasTheStagesOfTheSpecification()
    {
        string[] tags = ["rphf", "pref", "blwf", "pstf", "pres", "abvs", "blws", "psts"];
        FontFace face = FeatureFace(tags, ["abvm", "blwm", "dist", "kern", "mark", "mkmk"]);

        var plan = FeaturePlan.CreateDefault(face, s_myanmar, LanguageSystemTag.Default, TextDirection.LeftToRight, false, MyanmarShaper.Instance.AddFeatures);

        int[] stages = [.. tags.Select(tag => StageOf(plan, tag))];
        Assert.IsTrue(stages.All(static s => s >= 0), "every feature of the face is in the plan");
        Assert.IsTrue(stages[0] < stages[1] && stages[1] < stages[2] && stages[2] < stages[3] && stages[3] < stages[4], "rphf, pref, blwf, pstf, pres each a stage after the other");
        Assert.AreEqual(stages[4], stages[5], "abvs with pres");
        Assert.AreEqual(stages[4], stages[6], "blws with pres");
        Assert.AreEqual(stages[4], stages[7], "psts with pres");
        foreach (string tag in tags)
        {
            Assert.AreEqual(0u, plan.GetMask(SfntTag.Make(tag)), tag + " applies to every glyph");
        }

        foreach (string tag in new[] { "abvm", "blwm", "dist", "kern", "mark", "mkmk" })
        {
            Assert.IsTrue(plan.PositioningStages.Any(s => s.Lookups.Any(l => l.FeatureTag == SfntTag.Make(tag))), tag + " is a positioning feature");
        }
    }

    #endregion

    #region Shaper selection

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void ShaperSelection_UsesTheDedicatedShapersOfKhmerAndMyanmar()
    {
        Assert.AreSame(KhmerShaper.Instance, ScriptShaper.For(s_khmer));
        Assert.AreSame(MyanmarShaper.Instance, ScriptShaper.For(s_myanmar));
        Assert.AreSame(ScriptShaper.Default, ScriptShaper.For(ScriptTag.FromScript(UnicodeScript.Latin)));
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void UnspecifiedScript_IsDetectedFromTheText()
    {
        const string Chars = "1780 17C1";
        FontFace face = Face(Chars);

        ShapedText shaped = Shape(face, Text("1780 17C1"), ScriptTag.Unspecified);

        CollectionAssert.AreEqual(Glyphs(Chars, "17C1 1780"), shaped.GlyphIds.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-174")]
    public void EmptyAndUnrelatedText_IsLeftAlone()
    {
        FontFace face = Face("0061 0062");

        ShapedText empty = Shape(face, string.Empty, s_khmer);
        ShapedText latin = Shape(face, "ab", s_myanmar);

        Assert.AreEqual(0, empty.GlyphIds.Length);
        CollectionAssert.AreEqual(Glyphs("0061 0062", "0061 0062"), latin.GlyphIds.ToArray());
    }

    #endregion

    private static string Text(string spaced)
    {
        return string.Concat(ParseText(spaced).Select(static c => char.ConvertFromUtf32(c)));
    }

    private static int[] ParseText(string spaced)
    {
        return spaced.Length == 0 ? [] : [.. spaced.Split(' ').Select(static h => int.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
    }

    /// <summary>The glyph of a Hebrew character of the bundled font.</summary>
    private static int HebrewGlyph(int codePoint)
    {
        Assert.IsTrue(s_hebrew.Value.TryGetGlyph(codePoint, out ushort glyph), "Noto Sans Hebrew maps U+" + codePoint.ToString("X4", CultureInfo.InvariantCulture));
        return glyph;
    }

    /// <summary>A glyph no character of a test maps to: the Hebrew points, which have ink.</summary>
    private static int Spare(int index)
    {
        return HebrewGlyph(0x05B0 + index);
    }

    /// <summary>Maps each distinct character of a text to a Hebrew letter, in order of first appearance.</summary>
    private static Dictionary<int, int> Map(string spaced)
    {
        var map = new Dictionary<int, int>();
        foreach (int codePoint in ParseText(spaced))
        {
            if (!map.ContainsKey(codePoint))
            {
                map[codePoint] = HebrewGlyph(0x05D0 + map.Count);
            }
        }

        return map;
    }

    private static FontFace Face(string chars)
    {
        return ShapingTestFaces.Build(Map(chars));
    }

    private static FontFace Gsub(Dictionary<int, int> map, (string Tag, int[] Lookups)[] features, Action<TableWriter, int>[] lookups)
    {
        return ShapingTestFaces.Build(map, gsub: LayoutTestData.LayoutTable(features, lookups));
    }

    /// <summary>The glyphs of a text of characters, mapped as <see cref="Map"/> maps <paramref name="chars"/>.</summary>
    private static ushort[] Glyphs(string chars, string spaced)
    {
        Dictionary<int, int> map = Map(chars);
        return [.. ParseText(spaced).Select(c => (ushort)map[c])];
    }

    private static int[] Widen(ReadOnlySpan<ushort> glyphs)
    {
        int[] result = new int[glyphs.Length];
        for (int i = 0; i < glyphs.Length; i++)
        {
            result[i] = glyphs[i];
        }

        return result;
    }

    private static void AssertClusters(ShapedText shaped, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, shaped.Clusters.ToArray());
    }

    private static ShapedText Shape(FontFace face, string text, ScriptTag script)
    {
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, script, LanguageSystemTag.Default, false);
        return TextShaper.Shared.Shape(text, 0, text.Length, request);
    }

    /// <summary>A face whose GSUB has one no-op lookup per feature, and whose GPOS has one pair adjustment per positioning feature.</summary>
    private static FontFace FeatureFace(string[] substitution, string[] positioning)
    {
        Dictionary<int, int> map = Map("1780");
        int glyph = map[0x1780];
        byte[] gsub = LayoutTestData.LayoutTable(
            [.. substitution.Select(static (tag, i) => (tag, new[] { i }))],
            [.. substitution.Select(_ => LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(glyph, Spare(0))))]);
        byte[] gpos = LayoutTestData.LayoutTable(
            [.. positioning.Select(static (tag, i) => (tag, new[] { i }))],
            [.. positioning.Select(_ => LayoutTestData.Lookup(2, 0, ShapingTestFaces.PairAdjustment(glyph, glyph, 10)))]);
        return ShapingTestFaces.Build(map, gsub: gsub, gpos: gpos);
    }

    /// <summary>Gets the index of the GSUB stage that has the lookups of a feature, -1 when the plan has none.</summary>
    private static int StageOf(FeaturePlan plan, string tag)
    {
        uint feature = SfntTag.Make(tag);
        foreach (FeatureStage stage in plan.SubstitutionStages)
        {
            if (stage.Lookups.Any(l => l.FeatureTag == feature))
            {
                return stage.Index;
            }
        }

        return -1;
    }
}
