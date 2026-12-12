// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// Family and style matching (T12.02.05, FR-LYT-063, FR-LYT-064, chapter 12 section 6.5): the tiers of name IDs 1, 16, 21, 4 and 6 in any
/// language, the GDI rules of the faces of an ID 1 family, the CSS Fonts 4 order for the other families, the <c>@</c> prefix, the
/// synthesis flags and the order of ties. The expected orders are worked out by hand from the rules of the chapter; the fonts are small
/// ones that the tests build byte by byte, with the names, weights, widths and flags that the test states.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontMatcherTests
{
    private const ushort Regular = 0x40;
    private const ushort Bold = 0x20;
    private const ushort Italic = 0x01;
    private const ushort BoldItalic = 0x21;
    private const ushort Oblique = 0x240;

    private static readonly int[] s_advances = [300, 520, 610, 700];
    private static readonly (int X, int Y)[][] s_contours =
    [
        [],
        [(0, 0), (250, 700), (500, 0)],
        [(0, 0), (0, 100), (100, 100), (100, 0)],
        [(50, 0), (50, 200), (150, 200), (150, 0)],
    ];

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "ps-fontmatcher-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A temporary folder that stays behind is harmless.
        }
    }

    // ------------------------------------------------------------------ the GDI family (name ID 1)

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void GdiFamily_RegularBoldItalicAndBoldItalicFaces_AreChosenByTheirFlags_AndRankedByTheFlagsThatDiffer()
    {
        FontMatcher matcher = MatcherOf(
            Face("Segoe UI", "Segoe UI Regular"),
            Face("Segoe UI", "Segoe UI Bold", 700, Bold, 1),
            Face("Segoe UI", "Segoe UI Italic", 400, Italic, 2),
            Face("Segoe UI", "Segoe UI Bold Italic", 700, BoldItalic, 3));

        // Regular, then the faces with one flag that differs (in index order), then the face with two.
        Assert.AreEqual("Segoe UI Regular|Segoe UI Bold|Segoe UI Italic|Segoe UI Bold Italic", Order(matcher, "Segoe UI", bold: false, italic: false));
        // Bold: the exact face, the regular face, bold italic (one flag off), italic (two off).
        Assert.AreEqual("Segoe UI Bold|Segoe UI Regular|Segoe UI Bold Italic|Segoe UI Italic", Order(matcher, "Segoe UI", bold: true, italic: false));
        Assert.AreEqual("Segoe UI Italic|Segoe UI Regular|Segoe UI Bold Italic|Segoe UI Bold", Order(matcher, "Segoe UI", bold: false, italic: true));
        // Bold italic: the exact face, the faces with one of the flags (the bold weight 700 is nearer to 700 than the italic 400), the regular face.
        Assert.AreEqual("Segoe UI Bold Italic|Segoe UI Bold|Segoe UI Italic|Segoe UI Regular", Order(matcher, "Segoe UI", bold: true, italic: true));

        foreach ((bool bold, bool italic) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            FontMatch first = matcher.Match("Segoe UI", bold, italic)[0];
            Assert.IsFalse(first.SyntheticBold || first.SyntheticItalic, $"bold {bold}, italic {italic}: the face has the style.");
            Assert.AreEqual(FontNameMatch.GdiFamily, first.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void GdiFamily_SemiboldFamilyOfName1_IsItsOwnFamily_AndSynthesizesBoldAndItalic()
    {
        FontMatcher matcher = MatcherOf(
            Face("Segoe UI", "Segoe UI Regular"),
            Face("Segoe UI", "Segoe UI Bold", 700, Bold, 1),
            Face("Segoe UI Semibold", "Segoe UI Semibold", 600, Regular, 0, typographic: "Segoe UI"));

        IReadOnlyList<FontMatch> plain = matcher.Match("Segoe UI Semibold", bold: false, italic: false);
        IReadOnlyList<FontMatch> bold = matcher.Match("segoe ui SEMIBOLD", bold: true, italic: false);
        IReadOnlyList<FontMatch> italic = matcher.Match("Segoe UI Semibold", bold: false, italic: true);
        IReadOnlyList<FontMatch> boldItalic = matcher.Match("Segoe UI Semibold", bold: true, italic: true);

        Assert.AreEqual("Segoe UI Semibold", Order(matcher, "Segoe UI Semibold", false, false), "Only the face of the family: the typographic family does not take part when ID 1 matches.");
        Assert.AreEqual(2, matcher.Match("Segoe UI", false, false).Count, "Segoe UI is the ID 1 family of two faces; the semibold face has it as ID 16 only.");
        Assert.AreEqual((false, false), (plain[0].SyntheticBold, plain[0].SyntheticItalic));
        Assert.AreEqual((true, false), (bold[0].SyntheticBold, bold[0].SyntheticItalic), "The face is not flagged bold, so bold is synthesized on it.");
        Assert.AreEqual((false, true), (italic[0].SyntheticBold, italic[0].SyntheticItalic));
        Assert.AreEqual((true, true), (boldItalic[0].SyntheticBold, boldItalic[0].SyntheticItalic));
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void GdiFamily_BoldItalicWithoutSuchAFace_TakesTheBoldOrItalicFaceNearerTo700_AndSynthesizesTheOtherStyle()
    {
        FontMatcher regularAndBold = MatcherOf(Face("Fam", "Fam Regular"), Face("Fam", "Fam Bold", 700, Bold, 1));
        FontMatcher regularAndItalic = MatcherOf(Face("Fam", "Fam Regular"), Face("Fam", "Fam Italic", 400, Italic, 2));
        FontMatcher both = MatcherOf(Face("Fam", "Fam Regular"), Face("Fam", "Fam Bold", 700, Bold, 1), Face("Fam", "Fam Italic", 400, Italic, 2));
        // The bold face is 200 away from 700, the italic face 100: the italic face is nearer.
        FontMatcher nearer = MatcherOf(Face("Fam", "Fam Regular"), Face("Fam", "Fam Heavy", 900, Bold, 1), Face("Fam", "Fam Semi Italic", 600, Italic, 2));
        FontMatcher onlyRegular = MatcherOf(Face("Fam", "Fam Regular"));

        AssertFirst(regularAndBold, "Fam", true, true, "Fam Bold", synthBold: false, synthItalic: true);
        AssertFirst(regularAndItalic, "Fam", true, true, "Fam Italic", synthBold: true, synthItalic: false);
        AssertFirst(both, "Fam", true, true, "Fam Bold", synthBold: false, synthItalic: true);
        AssertFirst(nearer, "Fam", true, true, "Fam Semi Italic", synthBold: true, synthItalic: false);
        Assert.AreEqual("Fam Semi Italic|Fam Heavy|Fam Regular", Order(nearer, "Fam", true, true));
        AssertFirst(onlyRegular, "Fam", true, true, "Fam Regular", synthBold: true, synthItalic: true);
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void GdiFamily_BoldOrItalicRequest_PrefersTheRegularFaceToAFaceWithTheOtherStyle()
    {
        FontMatcher regularAndItalic = MatcherOf(Face("Fam", "Fam Regular"), Face("Fam", "Fam Italic", 400, Italic, 2));
        FontMatcher regularAndBold = MatcherOf(Face("Fam", "Fam Regular"), Face("Fam", "Fam Bold", 700, Bold, 1));
        FontMatcher onlyBold = MatcherOf(Face("Fam", "Fam Bold", 700, Bold, 1));
        FontMatcher onlyItalic = MatcherOf(Face("Fam", "Fam Italic", 400, Italic, 2));

        AssertFirst(regularAndItalic, "Fam", true, false, "Fam Regular", synthBold: true, synthItalic: false);
        AssertFirst(regularAndBold, "Fam", false, true, "Fam Regular", synthBold: false, synthItalic: true);
        AssertFirst(onlyBold, "Fam", false, false, "Fam Bold", synthBold: false, synthItalic: false);
        AssertFirst(onlyBold, "Fam", false, true, "Fam Bold", synthBold: false, synthItalic: true);
        AssertFirst(onlyItalic, "Fam", true, false, "Fam Italic", synthBold: true, synthItalic: false);
        AssertFirst(onlyItalic, "Fam", false, false, "Fam Italic", synthBold: false, synthItalic: false);
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void GdiFamily_FlagsComeFromFsSelectionOrMacStyle()
    {
        // Bold by macStyle bit 0 only, italic by fsSelection bit 0 only: the face reads as bold italic.
        FontMatcher matcher = MatcherOf(Face("Fam", "Fam Regular"), Face("Fam", "Fam Both", 700, Italic, 1));

        AssertFirst(matcher, "Fam", true, true, "Fam Both", synthBold: false, synthItalic: false);
    }

    // ------------------------------------------------------------------ typographic families (ID 16) and CSS Fonts 4 matching

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void TypographicFamily_WeightsFollowCssFonts4_ForRegularAndBoldRequests()
    {
        FontMatcher matcher = AcmeMatcher();

        // 400: upwards to 500 (Medium), then downwards (Light), then above 500 (Black); the italic face last by its style.
        Assert.AreEqual("Acme Medium|Acme Light|Acme Black|Acme Semibold Italic", Order(matcher, "Acme", false, false));
        // 700: upwards from 700 (Black), then downwards (Medium, Light).
        Assert.AreEqual("Acme Black|Acme Medium|Acme Light|Acme Semibold Italic", Order(matcher, "ACME", true, false));
        // Italic: the italic face first, then the upright faces in the order of the weight 400.
        Assert.AreEqual("Acme Semibold Italic|Acme Medium|Acme Light|Acme Black", Order(matcher, "Acme", false, true));
        Assert.AreEqual("Acme Semibold Italic|Acme Black|Acme Medium|Acme Light", Order(matcher, "Acme", true, true));
        Assert.AreEqual(FontNameMatch.TypographicFamily, matcher.Match("Acme", false, false)[0].Name);
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void TypographicFamily_SynthesisIsRequestedForBoldBelow600AndForUprightFacesOnly()
    {
        FontMatcher matcher = AcmeMatcher();

        (bool Bold, bool Italic)[] regular = Flags(matcher.Match("Acme", false, false));
        (bool Bold, bool Italic)[] bold = Flags(matcher.Match("Acme", true, false));
        (bool Bold, bool Italic)[] italic = Flags(matcher.Match("Acme", false, true));
        (bool Bold, bool Italic)[] boldItalic = Flags(matcher.Match("Acme", true, true));

        CollectionAssert.AreEqual(new[] { (false, false), (false, false), (false, false), (false, false) }, regular, "Nothing is requested.");
        // Black 900: has bold. Medium 500 and Light 300: below 600. Semibold Italic 600: bold enough (the boundary is below 600).
        CollectionAssert.AreEqual(new[] { (false, false), (true, false), (true, false), (false, false) }, bold);
        // Semibold Italic is slanted; the upright faces need the slant.
        CollectionAssert.AreEqual(new[] { (false, false), (false, true), (false, true), (false, true) }, italic);
        CollectionAssert.AreEqual(new[] { (false, false), (false, true), (true, true), (true, true) }, boldItalic);
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void TypographicFamily_WidthComesFirst_NarrowerFacesBeforeWiderOnesAtEqualDistance()
    {
        FontMatcher widths = MatcherOf(
            Face("Wide Seven", "Wide W7", 400, Regular, 0, 7, typographic: "Wide"),
            Face("Wide Two", "Wide W2", 400, Regular, 0, 2, typographic: "Wide"),
            Face("Wide Six", "Wide W6", 400, Regular, 0, 6, typographic: "Wide"),
            Face("Wide Normal", "Wide W5", 400, Regular, 0, 5, typographic: "Wide"),
            Face("Wide Three", "Wide W3", 400, Regular, 0, 3, typographic: "Wide"),
            Face("Wide Nine", "Wide W9", 400, Regular, 0, 9, typographic: "Wide"),
            Face("Wide Four", "Wide W4", 400, Regular, 0, 4, typographic: "Wide"));
        FontMatcher widthBeforeWeight = MatcherOf(
            Face("Mix Condensed Bold", "Mix Condensed Bold", 700, Bold, 1, 3, typographic: "Mix"),
            Face("Mix Regular", "Mix Normal Regular", 400, Regular, 0, 5, typographic: "Mix"));

        // Normal width is not above 100 percent: narrower faces nearest first (4, 3, 2), then wider ones nearest first (6, 7, 9).
        Assert.AreEqual("Wide W5|Wide W4|Wide W3|Wide W2|Wide W6|Wide W7|Wide W9", Order(widths, "Wide", false, false));
        Assert.AreEqual("Mix Normal Regular|Mix Condensed Bold", Order(widthBeforeWeight, "Mix", true, false), "The width is matched before the weight.");
        Assert.IsTrue(widthBeforeWeight.Match("Mix", true, false)[0].SyntheticBold);
        Assert.IsFalse(widthBeforeWeight.Match("Mix", true, false)[1].SyntheticBold);
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void TypographicFamily_StyleOrder_ItalicObliqueNormal_AndNormalObliqueItalic()
    {
        FontMatcher matcher = MatcherOf(
            Face("Slanted Italic", "Slanted Italic", 400, 0x41, 2, typographic: "Slanted"),
            Face("Slanted Oblique", "Slanted Oblique", 400, Oblique, 0, typographic: "Slanted"),
            Face("Slanted Upright", "Slanted Upright", 400, Regular, 0, typographic: "Slanted"));

        Assert.AreEqual("Slanted Upright|Slanted Oblique|Slanted Italic", Order(matcher, "Slanted", false, false));
        Assert.AreEqual("Slanted Italic|Slanted Oblique|Slanted Upright", Order(matcher, "Slanted", false, true));
        CollectionAssert.AreEqual(new[] { (false, false), (false, false), (false, true) }, Flags(matcher.Match("Slanted", false, true)), "Italic and oblique faces are slanted; only the upright one needs synthesis.");
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void TypographicFamily_FacesOfEqualRankKeepTheOrderOfTheIndex()
    {
        FontMatcher matcher = MatcherOf(
            Face("Twin B", "Twin Second", 500, Regular, 0, typographic: "Twin"),
            Face("Twin A", "Twin First", 500, Regular, 0, typographic: "Twin"),
            Face("Twin C", "Twin Third", 500, Regular, 0, typographic: "Twin"));

        Assert.AreEqual("Twin Second|Twin First|Twin Third", Order(matcher, "Twin", false, false));
    }

    // ------------------------------------------------------------------ the name tiers

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void Names_Id1BeatsId16BeatsId21BeatsFullAndPostScriptNames()
    {
        FontMatcher matcher = MatcherOf(
            Face("Tier", "Face With Id 1", 400, Regular, 0),
            Face("Other One", "Face With Id 16", 400, Regular, 0, typographic: "Tier"),
            Face("Other Two", "Face With Id 21", 400, Regular, 0, wws: "Tier"),
            Face("Other Three", "Tier", 400, Regular, 0),
            Face("Other Four", "Face With Id 6", 400, Regular, 0, postScript: "Tier"),
            Face("Lower Sixteen", "Lower 16", 400, Regular, 0, typographic: "Lower"),
            Face("Lower Twenty One", "Lower 21", 400, Regular, 0, wws: "Lower"),
            Face("Last", "Last 21", 400, Regular, 0, wws: "Wws Only"),
            Face("Last Other", "Wws Only", 400, Regular, 0));

        Assert.AreEqual("Face With Id 1", Order(matcher, "Tier", false, false));
        Assert.AreEqual(FontNameMatch.GdiFamily, matcher.Match("Tier", false, false)[0].Name);
        Assert.AreEqual("Lower 16", Order(matcher, "Lower", false, false), "ID 16 comes before ID 21.");
        Assert.AreEqual("Last 21", Order(matcher, "Wws Only", false, false), "ID 21 comes before the full name.");
        Assert.AreEqual(FontNameMatch.WwsFamily, matcher.Match("Wws Only", false, false)[0].Name);
    }

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void Names_Id21Family_IsMatchedByCssFonts4Order()
    {
        FontMatcher matcher = MatcherOf(
            Face("Foo X", "Foo X Bold", 700, Bold, 1, wws: "Foo WWS"),
            Face("Foo Y", "Foo Y Regular", 400, Regular, 0, wws: "Foo WWS", typographic: "Foo Typo"));

        Assert.AreEqual("Foo Y Regular|Foo X Bold", Order(matcher, "foo wws", false, false));
        Assert.AreEqual("Foo X Bold|Foo Y Regular", Order(matcher, "FOO WWS", true, false));
        Assert.AreEqual("Foo Y Regular", Order(matcher, "Foo Typo", false, false), "ID 16 of one face only.");
    }

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void Names_FullNameOrPostScriptName_PicksTheFaceAndSynthesizesOnlyWhatItLacks()
    {
        FontMatcher matcher = MatcherOf(
            Face("Acme Display", "Acme Display Regular", 400, Regular, 0, postScript: "AcmeDisplay-Regular"),
            Face("Acme Display", "Acme Display Bold", 700, Bold, 1, postScript: "AcmeDisplay-Bold"));

        FontMatch byFullName = matcher.Match("acme display bold", bold: false, italic: false)[0];
        FontMatch byPostScript = matcher.Match("ACMEDISPLAY-BOLD", bold: true, italic: false)[0];
        FontMatch italic = matcher.Match("AcmeDisplay-Regular", bold: false, italic: true)[0];
        FontMatch boldOnRegular = matcher.Match("Acme Display Regular", bold: true, italic: false)[0];

        Assert.AreEqual("Acme Display Bold", byFullName.Entry.FullName);
        Assert.AreEqual(FontNameMatch.FullOrPostScriptName, byFullName.Name);
        Assert.IsFalse(byFullName.SyntheticBold, "The request is regular: a bold face is used as it is.");
        Assert.AreEqual("Acme Display Bold", byPostScript.Entry.FullName);
        Assert.IsFalse(byPostScript.SyntheticBold);
        Assert.AreEqual("Acme Display Regular", italic.Entry.FullName);
        Assert.IsTrue(italic.SyntheticItalic);
        Assert.IsTrue(boldOnRegular.SyntheticBold);
        Assert.AreEqual(1, matcher.Match("Acme Display Bold", false, false).Count, "A full name names one face.");
        Assert.AreEqual(2, matcher.Match("Acme Display", false, false).Count, "The family of ID 1 names both.");
    }

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void Names_FullNameOfOneFaceAndPostScriptNameOfAnother_BothAreCandidates_InCssOrder()
    {
        FontMatcher matcher = MatcherOf(
            Face("Alpha", "Shared Name", 700, Bold, 1),
            Face("Beta", "Beta Full", 400, Regular, 0, postScript: "Shared Name"));

        Assert.AreEqual("Beta Full|Shared Name", Order(matcher, "Shared Name", false, false));
        Assert.AreEqual("Shared Name|Beta Full", Order(matcher, "Shared Name", true, false));
    }

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void Names_AnyLanguageOfTheNameTable_Matches()
    {
        FontMatcher matcher = MatcherOf(
            Face(
                "English Name",
                "English Full",
                400,
                Regular,
                0,
                typographic: "English Typographic",
                extra:
                [
                    (3, 1, 0x407, 1, "Deutscher Name"),
                    (3, 1, 0x411, 16, "游ゴシック"),
                    (1, 0, 0, 1, "Mac Name"),
                    (0, 3, 0, 6, "Unicode-Platform-PostScript"),
                    (3, 1, 0x407, 21, "Deutsche WWS Familie"),
                ]),
            Face("Another", "Another Full", 400, Regular, 0));

        Assert.AreEqual("English Full", Order(matcher, "Deutscher Name", false, false));
        Assert.AreEqual("English Full", Order(matcher, "mac name", false, false));
        Assert.AreEqual("English Full", Order(matcher, "游ゴシック", false, false));
        Assert.AreEqual("English Full", Order(matcher, "English Typographic", false, false));
        Assert.AreEqual("English Full", Order(matcher, "unicode-platform-postscript", false, false));
        Assert.AreEqual("English Full", Order(matcher, "DEUTSCHE WWS FAMILIE", false, false));
        Assert.AreEqual(string.Empty, Order(matcher, "Name that nobody has", false, false));
    }

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void Names_IgnoreCaseAndLeadingAndTrailingWhiteSpace_OfTheTypefaceAndOfTheNames()
    {
        FontMatcher matcher = MatcherOf(
            Face("  Padded Name ", "Padded Full", 400, Regular, 0),
            Face("Straße Sans", "Strasse Full", 400, Regular, 0));

        Assert.AreEqual("Padded Full", Order(matcher, "padded name", false, false));
        Assert.AreEqual("Padded Full", Order(matcher, "\t PADDED NAME \r\n", false, false));
        Assert.AreEqual("Strasse Full", Order(matcher, "STRAßE sans", false, false));
        Assert.AreEqual(string.Empty, Order(matcher, "Padded  Name", false, false), "White space inside a name counts.");
        Assert.AreEqual(string.Empty, Order(matcher, "   ", false, false));
        Assert.AreEqual(string.Empty, Order(matcher, string.Empty, false, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => matcher.Match(null!, false, false));
    }

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void Names_NoFaces_MatchNothing()
    {
        FontMatcher matcher = new(FontIndex.Empty.Entries);

        Assert.AreEqual(0, matcher.Match("Anything", false, false).Count);
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontMatcher(null!));
    }

    // ------------------------------------------------------------------ the @ prefix

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void VerticalPrefix_SelectsTheSameFamily_AndMarksTheMatchVertical()
    {
        FontMatcher matcher = MatcherOf(
            Face("MS Gothic", "MS Gothic Regular"),
            Face("MS Gothic", "MS Gothic Bold", 700, Bold, 1));

        IReadOnlyList<FontMatch> vertical = matcher.Match("@MS Gothic", bold: true, italic: false);
        IReadOnlyList<FontMatch> spaced = matcher.Match("  @  ms gothic ", bold: false, italic: false);
        IReadOnlyList<FontMatch> horizontal = matcher.Match("MS Gothic", bold: true, italic: false);

        Assert.AreEqual(Order(matcher, "MS Gothic", true, false), Order(matcher, "@MS Gothic", true, false));
        Assert.AreEqual("MS Gothic Bold|MS Gothic Regular", Order(matcher, "@MS Gothic", true, false));
        Assert.IsTrue(vertical.All(static m => m.Vertical));
        Assert.AreEqual("MS Gothic Regular", spaced[0].Entry.FullName);
        Assert.IsTrue(spaced[0].Vertical);
        Assert.IsFalse(horizontal.Any(static m => m.Vertical));
    }

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void VerticalPrefix_OnlyOneAtSign_AndAFamilyNamedWithAnAtSignStaysReachable()
    {
        FontMatcher matcher = MatcherOf(
            Face("@Odd", "Odd With At"),
            Face("Both", "Both Plain"),
            Face("@Both", "Both With At"));

        Assert.AreEqual("Odd With At", Order(matcher, "@Odd", false, false));
        Assert.IsFalse(matcher.Match("@Odd", false, false)[0].Vertical, "The family is really named @Odd.");
        Assert.AreEqual("Both Plain", Order(matcher, "@Both", false, false), "The family without the prefix is preferred.");
        Assert.IsTrue(matcher.Match("@Both", false, false)[0].Vertical);
        Assert.AreEqual("Both With At", Order(matcher, "@@Both", false, false), "Only one at sign is the prefix; the rest is a name as written.");
        Assert.AreEqual(string.Empty, Order(matcher, "@Missing", false, false));
        Assert.AreEqual(string.Empty, Order(matcher, "@", false, false));
        Assert.AreEqual(string.Empty, Order(matcher, "@   ", false, false));
    }

    // ------------------------------------------------------------------ ties

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void Ties_DocumentFontsBeforeMemoryFonts_ThenTheOrderOfRegistration()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);
        builder.AddMemoryFont(Face("Same", "Same Memory One"));
        builder.AddMemoryFont(Face("Same", "Same Memory Two"));
        builder.AddDocumentFont(Face("Same", "Same Document"));
        var matcher = new FontMatcher(builder.Build().Entries);

        Assert.AreEqual("Same Document|Same Memory One|Same Memory Two", Order(matcher, "Same", false, false));
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void Ties_FilesOfTheCallerBeforeSystemFolders_EachInOrdinalPathOrder_ThenFaceIndex()
    {
        string zebra = WriteFont("caller/zebra.ttf", Face("Same", "Same Zebra"));
        string apple = WriteFont("caller/apple.ttf", Face("Same", "Same Apple"));
        WriteFont("system/aaa.ttf", Face("Same", "Same System"));
        string collection = WriteFont("caller/mango.ttc", SfntTestFonts.Collection(1, [Tables("Same", "Same Mango Zero", 400, Regular, 0, 5, null, null, null, null), Tables("Same", "Same Mango One", 400, Regular, 0, 5, null, null, null, null)]));
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var options = new FontOptions { Sources = new FontSources { Files = [zebra, collection, apple], IncludeSystemFonts = true } };
        using var provider = FontProvider.CreateCore(options, reporter, isShared: false, Host(Path.Combine(_root, "system")));
        var matcher = new FontMatcher(provider.Index.Entries);

        // Caller files in path order (apple, mango with face 0 and 1, zebra), then the system fonts.
        Assert.AreEqual("Same Apple|Same Mango Zero|Same Mango One|Same Zebra|Same System", Order(matcher, "Same", false, false));
        Assert.AreEqual("Same Apple", provider.Resolve(new FontRequest("Same")).Face!.FullName);
    }

    // ------------------------------------------------------------------ through the provider

    [TestMethod]
    [Requirement("FR-LYT-063")]
    [Requirement("FR-LYT-064")]
    public void Provider_Resolve_UsesTheMatcher_ForTypographicFamiliesNamesAndTheVerticalPrefix()
    {
        using FontProvider provider = ProviderOf(
            Face("Acme Light", "Acme Light", 300, Regular, 0, typographic: "Acme"),
            Face("Acme Medium", "Acme Medium", 500, Regular, 0, typographic: "Acme"),
            Face("Acme Black", "Acme Black", 900, Regular, 0, typographic: "Acme", postScript: "Acme-Black"),
            Face("Segoe UI", "Segoe UI Regular"),
            Face("Segoe UI Semibold", "Segoe UI Semibold", 600, Regular, 0, typographic: "Segoe UI"));

        FontResolution regular = provider.Resolve(new FontRequest("Acme"));
        FontResolution bold = provider.Resolve(new FontRequest("acme", Bold: true));
        FontResolution italic = provider.Resolve(new FontRequest("Acme", Italic: true));
        FontResolution byPostScript = provider.Resolve(new FontRequest("Acme-Black"));
        FontResolution vertical = provider.Resolve(new FontRequest("@Acme"));
        FontResolution semibold = provider.Resolve(new FontRequest("Segoe UI Semibold", Bold: true));

        Assert.AreEqual("Acme Medium", regular.Face!.FullName);
        Assert.IsFalse(regular.SyntheticBold || regular.SyntheticItalic);
        Assert.AreEqual("Acme Black", bold.Face!.FullName);
        Assert.IsFalse(bold.SyntheticBold, "The black face has a bold weight.");
        Assert.AreEqual("Acme Medium", italic.Face!.FullName);
        Assert.IsTrue(italic.SyntheticItalic);
        Assert.AreEqual("Acme Black", byPostScript.Face!.FullName);
        Assert.AreEqual("Acme Medium", vertical.Face!.FullName);
        Assert.AreEqual("@Acme", vertical.Request.Family, "The request stays as it was written.");
        Assert.AreEqual("Segoe UI Semibold", semibold.Face!.FullName);
        Assert.IsTrue(semibold.SyntheticBold);
        Assert.IsFalse(provider.Resolve(new FontRequest("Nothing Like It")).IsResolved);
    }

    [TestMethod]
    [Requirement("FR-LYT-063")]
    public void Provider_Resolve_FaceThatVanishedAfterIndexing_LeavesTheNextFaceOfTheSameTier()
    {
        string light = WriteFont("files/a.ttf", Face("Moving Light", "Moving Light", 300, Regular, 0, typographic: "Moving"));
        string medium = WriteFont("files/b.ttf", Face("Moving Medium", "Moving Medium", 500, Regular, 0, typographic: "Moving"));
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        using var provider = FontProvider.CreateCore(
            new FontOptions { Sources = new FontSources { Files = [light, medium], IncludeSystemFonts = false } },
            reporter,
            isShared: false,
            Host(string.Empty));
        File.Delete(medium);

        FontResolution resolution = provider.Resolve(new FontRequest("Moving"));

        Assert.AreEqual("Moving Light", resolution.Face!.FullName);
    }

    [TestMethod]
    [Requirement("FR-LYT-064")]
    public void Provider_Resolve_SeesTheDocumentFonts_AndMatchesThemFirstAmongEqualFaces()
    {
        using FontProvider provider = ProviderOf(Face("Shared", "Shared Installed"), Face("Shared", "Shared Installed Bold", 700, Bold, 1));
        FontFace embedded = Assert.ContainsSingle(FontFace.Load(Face("Shared", "Shared Embedded")));

        using FontProvider overlay = provider.WithDocumentFonts([embedded]);

        Assert.AreEqual("Shared Installed", provider.Resolve(new FontRequest("Shared")).Face!.FullName);
        Assert.AreEqual("Shared Embedded", overlay.Resolve(new FontRequest("Shared")).Face!.FullName, "Two regular faces tie; the document comes first.");
        Assert.AreEqual("Shared Installed Bold", overlay.Resolve(new FontRequest("Shared", Bold: true)).Face!.FullName, "The exact style wins over the origin.");
    }

    // ------------------------------------------------------------------ helpers

    private static void AssertFirst(FontMatcher matcher, string typeface, bool bold, bool italic, string expected, bool synthBold, bool synthItalic)
    {
        FontMatch first = matcher.Match(typeface, bold, italic)[0];
        string message = $"{typeface}, bold {bold}, italic {italic}";
        Assert.AreEqual(expected, first.Entry.FullName, message);
        Assert.AreEqual(synthBold, first.SyntheticBold, message + ": synthetic bold");
        Assert.AreEqual(synthItalic, first.SyntheticItalic, message + ": synthetic italic");
    }

    private static string Order(FontMatcher matcher, string typeface, bool bold, bool italic)
    {
        return string.Join("|", matcher.Match(typeface, bold, italic).Select(static m => m.Entry.FullName));
    }

    private static (bool Bold, bool Italic)[] Flags(IReadOnlyList<FontMatch> matches)
    {
        return [.. matches.Select(static m => (m.SyntheticBold, m.SyntheticItalic))];
    }

    private static FontMatcher AcmeMatcher()
    {
        return MatcherOf(
            Face("Acme Light", "Acme Light", 300, Regular, 0, typographic: "Acme"),
            Face("Acme Medium", "Acme Medium", 500, Regular, 0, typographic: "Acme"),
            Face("Acme Black", "Acme Black", 900, Regular, 0, typographic: "Acme"),
            Face("Acme Semibold", "Acme Semibold Italic", 600, 0x41, 2, typographic: "Acme"));
    }

    private static FontMatcher MatcherOf(params byte[][] fonts)
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var builder = new FontIndexBuilder(reporter);
        foreach (byte[] font in fonts)
        {
            Assert.AreEqual(1, builder.AddMemoryFont(font));
        }

        return new FontMatcher(builder.Build().Entries);
    }

    private static FontProvider ProviderOf(params byte[][] fonts)
    {
        var options = new FontOptions { Sources = new FontSources { MemoryFonts = [.. fonts.Select(static f => (ReadOnlyMemory<byte>)f)], IncludeSystemFonts = false } };
        return FontProvider.Create(options);
    }

    private static SystemFontEnvironment Host(string fonts)
    {
        return new SystemFontEnvironment(
            fonts.Length == 0 ? FontHostPlatform.None : FontHostPlatform.Windows,
            static _ => null,
            folder => folder == Environment.SpecialFolder.Fonts ? fonts : string.Empty);
    }

    private string WriteFont(string relativePath, byte[] data)
    {
        string path = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static byte[] Face(
        string family,
        string fullName,
        int weight = 400,
        ushort selection = Regular,
        ushort macStyle = 0,
        int width = 5,
        string? typographic = null,
        string? wws = null,
        string? postScript = null,
        IReadOnlyList<(int Platform, int Encoding, int Language, int NameId, string Value)>? extra = null)
    {
        return SfntTestFonts.Font(SfntTestFonts.TrueType, Tables(family, fullName, weight, selection, macStyle, width, typographic, wws, postScript, extra));
    }

    private static List<(string Tag, byte[] Data)> Tables(
        string family,
        string fullName,
        int weight,
        ushort selection,
        ushort macStyle,
        int width,
        string? typographic,
        string? wws,
        string? postScript,
        IReadOnlyList<(int Platform, int Encoding, int Language, int NameId, string Value)>? extra)
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables([.. s_contours.Select(static c => c.Length == 0 ? [] : GlyfTestData.Simple(GlyfTestData.On(c)))]);
        FontTableWriter hmtx = new();
        foreach (int advance in s_advances)
        {
            hmtx.U16(advance).S16(0);
        }

        var names = new List<(int Platform, int Encoding, int Language, int NameId, string Value)>
        {
            (3, 1, 0x409, 1, family),
            (3, 1, 0x409, 2, "Regular"),
            (3, 1, 0x409, 4, fullName),
        };
        if (typographic is not null)
        {
            names.Add((3, 1, 0x409, 16, typographic));
            names.Add((3, 1, 0x409, 17, "Style"));
        }

        if (wws is not null)
        {
            names.Add((3, 1, 0x409, 21, wws));
        }

        if (postScript is not null)
        {
            names.Add((3, 1, 0x409, 6, postScript));
        }

        names.AddRange(extra ?? []);
        byte[] cmap = TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment(65, 67, -64), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])));
        return
        [
            ("head", TableBytes.Head(unitsPerEm: 1000, macStyle: macStyle, indexToLocFormat: 1, xMin: 0, yMin: 0, xMax: 500, yMax: 700)),
            ("hhea", TableBytes.Hhea(ascender: 800, descender: -200, lineGap: 0, numberOfMetrics: 4)),
            ("maxp", TableBytes.Maxp10(4)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", cmap),
            ("loca", loca),
            ("glyf", glyf),
            ("OS/2", TableBytes.Os2(4, weight: weight, width: width, selection: selection)),
            ("post", TableBytes.PostHeader(0x00030000).ToArray()),
            ("name", NameTable(names)),
        ];
    }

    private static byte[] NameTable(List<(int Platform, int Encoding, int Language, int NameId, string Value)> records)
    {
        var values = new List<byte[]>();
        foreach ((int platform, _, _, _, string value) in records)
        {
            values.Add(platform == 1 ? Encoding.Latin1.GetBytes(value) : Encoding.BigEndianUnicode.GetBytes(value));
        }

        FontTableWriter writer = new FontTableWriter().U16(0).U16(records.Count).U16(6 + (12 * records.Count));
        int offset = 0;
        for (int i = 0; i < records.Count; i++)
        {
            (int platform, int encoding, int language, int nameId, _) = records[i];
            writer.U16(platform).U16(encoding).U16(language).U16(nameId).U16(values[i].Length).U16(offset);
            offset += values[i].Length;
        }

        foreach (byte[] value in values)
        {
            writer.Bytes(value);
        }

        return writer.ToArray();
    }
}
