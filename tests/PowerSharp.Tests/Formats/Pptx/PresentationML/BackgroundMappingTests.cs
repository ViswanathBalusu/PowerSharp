// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.PresentationML;

/// <summary>
/// Tests of the background model and its mapping (T10.01.08): <see cref="SlideBackground"/> on every page kind, the reader and the writer of <c>p:bg</c>
/// (<c>p:bgPr</c> and <c>p:bgRef</c>, <c>bwMode</c>, <c>shadeToTitle</c>), the mutual exclusion of the two forms, the empty <c>a:effectLst</c> that PowerPoint writes, and the content
/// that the model does not hold. The expected XML is written out by hand from CT_Background, CT_BackgroundProperties and CT_BackgroundFillStyleReference of ECMA-376 Part 1
/// section 19.3.1 (child order, attribute names and defaults) and from the rules of spec 10 section 5.5; XML is compared as an infoset, not as text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-072")]
[Requirement("FR-FMT-074")]
[Requirement("SR-FMT-040")]
[Requirement("SR-FMT-041")]
[Requirement("SR-FMT-042")]
[Requirement("SR-FMT-111")]
public sealed class BackgroundMappingTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string X = "urn:test:x";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";

    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";
    private const string EmptyEffects = "<a:effectLst/>";

    private static readonly XNamespace s_p = P;
    private static readonly ImageReference s_png = new(BlobId.Compute(Encoding.UTF8.GetBytes("png bytes")), "image/png", "/ppt/media/image1.png");

    // Backgrounds as PowerPoint writes them, so that writing what was read gives the same infoset (the round-trip test). Each is the p:bg element.
    private static readonly string[] s_roundTripFixtures =
    [
        // A solid fill and the empty effect list.
        "<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"1F497D\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>",

        // Black-and-white mode and shadeToTitle, a no-fill background.
        "<p:bg bwMode=\"gray\"><p:bgPr shadeToTitle=\"1\"><a:noFill/><a:effectLst/></p:bgPr></p:bg>",

        // shadeToTitle written at its default stays written.
        "<p:bg><p:bgPr shadeToTitle=\"0\"><a:solidFill><a:schemeClr val=\"bg1\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>",

        // A gradient with a rotation flag and a linear direction.
        "<p:bg><p:bgPr><a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"accent1\"/></a:gs><a:gs pos=\"100000\"><a:schemeClr val=\"accent2\"/></a:gs></a:gsLst>"
        + "<a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill><a:effectLst/></p:bgPr></p:bg>",

        // A pattern.
        "<p:bg><p:bgPr><a:pattFill prst=\"pct5\"><a:fgClr><a:srgbClr val=\"FF0000\"/></a:fgClr><a:bgClr><a:srgbClr val=\"FFFFFF\"/></a:bgClr></a:pattFill><a:effectLst/></p:bgPr></p:bg>",

        // An effect list maps to the effect records and is written back from them; an effect DAG maps to its tree and is written back as read.
        "<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:effectLst><a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" algn=\"tl\" rotWithShape=\"0\">"
        + "<a:prstClr val=\"black\"><a:alpha val=\"40000\"/></a:prstClr></a:outerShdw></a:effectLst></p:bgPr></p:bg>",
        "<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:effectDag><a:cont type=\"tree\"/></a:effectDag></p:bgPr></p:bg>",

        // The extension list of p:bgPr follows the effects.
        "<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:effectLst/><p:extLst><p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><y:thing xmlns:y=\"urn:test:y\" v=\"1\"/></p:ext></p:extLst></p:bgPr></p:bg>",

        // A reference to a background style, with and without a color, and with an element after the color that no record holds.
        "<p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>",
        "<p:bg bwMode=\"auto\"><p:bgRef idx=\"3\"><a:srgbClr val=\"336699\"/></p:bgRef></p:bg>",
        "<p:bg><p:bgRef idx=\"0\"/></p:bg>",
        "<p:bg><p:bgRef idx=\"1002\"><a:schemeClr val=\"bg2\"/><a:srgbClr val=\"00FF00\"/></p:bgRef></p:bg>",

        // A mode that is not in the schema keeps its spelling.
        "<p:bg bwMode=\"mauve\"><p:bgRef idx=\"1\"/></p:bg>",
    ];

    // ---- every page kind owns a background (FR-FMT-072, IR-FMT-003) -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void EveryPageKind_OwnsOneBackground_ThatDeclaresNothing()
    {
        using var presentation = new Presentation();
        SlideBase[] pages =
        [
            new Slide(presentation),
            new SlideLayout(presentation),
            new SlideMaster(presentation),
            new NotesSlide(presentation),
            new NotesMaster(presentation),
            new HandoutMaster(presentation),
        ];

        foreach (SlideBase page in pages)
        {
            Assert.IsNull(page.BackgroundOrNull, page.Kind + ": nothing is created before it is asked for.");
            SlideBackground background = page.Background;

            Assert.IsNotNull(background, page.Kind.ToString());
            Assert.AreSame(background, page.Background, page.Kind + ": one background for the whole life of the page.");
            Assert.AreSame(page, background.Parent, page.Kind.ToString());
            Assert.IsNull(background.Properties, page.Kind.ToString());
            Assert.IsNull(background.StyleReference, page.Kind.ToString());
            Assert.IsNull(background.BlackWhiteMode, page.Kind.ToString());
            Assert.IsNull(background.BlackWhiteModeToken, page.Kind.ToString());
            Assert.IsFalse(background.HasPreserved, page.Kind.ToString());
        }

        Assert.AreEqual(6, pages.Select(static page => page.Background).Distinct().Count());
    }

    [TestMethod]
    public void Background_IsCreatedOnFirstUse_AndReadingItIsNotAMutation()
    {
        using var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        long version = presentation.Version;

        SlideBackground background = slide.Background;

        Assert.AreSame(background, slide.BackgroundOrNull);
        Assert.AreEqual(version, presentation.Version);
        Assert.AreSame(presentation, background.Presentation);
    }

    // ---- the model: the two forms exclude each other (invariant 2 of spec 10 section 3.4) -------------------------------------------------------------------------

    [TestMethod]
    public void Assigning_OneForm_RemovesTheOther_InOneMutation()
    {
        using var presentation = new Presentation();
        SlideBackground background = AddSlide(presentation).Background;
        var properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)));
        var reference = new BackgroundStyleReference(1001, ColorSpec.FromScheme(SchemeColor.Background1));
        long version = presentation.Version;

        background.Properties = properties;
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(properties, background.Properties);
        Assert.IsNull(background.StyleReference);

        background.StyleReference = reference;
        Assert.AreEqual(version + 2, presentation.Version, "Replacing one form with the other is one mutation.");
        Assert.AreEqual(reference, background.StyleReference);
        Assert.IsNull(background.Properties);

        background.Properties = properties;
        Assert.AreEqual(version + 3, presentation.Version);
        Assert.AreEqual(properties, background.Properties);
        Assert.IsNull(background.StyleReference);
    }

    [TestMethod]
    public void Assigning_NullToOneForm_LeavesTheOtherAlone()
    {
        using var presentation = new Presentation();
        SlideBackground background = AddSlide(presentation).Background;
        var reference = new BackgroundStyleReference(2);
        background.StyleReference = reference;
        long version = presentation.Version;

        background.Properties = null;

        Assert.AreEqual(version, presentation.Version, "There was nothing to remove.");
        Assert.AreEqual(reference, background.StyleReference);

        background.StyleReference = null;
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsNull(background.StyleReference);
        Assert.IsNull(background.Properties);
    }

    [TestMethod]
    public void Assigning_AnEqualValue_ChangesNothing()
    {
        using var presentation = new Presentation();
        SlideBackground background = AddSlide(presentation).Background;
        background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)), shadeToTitle: true);
        background.BlackWhiteMode = BlackWhiteMode.Gray;
        long version = presentation.Version;

        background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)), shadeToTitle: true);
        background.BlackWhiteMode = BlackWhiteMode.Gray;

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Records_HaveValueEquality_AndRejectWhatTheSchemaCannotHold()
    {
        Assert.AreEqual(new BackgroundProperties(Fill.None, shadeToTitle: true), new BackgroundProperties(Fill.None, shadeToTitle: true));
        Assert.AreNotEqual(new BackgroundProperties(Fill.None, shadeToTitle: true), new BackgroundProperties(Fill.None, shadeToTitle: false));
        Assert.AreEqual(new BackgroundProperties(Fill.None, new EffectList(Glow: new Glow(ColorSpec.FromSrgb(1, 1, 1)))), new BackgroundProperties(Fill.None, new EffectList(Glow: new Glow(ColorSpec.FromSrgb(1, 1, 1)))));
        Assert.AreNotEqual(new BackgroundProperties(Fill.None), new BackgroundProperties(Fill.None, EffectList.Empty), "No effects declared differs from the explicit empty list.");
        Assert.AreEqual(new BackgroundStyleReference(5, ColorSpec.FromSrgb(1, 1, 1)), new BackgroundStyleReference(5, ColorSpec.FromSrgb(1, 1, 1)));
        Assert.AreNotEqual(new BackgroundStyleReference(5), new BackgroundStyleReference(6));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new BackgroundProperties(null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BackgroundStyleReference(-1));
    }

    [TestMethod]
    public void BlackWhiteMode_IsADeclaredValue_AndAnUnknownModeOnlyComesFromAFile()
    {
        using var presentation = new Presentation();
        SlideBackground background = AddSlide(presentation).Background;

        background.BlackWhiteMode = BlackWhiteMode.InverseGray;
        Assert.AreEqual("invGray", background.BlackWhiteModeToken);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => background.BlackWhiteMode = BlackWhiteMode.Unknown);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => background.BlackWhiteMode = (BlackWhiteMode)99);
        Assert.AreEqual(BlackWhiteMode.InverseGray, background.BlackWhiteMode, "A rejected value changes nothing.");

        background.BlackWhiteMode = null;
        Assert.IsNull(background.BlackWhiteModeToken);
    }

    [TestMethod]
    public void Rollback_RestoresBothFormsAndTheBlackWhiteMode()
    {
        using var presentation = new Presentation();
        SlideBackground background = AddSlide(presentation).Background;
        var properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(9, 9, 9)));
        background.Properties = properties;
        background.BlackWhiteMode = BlackWhiteMode.Black;

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            background.StyleReference = new BackgroundStyleReference(1001);
            background.BlackWhiteMode = BlackWhiteMode.White;
            Assert.IsNull(background.Properties);
            Assert.IsTrue(transaction.IsReversible);

            transaction.Rollback();
        }

        Assert.AreEqual(properties, background.Properties);
        Assert.IsNull(background.StyleReference);
        Assert.AreEqual(BlackWhiteMode.Black, background.BlackWhiteMode);
    }

    // ---- reading (SR-FMT-040 to SR-FMT-042) -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_BackgroundProperties_MapsTheFillAndKeepsTheDefaults()
    {
        using Outcome outcome = Read("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>" + Tree);

        SlideBackground background = outcome.Slide.Background;
        Assert.AreEqual(new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(0xFF, 0, 0)), EffectList.Empty, shadeToTitle: false), background.Properties);
        Assert.IsNull(background.StyleReference);
        Assert.IsNull(background.BlackWhiteMode, "An absent bwMode is not declared.");
        Assert.IsFalse(background.HasPreserved);
        Assert.IsFalse(outcome.Slide.HasPreserved);
        outcome.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ShadeToTitleAndBlackWhiteMode_AreMapped()
    {
        using Outcome outcome = Read("<p:bg bwMode=\"ltGray\"><p:bgPr shadeToTitle=\"true\"><a:noFill/></p:bgPr></p:bg>" + Tree);

        SlideBackground background = outcome.Slide.Background;
        Assert.AreEqual(new BackgroundProperties(Fill.None, shadeToTitle: true), background.Properties);
        Assert.AreEqual(BlackWhiteMode.LightGray, background.BlackWhiteMode);
        Assert.AreEqual("ltGray", background.BlackWhiteModeToken);
    }

    [TestMethod]
    public void Read_EveryBlackWhiteModeToken_MapsToItsMember()
    {
        (string Token, BlackWhiteMode Mode)[] expected =
        [
            ("clr", BlackWhiteMode.Color),
            ("auto", BlackWhiteMode.Automatic),
            ("gray", BlackWhiteMode.Gray),
            ("ltGray", BlackWhiteMode.LightGray),
            ("invGray", BlackWhiteMode.InverseGray),
            ("grayWhite", BlackWhiteMode.GrayWhite),
            ("blackGray", BlackWhiteMode.BlackGray),
            ("blackWhite", BlackWhiteMode.BlackWhite),
            ("black", BlackWhiteMode.Black),
            ("white", BlackWhiteMode.White),
            ("hidden", BlackWhiteMode.Hidden),
        ];

        foreach ((string token, BlackWhiteMode mode) in expected)
        {
            using Outcome outcome = Read("<p:bg bwMode=\"" + token + "\"><p:bgRef idx=\"1\"/></p:bg>" + Tree);

            Assert.AreEqual(mode, outcome.Slide.Background.BlackWhiteMode, token);
            Assert.AreEqual(token, outcome.Slide.Background.BlackWhiteModeToken, token);
        }
    }

    [TestMethod]
    public void Read_UnknownBlackWhiteModeToken_IsKeptAndWrittenBack()
    {
        using Outcome outcome = Read("<p:bg bwMode=\"Gray\"><p:bgRef idx=\"1\"/></p:bg>" + Tree);

        Assert.AreEqual(BlackWhiteMode.Unknown, outcome.Slide.Background.BlackWhiteMode, "Tokens are case-sensitive.");
        Assert.AreEqual("Gray", outcome.Slide.Background.BlackWhiteModeToken);
        Assert.AreEqual("Gray", (string?)Background(WriteSlide(outcome)).Attribute("bwMode"));
    }

    [TestMethod]
    public void Read_StyleReference_MapsTheIndexAndTheColor()
    {
        using Outcome outcome = Read("<p:bg><p:bgRef idx=\"1003\"><a:schemeClr val=\"bg2\"/></p:bgRef></p:bg>" + Tree);

        SlideBackground background = outcome.Slide.Background;
        Assert.AreEqual(new BackgroundStyleReference(1003, ColorSpec.FromScheme(SchemeColor.Background2)), background.StyleReference);
        Assert.IsNull(background.Properties);
        Assert.IsFalse(background.HasPreserved);
        outcome.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_StyleReferenceWithoutColor_HasNoColor()
    {
        using Outcome outcome = Read("<p:bg><p:bgRef idx=\"1\"/></p:bg>" + Tree);

        Assert.AreEqual(new BackgroundStyleReference(1), outcome.Slide.Background.StyleReference);
        Assert.IsNull(outcome.Slide.Background.StyleReference!.Color);
    }

    [TestMethod]
    public void Read_StyleReferenceWithoutIndex_ReportsPS0410AndReadsZero()
    {
        using Outcome outcome = Read("<p:bg><p:bgRef><a:srgbClr val=\"00FF00\"/></p:bgRef></p:bg>" + Tree);

        Assert.AreEqual(new BackgroundStyleReference(0, ColorSpec.FromSrgb(0, 0xFF, 0)), outcome.Slide.Background.StyleReference);
        outcome.Sink.AssertCount("PS0410", 1);
    }

    [TestMethod]
    public void Read_StyleReferenceIndexBeyondInt32_IsClamped()
    {
        using Outcome outcome = Read("<p:bg><p:bgRef idx=\"4294967295\"/></p:bg>" + Tree);

        Assert.AreEqual(int.MaxValue, outcome.Slide.Background.StyleReference!.Index);
        outcome.Sink.AssertCount("PS0411", 1);
    }

    [TestMethod]
    public void Read_PropertiesWithoutFill_ReportsPS0410AndReadsNoFill()
    {
        using Outcome outcome = Read("<p:bg><p:bgPr><a:effectLst/></p:bgPr></p:bg>" + Tree);

        Assert.AreEqual(new BackgroundProperties(Fill.None, EffectList.Empty), outcome.Slide.Background.Properties);
        outcome.Sink.AssertCount("PS0410", 1);
    }

    [TestMethod]
    public void Read_BothChoices_MapsTheFirstAndPreservesTheSecond()
    {
        using Outcome outcome = Read(
            "<p:bg><p:bgRef idx=\"1001\"/><p:bgPr><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>" + Tree);

        SlideBackground background = outcome.Slide.Background;
        Assert.AreEqual(new BackgroundStyleReference(1001), background.StyleReference);
        Assert.IsNull(background.Properties, "The two forms are mutually exclusive.");
        AssertSequence(Describe(background.Preserved), "Element p:bgPr BeforeChild(1)");
    }

    [TestMethod]
    public void Read_EmptyBackground_DeclaresNothingAndIsNotWritten()
    {
        using Outcome outcome = Read("<p:bg bwMode=\"gray\"/>" + Tree);

        Assert.IsNull(outcome.Slide.Background.Properties);
        Assert.IsNull(outcome.Slide.Background.StyleReference);
        Assert.AreEqual(BlackWhiteMode.Gray, outcome.Slide.Background.BlackWhiteMode);
        Assert.IsNull(WriteSlide(outcome).Element(s_p + "cSld")!.Element(s_p + "bg"), "The schema requires one of the two children, so there is no p:bg to write.");
    }

    [TestMethod]
    public void Read_NoBackground_LeavesTheInheritance()
    {
        using Outcome outcome = Read(Tree);

        Assert.IsNull(outcome.Slide.BackgroundOrNull);
        Assert.IsNull(WriteSlide(outcome).Element(s_p + "cSld")!.Element(s_p + "bg"));
        Assert.IsNull(outcome.Slide.BackgroundOrNull, "Writing does not create it.");
    }

    [TestMethod]
    public void Read_TheSecondBackground_IsPreservedNotMapped()
    {
        using Outcome outcome = Read("<p:bg><p:bgRef idx=\"1\"/></p:bg><p:bg><p:bgRef idx=\"2\"/></p:bg>" + Tree);

        Assert.AreEqual(new BackgroundStyleReference(1), outcome.Slide.Background.StyleReference);
        Assert.IsTrue(outcome.Slide.Preserved.Any(static payload => payload.LocalName == "bg"));
    }

    // ---- reading and writing: what the model does not hold -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_UnknownContentOfTheBackground_KeepsItsPlace()
    {
        string body = "<p:bg x:mark=\"1\" other=\"2\" bwMode=\"gray\"><p:first/><p:bgRef idx=\"1001\"/><p:last><y:z xmlns:y=\"urn:test:y\"/></p:last></p:bg>" + Tree;
        using Outcome outcome = Read(body);

        SlideBackground background = outcome.Slide.Background;
        AssertSequence(
            Describe(background.Preserved),
            "Attribute x:mark Attributes",
            "Attribute other Attributes",
            "Element p:first BeforeChild(0)",
            "Element p:last BeforeChild(1)");
        Assert.IsFalse(outcome.Slide.HasPreserved, "The unknown content belongs to p:bg, not to the page.");

        XElement bg = Background(WriteSlide(outcome));
        AssertSequence(bg.Elements().Select(static e => e.Name.LocalName), "first", "bgRef", "last");
        Assert.AreEqual("1", (string?)bg.Attribute(XName.Get("mark", X)));
        Assert.AreEqual("2", (string?)bg.Attribute("other"));
        Assert.AreEqual("gray", (string?)bg.Attribute("bwMode"));
        Assert.IsNotNull(bg.Element(s_p + "last")!.Element(XName.Get("z", "urn:test:y")));
    }

    [TestMethod]
    public void RoundTrip_ContentOfTheBackgroundInAnIgnorableNamespace_StaysInTheBackground()
    {
        using Outcome outcome = Read("<p:bg><x:before/><p:bgRef idx=\"1\"/><x:after/></p:bg>" + Tree);

        AssertSequence(Describe(outcome.Slide.Background.Preserved), "Element x:before BeforeChild(0)", "Element x:after BeforeChild(1)");
        XElement bg = Background(WriteSlide(outcome));
        AssertSequence(bg.Elements().Select(static e => e.Name.LocalName), "before", "bgRef", "after");
    }

    [TestMethod]
    public void Read_PreservedContent_IsInTheInventoryOfThePresentation()
    {
        using Outcome outcome = Read("<p:bg><p:first/><p:bgRef idx=\"1\"/></p:bg>" + Tree);

        outcome.Presentation.PageIds.AssignNewId(outcome.Slide);
        outcome.Presentation.Slides.AttachLast(outcome.Slide);
        Assert.IsTrue(outcome.Presentation.PreservedContent.Items.Any(item => ReferenceEquals(item.Owner, outcome.Slide.Background)), "The background is a holder of preserved content.");
    }

    [TestMethod]
    [Requirement("SR-FMT-060")]
    public void RoundTrip_TheEffectListOfTheBackground_MapsToTheEffectRecords_AndIsWrittenBack()
    {
        string effects = "<a:effectLst><a:glow rad=\"101600\"><a:srgbClr val=\"FF0000\"/></a:glow></a:effectLst>";
        using Outcome outcome = Read("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill>" + effects + "</p:bgPr></p:bg>" + Tree);

        Assert.AreEqual(new EffectList(Glow: new Glow(ColorSpec.FromSrgb(0xFF, 0, 0), new Length(101_600))), outcome.Slide.Background.Properties!.Effects);
        outcome.Sink.AssertNone();

        XElement bgPr = Background(WriteSlide(outcome)).Element(s_p + "bgPr")!;

        AssertSequence(bgPr.Elements().Select(static e => e.Name.LocalName), "solidFill", "effectLst");
        Assert.IsTrue(XNode.DeepEquals(Normalize(XElement.Parse(effects.Replace("<a:effectLst>", "<a:effectLst xmlns:a=\"" + A + "\">", StringComparison.Ordinal))), Normalize(bgPr.Element(XName.Get("effectLst", A))!)));
    }

    [TestMethod]
    public void Read_EffectDag_MapsToItsTree_AndIsWrittenBackAsRead()
    {
        string dag = "<a:effectDag><a:cont type=\"tree\"><a:blur rad=\"1\"/></a:cont></a:effectDag>";
        using Outcome outcome = Read("<p:bg><p:bgPr><a:noFill/>" + dag + "</p:bgPr></p:bg>" + Tree);

        Assert.IsInstanceOfType<EffectDag>(outcome.Slide.Background.Properties!.Effects);
        var expected = new EffectContainer(
            children: [new DagContainer(new EffectContainer(EffectContainerType.Tree, null, [new DagListEffect(new EffectList(Blur: new Blur(new Length(1))))]))]);
        Assert.AreEqual(expected, ((EffectDag)outcome.Slide.Background.Properties.Effects!).Root);
        outcome.Sink.AssertNone();
        AssertEquivalent("<p:bg><p:bgPr><a:noFill/>" + dag + "</p:bgPr></p:bg>", Background(WriteSlide(outcome)));
    }

    [TestMethod]
    public void Edit_ChangingTheFill_KeepsTheEffectDag_AndRemovingItWritesAnEmptyList()
    {
        string dag = "<a:effectDag><a:alphaOutset rad=\"5\"/><a:bogus/></a:effectDag>";
        using Outcome outcome = Read("<p:bg><p:bgPr><a:noFill/>" + dag + "</p:bgPr></p:bg>" + Tree);

        outcome.Slide.Background.Properties = outcome.Slide.Background.Properties! with { Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)) };
        AssertEquivalent("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"010203\"/></a:solidFill>" + dag + "</p:bgPr></p:bg>", Background(WriteSlide(outcome)));

        outcome.Slide.Background.Properties = outcome.Slide.Background.Properties! with { Effects = null };
        AssertEquivalent("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"010203\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>", Background(WriteSlide(outcome)));
    }

    [TestMethod]
    public void Read_ASecondEffectProperties_IsKeptBehindTheFirst()
    {
        string fixture = "<p:bg><p:bgPr><a:noFill/><a:effectLst><a:softEdge rad=\"5\"/></a:effectLst><a:effectDag/></p:bgPr></p:bg>";
        using Outcome outcome = Read(fixture + Tree);

        Assert.AreEqual(new EffectList(SoftEdge: new SoftEdge(new Length(5))), outcome.Slide.Background.Properties!.Effects);
        AssertEquivalent(fixture, Background(WriteSlide(outcome)));
    }

    [TestMethod]
    public void Edit_ReplacingTheEffects_DropsTheEffectDagAndWhatWasKeptOfTheOldList()
    {
        using Outcome outcome = Read(
            "<p:bg><p:bgPr><a:noFill/><a:effectDag><a:cont/></a:effectDag></p:bgPr></p:bg>" + Tree);

        outcome.Slide.Background.Properties = outcome.Slide.Background.Properties! with { Effects = new EffectList(Blur: Blur.Default) };

        AssertEquivalent("<p:bg><p:bgPr><a:noFill/><a:effectLst><a:blur/></a:effectLst></p:bgPr></p:bg>", Background(WriteSlide(outcome)));

        using Outcome tokens = Read("<p:bg><p:bgPr><a:noFill/><a:effectLst><a:outerShdw algn=\"middle\"/></a:effectLst></p:bgPr></p:bg>" + Tree);

        tokens.Slide.Background.Properties = tokens.Slide.Background.Properties! with { Effects = new EffectList(OuterShadow: OuterShadow.Default(ColorSpec.FromSrgb(0, 0, 0)) with { Distance = new Length(1) }) };

        AssertEquivalent(
            "<p:bg><p:bgPr><a:noFill/><a:effectLst><a:outerShdw dist=\"1\"><a:srgbClr val=\"000000\"/></a:outerShdw></a:effectLst></p:bgPr></p:bg>",
            Background(WriteSlide(tokens)),
            "The unknown alignment and the absent color belonged to the list that was replaced.");
    }

    [TestMethod]
    public void Write_ANewBackgroundWithEffects_WritesTheListInSchemaOrder()
    {
        using var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        slide.Background.Properties = new BackgroundProperties(
            Fill.None,
            new EffectList(SoftEdge: new SoftEdge(new Length(12_700)), Blur: new Blur(new Length(6_350), Grow: false)));

        XElement actual = Background(WriteNew(slide));

        AssertEquivalent("<p:bg><p:bgPr><a:noFill/><a:effectLst><a:blur rad=\"6350\" grow=\"0\"/><a:softEdge rad=\"12700\"/></a:effectLst></p:bgPr></p:bg>", actual);
    }

    [TestMethod]
    public void Write_BackgroundWithoutDeclaredEffects_EmitsAnEmptyEffectList()
    {
        using Outcome outcome = Read("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill></p:bgPr></p:bg>" + Tree);

        XElement bgPr = Background(WriteSlide(outcome)).Element(s_p + "bgPr")!;

        AssertSequence(bgPr.Elements().Select(static e => e.Name.LocalName), "solidFill", "effectLst");
        Assert.IsFalse(bgPr.Element(XName.Get("effectLst", A))!.HasElements);
        Assert.IsFalse(bgPr.Element(XName.Get("effectLst", A))!.HasAttributes);
    }

    [TestMethod]
    public void Write_ANewBackground_ListsTheFillAndTheEmptyEffectListInSchemaOrder()
    {
        using var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        slide.Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(0x12, 0x34, 0x56)));

        XElement actual = Background(WriteNew(slide));

        AssertEquivalent("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"123456\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>", actual);
    }

    [TestMethod]
    public void Write_ShadeToTitle_IsWrittenWhenTrue()
    {
        using var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        slide.Background.Properties = new BackgroundProperties(Fill.None, shadeToTitle: true);
        slide.Background.BlackWhiteMode = BlackWhiteMode.BlackWhite;

        XElement actual = Background(WriteNew(slide));

        AssertEquivalent("<p:bg bwMode=\"blackWhite\"><p:bgPr shadeToTitle=\"1\"><a:noFill/><a:effectLst/></p:bgPr></p:bg>", actual);
    }

    [TestMethod]
    public void Write_ANewStyleReference_WritesTheIndexAndTheColor()
    {
        using var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        slide.Background.StyleReference = new BackgroundStyleReference(1001, ColorSpec.FromScheme(SchemeColor.Background1));

        XElement actual = Background(WriteNew(slide));

        AssertEquivalent("<p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>", actual);
    }

    [TestMethod]
    public void Write_ABackgroundThatDeclaresNothing_WritesNoElement()
    {
        using var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        _ = slide.Background;
        slide.Background.BlackWhiteMode = BlackWhiteMode.Gray;

        XElement root = WriteNew(slide);

        AssertSequence(root.Element(s_p + "cSld")!.Elements().Select(static e => e.Name.LocalName), "spTree");
    }

    [TestMethod]
    public void Write_ClearingTheBackground_RestoresInheritance()
    {
        using Outcome outcome = Read("<p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>" + Tree);

        outcome.Slide.Background.StyleReference = null;

        AssertSequence(WriteSlide(outcome).Element(s_p + "cSld")!.Elements().Select(static e => e.Name.LocalName), "spTree");
    }

    [TestMethod]
    public void Write_BackgroundAtItsPlaceInTheCommonSlideData_PrecedesTheShapeTree()
    {
        using Outcome outcome = Read("<p:bg><p:bgRef idx=\"1\"/></p:bg>" + Tree);

        AssertSequence(WriteSlide(outcome).Element(s_p + "cSld")!.Elements().Select(static e => e.Name.LocalName), "bg", "spTree");
    }

    [TestMethod]
    public void RoundTrip_EveryBackgroundForm_GivesTheSameInfoset()
    {
        foreach (string fixture in s_roundTripFixtures)
        {
            using Outcome outcome = Read(fixture + Tree);

            XElement actual = Background(WriteSlide(outcome));

            AssertEquivalent(fixture, actual, fixture);
            outcome.Sink.AssertNone(DiagnosticSeverity.Warning);

            // A second pass changes nothing.
            using Outcome again = Read(WriteSlideText(outcome));
            Assert.AreEqual(outcome.Slide.Background.Properties, again.Slide.Background.Properties, fixture);
            Assert.AreEqual(outcome.Slide.Background.StyleReference, again.Slide.Background.StyleReference, fixture);
            Assert.AreEqual(outcome.Slide.Background.BlackWhiteModeToken, again.Slide.Background.BlackWhiteModeToken, fixture);
            Assert.AreEqual(WriteSlideText(outcome), WriteSlideText(again), fixture);
        }
    }

    [TestMethod]
    public void RoundTrip_AFillThatWasReadKeepsWhatItsRecordCannotHold()
    {
        // The unknown tile alignment token and the extra element of the gradient stop are details of the fill (FillReadDetails), given back by the background.
        string fixture = "<p:bg><p:bgPr><a:blipFill><a:blip/><a:tile algn=\"middle\"/></a:blipFill><a:effectLst/></p:bgPr></p:bg>";
        using Outcome outcome = Read(fixture + Tree);

        AssertEquivalent(fixture, Background(WriteSlide(outcome)));
    }

    // ---- editing a background that was read -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Edit_ReplacingTheFill_KeepsTheEffectsAndDropsTheDetailsOfTheOldFill()
    {
        using Outcome outcome = Read(
            "<p:bg><p:bgPr shadeToTitle=\"0\"><a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\"/></a:gs></a:gsLst><a:lin ang=\"0\"/></a:gradFill>"
            + "<a:effectLst><a:glow rad=\"1000\"><a:srgbClr val=\"00FF00\"/></a:glow></a:effectLst></p:bgPr></p:bg>" + Tree);

        outcome.Slide.Background.Properties = outcome.Slide.Background.Properties! with { Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0xFF)) };

        AssertEquivalent(
            "<p:bg><p:bgPr shadeToTitle=\"0\"><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill><a:effectLst><a:glow rad=\"1000\"><a:srgbClr val=\"00FF00\"/></a:glow></a:effectLst></p:bgPr></p:bg>",
            Background(WriteSlide(outcome)));
    }

    [TestMethod]
    public void Edit_SwitchingToAStyleReferenceAndBack_DropsWhatWasKeptOfTheProperties()
    {
        using Outcome outcome = Read(
            "<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:effectDag><a:cont type=\"tree\"/></a:effectDag></p:bgPr></p:bg>" + Tree);

        outcome.Slide.Background.StyleReference = new BackgroundStyleReference(1001);
        outcome.Slide.Background.StyleReference = null;
        outcome.Slide.Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)));

        AssertEquivalent("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"010203\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>", Background(WriteSlide(outcome)));
    }

    [TestMethod]
    public void Edit_ChangingTheColorOfAReference_KeepsTheElementsThatWereReadBehindIt()
    {
        using Outcome outcome = Read("<p:bg><p:bgRef idx=\"1002\"><a:schemeClr val=\"bg2\"/><a:srgbClr val=\"00FF00\"/></p:bgRef></p:bg>" + Tree);

        outcome.Slide.Background.StyleReference = new BackgroundStyleReference(1003, ColorSpec.FromScheme(SchemeColor.Accent1));

        AssertEquivalent("<p:bg><p:bgRef idx=\"1003\"><a:schemeClr val=\"accent1\"/><a:srgbClr val=\"00FF00\"/></p:bgRef></p:bg>", Background(WriteSlide(outcome)));
    }

    // ---- every page part that has a p:cSld --------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_TheBackgroundOfEveryPartKind_IsMapped()
    {
        (PageSchema Schema, Func<Presentation, SlideBase> Create, string Root)[] kinds =
        [
            (PageSchema.Slide, static presentation => new Slide(presentation), "sld"),
            (PageSchema.Layout, static presentation => new SlideLayout(presentation), "sldLayout"),
            (PageSchema.Master, static presentation => new SlideMaster(presentation), "sldMaster"),
            (PageSchema.Notes, static presentation => new NotesSlide(presentation), "notes"),
        ];

        foreach ((PageSchema schema, Func<Presentation, SlideBase> create, string root) in kinds)
        {
            string xml = "<p:" + root + " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"><p:cSld><p:bg bwMode=\"gray\"><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>"
                + Tree + "</p:cSld></p:" + root + ">";
            using var presentation = new Presentation();
            SlideBase page = create(presentation);
            var sink = new RecordingDiagnosticsSink();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
            var context = new PptxReadContext(scope);
            using (PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true))
            {
                _ = CommonSlideDataMapper.Read(context, reader, page, schema, static _ => { }, null);
            }

            Assert.AreEqual(new BackgroundStyleReference(1001, ColorSpec.FromScheme(SchemeColor.Background1)), page.Background.StyleReference, root);
            Assert.AreEqual(BlackWhiteMode.Gray, page.Background.BlackWhiteMode, root);
            Assert.IsFalse(page.HasPreserved, root);

            using var output = new MemoryStream();
            CommonSlideDataMapper.Write(page, schema, static _ => { }, output, scope, SlidePart, null);
            var written = XElement.Parse(Encoding.UTF8.GetString(output.ToArray()).TrimStart('\uFEFF'));
            AssertEquivalent("<p:bg bwMode=\"gray\"><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>", written.Element(s_p + "cSld")!.Element(s_p + "bg")!, root);
        }
    }

    // ---- a picture background ------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_PictureBackground_ResolvesTheImageThroughTheHost_AndWriteCreatesTheRelationship()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId7");
        var host = new RelationshipBlipHost(relationships, static part => part.Value == "/ppt/media/image1.png" ? s_png : null);
        using Outcome outcome = Read(
            "<p:bg><p:bgPr><a:blipFill dpi=\"0\" rotWithShape=\"1\"><a:blip r:embed=\"rId7\"/><a:srcRect/><a:stretch><a:fillRect/></a:stretch></a:blipFill><a:effectLst/></p:bgPr></p:bg>" + Tree,
            new PageReadOptions { BlipHost = host });

        var picture = (PictureFill)outcome.Slide.Background.Properties!.Fill;
        Assert.AreEqual(s_png, picture.Blip.Image);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);

        // The relationship of the part that is written is new: the identifier is not copied from the part that was read (SR-FMT-038).
        var written = new RelationshipCollection(PartName.Parse(SlidePart));
        var writeHost = new RelationshipBlipWriteHost(written, static image => image.PartName is { } name ? PartName.Parse(name) : null);
        XElement root = WriteSlide(outcome, writeHost);

        XElement blip = Background(root).Descendants(XName.Get("blip", A)).Single();
        string? id = (string?)blip.Attribute(XName.Get("embed", R));
        Assert.AreEqual("rId1", id);
        Relationship relationship = written.GetById(id!)!;
        Assert.AreEqual("/ppt/media/image1.png", relationship.ResolvedTarget!.Value.Value);
        Assert.AreEqual(ImageType, relationship.Type);
    }

    [TestMethod]
    public void Read_PictureBackgroundWithoutHost_ReportsPS1003AndKeepsTheIdentifier()
    {
        using Outcome outcome = Read("<p:bg><p:bgPr><a:blipFill><a:blip r:embed=\"rId7\"/><a:stretch/></a:blipFill><a:effectLst/></p:bgPr></p:bg>" + Tree);

        Assert.IsInstanceOfType<PictureFill>(outcome.Slide.Background.Properties!.Fill);
        Assert.IsNull(((PictureFill)outcome.Slide.Background.Properties.Fill).Blip.Image);
        outcome.Sink.AssertCount("PS1003", 1);
    }

    [TestMethod]
    public void Write_PictureBackgroundWithImageAndNoHost_Throws()
    {
        using var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        slide.Background.Properties = new BackgroundProperties(new PictureFill(new Blip(s_png)));

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => WriteNew(slide));
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(true, 0)]
    public void Save_ABlackWhiteMode_IsReportedWhenNoFillOrStyleCanCarryIt(bool hasFill, int expected)
    {
        var sink = new RecordingDiagnosticsSink();
        using var presentation = Presentation.Load(new MemoryStream(MinimalPptx.Build(MinimalPptxVariant.Transitional)), new LoadOptions { Format = DocumentFormat.Pptx });
        SlideBackground background = presentation.Slides[0].Background;
        background.Properties = hasFill ? new BackgroundProperties(new SolidFill(ColorSpec.FromSrgb(0, 0, 255))) : null;
        background.BlackWhiteMode = BlackWhiteMode.Gray;

        presentation.Save(Stream.Null, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Diagnostic[] reported = [.. sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString() == "PS0102")];
        Assert.HasCount(expected, reported);
        Assert.IsTrue(reported.All(static diagnostic => diagnostic.Location?.PartName == MinimalPptx.SlidePartName));
        Assert.IsTrue(reported.All(static diagnostic => diagnostic.Message.EndsWith(": Attribute bwMode.", StringComparison.Ordinal)));
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static string Sld(string cSldInner)
    {
        return "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\"><p:cSld>"
            + cSldInner + "</p:cSld></p:sld>";
    }

    // Reads the slide whose p:cSld holds the content (or, when the text holds a p:sld element, the whole part).
    private static Outcome Read(string content, PageReadOptions? options = null)
    {
        int whole = content.IndexOf("<p:sld ", StringComparison.Ordinal);
        string xml = whole >= 0 ? content[whole..] : Sld(content);
        var outcome = new Outcome();
        try
        {
            outcome.Context = new PptxReadContext(outcome.Scope);
            outcome.Slide = new Slide(outcome.Presentation);
            using PptxPartReader reader = outcome.Context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
            outcome.Layout = CommonSlideDataMapper.Read(outcome.Context, reader, outcome.Slide, PageSchema.Slide, static _ => { }, options);
            return outcome;
        }
        catch
        {
            outcome.Dispose();
            throw;
        }
    }

    private static XElement WriteSlide(Outcome outcome, IBlipWriteHost? host = null)
    {
        return XElement.Parse(WriteSlideText(outcome, host));
    }

    private static string WriteSlideText(Outcome outcome, IBlipWriteHost? host = null)
    {
        using var stream = new MemoryStream();
        CommonSlideDataMapper.Write(
            outcome.Slide,
            PageSchema.Slide,
            static _ => { },
            stream,
            outcome.Scope,
            SlidePart,
            new PageWriteOptions { Layout = outcome.Layout, BlipHost = host });
        return Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF');
    }

    // Writes a slide that was made in memory.
    private static XElement WriteNew(Slide slide)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        CommonSlideDataMapper.Write(slide, PageSchema.Slide, static _ => { }, stream, scope, SlidePart, null);
        return XElement.Parse(Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF'));
    }

    private static XElement Background(XElement root)
    {
        return root.Element(s_p + "cSld")!.Element(s_p + "bg")!;
    }

    // Compares an expected p:bg, written without namespace declarations, with the element that was written, as infosets.
    private static void AssertEquivalent(string expectedBackground, XElement actual, string? message = null)
    {
        var expected = XElement.Parse(
            expectedBackground.Insert(expectedBackground.IndexOf('>', StringComparison.Ordinal), " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\""));
        Assert.IsTrue(XNode.DeepEquals(Normalize(expected), Normalize(actual)), (message ?? string.Empty) + "\nExpected: " + expected + "\nActual:   " + actual);
    }

    // Namespace declarations are not part of the comparison: the writer declares them where it needs them.
    private static XElement Normalize(XElement element)
    {
        var copy = new XElement(element);
        foreach (XElement descendant in copy.DescendantsAndSelf())
        {
            descendant.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return copy;
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    private static string[] Describe(IEnumerable<PreservedPayload> payloads)
    {
        return payloads.Select(static payload =>
        {
            string name = string.IsNullOrEmpty(payload.Prefix) ? payload.LocalName : payload.Prefix + ":" + payload.LocalName;
            return payload.Kind + " " + name + " " + payload.Anchor;
        }).ToArray();
    }

    private sealed class Outcome : IDisposable
    {
        public Outcome()
        {
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Presentation = new Presentation();
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public Presentation Presentation { get; }

        public PptxReadContext Context { get; set; } = null!;

        public Slide Slide { get; set; } = null!;

        public PagePartLayout Layout { get; set; } = null!;

        public void Dispose()
        {
            Scope.Dispose();
            Presentation.Dispose();
        }
    }
}
