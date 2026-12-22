// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Themes;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Themes;

/// <summary>
/// Tests of the theme override parts and the shared themes of a load (<see cref="ThemeOverridePartMapper"/>, <see cref="ThemePartWiring"/>, T08.01.07, SR-THM-020,
/// SR-THM-021, FR-THM-003, FR-THM-102): partial, empty and malformed overrides of a slide, a layout and a notes slide, the parts that an empty override does not get, and
/// a theme part that several masters relate to. Every deck is one hand-written package (see <see cref="Deck"/>); the expected names, orders and counts are worked out by hand
/// from the XML of each test, from the child order of <c>a:themeOverride</c> (ECMA-376 Part 1 section 20.1.6.10: <c>a:clrScheme</c>, <c>a:fontScheme</c>, <c>a:fmtScheme</c>)
/// and from the rules of spec 08 sections 5.2 and 8.1 and spec 21 section 6.4 (the smallest free number of a family is taken first).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-THM-020")]
[Requirement("SR-THM-021")]
[Requirement("FR-THM-003")]
[Requirement("FR-THM-102")]
public sealed class ThemeOverridePartTests
{
    private const string A = ThemePartReaderTests.A;
    private const string R = ThemePartReaderTests.R;
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string OverrideType = "application/vnd.openxmlformats-officedocument.themeOverride+xml";

    private const string MasterPart = "/ppt/slideMasters/slideMaster1.xml";
    private const string LayoutPart = "/ppt/slideLayouts/slideLayout1.xml";
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string NotesPart = "/ppt/notesSlides/notesSlide1.xml";
    private const string NotesMasterPart = "/ppt/notesMasters/notesMaster1.xml";
    private const string HandoutMasterPart = "/ppt/handoutMasters/handoutMaster1.xml";
    private const string Override1 = "/ppt/theme/themeOverride1.xml";
    private const string Override2 = "/ppt/theme/themeOverride2.xml";
    private const string Override3 = "/ppt/theme/themeOverride3.xml";
    private const string Theme1 = "/ppt/theme/theme1.xml";
    private const string Theme2 = "/ppt/theme/theme2.xml";
    private const string Theme3 = "/ppt/theme/theme3.xml";
    private const string Image = "/ppt/media/image1.png";

    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";

    private static readonly XNamespace s_a = A;

    private static readonly string[] s_allChildren = ["clrScheme", "fontScheme", "fmtScheme"];
    private static readonly string[] s_colorsAndFormats = ["clrScheme", "fmtScheme"];
    private static readonly string[] s_rId1 = ["rId1"];
    private static readonly string[] s_rId1And2 = ["rId1", "rId2"];
    private static readonly string[] s_threeThemes = [Theme1, Theme2, Theme3];
    private static readonly string[] s_withAddedMaster = [Theme1, "/ppt/theme/theme4.xml", Theme2, Theme3];
    private static readonly string[] s_themeChildren = ["themeElements", "objectDefaults", "extraClrSchemeLst"];

    // ---- read: partial, empty and complete overrides (SR-THM-020) --------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadForPage_OverrideWithOnlyColors_HasOnlyColors()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: false, formats: false));
        ThemeOverride? result = load.ReadLayoutOverride();

        Assert.IsNotNull(result);
        Assert.AreSame(result, load.Layout.ThemeOverride);
        Assert.AreEqual("Override Colors", result.Colors?.Name);
        Assert.IsNull(result.Fonts);
        Assert.IsNull(result.Formats);
        Assert.IsFalse(result.IsEmpty);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void ReadForPage_OverrideWithOnlyFontsAndFormats_HasThoseTwo()
    {
        using Load load = Deck(slideOverride: OverrideXml(colors: false, fonts: true, formats: true));
        ThemeOverride? result = load.ReadSlideOverride();

        Assert.IsNotNull(result);
        Assert.IsNull(result.Colors);
        Assert.AreEqual("Team Fonts", result.Fonts?.Name);
        Assert.AreEqual("Heading Sans", result.Fonts?.Major.Latin.Typeface);
        Assert.AreEqual("Team Formats", result.Formats?.Name);
        Assert.AreSame(result, load.Slide.ThemeOverride);
    }

    [TestMethod]
    public void ReadForPage_AllThreePages_EachGetsTheOverrideOfItsOwnPart()
    {
        using Load load = Deck(
            layoutOverride: OverrideXml(colors: true, fonts: false, formats: false),
            slideOverride: OverrideXml(colors: false, fonts: true, formats: false),
            notesOverride: OverrideXml(colors: false, fonts: false, formats: true));

        ThemeOverride? layout = load.ReadLayoutOverride();
        ThemeOverride? slide = load.ReadSlideOverride();
        ThemeOverride? notes = load.ReadNotesOverride();

        Assert.IsNotNull(layout?.Colors);
        Assert.IsNull(layout.Fonts);
        Assert.IsNotNull(slide?.Fonts);
        Assert.IsNull(slide.Colors);
        Assert.IsNotNull(notes?.Formats);
        Assert.IsNull(notes.Colors);
        Assert.AreSame(notes, load.Notes.ThemeOverride);
        Assert.IsTrue(load.Sources.TryGet(layout, out LoadedThemePart? layoutPart));
        Assert.AreEqual(Override1, layoutPart.Part.Value);
        Assert.IsTrue(load.Sources.TryGet(slide, out LoadedThemePart? slidePart));
        Assert.AreEqual(Override2, slidePart.Part.Value);
        Assert.IsTrue(load.Sources.TryGet(notes, out LoadedThemePart? notesPart));
        Assert.AreEqual(Override3, notesPart.Part.Value);
    }

    [TestMethod]
    public void ReadForPage_OverrideWithoutChildren_IsEmptyAndPlansNoPart()
    {
        using Load load = Deck(layoutOverride: "<a:themeOverride xmlns:a=\"" + A + "\"/>");
        ThemeOverride? result = load.ReadLayoutOverride();

        Assert.IsNotNull(result);
        Assert.IsTrue(result.IsEmpty);
        Assert.IsNull(ThemeOverridePartMapper.Plan(result, new PartNameAllocator(), load.Sources));
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void ReadForPage_PageWithoutOverrideRelationship_ReturnsNull()
    {
        using Load load = Deck();

        Assert.IsNull(load.ReadLayoutOverride());
        Assert.IsNull(load.Layout.ThemeOverride);
        Assert.AreEqual(0, load.Sources.Count);
    }

    [TestMethod]
    public void ReadForPage_RegistersTheOverrideWithItsPartInTheTracker()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: true, formats: true));
        ThemeOverride? result = load.ReadLayoutOverride();

        Assert.IsNotNull(result);
        Assert.IsTrue(load.Tracker.TryGetSourcePart(result, out PartName part));
        Assert.AreEqual(Override1, part.Value);
        Assert.IsTrue(load.Sources.IsRead(PartName.Parse(Override1)));
        Assert.IsFalse(load.Sources.IsUnusable(PartName.Parse(Override1)));
    }

    [TestMethod]
    public void ReadForPage_AMasterIsNoPage_Throws()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: false, formats: false));

        Assert.ThrowsExactly<ArgumentException>(() => ThemeOverridePartMapper.ReadForPage(load.Context, load.SlideMaster, load.Node(LayoutPart), load.Sources));
    }

    // ---- read: malformed overrides (SR-THM-021, PS0806) ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadForPage_MalformedXml_IsIgnoredWithPS0806AtTheFailure()
    {
        // The end tag on line 3 does not match the start tag on line 2.
        string xml = "<a:themeOverride xmlns:a=\"" + A + "\">\n<a:clrScheme name=\"Broken\">\n</a:themeOverride>";
        using Load load = Deck(layoutOverride: xml);
        ThemeOverride? result = load.ReadLayoutOverride();

        Assert.IsNull(result);
        Assert.IsNull(load.Layout.ThemeOverride);
        Diagnostic warning = load.Sink.Only("PS0806");
        Assert.AreEqual(DiagnosticSeverity.Warning, warning.Severity);
        Assert.AreEqual(Override1, warning.Location?.PartName);
        Assert.AreEqual(3, warning.Location?.Line);
        Assert.IsTrue(load.Sources.IsUnusable(PartName.Parse(Override1)));
        Assert.IsFalse(load.Sources.IsRead(PartName.Parse(Override1)));
        Assert.AreEqual(0, load.Sources.Count);
    }

    [TestMethod]
    public void ReadForPage_WellFormedPrefixThenGarbage_LeavesNothingOfTheHalfReadOverride()
    {
        // The color scheme is complete, then the part breaks: nothing of it reaches the page.
        string xml = "<a:themeOverride xmlns:a=\"" + A + "\"><a:clrScheme name=\"Fine\">" + ThemePartReaderTests.TeamSlots + "</a:clrScheme><a:fontScheme name=\"X\"></a:themeOverride>";
        using Load load = Deck(slideOverride: xml);

        Assert.IsNull(load.ReadSlideOverride());
        Assert.IsNull(load.Slide.ThemeOverride);
        load.Sink.AssertCount("PS0806", 1);
        load.Sink.AssertNone("PS0802");
    }

    [TestMethod]
    public void ReadForPage_OtherRootElement_IsIgnoredWithPS0806AndPS2108()
    {
        using Load load = Deck(layoutOverride: "<a:theme xmlns:a=\"" + A + "\" name=\"Not an override\"/>");

        Assert.IsNull(load.ReadLayoutOverride());
        Assert.IsNull(load.Layout.ThemeOverride);
        load.Sink.AssertCodesInAnyOrder("PS2108", "PS0806");
        Assert.IsTrue(load.Sources.IsUnusable(PartName.Parse(Override1)));
    }

    [TestMethod]
    public void ReadForPage_UnusablePartRelatedFromTwoPages_IsReportedOnce()
    {
        using Load load = Deck(layoutOverride: "<a:themeOverride xmlns:a=\"" + A + "\"><a:clrScheme></a:themeOverride>", sharedOverride: true);

        Assert.IsNull(load.ReadLayoutOverride());
        Assert.IsNull(load.ReadSlideOverride());
        load.Sink.AssertCount("PS0806", 1);
    }

    // ---- read: shared override part ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadForPage_PartRelatedFromTwoPages_GivesEachItsOwnOverrideAndTheLaterOneANewPartOnSave()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: false, formats: false), sharedOverride: true);
        ThemeOverride? first = load.ReadLayoutOverride();
        ThemeOverride? second = load.ReadSlideOverride();

        Assert.IsNotNull(first);
        Assert.IsNotNull(second);
        Assert.AreNotSame(first, second);
        Assert.IsTrue(load.Sources.TryGet(first, out LoadedThemePart? firstSource));
        Assert.IsFalse(firstSource.Shared);
        Assert.IsTrue(load.Sources.TryGet(second, out LoadedThemePart? secondSource));
        Assert.IsTrue(secondSource.Shared);

        var names = new PartNameAllocator();
        Assert.IsTrue(names.Reserve(PartName.Parse(Override1)));
        CustomDataPartContent? firstPlan = ThemeOverridePartMapper.Plan(first, names, load.Sources);
        CustomDataPartContent? secondPlan = ThemeOverridePartMapper.Plan(second, names, load.Sources);

        Assert.AreEqual(Override1, firstPlan?.Entry.Name.Value);
        Assert.AreEqual(Override1, firstPlan?.Entry.Part.Source?.Value);
        Assert.AreEqual("/ppt/theme/themeOverride2.xml", secondPlan?.Entry.Name.Value);
        Assert.IsNull(secondPlan?.Entry.Part.Source);
    }

    // ---- write: empty overrides write no part (FR-THM-102) -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_NoOverrideAndEmptyOverride_PlanNoPart()
    {
        var names = new PartNameAllocator();

        Assert.IsNull(ThemeOverridePartMapper.Plan(null, names, null));
        Assert.IsNull(ThemeOverridePartMapper.Plan(new ThemeOverride(), names, null));
        Assert.IsFalse(names.Contains(PartName.Parse(Override1)), "No name was taken for the parts that were not planned.");
    }

    [TestMethod]
    public void Plan_LoadedOverrideThatWasCleared_PlansNoPartAndItsRelationshipIsDropped()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: true, formats: false));
        ThemeOverride? result = load.ReadLayoutOverride();
        Assert.IsNotNull(result);
        result.Clear();

        Assert.IsTrue(result.IsEmpty);
        Assert.IsNull(ThemeOverridePartMapper.Plan(result, new PartNameAllocator(), load.Sources));

        // The layout part as the load had it: relationships to its master (rId1) and to the override (rId2); the save leaves the override out.
        ImmutableArray<Relationship> relationships = ThemeOverridePartMapper.PlanRelationships(load.RelationshipsOf(LayoutPart), PartName.Parse(LayoutPart), null, load.Sources);
        CollectionAssert.AreEqual(s_rId1, relationships.Select(r => r.Id).ToArray());
    }

    // ---- write: parts of overrides --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_LoadedOverride_KeepsThePartNameAndItsSource()
    {
        using Load load = Deck(slideOverride: OverrideXml(colors: true, fonts: false, formats: false));
        ThemeOverride? result = load.ReadSlideOverride();
        var names = new PartNameAllocator();
        Assert.IsTrue(names.Reserve(PartName.Parse(Override2)));

        CustomDataPartContent? plan = ThemeOverridePartMapper.Plan(result, names, load.Sources);

        Assert.IsNotNull(plan);
        Assert.AreEqual(Override2, plan.Entry.Name.Value);
        Assert.AreEqual(Override2, plan.Entry.Part.Source?.Value);
        Assert.AreEqual(PartKind.ThemeOverride, plan.Entry.Kind);
        Assert.AreEqual(OverrideType, plan.Entry.Part.ContentType);
    }

    [TestMethod]
    public void Plan_NewOverrides_TakeTheSmallestFreeNumbers()
    {
        var names = new PartNameAllocator();
        Assert.IsTrue(names.Reserve(PartName.Parse(Override2)));
        ThemeOverride first = NewOverride();
        ThemeOverride second = NewOverride();

        CustomDataPartContent? one = ThemeOverridePartMapper.Plan(first, names, null);
        CustomDataPartContent? two = ThemeOverridePartMapper.Plan(second, names, null);

        Assert.AreEqual(Override1, one?.Entry.Name.Value);
        Assert.AreEqual(Override3, two?.Entry.Name.Value, "Number 2 is taken by a loaded part.");
        Assert.IsNull(one?.Entry.Part.Source);
        Assert.IsTrue(one!.Entry.Part.Relationships.IsEmpty);
    }

    [TestMethod]
    public void Plan_PartialOverrideBuiltInReverseOrder_IsWrittenInSchemaOrder()
    {
        // Formats before colors in the model: the part still has a:clrScheme first.
        var themeOverride = new ThemeOverride();
        themeOverride.Formats = new FormatScheme();
        themeOverride.Colors = new ColorScheme();
        CustomDataPartContent? plan = ThemeOverridePartMapper.Plan(themeOverride, new PartNameAllocator(), null);

        XElement root = Write(plan);

        Assert.AreEqual(s_a + "themeOverride", root.Name);
        CollectionAssert.AreEqual(s_colorsAndFormats, root.Elements().Select(e => e.Name.LocalName).ToArray());
    }

    [TestMethod]
    public void Plan_LoadedOverride_RoundTripsToTheSameComponents()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: true, formats: true));
        ThemeOverride? result = load.ReadLayoutOverride();
        CustomDataPartContent? plan = ThemeOverridePartMapper.Plan(result, new PartNameAllocator(), load.Sources);

        XElement root = Write(plan);

        CollectionAssert.AreEqual(s_allChildren, root.Elements().Select(e => e.Name.LocalName).ToArray());
        Assert.AreEqual("Override Colors", (string?)root.Element(s_a + "clrScheme")!.Attribute("name"));
        Assert.AreEqual("Team Fonts", (string?)root.Element(s_a + "fontScheme")!.Attribute("name"));
        Assert.AreEqual("Team Formats", (string?)root.Element(s_a + "fmtScheme")!.Attribute("name"));
        Assert.AreEqual("A1B2C3", (string?)root.Element(s_a + "clrScheme")!.Element(s_a + "accent1")!.Element(s_a + "srgbClr")!.Attribute("val"));
    }

    // ---- relationships of an override part (the image of a background fill style) -----------------------------------------------------------------------

    [TestMethod]
    public void Plan_ImageOfAFormatScheme_KeepsItsRelationshipWhileTheFormatsAreThere()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: false, formats: true), overrideImage: true);
        ThemeOverride? result = load.ReadLayoutOverride();

        CustomDataPartContent? plan = ThemeOverridePartMapper.Plan(result, new PartNameAllocator(), load.Sources);

        Assert.IsNotNull(plan);
        Relationship kept = plan.Entry.Part.Relationships.Single();
        Assert.AreEqual("rId1", kept.Id);
        Assert.AreEqual(Image, kept.ResolvedTarget?.Value);
        XElement blip = Write(plan).Descendants(s_a + "blip").Single();
        Assert.AreEqual("rId1", (string?)blip.Attribute(XName.Get("embed", R)));
    }

    [TestMethod]
    public void Plan_FormatsRemoved_DropsTheRelationshipNothingRefersToAnymore()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: false, formats: true), overrideImage: true);
        ThemeOverride? result = load.ReadLayoutOverride();
        Assert.IsNotNull(result);
        result.Formats = null;

        CustomDataPartContent? plan = ThemeOverridePartMapper.Plan(result, new PartNameAllocator(), load.Sources);

        Assert.IsNotNull(plan);
        Assert.IsTrue(plan.Entry.Part.Relationships.IsEmpty);
        Assert.AreEqual(0, Write(plan).Descendants(s_a + "blip").Count());
    }

    [TestMethod]
    public void WritePart_RelationshipMap_RewritesTheIdentifierOfTheImage()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: false, fonts: false, formats: true), overrideImage: true);
        ThemeOverride? result = load.ReadLayoutOverride();
        Assert.IsNotNull(result);
        using var stream = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));

        ThemeOverridePartMapper.WritePart(result, stream, scope, Override1, relationshipIds: id => id == "rId1" ? "rId9" : null);

        XElement blip = XElement.Parse(Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF')).Descendants(s_a + "blip").Single();
        Assert.AreEqual("rId9", (string?)blip.Attribute(XName.Get("embed", R)));
    }

    // ---- the relationship of the page ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PlanRelationships_NewOverride_AppendsTheNextFreeIdentifier()
    {
        // A layout part with one relationship (rId1) gets rId2 for its override.
        ImmutableArray<Relationship> existing = [new Relationship("rId1", Odr + "slideMaster", "../slideMasters/slideMaster1.xml", TargetMode.Internal) { ResolvedTarget = PartName.Parse(MasterPart) }];

        ImmutableArray<Relationship> planned = ThemeOverridePartMapper.PlanRelationships(existing, PartName.Parse(LayoutPart), PartName.Parse(Override1));

        CollectionAssert.AreEqual(s_rId1And2, planned.Select(r => r.Id).ToArray());
        Assert.AreEqual(Odr + "themeOverride", planned[1].Type);
        Assert.AreEqual("../theme/themeOverride1.xml", planned[1].Target);
        Assert.AreEqual(Override1, planned[1].ResolvedTarget?.Value);
    }

    [TestMethod]
    public void PlanRelationships_ReplacedOverride_KeepsTheIdentifierOfTheSameTargetAndDropsTheStaleOne()
    {
        using Load load = Deck(layoutOverride: OverrideXml(colors: true, fonts: false, formats: false));
        ImmutableArray<Relationship> loaded = load.RelationshipsOf(LayoutPart);

        ImmutableArray<Relationship> same = ThemeOverridePartMapper.PlanRelationships(loaded, PartName.Parse(LayoutPart), PartName.Parse(Override1), load.Sources);
        ImmutableArray<Relationship> moved = ThemeOverridePartMapper.PlanRelationships(loaded, PartName.Parse(LayoutPart), PartName.Parse(Override3), load.Sources);

        CollectionAssert.AreEqual(s_rId1And2, same.Select(r => r.Id).ToArray());
        Assert.AreEqual(Override1, same[1].ResolvedTarget?.Value);
        CollectionAssert.AreEqual(s_rId1And2, moved.Select(r => r.Id).ToArray());
        Assert.AreEqual(Override3, moved[1].ResolvedTarget?.Value, "The relationship to the old override part was dropped and a new one took the free identifier.");
    }

    [TestMethod]
    public void PlanRelationships_RelationshipToAPreservedUnusablePart_IsKept()
    {
        using Load load = Deck(layoutOverride: "<a:themeOverride xmlns:a=\"" + A + "\"><a:clrScheme></a:themeOverride>");
        Assert.IsNull(load.ReadLayoutOverride());

        ImmutableArray<Relationship> planned = ThemeOverridePartMapper.PlanRelationships(load.RelationshipsOf(LayoutPart), PartName.Parse(LayoutPart), null, load.Sources);
        ImmutableArray<Relationship> withoutSources = ThemeOverridePartMapper.PlanRelationships(load.RelationshipsOf(LayoutPart), PartName.Parse(LayoutPart), null);

        CollectionAssert.AreEqual(s_rId1And2, planned.Select(r => r.Id).ToArray());
        CollectionAssert.AreEqual(s_rId1, withoutSources.Select(r => r.Id).ToArray());
    }

    // ---- shared themes (FR-THM-003, INV-THM-1, PS0810) ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadThemes_OnePartPerMaster_EachMasterOwnsItsTheme()
    {
        using Load load = Deck();
        load.ReadThemes();

        Assert.AreEqual("Theme One", load.SlideMaster.Theme.Name);
        Assert.AreEqual("Theme Two", load.NotesMaster.Theme.Name);
        Assert.AreEqual("Theme Three", load.HandoutMaster.Theme.Name);
        Assert.AreEqual("Heading Sans", load.SlideMaster.Theme.Fonts.Major.Latin.Typeface);
        load.Sink.AssertNone(DiagnosticSeverity.Info);
        Assert.IsTrue(load.Sources.TryGet(load.NotesMaster, out LoadedThemePart? loaded));
        Assert.AreEqual(Theme2, loaded.Part.Value);
        Assert.IsFalse(loaded.Shared);
        Assert.IsTrue(load.Tracker.TryGetSourcePart(load.NotesMaster.Theme, out PartName registered));
        Assert.AreEqual(Theme2, registered.Value);
    }

    [TestMethod]
    public void ReadThemes_ThemePartRelatedFromThreeMasters_IsSplitWithOnePS0810()
    {
        using Load load = Deck(shareThemes: true);
        load.ReadThemes();

        Assert.AreNotSame(load.SlideMaster.Theme, load.NotesMaster.Theme);
        Assert.AreNotSame(load.NotesMaster.Theme, load.HandoutMaster.Theme);
        Assert.AreNotSame(load.SlideMaster.Theme, load.HandoutMaster.Theme);
        Assert.AreEqual("Theme One", load.SlideMaster.Theme.Name);
        Assert.AreEqual("Theme One", load.NotesMaster.Theme.Name);
        Assert.AreEqual("Theme One", load.HandoutMaster.Theme.Name);

        // One diagnostic for the part, whatever the number of masters that share it.
        Diagnostic info = load.Sink.Only("PS0810");
        Assert.AreEqual(DiagnosticSeverity.Info, info.Severity);
        Assert.AreEqual(Theme1, info.Location?.PartName);
        Assert.IsFalse(load.Sources.TryGet(load.SlideMaster, out LoadedThemePart? first) && first.Shared);
        Assert.IsTrue(load.Sources.TryGet(load.NotesMaster, out LoadedThemePart? second) && second.Shared);
        Assert.IsTrue(load.Sources.TryGet(load.HandoutMaster, out LoadedThemePart? third) && third.Shared);
    }

    [TestMethod]
    public void ReadThemes_SharedThemes_AreIndependentAfterTheSplit()
    {
        using Load load = Deck(shareThemes: true);
        load.ReadThemes();

        load.NotesMaster.Theme.Name = "Edited";
        load.NotesMaster.Theme.Fonts.Major.Latin = new ThemeFont("Changed");

        Assert.AreEqual("Theme One", load.SlideMaster.Theme.Name);
        Assert.AreEqual("Theme One", load.HandoutMaster.Theme.Name);
        Assert.AreEqual("Heading Sans", load.SlideMaster.Theme.Fonts.Major.Latin.Typeface);
        Assert.AreEqual("Heading Sans", load.HandoutMaster.Theme.Fonts.Major.Latin.Typeface);
    }

    [TestMethod]
    public void PlanThemes_SharedPart_WritesOnePartPerMasterAndTheFirstKeepsTheName()
    {
        using Load load = Deck(shareThemes: true);
        load.ReadThemes();
        var names = new PartNameAllocator();
        Assert.IsTrue(names.Reserve(PartName.Parse(Theme1)));

        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster, load.NotesMaster, load.HandoutMaster], names, load.Sources);

        Assert.AreEqual(3, plan.Parts.Length);
        string[] planned = [.. plan.Parts.Select(p => p.Entry.Name.Value)];
        CollectionAssert.AreEqual(s_threeThemes, planned);
        Assert.AreEqual(Theme1, plan.Parts[0].Entry.Part.Source?.Value);
        Assert.IsNull(plan.Parts[1].Entry.Part.Source);
        Assert.IsNull(plan.Parts[2].Entry.Part.Source);
        Assert.IsTrue(plan.TryGetThemePart(load.NotesMaster, out PartName notesTheme));
        Assert.AreEqual(Theme2, notesTheme.Value);
        Assert.IsTrue(plan.Parts.All(p => p.Entry.Kind == PartKind.Theme && p.Entry.Part.ContentType == ThemeType));
    }

    [TestMethod]
    public void PlanThemes_LoadedNames_AreKeptAndNewMastersTakeFreeNumbers()
    {
        using Load load = Deck();
        load.ReadThemes();
        var names = new PartNameAllocator();
        foreach (string name in s_threeThemes)
        {
            Assert.IsTrue(names.Reserve(PartName.Parse(name)));
        }

        var added = new SlideMaster(load.Presentation);
        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster, added, load.NotesMaster, load.HandoutMaster], names, load.Sources);

        string[] planned = [.. plan.Parts.Select(p => p.Entry.Name.Value)];
        CollectionAssert.AreEqual(s_withAddedMaster, planned);
        Assert.IsNull(plan.Parts[1].Entry.Part.Source, "A master that was not read from a part has a new part.");
        Assert.IsTrue(plan.Parts[0].Entry.Part.Relationships.IsEmpty);
    }

    [TestMethod]
    public void PlanThemes_MastersThatWereNotLoaded_GetNumbersInMasterOrder()
    {
        var presentation = new Presentation();
        var first = new SlideMaster(presentation);
        var second = new SlideMaster(presentation);
        var notes = new NotesMaster(presentation);

        MasterThemePlan plan = ThemePartWiring.Plan([first, second, notes], new PartNameAllocator(), null);

        CollectionAssert.AreEqual(s_threeThemes, plan.Parts.Select(p => p.Entry.Name.Value).ToArray());
        Assert.IsTrue(plan.TryGetThemePart(second, out PartName name));
        Assert.AreEqual(Theme2, name.Value);
    }

    [TestMethod]
    public void PlanThemes_ThemeThatReplacedTheLoadedOne_KeepsThePartNameOfTheMaster()
    {
        using Load load = Deck();
        load.ReadThemes();
        load.NotesMaster.Theme = new Theme { Name = "Replacement" };
        var names = new PartNameAllocator();
        Assert.IsTrue(names.Reserve(PartName.Parse(Theme2)));

        MasterThemePlan plan = ThemePartWiring.Plan([load.NotesMaster], names, load.Sources);

        Assert.AreEqual(Theme2, plan.Parts[0].Entry.Name.Value);
        XElement root = Write(plan.Parts[0]);
        Assert.AreEqual("Replacement", (string?)root.Attribute("name"));
    }

    [TestMethod]
    public void PlanThemes_ImageOfABackgroundFill_KeepsItsRelationshipInEveryPartOfASplitTheme()
    {
        using Load load = Deck(shareThemes: true, themeImage: true);
        load.ReadThemes();
        var names = new PartNameAllocator();
        Assert.IsTrue(names.Reserve(PartName.Parse(Theme1)));

        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster, load.NotesMaster], names, load.Sources);

        foreach (CustomDataPartContent part in plan.Parts)
        {
            Relationship image = part.Entry.Part.Relationships.Single();
            Assert.AreEqual("rId1", image.Id);
            Assert.AreEqual(Image, image.ResolvedTarget?.Value);
            Assert.AreEqual("rId1", (string?)Write(part).Descendants(s_a + "blip").Single().Attribute(XName.Get("embed", R)));
        }
    }

    [TestMethod]
    public void PlanThemes_Content_IsAThemePartWithTheThreeSchemes()
    {
        using Load load = Deck();
        load.ReadThemes();

        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster], new PartNameAllocator(), load.Sources);
        XElement root = Write(plan.Parts[0]);

        Assert.AreEqual(s_a + "theme", root.Name);
        Assert.AreEqual("Theme One", (string?)root.Attribute("name"));
        CollectionAssert.AreEqual(s_themeChildren, root.Elements().Select(e => e.Name.LocalName).ToArray());
        CollectionAssert.AreEqual(s_allChildren, root.Element(s_a + "themeElements")!.Elements().Select(e => e.Name.LocalName).ToArray());
    }

    [TestMethod]
    public void ReadThemes_ExtensionOrderOfTheFile_SurvivesTheCopyThatTheMasterStores()
    {
        // The theme family extension comes before the unknown extension in the file; the written list has the same order.
        const string FamilyUri = ThemePartReader.ThemeFamilyUri;
        const string NoteUri = "{EEEEEEEE-5555-4555-8555-555555555555}";
        string extensions = "<a:extLst><a:ext uri=\"" + FamilyUri + "\"><thm15:themeFamily xmlns:thm15=\"" + ThemePartReaderTests.Thm15
            + "\" name=\"Family\" id=\"{8F1C2A3B-4D5E-4F60-8A1B-2C3D4E5F6A7B}\" vid=\"{0A1B2C3D-4E5F-4061-8273-94A5B6C7D8E9}\"/></a:ext>"
            + "<a:ext uri=\"" + NoteUri + "\"><x:themeNote/></a:ext></a:extLst>";
        using Load load = Deck(masterThemeXml: ThemePartReaderTests.MinimalTheme(after: extensions));
        load.ReadThemes();

        Assert.IsNotNull(ThemePartReader.GetExtensionLayout(load.SlideMaster.Theme));
        Assert.IsNotNull(ThemePartReader.GetExtensionLayout(load.SlideMaster.Theme.Fonts.Major));
        MasterThemePlan plan = ThemePartWiring.Plan([load.SlideMaster], new PartNameAllocator(), load.Sources);
        XElement list = Write(plan.Parts[0]).Element(s_a + "extLst")!;
        string[] expected = [FamilyUri, NoteUri];
        CollectionAssert.AreEqual(expected, list.Elements(s_a + "ext").Select(e => (string)e.Attribute("uri")!).ToArray());
    }

    // ---- masters whose theme cannot be used (PS0801) ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadThemes_MasterWithoutThemePart_KeepsTheDefaultThemeWithPS0801()
    {
        using Load load = Deck(notesTheme: false);
        load.ReadThemes();

        Assert.AreEqual(BuiltInThemes.Default.Name, load.NotesMaster.Theme.Name);
        Assert.IsFalse(load.Sources.TryGet(load.NotesMaster, out _));
        Diagnostic missing = load.Sink.Only("PS0801");
        Assert.AreEqual(NotesMasterPart, missing.Location?.PartName);
        Assert.AreEqual("Theme One", load.SlideMaster.Theme.Name);
    }

    [TestMethod]
    public void ReadThemes_ThemePartThatIsNotWellFormed_KeepsTheDefaultThemeWithPS2103AndPS0801()
    {
        using Load load = Deck(notesThemeXml: "<a:theme xmlns:a=\"" + A + "\"><a:themeElements></a:theme>");
        load.ReadThemes();

        Assert.AreEqual(BuiltInThemes.Default.Name, load.NotesMaster.Theme.Name);
        load.Sink.AssertCodesInAnyOrder("PS2103", "PS0801");
        Assert.IsTrue(load.Sources.IsUnusable(PartName.Parse(Theme2)));
    }

    [TestMethod]
    public void ReadThemes_ThemePartWithAnotherRoot_KeepsTheDefaultThemeWithPS2108AndPS0801()
    {
        using Load load = Deck(notesThemeXml: "<a:themeOverride xmlns:a=\"" + A + "\"/>");
        load.ReadThemes();

        Assert.AreEqual(BuiltInThemes.Default.Name, load.NotesMaster.Theme.Name);
        load.Sink.AssertCodesInAnyOrder("PS2108", "PS0801");
    }

    [TestMethod]
    public void Plan_NotAMaster_Throws()
    {
        var presentation = new Presentation();

        Assert.ThrowsExactly<ArgumentException>(() => ThemePartWiring.Plan([new Slide(presentation)], new PartNameAllocator(), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => ThemePartWiring.Plan(null!, new PartNameAllocator(), null));
        var master = new SlideMaster(presentation);
        Assert.ThrowsExactly<ArgumentException>(() => ThemePartWiring.Plan([master, master], new PartNameAllocator(), null));
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------------

    private static ThemeOverride NewOverride()
    {
        return new ThemeOverride { Colors = new ColorScheme() };
    }

    // The XML of the part that a content writer made, without its declaration.
    private static XElement Write(CustomDataPartContent? content, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        Assert.IsNotNull(content);
        using var stream = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        content.Write(stream, scope, conformance);
        return XElement.Parse(new UTF8Encoding(false).GetString(stream.ToArray()).TrimStart('\uFEFF'));
    }

    // a:themeOverride with the components that are asked for, in schema order, with names that the tests look at.
    private static string OverrideXml(bool colors, bool fonts, bool formats)
    {
        return "<a:themeOverride" + ThemePartReaderTests.Roots + ">"
            + (colors ? "<a:clrScheme name=\"Override Colors\">" + ThemePartReaderTests.TeamSlots + "</a:clrScheme>" : string.Empty)
            + (fonts ? ThemePartReaderTests.FontScheme : string.Empty)
            + (formats ? ThemePartReaderTests.FormatScheme : string.Empty)
            + "</a:themeOverride>";
    }

    private static string ThemeXml(string name, bool image = false)
    {
        // The format scheme of the fixtures has a background fill with r:embed="rId1".
        string formats = image ? ThemePartReaderTests.FormatScheme : ThemePartReaderTests.FormatScheme.Replace("<a:blip r:embed=\"rId1\"/>", "<a:blip/>", StringComparison.Ordinal);
        return ThemePartReaderTests.MinimalTheme(formats: formats).Replace("name=\"T\"", "name=\"" + name + "\"", StringComparison.Ordinal);
    }

    // The package: the presentation lists the slide master (rId1), the notes master (rId2), the handout master (rId3) and the slide (rId4). The master relates to its layout (rId1)
    // and its theme (rId2); the layout to the master (rId1) and, with an override, to it (rId2); the slide to the layout (rId1), with an override (rId2), with a notes slide
    // (rId3); the notes slide to the notes master (rId1), the slide (rId2) and with an override (rId3). Themes: theme1 of the master, theme2 of the notes master, theme3 of the
    // handout master, or theme1 of all with shareThemes. An override with an image has a relationship rId1 to /ppt/media/image1.png, and so has a theme with an image.
    private static Load Deck(
        string? layoutOverride = null,
        string? slideOverride = null,
        string? notesOverride = null,
        bool sharedOverride = false,
        bool overrideImage = false,
        bool shareThemes = false,
        bool themeImage = false,
        bool notesTheme = true,
        string? notesThemeXml = null,
        string? masterThemeXml = null)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");

        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"" + R + "\"/>");
        presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
        presentation.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster1.xml", id: "rId2");
        presentation.AddRelationship(Odr + "handoutMaster", "handoutMasters/handoutMaster1.xml", id: "rId3");
        presentation.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId4");
        builder.AddPart(presentation);

        var master = new BuilderPart(MasterPart, Pml + "slideMaster+xml", PageXml("sldMaster"));
        master.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
        master.AddRelationship(Odr + "theme", "../theme/theme1.xml", id: "rId2");
        builder.AddPart(master);

        var layout = new BuilderPart(LayoutPart, Pml + "slideLayout+xml", PageXml("sldLayout"));
        layout.AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml", id: "rId1");
        if (layoutOverride is not null)
        {
            layout.AddRelationship(Odr + "themeOverride", "../theme/themeOverride1.xml", id: "rId2");
            builder.AddPart(OverridePart(Override1, layoutOverride, overrideImage));
        }

        builder.AddPart(layout);

        var slide = new BuilderPart(SlidePart, Pml + "slide+xml", PageXml("sld"));
        slide.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
        if (slideOverride is not null)
        {
            slide.AddRelationship(Odr + "themeOverride", "../theme/themeOverride2.xml", id: "rId2");
            builder.AddPart(OverridePart(Override2, slideOverride, overrideImage));
        }
        else if (sharedOverride)
        {
            slide.AddRelationship(Odr + "themeOverride", "../theme/themeOverride1.xml", id: "rId2");
        }

        slide.AddRelationship(Odr + "notesSlide", "../notesSlides/notesSlide1.xml", id: "rId3");
        builder.AddPart(slide);

        var notes = new BuilderPart(NotesPart, Pml + "notesSlide+xml", PageXml("notes"));
        notes.AddRelationship(Odr + "notesMaster", "../notesMasters/notesMaster1.xml", id: "rId1");
        notes.AddRelationship(Odr + "slide", "../slides/slide1.xml", id: "rId2");
        if (notesOverride is not null)
        {
            notes.AddRelationship(Odr + "themeOverride", "../theme/themeOverride3.xml", id: "rId3");
            builder.AddPart(OverridePart(Override3, notesOverride, overrideImage));
        }

        builder.AddPart(notes);

        var notesMaster = new BuilderPart(NotesMasterPart, Pml + "notesMaster+xml", PageXml("notesMaster"));
        if (notesTheme)
        {
            notesMaster.AddRelationship(Odr + "theme", shareThemes ? "../theme/theme1.xml" : "../theme/theme2.xml", id: "rId1");
        }

        builder.AddPart(notesMaster);

        var handoutMaster = new BuilderPart(HandoutMasterPart, Pml + "handoutMaster+xml", PageXml("handoutMaster"));
        handoutMaster.AddRelationship(Odr + "theme", shareThemes ? "../theme/theme1.xml" : "../theme/theme3.xml", id: "rId1");
        builder.AddPart(handoutMaster);

        builder.AddPart(ThemePart(Theme1, masterThemeXml ?? ThemeXml("Theme One", themeImage), themeImage));
        if (!shareThemes)
        {
            if (notesTheme)
            {
                builder.AddPart(ThemePart(Theme2, notesThemeXml ?? ThemeXml("Theme Two"), image: false));
            }

            builder.AddPart(ThemePart(Theme3, ThemeXml("Theme Three"), image: false));
        }

        if (overrideImage || themeImage)
        {
            builder.AddPart(new BuilderPart(Image, "image/png", "png"));
        }

        return new Load(builder);
    }

    private static string PageXml(string root)
    {
        return "<p:" + root + " xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld>" + Tree + "</p:cSld></p:" + root + ">";
    }

    private static BuilderPart OverridePart(string name, string xml, bool image)
    {
        var part = new BuilderPart(name, OverrideType, xml);
        if (image)
        {
            part.AddRelationship(Odr + "image", "../media/image1.png", id: "rId1");
        }

        return part;
    }

    private static BuilderPart ThemePart(string name, string xml, bool image)
    {
        var part = new BuilderPart(name, ThemeType, xml);
        if (image)
        {
            part.AddRelationship(Odr + "image", "../media/image1.png", id: "rId1");
        }

        return part;
    }

    private sealed class Load : IDisposable
    {
        private readonly MemoryStream _source;

        public Load(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Context = new PptxReadContext(Scope);
            Tracker = SourcePartTracker.RegisterGraph(Graph);
            Sources = new ThemePartSources();
            Presentation = new Presentation();
            SlideMaster = new SlideMaster(Presentation);
            NotesMaster = new NotesMaster(Presentation);
            HandoutMaster = new HandoutMaster(Presentation);
            Layout = new SlideLayout(Presentation);
            Slide = new Slide(Presentation);
            Notes = new NotesSlide(Presentation);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public PptxReadContext Context { get; }

        public SourcePartTracker Tracker { get; }

        public ThemePartSources Sources { get; }

        public Presentation Presentation { get; }

        public SlideMaster SlideMaster { get; }

        public NotesMaster NotesMaster { get; }

        public HandoutMaster HandoutMaster { get; }

        public SlideLayout Layout { get; }

        public Slide Slide { get; }

        public NotesSlide Notes { get; }

        public PartGraphNode Node(string name)
        {
            return Graph.GetNode(PartName.Parse(name))!;
        }

        public ImmutableArray<Relationship> RelationshipsOf(string name)
        {
            return [.. Node(name).Part.Relationships];
        }

        public ThemeOverride? ReadLayoutOverride()
        {
            return ThemeOverridePartMapper.ReadForPage(Context, Layout, Node(LayoutPart), Sources, Tracker);
        }

        public ThemeOverride? ReadSlideOverride()
        {
            return ThemeOverridePartMapper.ReadForPage(Context, Slide, Node(SlidePart), Sources, Tracker);
        }

        public ThemeOverride? ReadNotesOverride()
        {
            return ThemeOverridePartMapper.ReadForPage(Context, Notes, Node(NotesPart), Sources, Tracker);
        }

        // The slide master, the notes master and the handout master with the theme part that each relates to (null when it has none).
        public void ReadThemes()
        {
            ThemePartWiring.Read(
                Context,
                [
                    new MasterThemeBinding(SlideMaster, PartName.Parse(MasterPart), ThemeOf(MasterPart)),
                    new MasterThemeBinding(NotesMaster, PartName.Parse(NotesMasterPart), ThemeOf(NotesMasterPart)),
                    new MasterThemeBinding(HandoutMaster, PartName.Parse(HandoutMasterPart), ThemeOf(HandoutMasterPart)),
                ],
                Sources,
                Tracker);
        }

        private PartGraphNode? ThemeOf(string part)
        {
            return PowerSharp.Formats.Pptx.Parts.CommonSlideDataMapper.FindRelated(Node(part), PartKind.Theme);
        }

        public void Dispose()
        {
            Tracker.Dispose();
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
