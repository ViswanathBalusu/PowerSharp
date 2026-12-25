// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Itemization and caps (T12.05.02, FR-LYT-191, FR-LYT-192, chapter 12 sections 6.4 and 6.11.1): where a paragraph is cut into items, what
/// caps do to the text, and how offsets lead back to the model. The expected cuts are worked out by hand from the chapter.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ItemizerTests
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .,()\u00DF\u0130";
    private const string Han = "\u6F22\u5B57";
    private const string Hebrew = "\u05D0\u05D1\u05D2";

    private static readonly byte[] s_latin = Font("Latin", null, (Letters, 500));
    private static readonly byte[] s_ideographs = Font("Ideographs", null, (Han + "\u3002\uFF08", 1000));
    private static readonly byte[] s_hebrew = Font("Hebrew", null, (Hebrew, 600));
    private static readonly byte[] s_tahoma = Font("Tahoma", null, ("\u0634", 700));

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void MixedScripts_CutAtSlotScriptAndFace()
    {
        using FontProvider provider = Provider(s_latin, s_ideographs);

        ItemizedParagraph result = Itemize(provider, ("ab" + Han + "cd", Style("Latin", "Ideographs")));

        Assert.AreEqual("ab:Latin:Latin:Latin:0|" + Han + ":Han:EastAsian:Ideographs:0|cd:Latin:Latin:Latin:0", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void MixedDirections_CutAtTheBidiLevel()
    {
        using FontProvider provider = Provider(s_latin, s_hebrew);

        ItemizedParagraph result = Itemize(provider, ("ab " + Hebrew + " 12", Style("Latin", complexScript: "Hebrew")));

        // UAX #9: the Hebrew letters are level 1; the space between them and the number takes the embedding level of the number run (I1: 2).
        Assert.AreEqual("0,0,0,1,1,1,1,2,2", string.Join(',', result.Bidi.Levels.ToArray()));
        Assert.AreEqual("0:3@0|3:3@1|6:1@1|7:2@2", string.Join('|', result.Items.Select(static i => $"{i.Start}:{i.Length}@{i.Level}")));
        Assert.IsTrue(result.Items[1].IsRightToLeft);
    }

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void Fallback_CutsWhereAnotherFaceServesTheCluster()
    {
        using FontProvider provider = Provider(Font("Latin", null, ("ab", 500)), s_tahoma);

        ItemizedParagraph result = Itemize(provider, ("\u0634", Style("Latin")), ("ab", Style("Latin")));

        Assert.AreEqual("Tahoma|Latin", string.Join('|', result.Items.Select(static i => i.Face!.FamilyName)));
        Assert.AreEqual("0:1|1:2", string.Join('|', result.Items.Select(static i => $"{i.Start}:{i.Length}")));
    }

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void EqualStylesOfTwoRunsAreOneItem_AndEveryOtherDifferenceCuts()
    {
        using FontProvider provider = Provider(s_latin);
        LayoutRunStyle style = Style("Latin");

        Assert.HasCount(1, Itemize(provider, ("ab", style), ("cd", Style("Latin"))).Items);
        Assert.HasCount(2, Itemize(provider, ("ab", style), ("cd", style with { SizePt = 11 })).Items);
        Assert.HasCount(2, Itemize(provider, ("ab", style), ("cd", style with { SpacingPt = 1 })).Items);
        Assert.HasCount(2, Itemize(provider, ("ab", style), ("cd", style with { Language = "de-DE" })).Items);
        Assert.HasCount(2, Itemize(provider, ("ab", style), ("cd", style with { StyleKey = 4 })).Items);
    }

    [TestMethod]
    [Requirement("FR-LYT-192")]
    public void CapsAll_SharpSBecomesTwoLettersOfOneModelCharacter()
    {
        using FontProvider provider = Provider(s_latin);

        ItemizedParagraph result = Itemize(provider, ("x", Style("Latin")), ("Stra\u00DFe", Style("Latin", language: "de-DE") with { Caps = LayoutCaps.All }));

        Assert.AreEqual("xSTRASSE", result.Text);
        Assert.AreEqual((5, 1), result.GetModelRange(5, 2));
        Assert.AreEqual((5, 1), result.GetModelRange(5, 1));
        Assert.AreEqual((5, 1), result.GetModelRange(6, 1));
        Assert.AreEqual((6, 1), result.GetModelRange(7, 1));
        Assert.AreEqual((0, 7), result.GetModelRange(0, 8));
        Assert.AreEqual((7, 0), result.GetModelRange(8, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-192")]
    public void CapsAll_UsesTheLanguageOfTheRun()
    {
        using FontProvider provider = Provider(s_latin);
        LayoutRunStyle caps = Style("Latin") with { Caps = LayoutCaps.All };

        Assert.AreEqual("I", Itemize(provider, ("i", caps)).Text);
        Assert.AreEqual("\u0130", Itemize(provider, ("i", caps with { Language = "tr-TR" })).Text);
    }

    [TestMethod]
    [Requirement("FR-LYT-192")]
    public void CapsAll_KeepsSurrogatePairsApartInTheMap()
    {
        string upper = CapsTransform.ToCapitals("a\U00010428b", "en-US", out OffsetMap? map);

        // DESERET SMALL LETTER LONG I has the capital U+10400.
        Assert.AreEqual("A\U00010400B", upper);
        Assert.AreEqual("0,1,2,3,4", string.Join(',', Enumerable.Range(0, 5).Select(i => map![i])));
        Assert.AreSame("AB", CapsTransform.ToCapitals("AB", "en-US", out map));
        Assert.IsNull(map);
    }

    [TestMethod]
    [Requirement("FR-LYT-192")]
    public void SmallCaps_WithoutTheFeature_ShrinkOnlyTheLowerCaseLetters()
    {
        using FontProvider provider = Provider(s_latin);

        ItemizedParagraph result = Itemize(provider, ("Ab\u00DF1c", Style("Latin") with { Caps = LayoutCaps.Small }));

        Assert.AreEqual("ABSS1C", result.Text);
        Assert.AreEqual("0:1x1|1:3x0.8|4:1x1|5:1x0.8", string.Join('|', result.Items.Select(static i => FormattableString.Invariant($"{i.Start}:{i.Length}x{i.SizeScale}"))));
        Assert.IsFalse(result.Items[1].UsesSmallCapsFeature);
        Assert.AreEqual(8f, result.Items[1].GetEmSize(1), 1e-5f);
        Assert.AreEqual((2, 1), result.GetModelRange(3, 1));
    }

    [TestMethod]
    [Requirement("FR-LYT-152")]
    public void SmallCaps_WithTheFeature_KeepTheText()
    {
        using FontProvider provider = Provider(Font("Caps", [("GSUB", SingleSubstitution("smcp", [1, 2], [3, 4]))], ("abAB", 500)));

        // The layout tables of the test helper give the Latin script only the language system of Turkish.
        ItemizedParagraph result = Itemize(provider, ("Ab", Style("Caps", language: "tr-TR") with { Caps = LayoutCaps.Small }));

        Assert.AreEqual("Ab", result.Text);
        Assert.HasCount(1, result.Items);
        Assert.IsTrue(result.Items[0].UsesSmallCapsFeature);
        Assert.AreEqual(1f, result.Items[0].SizeScale);
    }

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void TabsBreaksAndObjectsAreItemsOfTheirOwn()
    {
        using FontProvider provider = Provider(s_latin);
        LayoutRunStyle style = Style("Latin");
        var paragraph = new LayoutParagraph(
            new LayoutParagraphStyle(),
            [
                new LayoutInline.Text("a\t\tb", style, 0, 4),
                new LayoutInline.Break(style, 4),
                new LayoutInline.Object(new InlineObjectMetrics(20, 8, 2), 7, style, 5),
                new LayoutInline.Text("12", style, 6, 1, IsField: true),
            ],
            style with { SizePt = 30 },
            null,
            0);

        ItemizedParagraph result = Itemizer(provider).Itemize(paragraph);

        Assert.AreEqual("a\t\tb\u2028\uFFFC12", result.Text);
        Assert.AreEqual("Text,Tab,Tab,Text,Break,Object,Text", string.Join(',', result.Items.Select(static i => i.Kind)));
        Assert.AreEqual(7, result.Items[5].InlineObject!.ObjectId);
        Assert.IsNotNull(result.Items[4].Face);
        Assert.AreEqual((6, 1), result.GetModelRange(7, 1), "A field is one unit of the model.");
        Assert.AreEqual(30f, result.EndItem.GetEmSize(1));
        Assert.AreEqual(5, result.FindItem(5));
    }

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void EmptyParagraph_HasNoItemsButTheFaceOfItsEnd()
    {
        using FontProvider provider = Provider(s_latin);

        ItemizedParagraph result = Itemize(provider);

        Assert.AreEqual(string.Empty, result.Text);
        Assert.IsEmpty(result.Items);
        Assert.AreEqual("Latin", result.EndItem.Face!.FamilyName);
        Assert.AreEqual((0, 0), result.GetModelRange(0, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void VerticalText_CutsAtTheOrientation()
    {
        using FontProvider provider = Provider(s_latin, s_ideographs);
        LayoutParagraph paragraph = Paragraph(null, (Han + "ab\uFF08", Style("Latin", "Ideographs")));

        // Vertical_Orientation: ideographs U, Latin letters R, U+FF08 Tr, which rotates because the face has no vertical alternate.
        Assert.AreEqual("0:2Upright|2:2Sideways|4:1Sideways", Orientations(Itemizer(provider).Itemize(paragraph, LayoutVerticalType.EastAsianVertical)));
        Assert.AreEqual("0:2Stacked|2:2Stacked|4:1Stacked", Orientations(Itemizer(provider).Itemize(paragraph, LayoutVerticalType.WordArtVertical)));
        Assert.AreEqual("0:2Horizontal|2:2Horizontal|4:1Horizontal", Orientations(Itemizer(provider).Itemize(paragraph, LayoutVerticalType.Vertical270)));
    }

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void VerticalText_AVerticalAlternateKeepsABracketUpright()
    {
        using FontProvider provider = Provider(Font("Ideographs", [("GSUB", SingleSubstitution("vert", [1], [3]))], ("\uFF08\u6F22", 1000)));

        ItemizedParagraph result = Itemizer(provider).Itemize(Paragraph(null, ("\uFF08\u6F22", Style("Ideographs"))), LayoutVerticalType.EastAsianVertical);

        Assert.AreEqual("0:2Upright", Orientations(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-105")]
    public void RightToLeftRuns_AreOneEmbedding()
    {
        using FontProvider provider = Provider(s_latin);
        LayoutRunStyle rtl = Style("Latin") with { RightToLeft = true };

        ItemizedParagraph result = Itemize(provider, ("a", Style("Latin")), ("b", rtl), ("c", rtl with { SizePt = 12 }));

        // RLE raises to level 1; Latin letters inside it are level 2 (rule I2).
        Assert.AreEqual("0,2,2", string.Join(',', result.Bidi.Levels.ToArray()));
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void MissingSymbolFont_ShapesTheUnicodeCharacters_AndKeepsTheOffsets()
    {
        using FontProvider provider = Provider(Font("Latin", null, ("\u263A", 600)));

        ItemizedParagraph result = Itemize(provider, ("JJ", Style("Wingdings")));

        // Wingdings 0x4A is the smiling face.
        Assert.AreEqual("JJ", result.Text);
        Assert.AreEqual("\u263A\u263A", result.Items.Single().Mapped!.Text);
        Assert.AreEqual((1, 1), result.Items[0].Mapped!.Offsets.GetSourceRange(1, 1));
    }

    [TestMethod]
    [Requirement("FR-LYT-294")]
    public void BaselineShift_ScalesTheSize_WithTheAutofitScale()
    {
        using FontProvider provider = Provider(s_latin);

        ItemizedParagraph result = Itemize(provider, ("a", Style("Latin", size: 18) with { BaselineShift = 0.3f }));

        Assert.AreEqual(6f, result.Items[0].GetEmSize(0.5f), 1e-5f);
    }

    [TestMethod]
    [Requirement("FR-LYT-191")]
    public void ThemeScriptMap_GivesTheEastAsianTypefaceOfTheLanguage()
    {
        using FontProvider provider = Provider(s_latin, s_ideographs);
        LayoutRunStyle style = Style("Latin", language: "ja-JP");
        var theme = new ThemeScriptMap([new KeyValuePair<string, string>("Jpan", "Ideographs")]);

        ItemizedParagraph result = Itemize(provider, (Han, style with { Fonts = style.Fonts with { EastAsian = new FontSlotRequest(string.Empty, theme) } }));

        Assert.AreEqual("Ideographs", result.Items.Single().Face!.FamilyName);
    }

    private static ItemizedParagraph Itemize(IFontProvider provider, params (string Text, LayoutRunStyle Style)[] runs)
    {
        return Itemizer(provider).Itemize(Paragraph(null, runs));
    }

    private static string Describe(ItemizedParagraph paragraph)
    {
        return string.Join('|', paragraph.Items.Select(i => $"{paragraph.Text.Substring(i.Start, i.Length)}:{i.Script}:{i.Slot}:{i.Face!.FamilyName}:{i.Level}"));
    }

    private static string Orientations(ItemizedParagraph paragraph)
    {
        return string.Join('|', paragraph.Items.Select(static i => $"{i.Start}:{i.Length}{i.Orientation}"));
    }
}
