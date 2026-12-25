// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping.Shapers;

/// <summary>
/// The Universal Shaping Engine (T12.08.06, FR-LYT-175) for Balinese, Javanese, Tibetan and Tai Tham, after the Microsoft specification
/// "Creating and supporting OpenType fonts for the Universal Shaping Engine": character classes with the specification's overrides,
/// cluster validation, dotted circles, split vowels, the feature stages and the reordering of reph, pre-base forms and pre-base vowels.
/// </summary>
/// <remarks>
/// <para>
/// The expected classes follow the specification's class tables applied by hand to Indic_Syllabic_Category, Indic_Positional_Category
/// and General_Category of the UCD, with the overrides of its files IndicSyllabicCategory-Additional.txt and
/// IndicPositionalCategory-Additional.txt where they name the character; the expected clusters follow its cluster models.
/// </para>
/// <para>
/// The shaping tests use the tables of the bundled Noto Sans Hebrew (no font of these scripts is bundled) with a <c>cmap</c> and a
/// <c>GSUB</c> written by the test: the characters map to the glyphs of <see cref="s_map"/>; <c>rphf</c> joins Balinese RA and ADEG ADEG
/// to the reph 40; <c>pref</c> turns Javanese CAKRA into 41; <c>blwf</c> joins Tai Tham SAKOT and LOW YA to 42; the topographical
/// features turn Phags-pa KA (29) and KHA (30) into init 50 and 52, fina 51 and 53, isol 54 and 55, medi 56 and 57; <c>abvs</c> turns
/// ULU CANDRA into 43; <c>nukt</c>, <c>cjct</c> and <c>haln</c> have a lookup for an unused glyph, for the plan.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class UseShaperTests
{
    private const string BaseFont = "Noto Sans Hebrew";

    private static readonly Dictionary<int, int> s_map = new()
    {
        [0x1B13] = 1, // BALINESE LETTER KA
        [0x1B2D] = 2, // BALINESE LETTER RA
        [0x1B44] = 3, // BALINESE ADEG ADEG
        [0x1B3E] = 4, // BALINESE VOWEL SIGN TALING
        [0x1B35] = 5, // BALINESE VOWEL SIGN TEDUNG
        [0x1B03] = 6, // BALINESE SIGN SURANG
        [0x1B01] = 7, // BALINESE SIGN ULU CANDRA
        [0x1B04] = 8, // BALINESE SIGN BISAH
        [0x25CC] = 9, // DOTTED CIRCLE
        [0x1B05] = 10, // BALINESE LETTER AKARA
        [0xA98F] = 11, // JAVANESE LETTER KA
        [0xA9BF] = 12, // JAVANESE CONSONANT SIGN CAKRA
        [0xA9BA] = 13, // JAVANESE VOWEL SIGN TALING
        [0xA9C0] = 14, // JAVANESE PANGKON
        [0xA9B4] = 15, // JAVANESE VOWEL SIGN TARUNG
        [0x0F40] = 16, // TIBETAN LETTER KA
        [0x0F90] = 17, // TIBETAN SUBJOINED LETTER KA
        [0x0F71] = 18, // TIBETAN VOWEL SIGN AA
        [0x0F72] = 19, // TIBETAN VOWEL SIGN I
        [0x0F62] = 20, // TIBETAN LETTER RA
        [0x1A20] = 21, // TAI THAM LETTER HIGH KA
        [0x1A60] = 22, // TAI THAM SIGN SAKOT
        [0x1A3F] = 23, // TAI THAM LETTER LOW YA
        [0x1A6E] = 24, // TAI THAM VOWEL SIGN E
        [0x1A63] = 25, // TAI THAM VOWEL SIGN AA
        [0x1A55] = 26, // TAI THAM CONSONANT SIGN MEDIAL RA
        [0xA840] = 29, // PHAGS-PA LETTER KA
        [0xA841] = 30, // PHAGS-PA LETTER KHA
        [0x0F7F] = 31, // TIBETAN SIGN RNAM BCAD
    };

    private static readonly Lazy<FontFace> s_face = new(static () => Face(Gsub()));

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [DataRow(0x1B13, nameof(UseCategory.Base), DisplayName = "Balinese KA: Consonant is B")]
    [DataRow(0x1B05, nameof(UseCategory.Base), DisplayName = "Balinese AKARA: Vowel_Independent is B")]
    [DataRow(0x1B03, nameof(UseCategory.ConsFinalAbove), DisplayName = "Balinese SURANG: Consonant_Final, Top is FAbv")]
    [DataRow(0x1B3E, nameof(UseCategory.VowelPre), DisplayName = "Balinese TALING: Vowel_Dependent, Left is VPre")]
    [DataRow(0x1B35, nameof(UseCategory.VowelPost), DisplayName = "Balinese TEDUNG: Right is VPst")]
    [DataRow(0x1B40, nameof(UseCategory.VowelPrePost), DisplayName = "Balinese TALING TEDUNG: Left_And_Right is VPrePst")]
    [DataRow(0x1B44, nameof(UseCategory.Halant), DisplayName = "Balinese ADEG ADEG: Virama is H")]
    [DataRow(0x1B01, nameof(UseCategory.VowelModAbove), DisplayName = "Balinese ULU CANDRA: Bindu, Top is VMAbv")]
    [DataRow(0x1B04, nameof(UseCategory.VowelModPost), DisplayName = "Balinese BISAH: Visarga, Right is VMPst")]
    [DataRow(0x1B34, nameof(UseCategory.ConsModAbove), DisplayName = "Balinese REREKAN: Nukta, Top is CMAbv")]
    [DataRow(0xA9BF, nameof(UseCategory.ConsMedBelow), DisplayName = "Javanese CAKRA: Consonant_Medial, overridden to Bottom, is MBlw")]
    [DataRow(0xA9BE, nameof(UseCategory.ConsMedPost), DisplayName = "Javanese PENGKAL: Consonant_Medial, overridden to Right, is MPst")]
    [DataRow(0xA9BA, nameof(UseCategory.VowelPre), DisplayName = "Javanese TALING is VPre")]
    [DataRow(0xA9C0, nameof(UseCategory.Halant), DisplayName = "Javanese PANGKON is H")]
    [DataRow(0xA982, nameof(UseCategory.ConsFinalAbove), DisplayName = "Javanese LAYAR is FAbv")]
    [DataRow(0x0F90, nameof(UseCategory.ConsSub), DisplayName = "Tibetan subjoined KA: Consonant_Subjoined, Mn, is SUB")]
    [DataRow(0x0F71, nameof(UseCategory.ConsModBelow), DisplayName = "Tibetan AA: overridden to Nukta is CMBlw")]
    [DataRow(0x0F72, nameof(UseCategory.VowelBelow), DisplayName = "Tibetan I: overridden to Bottom is VBlw")]
    [DataRow(0x0F74, nameof(UseCategory.VowelAbove), DisplayName = "Tibetan U: overridden to Top is VAbv")]
    [DataRow(0x0F7F, nameof(UseCategory.BaseInd), DisplayName = "Tibetan RNAM BCAD: overridden to Consonant_Dead is IND")]
    [DataRow(0x0F84, nameof(UseCategory.VowelBelow), DisplayName = "Tibetan HALANTA: Pure_Killer, Bottom is VBlw")]
    [DataRow(0x1A60, nameof(UseCategory.Halant), DisplayName = "Tai Tham SAKOT: Invisible_Stacker is H")]
    [DataRow(0x1A6E, nameof(UseCategory.VowelPre), DisplayName = "Tai Tham E is VPre")]
    [DataRow(0x1A55, nameof(UseCategory.ConsMedPre), DisplayName = "Tai Tham medial RA: Consonant_Medial, Left is MPre")]
    [DataRow(0x1A56, nameof(UseCategory.ConsMedBelow), DisplayName = "Tai Tham medial LA is MBlw")]
    [DataRow(0x1A75, nameof(UseCategory.VowelModAbove), DisplayName = "Tai Tham TONE-1: Tone_Mark is VMAbv")]
    [DataRow(0x1A7B, nameof(UseCategory.VowelModAbove), DisplayName = "Tai Tham MAI SAM: overridden to Tone_Mark is VMAbv")]
    [DataRow(0x13000, nameof(UseCategory.Hieroglyph), DisplayName = "Egyptian hieroglyph is G")]
    [DataRow(0x13430, nameof(UseCategory.HieroglyphJoiner), DisplayName = "Egyptian joiner is J")]
    [DataRow(0x005B, nameof(UseCategory.HieroglyphSegmentBegin), DisplayName = "left square bracket is SB")]
    [DataRow(0x25CC, nameof(UseCategory.Base), DisplayName = "dotted circle: overridden to Consonant is B")]
    [DataRow(0xFE00, nameof(UseCategory.VariationSelector), DisplayName = "VS1 is VS")]
    [DataRow(0x034F, nameof(UseCategory.Cgj), DisplayName = "CGJ")]
    [DataRow(0x2060, nameof(UseCategory.WordJoiner), DisplayName = "WJ")]
    [DataRow(0x200C, nameof(UseCategory.Zwnj), DisplayName = "ZWNJ")]
    public void Get_GivesTheClassOfTheSpecification(int codePoint, string expected)
    {
        Assert.AreEqual(expected, UseCategories.Get(codePoint).ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [DataRow("Bali", true)]
    [DataRow("Java", true)]
    [DataRow("Tibt", true)]
    [DataRow("Lana", true)]
    [DataRow("Phag", true)]
    [DataRow("Nkoo", true, DisplayName = "N'Ko: the tag 'nko ' is in the table")]
    [DataRow("Zanb", true, DisplayName = "Zanabazar Square, the last row of the table")]
    [DataRow("Deva", false)]
    [DataRow("Latn", false)]
    public void IsUseScript_FollowsTheTableOfRegisteredTags(string script, bool expected)
    {
        Assert.AreEqual(expected, UseCategories.IsUseScript(ScriptTag.Parse(script)));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void For_ChoosesTheUseShaperForItsScriptsAndLeavesTheOthersTheirShapers()
    {
        foreach (string script in new[] { "Bali", "Java", "Tibt", "Lana", "Phag" })
        {
            Assert.AreSame(UseShaper.Instance, ScriptShaper.For(ScriptTag.Parse(script)), script);
        }

        Assert.AreSame(ArabicShaper.Instance, ScriptShaper.For(ScriptTag.Parse("Nkoo")), "chapter 12 section 6.10.2 gives N'Ko to the Arabic shaper");
        Assert.AreSame(ScriptShaper.Default, ScriptShaper.For(ScriptTag.Parse("Latn")));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [DataRow(new[] { 0x1B13, 0x1B03 }, "S2", DisplayName = "Balinese KA SURANG: B FAbv")]
    [DataRow(new[] { 0x1B13, 0x1B44, 0x1B2D, 0x1B3E, 0x1B35, 0x1B04 }, "S6", DisplayName = "Balinese B H B VPre VPst VMPst")]
    [DataRow(new[] { 0x1B13, 0x1B44 }, "V2", DisplayName = "Balinese KA ADEG: virama-terminated")]
    [DataRow(new[] { 0x1B13, 0x1B44, 0x200C, 0x1B13 }, "V3 S1", DisplayName = "a ZWNJ after a virama ends the cluster before a base")]
    [DataRow(new[] { 0x1B13, 0x1B44, 0x200D, 0x1B13 }, "S4", DisplayName = "a ZWJ after a virama keeps the conjunct")]
    [DataRow(new[] { 0x1B13, 0x1B04, 0x1B3E }, "S2 B1", DisplayName = "a pre-base vowel after a vowel modifier is out of order")]
    [DataRow(new[] { 0x1B3E, 0x1B3E }, "B1 B1", DisplayName = "marks without a base: a defective cluster each")]
    [DataRow(new[] { 0xA98F, 0xA9BF, 0xA9BA, 0xA9B4 }, "S4", DisplayName = "Javanese B MBlw VPre VPst")]
    [DataRow(new[] { 0xA98F, 0xA9BF, 0xA9BF }, "S2 B1", DisplayName = "a medial does not repeat")]
    [DataRow(new[] { 0x0F40, 0x0F90, 0x0F71, 0x0F72, 0x0F7E }, "S5", DisplayName = "Tibetan B SUB CMBlw VBlw VMAbv")]
    [DataRow(new[] { 0x0F40, 0x0F7F }, "S1 N1", DisplayName = "Tibetan RNAM BCAD: a stand-alone character without a dotted circle")]
    [DataRow(new[] { 0x1A20, 0x1A60, 0x1A3F, 0x1A6E, 0x1A63, 0x1A75 }, "S6", DisplayName = "Tai Tham B H B VPre VPst VMAbv")]
    [DataRow(new[] { 0x1A20, 0x1A55, 0x1A56 }, "S3", DisplayName = "Tai Tham B MPre MBlw")]
    [DataRow(new[] { 0x13000, 0x13430, 0x13001 }, "H3", DisplayName = "hieroglyphs joined")]
    [DataRow(new[] { 0x13437, 0x13000, 0x13440, 0x13438, 0x13430 }, "H5", DisplayName = "a hieroglyph cluster may end with a joiner")]
    [DataRow(new[] { 0x005B, 0x1B13 }, "N1 S1", DisplayName = "a segment mark without a hieroglyph stands alone")]
    [DataRow(new[] { 0x1B13, 0x200D, 0x200D, 0x1B13 }, "S2 N1 S1", DisplayName = "a second ZWJ starts a new cluster")]
    [DataRow(new[] { 0x1B13, 0x034F, 0x1B03 }, "S3", DisplayName = "CGJ anywhere in a cluster")]
    [DataRow(new[] { 0xFE00, 0x1B13, 0xFE00, 0xFE00 }, "N1 S2 N1", DisplayName = "a variation selector outside a cluster stands alone")]
    [DataRow(new[] { 0x11200, 0x1122C }, "S1 B1", DisplayName = "Khojki A and AA: a sequence of IndicShapingInvalidCluster.txt")]
    [DataRow(new[] { 0x11203, 0x1122C }, "S2", DisplayName = "Khojki I and AA: not in the list")]
    [DataRow(new[] { 0x0D9A, 0x0DD9, 0x0DCA }, "S3", DisplayName = "Sinhala EE = E and al-lakuna, its canonical decomposition")]
    [DataRow(new[] { 0x0D9A, 0x0DD9, 0x0DCF, 0x0DCA }, "S4", DisplayName = "Sinhala OO = E, AA and al-lakuna")]
    public void FindClusterEnd_FollowsTheClusterModels(int[] text, string expected)
    {
        Assert.AreEqual(expected, Clusters(text));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void FindClusterEnd_EndsAClusterAfter31Characters()
    {
        int[] text = [0x1B13, .. Enumerable.Repeat(0x1B01, 32)];

        Assert.AreEqual("S31 B1 B1", Clusters(text));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void AfterNormalization_PutsADottedCircleBeforeEachMarkWithoutABase()
    {
        ShapingBuffer buffer = Buffer([0x1B3E, 0x1B13, 0x1B04, 0x1B3E, 0x0F7F]);

        UseShaper.Instance.AfterNormalization(buffer, s_face.Value);

        int[] expectedText = [0x25CC, 0x1B3E, 0x1B13, 0x1B04, 0x25CC, 0x1B3E, 0x0F7F];
        int[] expectedClusters = [0, 0, 1, 2, 3, 3, 4];
        CollectionAssert.AreEqual(expectedText, CodePoints(buffer));
        CollectionAssert.AreEqual(expectedClusters, buffer.Info.ToArray().Select(static g => g.Cluster).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void AfterNormalization_PutsOneDottedCircleBeforeTheMarksOfAGraphemeCluster()
    {
        ShapingBuffer buffer = Buffer([0x1B3E, 0x1B3E, 0x1B3E]);
        buffer.Info[1].Cluster = 0;

        UseShaper.Instance.AfterNormalization(buffer, s_face.Value);

        int[] expected = [0x25CC, 0x1B3E, 0x1B3E, 0x25CC, 0x1B3E];
        CollectionAssert.AreEqual(expected, CodePoints(buffer));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [DataRow(new[] { 0x1B13, 0x1B40 }, new[] { 0x1B13, 0x1B3E, 0x1B35 }, DisplayName = "Balinese TALING TEDUNG = TALING + TEDUNG")]
    [DataRow(new[] { 0x0F40, 0x0F73 }, new[] { 0x0F40, 0x0F71, 0x0F72 }, DisplayName = "Tibetan II = AA + I")]
    [DataRow(new[] { 0x1B13, 0x1B3B }, new[] { 0x1B13, 0x1B3B }, DisplayName = "a split vowel whose parts the face does not map stays")]
    public void AfterNormalization_SplitsTheVowelsWithADecomposition(int[] text, int[] expected)
    {
        ShapingBuffer buffer = Buffer(text);

        UseShaper.Instance.AfterNormalization(buffer, s_face.Value);

        CollectionAssert.AreEqual(expected, CodePoints(buffer));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void AddFeatures_PutsTheFeatureGroupsInTheStagesOfTheSpecification()
    {
        var plan = FeaturePlan.CreateDefault(s_face.Value, ScriptTag.Parse("Bali"), LanguageSystemTag.Default, TextDirection.LeftToRight, false, UseShaper.Instance.AddFeatures);

        string[] stages = [.. plan.SubstitutionStages.Select(static s => string.Join(",", s.Lookups.Select(static l => Text(l.FeatureTag))))];

        string[] expected = ["", "nukt", "rphf", "pref", "blwf,cjct", "init,fina,isol,medi", "abvs,haln", ""];
        CollectionAssert.AreEqual(expected, stages, string.Join(" | ", stages));
        for (int stage = 1; stage <= 4; stage++)
        {
            Assert.IsNotNull(plan.GetGsubPause(stage), "the pause after stage " + stage);
        }

        Assert.AreNotEqual(0u, plan.GetMask(Tag("rphf")), "rphf applies to the glyphs the shaper marks");
        Assert.AreEqual(0u, plan.GetMask(Tag("pref")), "pref applies to the whole cluster");
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [DataRow(new[] { 0x1B2D, 0x1B44, 0x1B13, 0x1B35 }, new[] { 1, 40, 5 }, DisplayName = "Balinese: the reph goes after the base, before the post-base vowel")]
    [DataRow(new[] { 0x1B2D, 0x1B44, 0x1B13, 0x1B44, 0x1B13 }, new[] { 1, 40, 3, 1 }, DisplayName = "Balinese: the reph does not pass an explicit virama")]
    [DataRow(new[] { 0x1B13, 0x1B3E, 0x1B35 }, new[] { 4, 1, 5 }, DisplayName = "Balinese: TALING goes before the base")]
    [DataRow(new[] { 0x1B13, 0x1B40 }, new[] { 4, 1, 5 }, DisplayName = "Balinese: the pre-base part of a split vowel goes before the base")]
    [DataRow(new[] { 0x1B13, 0x1B44, 0x1B13, 0x1B3E }, new[] { 1, 3, 4, 1 }, DisplayName = "Balinese: a pre-base vowel does not pass an explicit virama")]
    [DataRow(new[] { 0x1B3E }, new[] { 4, 9 }, DisplayName = "Balinese: a lone TALING goes before its dotted circle")]
    [DataRow(new[] { 0xA98F, 0xA9BF }, new[] { 41, 11 }, DisplayName = "Javanese: the pre-base form of CAKRA goes before the base")]
    [DataRow(new[] { 0xA98F, 0xA9BF, 0xA9BA }, new[] { 13, 41, 11 }, DisplayName = "Javanese: TALING goes before the pre-base form")]
    [DataRow(new[] { 0x0F40, 0x0F90, 0x0F73 }, new[] { 16, 17, 18, 19 }, DisplayName = "Tibetan: II splits and nothing reorders")]
    [DataRow(new[] { 0x1A20, 0x1A60, 0x1A20, 0x1A6E }, new[] { 21, 22, 24, 21 }, DisplayName = "Tai Tham: E stays after an explicit SAKOT")]
    [DataRow(new[] { 0x1A20, 0x1A60, 0x1A3F, 0x1A6E, 0x1A63 }, new[] { 24, 21, 42, 25 }, DisplayName = "Tai Tham: a SAKOT blwf replaced does not block E")]
    [DataRow(new[] { 0x1B13, 0x1B01 }, new[] { 1, 43 }, DisplayName = "Balinese: abvs applies after the reordering")]
    public void Shape_ReordersAfterTheBasicFeatures(int[] text, int[] expected)
    {
        string script = text[0] switch
        {
            >= 0xA980 and <= 0xA9DF => "Java",
            >= 0x0F00 and <= 0x0FFF => "Tibt",
            >= 0x1A20 and <= 0x1AAF => "Lana",
            _ => "Bali",
        };

        ShapedText shaped = Shape(text, script);

        CollectionAssert.AreEqual(expected, shaped.GlyphIds.ToArray().Select(static g => (int)g).ToArray(), string.Join(" ", shaped.GlyphIds.ToArray()));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void Shape_MergesTheClustersOfAReorderedCluster()
    {
        ShapedText shaped = Shape([0x1B13, 0x1B3E, 0x1B35, 0x1B13], "Bali");

        int[] expectedGlyphs = [4, 1, 5, 1];
        int[] expectedClusters = [0, 0, 0, 3];
        CollectionAssert.AreEqual(expectedGlyphs, shaped.GlyphIds.ToArray().Select(static g => (int)g).ToArray());
        CollectionAssert.AreEqual(expectedClusters, shaped.Clusters.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [DataRow(new[] { 0xA840, 0xA841 }, new[] { 50, 53 }, DisplayName = "two joined clusters: init and fina")]
    [DataRow(new[] { 0xA840, 0xA841, 0xA840 }, new[] { 50, 57, 51 }, DisplayName = "three: init, medi, fina")]
    [DataRow(new[] { 0xA840 }, new[] { 54 }, DisplayName = "alone: isol")]
    public void Shape_AppliesTheTopographicalFeaturesByTheJoiningOfTheClusters(int[] text, int[] expected)
    {
        ShapedText shaped = Shape(text, "Phag");

        CollectionAssert.AreEqual(expected, shaped.GlyphIds.ToArray().Select(static g => (int)g).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void ReorderCluster_MovesTheVowelModifierBeforeThePreBaseVowel()
    {
        // KA, a pre-base vowel and a pre-base vowel modifier, as glyphs after the basic features: the modifier goes first, then the vowel.
        GlyphInfo[] cluster =
        [
            Glyph(0x1B13, 1),
            Glyph(0x1B3E, 4),
            Glyph(0x1C2E, 99), // a code point whose class the test sets below
        ];
        cluster[2].Indic.Category = (IndicCategory)(byte)UseCategory.VowelModPre;

        bool moved = UseShaper.ReorderCluster(cluster);

        Assert.IsTrue(moved);
        int[] expected = [99, 4, 1];
        CollectionAssert.AreEqual(expected, cluster.Select(static g => (int)g.GlyphId).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void ReorderCluster_MovesAPreBaseFormThatPrefReplacedByItself()
    {
        // Fonts have pref substitute a ligature of an earlier feature by the same glyph, only so that it goes before the base.
        GlyphInfo[] cluster = [Glyph(0xA9A4, 1), Glyph(0xA9A0, 2)];
        cluster[1].Indic.Flags |= (IndicFlags)(byte)UseGlyphFlags.Pref;

        Assert.IsTrue(UseShaper.ReorderCluster(cluster));

        int[] expected = [2, 1];
        CollectionAssert.AreEqual(expected, cluster.Select(static g => (int)g.GlyphId).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-140")]
    [DataRow("Taml", (int)MarkAdvances.Keep)]
    [DataRow("Khmr", (int)MarkAdvances.Keep)]
    [DataRow("Hang", (int)MarkAdvances.Keep)]
    [DataRow("Mymr", (int)MarkAdvances.ZeroBeforePositioning)]
    [DataRow("Bali", (int)MarkAdvances.ZeroBeforePositioning)]
    [DataRow("Thai", (int)MarkAdvances.ZeroAfterPositioning)]
    [DataRow("Arab", (int)MarkAdvances.ZeroAfterPositioning)]
    [DataRow("Latn", (int)MarkAdvances.ZeroAfterPositioning)]
    public void MarkAdvances_OfEachScript_KeepTheSpacingVowelSigns(string script, int expected)
    {
        Assert.AreEqual((MarkAdvances)expected, ScriptShaper.For(ScriptTag.Parse(script)).MarkAdvances);
    }

    private static GlyphInfo Glyph(int codePoint, ushort glyph)
    {
        var info = new GlyphInfo { CodePoint = codePoint, GlyphId = glyph };
        info.Indic.Category = (IndicCategory)(byte)UseCategories.Get(codePoint);
        info.Indic.Flags = (IndicFlags)(byte)UseClusterType.Standard;
        return info;
    }

    /// <summary>Describes the clusters of a text: per cluster its kind (S standard, V virama-terminated, N standalone, B defective, H hieroglyph) and length.</summary>
    private static string Clusters(int[] text)
    {
        UseCategory[] categories = [.. text.Select(UseCategories.Get)];
        var parts = new List<string>();
        int start = 0;
        while (start < text.Length)
        {
            int end = UseClusterMachine.FindClusterEnd(categories, text, start, out UseClusterType type);
            char letter = type switch
            {
                UseClusterType.Standard => 'S',
                UseClusterType.ViramaTerminated => 'V',
                UseClusterType.Broken => 'B',
                UseClusterType.Hieroglyph => 'H',
                UseClusterType.Number => 'U',
                UseClusterType.Symbol => 'Y',
                _ => 'N',
            };
            parts.Add(letter + (end - start).ToString(System.Globalization.CultureInfo.InvariantCulture));
            start = end;
        }

        return string.Join(" ", parts);
    }

    private static ShapingBuffer Buffer(int[] text)
    {
        var buffer = new ShapingBuffer(0, text.Length, TextDirection.LeftToRight, false);
        for (int i = 0; i < text.Length; i++)
        {
            Assert.IsTrue(buffer.TryAdd(text[i], i));
        }

        return buffer;
    }

    private static int[] CodePoints(ShapingBuffer buffer)
    {
        return [.. buffer.Info.ToArray().Select(static g => g.CodePoint)];
    }

    private static ShapedText Shape(int[] text, string script)
    {
        var builder = new StringBuilder();
        foreach (int codePoint in text)
        {
            builder.Append(char.ConvertFromUtf32(codePoint));
        }

        string s = builder.ToString();
        var request = new ShapingRequest(s_face.Value, 12, TextDirection.LeftToRight, ScriptTag.Parse(script), LanguageSystemTag.Default, false, default);
        return TextShaper.Shared.Shape(s, 0, s.Length, request);
    }

    private static uint Tag(string text)
    {
        return SfntTestFonts.Tag(text.PadRight(4));
    }

    private static string Text(uint tag)
    {
        return Encoding.ASCII.GetString([(byte)(tag >> 24), (byte)(tag >> 16), (byte)(tag >> 8), (byte)tag]);
    }

    /// <summary>The GSUB of the class remarks.</summary>
    private static byte[] Gsub()
    {
        Action<TableWriter, int>[] lookups =
        [
            LayoutTestData.Lookup(4, 0, Ligatures((2, 3, 40))),
            LayoutTestData.Lookup(1, 0, Single([12], [41])),
            LayoutTestData.Lookup(4, 0, Ligatures((22, 23, 42))),
            LayoutTestData.Lookup(1, 0, Single([29, 30], [50, 52])),
            LayoutTestData.Lookup(1, 0, Single([29, 30], [51, 53])),
            LayoutTestData.Lookup(1, 0, Single([29, 30], [54, 55])),
            LayoutTestData.Lookup(1, 0, Single([29, 30], [56, 57])),
            LayoutTestData.Lookup(1, 0, Single([7], [43])),
            LayoutTestData.Lookup(1, 0, Single([60], [61])),
            LayoutTestData.Lookup(1, 0, Single([62], [63])),
            LayoutTestData.Lookup(1, 0, Single([64], [65])),
        ];
        (string Tag, int[] Lookups)[] features =
        [
            ("abvs", [7]),
            ("blwf", [2]),
            ("cjct", [9]),
            ("fina", [4]),
            ("haln", [10]),
            ("init", [3]),
            ("isol", [5]),
            ("medi", [6]),
            ("nukt", [8]),
            ("pref", [1]),
            ("rphf", [0]),
        ];
        return LayoutTestData.LayoutTable(features, lookups);
    }

    /// <summary>A single substitution subtable of format 2; the glyphs are sorted for the coverage table.</summary>
    private static Action<TableWriter> Single(int[] glyphs, int[] substitutes)
    {
        int[] order = [.. Enumerable.Range(0, glyphs.Length).OrderBy(i => glyphs[i])];
        int[] sortedGlyphs = [.. order.Select(i => glyphs[i])];
        int[] sortedSubstitutes = [.. order.Select(i => substitutes[i])];
        return w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(sortedSubstitutes.Length).U16(sortedSubstitutes);
            w.Here16(coverage, subtable);
            w.Coverage1(sortedGlyphs);
        };
    }

    /// <summary>A ligature substitution subtable of two-glyph ligatures (first, second, ligature), the firsts in increasing order.</summary>
    private static Action<TableWriter> Ligatures(params (int First, int Second, int Ligature)[] ligatures)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(ligatures.Length);
            var setFields = new List<int>();
            for (int i = 0; i < ligatures.Length; i++)
            {
                setFields.Add(w.Offset16());
            }

            w.Here16(coverage, subtable);
            w.Coverage1([.. ligatures.Select(static l => l.First)]);
            for (int i = 0; i < ligatures.Length; i++)
            {
                w.Here16(setFields[i], subtable);
                int set = w.Position;
                w.U16(1);
                int ligatureField = w.Offset16();
                w.Here16(ligatureField, set);
                w.U16(ligatures[i].Ligature, 2, ligatures[i].Second);
            }
        };
    }

    private static FontFace Face(byte[] gsub)
    {
        List<(string Tag, byte[] Data)> tables = [.. ReadTables(TestFontFiles.Get(BaseFont).ReadAllBytes()).Where(static t => t.Tag is not ("cmap" or "GSUB" or "GPOS" or "GDEF"))];
        List<(uint Start, uint End, uint Glyph)> groups = [.. s_map.OrderBy(static p => p.Key).Select(static p => ((uint)p.Key, (uint)p.Key, (uint)p.Value))];
        tables.Add(("cmap", TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12, groups)))));
        tables.Add(("GSUB", gsub));
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        Assert.IsGreaterThan(80, faces[0].GlyphCount);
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
