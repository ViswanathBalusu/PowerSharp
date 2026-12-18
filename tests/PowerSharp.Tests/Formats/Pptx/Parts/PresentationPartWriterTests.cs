// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Parts;

/// <summary>
/// Tests of <see cref="PresentationPartWriter"/> (T21.04.02): <c>p:presentation</c> is written in the child order of SR-PPTX-020 with the mandatory ID lists
/// of SR-PPTX-021, new relationships in the order of SR-PPTX-005 and the conformance attribute of FR-PPTX-075. The round trips read a hand-written package with
/// <see cref="PresentationPartReader"/>, write it, and read the output again with the planned relationships; the expected XML and identifiers are worked out by hand
/// from each fixture.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-PPTX-020")]
[Requirement("SR-PPTX-021")]
[Requirement("SR-PPTX-005")]
[Requirement("FR-PPTX-075")]
[Requirement("SR-DOM-001")]
[Requirement("SR-DOM-002")]
[Requirement("SR-DOM-005")]
[Requirement("SR-DOM-007")]
[Requirement("SR-DOM-010")]
public sealed class PresentationPartWriterTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string X = "urn:test:x";
    private const string PresentationPart = "/ppt/presentation.xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    // ---- empty presentation and conformance --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_EmptyPresentation_WritesTheMandatoryListsAndTheSizes()
    {
        var presentation = new Presentation();
        string xml = WriteNew(presentation, OoxmlConformance.Transitional, out PresentationPartRelationships plan);

        Assert.AreEqual(
            Declaration + "<p:presentation xmlns:p=\"" + P + "\"><p:sldMasterIdLst /><p:notesMasterIdLst /><p:sldIdLst />"
            + "<p:sldSz cx=\"12192000\" cy=\"6858000\" /><p:notesSz cx=\"6858000\" cy=\"9144000\" /></p:presentation>",
            xml);
        Assert.AreEqual(0, plan.Relationships.Length);
    }

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional, null)]
    [DataRow(OoxmlConformance.Ecma376First, null)]
    [DataRow(OoxmlConformance.Strict, "strict")]
    public void Write_Conformance_IsWrittenForStrictOnly(OoxmlConformance conformance, string? expected)
    {
        var presentation = new Presentation { FirstSlideNumber = 3 };
        var root = XElement.Parse(WriteNew(presentation, conformance, out _));

        Assert.AreEqual(expected, (string?)root.Attribute("conformance"));

        // conformance is the last attribute of CT_Presentation; firstSlideNum comes before it.
        XAttribute[] attributes = root.Attributes().Where(static a => !a.IsNamespaceDeclaration).ToArray();
        Assert.AreEqual("firstSlideNum", attributes[0].Name.LocalName);
        Assert.AreEqual(expected is null ? 1 : 2, attributes.Length);
    }

    [TestMethod]
    public void Constructor_AsLoaded_Throws()
    {
        var presentation = new Presentation();
        PresentationPartRelationships plan = Plan(presentation, [], static _ => default);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PresentationPartWriter(presentation, plan, OoxmlConformance.AsLoaded));
    }

    // ---- attributes ---------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_RootAttributes_AreWrittenInSchemaOrderAndReadBack()
    {
        // The attributes of the reader fixture, in another order; conformance="transitional" is not written back for Transitional output.
        using var trip = RoundTrip.Run(
            string.Empty,
            "bookmarkIdSeed=\"7\" serverZoom=\"100000\" firstSlideNum=\"5\" showSpecialPlsOnTitleSld=\"0\" rtl=\"1\" removePersonalInfoOnSave=\"true\" compatMode=\"1\" "
            + "strictFirstAndLastChars=\"false\" embedTrueTypeFonts=\"1\" saveSubsetFonts=\"1\" autoCompressPictures=\"0\" conformance=\"transitional\"");

        StringAssert.Contains(
            trip.Xml,
            "<p:presentation xmlns:p=\"" + P + "\" serverZoom=\"100000\" firstSlideNum=\"5\" showSpecialPlsOnTitleSld=\"0\" rtl=\"1\" removePersonalInfoOnSave=\"1\" "
            + "compatMode=\"1\" strictFirstAndLastChars=\"0\" embedTrueTypeFonts=\"1\" saveSubsetFonts=\"1\" autoCompressPictures=\"0\" bookmarkIdSeed=\"7\">");

        PresentationSettings settings = trip.Again.Presentation.Settings;
        Assert.AreEqual(100.0, settings.ServerZoom!.Value.Percent);
        Assert.AreEqual(5, trip.Again.Presentation.FirstSlideNumber);
        Assert.IsFalse(settings.ShowSpecialPlaceholdersOnTitleSlide);
        Assert.IsTrue(settings.RightToLeft);
        Assert.IsTrue(settings.RemovePersonalInfoOnSave);
        Assert.IsTrue(settings.CompatibilityMode);
        Assert.IsFalse(settings.StrictFirstAndLastChars);
        Assert.IsTrue(settings.EmbedTrueTypeFonts);
        Assert.IsTrue(settings.SaveSubsetFonts);
        Assert.IsFalse(settings.AutoCompressPictures);
        Assert.AreEqual(7u, settings.BookmarkIdSeed);
        trip.Again.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void RoundTrip_UnknownRootAttributes_FollowTheKnownOnes()
    {
        using var trip = RoundTrip.Run(string.Empty, "rtl=\"1\" futureFlag=\"2\" x:extra=\"3\"", "xmlns:x=\"" + X + "\"");

        StringAssert.Contains(trip.Xml, "<p:presentation xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\" rtl=\"1\" futureFlag=\"2\" x:extra=\"3\">");
        AssertSequence(Describe(trip.Again.Presentation.Settings.Preserved), "Attribute futureFlag Attributes", "Attribute x:extra Attributes");
    }

    // ---- ID lists and relationships -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_IdLists_KeepTheirIdsAndRelationshipIds()
    {
        using var trip = RoundTrip.Run(
            "<p:sldMasterIdLst><p:sldMasterId id=\"2147483649\" r:id=\"rId2\"/><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
            + "<p:notesMasterIdLst><p:notesMasterId r:id=\"rId3\"/></p:notesMasterIdLst>"
            + "<p:handoutMasterIdLst><p:handoutMasterId r:id=\"rId4\"/></p:handoutMasterIdLst>"
            + "<p:sldIdLst><p:sldId id=\"300\" r:id=\"rId7\"/><p:sldId id=\"256\" r:id=\"rId5\"/><p:sldId id=\"257\" r:id=\"rId6\"/></p:sldIdLst>");

        Assert.AreEqual(
            Declaration + "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\">"
            + "<p:sldMasterIdLst><p:sldMasterId id=\"2147483649\" r:id=\"rId2\" /><p:sldMasterId id=\"2147483648\" r:id=\"rId1\" /></p:sldMasterIdLst>"
            + "<p:notesMasterIdLst><p:notesMasterId r:id=\"rId3\" /></p:notesMasterIdLst>"
            + "<p:handoutMasterIdLst><p:handoutMasterId r:id=\"rId4\" /></p:handoutMasterIdLst>"
            + "<p:sldIdLst><p:sldId id=\"300\" r:id=\"rId7\" /><p:sldId id=\"256\" r:id=\"rId5\" /><p:sldId id=\"257\" r:id=\"rId6\" /></p:sldIdLst>"
            + "<p:sldSz cx=\"12192000\" cy=\"6858000\" /><p:notesSz cx=\"6858000\" cy=\"9144000\" /></p:presentation>",
            trip.Xml);

        // rId8 (slide 4, not listed), rId9 (a second notes master), rId10 (slide 1 again) and rId12 (master 3, not listed) are referred to by nothing any more and
        // are dropped (FR-PPTX-070); the smart tags, font and tags relationships are not page relationships and are kept.
        AssertSequence(trip.Plan.Relationships.Select(static r => r.Id), "rId1", "rId2", "rId3", "rId4", "rId5", "rId6", "rId7", "rId11", "rId13", "rId14");

        Presentation again = trip.Again.Presentation;
        AssertSequence<uint>(again.Slides.Select(static s => s.Id), 300, 256, 257);
        AssertSequence<uint>(again.Masters.Select(static m => m.Id), 2147483649, 2147483648);
        AssertSequence(trip.Again.Result.Slides.Select(static s => s.Part.Name.Value), "/ppt/slides/slide3.xml", "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml");
        Assert.AreEqual("/ppt/handoutMasters/handoutMaster1.xml", trip.Again.Result.HandoutMaster!.Value.Part.Name.Value);
        trip.Again.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void PlanRelationships_NewRelationships_FollowTheOrderOfSRPPTX005()
    {
        // A slide that the part relates to already as rId3 keeps it; every other link is new and numbered from rId4 in the order of SR-PPTX-005, whatever the
        // order of the pages' creation and of the other targets: masters, notes master, slides, properties, view properties, theme, table styles, then the
        // customer data, then the embedded font.
        var presentation = new Presentation();
        SlideMaster master1 = AddMaster(presentation);
        SlideMaster master2 = AddMaster(presentation);
        Slide slide1 = AddSlide(presentation);
        Slide slide2 = AddSlide(presentation);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var parts = new Dictionary<SlideBase, PartName>
        {
            [master1] = Name("/ppt/slideMasters/slideMaster1.xml"),
            [master2] = Name("/ppt/slideMasters/slideMaster2.xml"),
            [slide1] = Name("/ppt/slides/slide1.xml"),
            [slide2] = Name("/ppt/slides/slide2.xml"),
            [notesMaster] = Name("/ppt/notesMasters/notesMaster1.xml"),
        };

        Relationship existing = NewRelationship("rId3", "slide", "slides/slide2.xml", "/ppt/slides/slide2.xml");
        PartName tags = Name("/ppt/tags/tag1.xml");
        PresentationPartRelationships plan = PresentationPartWriter.PlanRelationships(
            presentation,
            Name(PresentationPart),
            [existing],
            page => parts[page],
            [
                new PresentationPartTarget(PartKind.EmbeddedFont, Name("/ppt/fonts/font1.fntdata")),
                new PresentationPartTarget(PartKind.Theme, Name("/ppt/theme/theme1.xml")),
                new PresentationPartTarget(PartKind.TableStyles, Name("/ppt/tableStyles.xml")),
                new PresentationPartTarget(PartKind.ViewProperties, Name("/ppt/viewProps.xml")),
                new PresentationPartTarget(PartKind.PresentationProperties, Name("/ppt/presProps.xml")),
            ],
            relationships =>
            {
                ImmutableArray<Relationship> withTags = CustomerDataMapper.EnsureRelationship(
                    relationships, CustomerDataMapper.TagsRelationshipType, Name(PresentationPart), tags, out string id);
                return new CustomerDataPlan(withTags, [], new CustomerDataLinks([], id));
            });

        AssertSequence(
            plan.Relationships.Select(static r => r.Id + " " + r.Target),
            "rId3 slides/slide2.xml",
            "rId4 slideMasters/slideMaster1.xml",
            "rId5 slideMasters/slideMaster2.xml",
            "rId6 notesMasters/notesMaster1.xml",
            "rId7 slides/slide1.xml",
            "rId8 presProps.xml",
            "rId9 viewProps.xml",
            "rId10 theme/theme1.xml",
            "rId11 tableStyles.xml",
            "rId12 tags/tag1.xml",
            "rId13 fonts/font1.fntdata");
        Assert.AreEqual(Odr + "slideMaster", plan.Relationships[1].Type);
        Assert.AreEqual(Name("/ppt/slideMasters/slideMaster1.xml"), plan.Relationships[1].ResolvedTarget);
        Assert.IsTrue(plan.TryGetId(slide2, out string? kept));
        Assert.AreEqual("rId3", kept);
        Assert.IsTrue(plan.TryGetId(Name("/ppt/theme/theme1.xml"), out string? theme));
        Assert.AreEqual("rId10", theme);

        // The customer data is written at slot 10, after p:notesSz and before the end; the slides keep the order of the list.
        string xml = Write(presentation, plan, OoxmlConformance.Transitional);
        StringAssert.Contains(
            xml,
            "<p:sldIdLst><p:sldId id=\"" + slide1.Id.ToString(CultureInfo.InvariantCulture) + "\" r:id=\"rId7\" /><p:sldId id=\""
            + slide2.Id.ToString(CultureInfo.InvariantCulture) + "\" r:id=\"rId3\" /></p:sldIdLst>");
        StringAssert.EndsWith(xml, "<p:notesSz cx=\"6858000\" cy=\"9144000\" /><p:custDataLst><p:tags r:id=\"rId12\" /></p:custDataLst></p:presentation>");
    }

    [TestMethod]
    public void Write_PageWithoutRelationship_Throws()
    {
        var presentation = new Presentation();
        PresentationPartRelationships plan = Plan(presentation, [], static _ => default);
        _ = AddSlide(presentation);
        var writer = new PresentationPartWriter(presentation, plan, OoxmlConformance.Transitional);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Write(new MemoryStream(), scope));
    }

    // ---- sizes --------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("cx=\"9144000\" cy=\"6858000\" type=\"screen4x3\"", 9_144_000L, 6_858_000L, SlideSizePreset.Screen4x3)]
    [DataRow("cx=\"9906000\" cy=\"6858000\" type=\"A4\"", 9_906_000L, 6_858_000L, SlideSizePreset.A4)]
    [DataRow("cx=\"10287000\" cy=\"6858000\" type=\"35mm\"", 10_287_000L, 6_858_000L, SlideSizePreset.Slide35mm)]
    [DataRow("cx=\"9144000\" cy=\"5143500\" type=\"screen16x9\"", 9_144_000L, 5_143_500L, SlideSizePreset.Screen16x9)]
    [DataRow("cx=\"12192000\" cy=\"6858000\"", 12_192_000L, 6_858_000L, SlideSizePreset.Widescreen)]
    [DataRow("cx=\"10000000\" cy=\"5000000\"", 10_000_000L, 5_000_000L, SlideSizePreset.Custom)]
    [DataRow("cx=\"12192000\" cy=\"6858000\" type=\"custom\"", 12_192_000L, 6_858_000L, SlideSizePreset.Custom)]
    public void RoundTrip_SlideSize_WritesTheTokenOfThePreset(string attributes, long width, long height, SlideSizePreset preset)
    {
        using var trip = RoundTrip.Run("<p:sldSz " + attributes + "/><p:notesSz cx=\"5000000\" cy=\"7000000\"/>");

        StringAssert.Contains(trip.Xml, "<p:sldSz " + attributes + " /><p:notesSz cx=\"5000000\" cy=\"7000000\" />");
        Assert.AreEqual(new SlideSize(new Length(width), new Length(height), preset), trip.Again.Presentation.SlideSize);
        Assert.AreEqual(new Size2D(new Length(5_000_000), new Length(7_000_000)), trip.Again.Presentation.NotesSize);
    }

    [TestMethod]
    public void ToSlideSizeType_EveryPresetButWidescreen_IsTheInverseOfTheReader()
    {
        foreach (SlideSizePreset preset in Enum.GetValues<SlideSizePreset>())
        {
            if (preset == SlideSizePreset.Widescreen)
            {
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresentationPartWriter.ToSlideSizeType(preset));
                continue;
            }

            Assert.IsTrue(PresentationPartReader.TryParseSlideSizeType(PresentationPartWriter.ToSlideSizeType(preset), out SlideSizePreset parsed));
            Assert.AreEqual(preset, parsed);
        }
    }

    // ---- custom shows, photo album, kinsoku ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_CustomShows_NameTheirSlidesThroughTheSlideRelationships()
    {
        // The show referred to slide 2 through rId6 and to slide 1 through rId10, a second relationship to it; the written show uses the relationships of the
        // ID list, and rId10 is dropped.
        using var trip = RoundTrip.Run(
            "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/><p:sldId id=\"257\" r:id=\"rId6\"/></p:sldIdLst>"
            + "<p:custShowLst><p:custShow name=\"Short\" id=\"4\"><p:sldLst><p:sld r:id=\"rId6\"/><p:sld r:id=\"rId10\"/><p:sld r:id=\"rId6\"/></p:sldLst></p:custShow>"
            + "<p:custShow name=\"Empty\" id=\"9\"><p:sldLst/></p:custShow></p:custShowLst>");

        StringAssert.Contains(
            trip.Xml,
            "<p:notesSz cx=\"6858000\" cy=\"9144000\" /><p:custShowLst><p:custShow name=\"Short\" id=\"4\"><p:sldLst><p:sld r:id=\"rId6\" /><p:sld r:id=\"rId5\" />"
            + "<p:sld r:id=\"rId6\" /></p:sldLst></p:custShow><p:custShow name=\"Empty\" id=\"9\"><p:sldLst /></p:custShow></p:custShowLst></p:presentation>");
        Assert.IsFalse(trip.Plan.Relationships.Any(static r => r.Id == "rId10"));

        CustomShowCollection shows = trip.Again.Presentation.CustomShows;
        Slide first = trip.Again.Presentation.Slides[0];
        Slide second = trip.Again.Presentation.Slides[1];
        AssertSequence(shows[0].Slides, second, first, second);
        Assert.AreEqual("Empty", shows[1].Name);
        Assert.AreEqual(9u, shows[1].Id);
        trip.Again.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void RoundTrip_CustomShowUnknownContent_StaysInPlace()
    {
        using var trip = RoundTrip.Run(
            "<p:custShowLst><p:custShow name=\"S\" id=\"1\" x:mark=\"1\"><p:sldLst/><x:note/>"
            + "<p:extLst><p:ext uri=\"{00000000-0000-0000-0000-000000000001}\"><x:data/></p:ext></p:extLst><x:tail/></p:custShow></p:custShowLst>",
            namespaces: "xmlns:x=\"" + X + "\"");

        StringAssert.Contains(
            WithoutInnerDeclarations(trip.Xml),
            "<p:custShow name=\"S\" id=\"1\" x:mark=\"1\"><p:sldLst /><x:note /><p:extLst><p:ext uri=\"{00000000-0000-0000-0000-000000000001}\"><x:data /></p:ext></p:extLst>"
            + "<x:tail /></p:custShow>");
        CustomShow show = trip.Again.Presentation.CustomShows[0];
        AssertSequence(Describe(show.Preserved), "Attribute x:mark Attributes", "Element x:note BeforeChild(1)", "Extension p:ext ExtensionList", "Element x:tail BeforeChild(2)");
    }

    [TestMethod]
    public void RoundTrip_PhotoAlbumAndKinsoku_KeepTheirDeclaredAttributes()
    {
        using var trip = RoundTrip.Run(
            "<p:photoAlbum bw=\"1\" layout=\"2pic\" frame=\"frameStyle3\"><p:extLst><p:ext uri=\"{00000000-0000-0000-0000-000000000002}\"/></p:extLst></p:photoAlbum>"
            + "<p:kinsoku lang=\"ja-JP\" invalStChars=\"!)\" invalEndChars=\"(\"/>");

        StringAssert.Contains(
            WithoutInnerDeclarations(trip.Xml),
            "<p:photoAlbum bw=\"1\" layout=\"2pic\" frame=\"frameStyle3\"><p:extLst><p:ext uri=\"{00000000-0000-0000-0000-000000000002}\" /></p:extLst></p:photoAlbum>"
            + "<p:kinsoku lang=\"ja-JP\" invalStChars=\"!)\" invalEndChars=\"(\" /></p:presentation>");

        PhotoAlbumSettings album = trip.Again.Presentation.PhotoAlbum!;
        Assert.IsTrue(album.BlackAndWhite);
        Assert.IsNull(album.ShowCaptions);
        Assert.AreEqual(PhotoAlbumLayout.TwoPictures, album.Layout);
        Assert.AreEqual(PhotoAlbumFrameShape.FrameStyle3, album.FrameShape);
        KinsokuSettings kinsoku = trip.Again.Presentation.Kinsoku!;
        Assert.AreEqual("ja-JP", kinsoku.Language);
        Assert.AreEqual("!)", kinsoku.InvalidLineStartChars);
        Assert.AreEqual("(", kinsoku.InvalidLineEndChars);
    }

    // ---- preserved content and hand-offs ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_UnregisteredHandOffsAndSmartTags_AreWrittenAtTheirSlots()
    {
        // The file has them in another order than SR-PPTX-020; the writer puts each in its slot: smart tags 6, fonts 7, default text style 12, verifier 13.
        using var trip = RoundTrip.Run(
            "<p:modifyVerifier cryptProviderType=\"rsaAES\" spinCount=\"100000\"/><p:defaultTextStyle><a:lvl1pPr/></p:defaultTextStyle>"
            + "<p:embeddedFontLst><p:embeddedFont><p:font typeface=\"F\"/><p:regular r:id=\"rId13\"/></p:embeddedFont></p:embeddedFontLst><p:smartTags r:id=\"rId11\"/>");

        AssertSequence(
            ChildNames(trip.Xml),
            "sldMasterIdLst", "notesMasterIdLst", "sldIdLst", "sldSz", "notesSz", "smartTags", "embeddedFontLst", "defaultTextStyle", "modifyVerifier");
        StringAssert.Contains(WithoutInnerDeclarations(trip.Xml), "<p:smartTags r:id=\"rId11\" />");
        StringAssert.Contains(WithoutInnerDeclarations(trip.Xml), "<p:regular r:id=\"rId13\" />");
        AssertSequence(
            Describe(trip.Again.Presentation.Settings.Preserved),
            "Element p:smartTags BeforeChild(6)", "Element p:embeddedFontLst BeforeChild(7)", "Element p:defaultTextStyle BeforeChild(12)");
        Assert.AreEqual(trip.First.Presentation.Security.WriteProtection, trip.Again.Presentation.Security.WriteProtection);
        Assert.IsTrue(trip.Plan.Relationships.Any(static r => r.Id == "rId11" && r.Type == Odr + "smartTags"));
    }

    // The ISO verifier of the vector of ModifyVerifierTests: password "Pa55w0rd-Ünïcode", salt 00..0F, SHA-512, 100,000 iterations (computed by a separate Python program).
    private const string IsoVerifier =
        "<p:modifyVerifier algorithmName=\"SHA-512\" hashValue=\"wNAuRbIdSDNLhCbW7uE/PLaypktRKvUY/27s0XomTbKfBMIX2UVwONFNV5N8uC3QbhGLxnVLXk8OCU7pmihJkg==\" "
        + "saltValue=\"AAECAwQFBgcICQoLDA0ODw==\" spinValue=\"100000\"/>";

    [TestMethod]
    public void RoundTrip_IsoModifyVerifier_GoesToTheSecuritySettingsAndIsWrittenBackAtItsSlot()
    {
        using var trip = RoundTrip.Run(IsoVerifier + "<p:defaultTextStyle><a:lvl1pPr/></p:defaultTextStyle>");

        AssertSequence(ChildNames(trip.Xml), "sldMasterIdLst", "notesMasterIdLst", "sldIdLst", "sldSz", "notesSz", "defaultTextStyle", "modifyVerifier");
        StringAssert.Contains(
            trip.Xml,
            "<p:modifyVerifier algorithmName=\"SHA-512\" hashValue=\"wNAuRbIdSDNLhCbW7uE/PLaypktRKvUY/27s0XomTbKfBMIX2UVwONFNV5N8uC3QbhGLxnVLXk8OCU7pmihJkg==\" "
            + "saltValue=\"AAECAwQFBgcICQoLDA0ODw==\" spinValue=\"100000\" />");
        Assert.AreEqual(new WriteProtection("SHA-512", 100000, false), trip.Again.Presentation.Security.WriteProtection);
        using var right = SecretValue.FromChars("Pa55w0rd-\u00dcn\u00efcode");
        using var wrong = SecretValue.FromChars("Pa55w0rd");
        Assert.IsTrue(trip.Again.Presentation.Security.VerifyWriteProtectionPassword(right));
        Assert.IsFalse(trip.Again.Presentation.Security.VerifyWriteProtectionPassword(wrong));
        AssertSequence(Describe(trip.Again.Presentation.Settings.Preserved), "Element p:defaultTextStyle BeforeChild(12)");
    }

    [TestMethod]
    public void SetWriteProtection_OnANewPresentation_WritesTheIsoElementLast()
    {
        var presentation = new Presentation();
        using var password = SecretValue.FromChars("to modify");
        presentation.Security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 25 });

        string xml = WriteNew(presentation, OoxmlConformance.Transitional, out _);

        AssertSequence(ChildNames(xml), "sldMasterIdLst", "notesMasterIdLst", "sldIdLst", "sldSz", "notesSz", "modifyVerifier");
        XElement verifier = XElement.Parse(xml[Declaration.Length..]).Elements().Last();
        AssertSequence(verifier.Attributes().Select(static a => a.Name.LocalName).ToArray(), "algorithmName", "hashValue", "saltValue", "spinValue");
        Assert.AreEqual("SHA-512", (string?)verifier.Attribute("algorithmName"));
        Assert.AreEqual("25", (string?)verifier.Attribute("spinValue"));
        Assert.HasCount(16, Convert.FromBase64String((string)verifier.Attribute("saltValue")!));
        Assert.HasCount(64, Convert.FromBase64String((string)verifier.Attribute("hashValue")!));
    }

    [TestMethod]
    public void SetWriteProtection_OnALoadedPresentation_ReplacesTheLegacyVerifier()
    {
        using var trip = RoundTrip.Run(
            "<p:modifyVerifier cryptProviderType=\"rsaFull\" cryptAlgorithmClass=\"hash\" cryptAlgorithmType=\"typeAny\" cryptAlgorithmSid=\"4\" spinCount=\"50000\" "
            + "saltData=\"gIGCg4SFhoeIiYqLjI2Ojw==\" hashData=\"dsGNTMdoqNJbxh4tYL9boeGUoZE=\"/>");
        Assert.IsTrue(trip.Again.Presentation.Security.WriteProtection!.IsLegacyForm);
        using var password = SecretValue.FromChars("new password");

        trip.First.Presentation.Security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 9 });
        string xml = Write(trip.First.Presentation, trip.Plan, OoxmlConformance.Transitional, trip.First.Result.ExtensionLists);

        AssertSequence(ChildNames(xml), "sldMasterIdLst", "notesMasterIdLst", "sldIdLst", "sldSz", "notesSz", "modifyVerifier");
        Assert.IsFalse(xml.Contains("cryptProviderType", StringComparison.Ordinal), "The legacy attributes are gone.");
        Assert.IsTrue(xml.Contains("algorithmName=\"SHA-512\"", StringComparison.Ordinal));
        Assert.AreEqual(1, Regex.Count(xml, "<p:modifyVerifier "));
    }

    [TestMethod]
    public void RemoveWriteProtection_OnALoadedPresentation_WritesNoVerifier()
    {
        using var trip = RoundTrip.Run(IsoVerifier);

        trip.First.Presentation.Security.RemoveWriteProtection();
        string xml = Write(trip.First.Presentation, trip.Plan, OoxmlConformance.Transitional, trip.First.Result.ExtensionLists);

        Assert.IsFalse(xml.Contains("modifyVerifier", StringComparison.Ordinal));
        Assert.IsNull(trip.First.Presentation.Security.WriteProtection);
        Assert.IsEmpty(trip.First.Presentation.Settings.Preserved, "The removed element is not kept as preserved content.");
    }

    [TestMethod]
    public void Write_PresentationWithoutProtection_WritesNoVerifierAndCreatesNoSecuritySettings()
    {
        var presentation = new Presentation();

        string xml = WriteNew(presentation, OoxmlConformance.Transitional, out _);

        Assert.IsFalse(xml.Contains("modifyVerifier", StringComparison.Ordinal));
        Assert.IsNull(presentation.ExistingSecurity);
    }
    [TestMethod]
    public void RoundTrip_UnknownElements_KeepTheirPlaceBetweenTheSchemaChildren()
    {
        using var trip = RoundTrip.Run(
            "<x:first/><p:sldIdLst/><p:sldSz cx=\"9144000\" cy=\"6858000\"/><x:second/><p:notesSz cx=\"6858000\" cy=\"9144000\"/><p:unknownChild/>"
            + "<p:extLst/><x:last/>",
            namespaces: "xmlns:x=\"" + X + "\"");

        AssertSequence(
            ChildNames(trip.Xml),
            "first", "sldMasterIdLst", "notesMasterIdLst", "sldIdLst", "sldSz", "second", "notesSz", "unknownChild", "last");

        // The empty extension list is not written, so x:last now follows p:unknownChild directly; a second save writes the same part.
        string again = WriteAgain(trip);
        Assert.AreEqual(trip.Xml, again);
    }

    [TestMethod]
    public void RoundTrip_ExtensionList_IsWrittenLastWithItsUnknownExtensions()
    {
        using var trip = RoundTrip.Run(
            "<p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:future/></p:ext></p:extLst><p:kinsoku invalStChars=\"\" invalEndChars=\"\"/>",
            namespaces: "xmlns:x=\"" + X + "\"");

        StringAssert.EndsWith(
            WithoutInnerDeclarations(trip.Xml),
            "<p:kinsoku invalStChars=\"\" invalEndChars=\"\" /><p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:future /></p:ext></p:extLst></p:presentation>");
        Assert.AreEqual("{11111111-2222-3333-4444-555555555555}", trip.Again.Presentation.Settings.Preserved.Single().ExtensionUri);
    }

    [TestMethod]
    public void RoundTrip_PreservedCustomerData_KeepsItsSlotAndRelationship()
    {
        using var trip = RoundTrip.Run("<p:kinsoku invalStChars=\"\" invalEndChars=\"\"/><p:custDataLst><p:tags r:id=\"rId14\"/></p:custDataLst>");

        AssertSequence(ChildNames(trip.Xml), "sldMasterIdLst", "notesMasterIdLst", "sldIdLst", "sldSz", "notesSz", "custDataLst", "kinsoku");
        Assert.IsTrue(trip.Plan.Relationships.Any(static r => r.Id == "rId14"));
        PreservedPayload payload = trip.Again.Presentation.Settings.Preserved.Single();
        Assert.AreEqual("Element p:custDataLst BeforeChild(10)", Describe(payload));
        Assert.AreEqual("rId14", payload.GetRelationshipId(payload.RelationshipReferences[0]));
    }

    [TestMethod]
    public void Write_RegisteredHandOffWriter_WritesTheElementInsteadOfThePreservedOne()
    {
        using var read = Outcome.Read(Package(Root(string.Empty, string.Empty) + "<p:defaultTextStyle><a:lvl2pPr/></p:defaultTextStyle></p:presentation>"));
        var owners = new List<object>();
        var table = new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow(
                [PartKind.Presentation],
                null,
                "defaultTextStyle",
                11,
                write: (writer, owner) =>
                {
                    owners.Add(owner);
                    writer.WriteStartElement("p", "defaultTextStyle", P);
                    writer.WriteStartElement("a", "lvl1pPr", A);
                    writer.WriteEndElement();
                    writer.WriteEndElement();
                }),
        ]);

        PresentationPartRelationships plan = Plan(read, []);
        string xml = Write(read.Presentation, plan, OoxmlConformance.Transitional, read.Result.ExtensionLists, table);

        Assert.AreEqual(
            Declaration + "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\"><p:sldMasterIdLst /><p:notesMasterIdLst /><p:sldIdLst />"
            + "<p:sldSz cx=\"12192000\" cy=\"6858000\" /><p:notesSz cx=\"6858000\" cy=\"9144000\" /><p:defaultTextStyle><a:lvl1pPr /></p:defaultTextStyle></p:presentation>",
            xml);
        Assert.AreEqual(1, owners.Count);
        Assert.AreSame(read.Presentation, owners[0]);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------

    private static string Root(string attributes, string namespaces)
    {
        return "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" " + namespaces + " " + attributes + ">";
    }

    private static PartName Name(string value)
    {
        return PartName.Parse(value);
    }

    private static Relationship NewRelationship(string id, string type, string target, string resolved)
    {
        return new Relationship(id, Odr + type, target, TargetMode.Internal) { ResolvedTarget = Name(resolved) };
    }

    private static SlideMaster AddMaster(Presentation presentation)
    {
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachRangeAt(presentation.Masters.Count, [master]);
        return master;
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        _ = presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachRangeAt(presentation.Slides.Count, [slide]);
        return slide;
    }

    private static PresentationPartRelationships Plan(Presentation presentation, ImmutableArray<Relationship> existing, Func<SlideBase, PartName> pagePart)
    {
        return PresentationPartWriter.PlanRelationships(presentation, Name(PresentationPart), existing, pagePart);
    }

    // Plans the relationships of a presentation that was read, with the relationships of its source part and the parts its pages were read from.
    private static PresentationPartRelationships Plan(Outcome read, ImmutableArray<Relationship> existing)
    {
        var parts = new Dictionary<SlideBase, PartName>(ReferenceEqualityComparer.Instance);
        foreach (PresentationPagePart<SlideMaster> master in read.Result.Masters)
        {
            parts[master.Page] = master.Part.Name;
        }

        foreach (PresentationPagePart<Slide> slide in read.Result.Slides)
        {
            parts[slide.Page] = slide.Part.Name;
        }

        if (read.Result.NotesMaster is { } notes)
        {
            parts[notes.Page] = notes.Part.Name;
        }

        if (read.Result.HandoutMaster is { } handout)
        {
            parts[handout.Page] = handout.Part.Name;
        }

        return PresentationPartWriter.PlanRelationships(read.Presentation, Name(PresentationPart), existing, page => parts[page]);
    }

    private static string WriteNew(Presentation presentation, OoxmlConformance conformance, out PresentationPartRelationships plan)
    {
        plan = Plan(presentation, [], static _ => throw new InvalidOperationException("No page is expected."));
        return Write(presentation, plan, conformance);
    }

    private static string Write(
        Presentation presentation,
        PresentationPartRelationships plan,
        OoxmlConformance conformance,
        IReadOnlyDictionary<ModelNode, ExtensionListLayout>? layouts = null,
        PptxElementHandlerTable? table = null)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var output = new MemoryStream();
        new PresentationPartWriter(presentation, plan, conformance, layouts, null, table).Write(output, scope);
        sink.AssertNone(DiagnosticSeverity.Warning);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static string WriteAgain(RoundTrip trip)
    {
        PresentationPartRelationships plan = Plan(trip.Again, [.. trip.Again.Node.Part.Relationships]);
        return Write(trip.Again.Presentation, plan, OoxmlConformance.Transitional, trip.Again.Result.ExtensionLists);
    }

    // The text of preserved payloads is the text the reader captured, which declares the prefixes it uses on its own elements again (spec 21 open question 14);
    // the comparisons leave those declarations out of everything behind the start tag of the root.
    private static string WithoutInnerDeclarations(string xml)
    {
        int rootEnd = xml.IndexOf('>', Declaration.Length);
        return xml[..(rootEnd + 1)] + Regex.Replace(xml[(rootEnd + 1)..], " xmlns:[A-Za-z0-9]+=\"[^\"]*\"", string.Empty);
    }

    private static string[] ChildNames(string xml)
    {
        return XElement.Parse(xml[Declaration.Length..]).Elements().Select(static e => e.Name.LocalName).ToArray();
    }

    // A package whose presentation part has the given XML, and either the relationships given or those of the reader fixture: rId1, rId2 and rId12 to slide
    // masters 1, 2 and 3; rId3 and rId9 to notes masters 1 and 2; rId4 to a handout master; rId5 to rId8 to slides 1 to 4; rId10 to slide 1 again; rId11 to a
    // smart tags part, rId13 to a font and rId14 to a tags part.
    private static OpcBuilder Package(string presentationXml, IEnumerable<Relationship>? relationships = null)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var presentation = new BuilderPart(PresentationPart, Pml + "presentation.main+xml", presentationXml);
        if (relationships is null)
        {
            presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
            presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster2.xml", id: "rId2");
            presentation.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster1.xml", id: "rId3");
            presentation.AddRelationship(Odr + "handoutMaster", "handoutMasters/handoutMaster1.xml", id: "rId4");
            presentation.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId5");
            presentation.AddRelationship(Odr + "slide", "slides/slide2.xml", id: "rId6");
            presentation.AddRelationship(Odr + "slide", "slides/slide3.xml", id: "rId7");
            presentation.AddRelationship(Odr + "slide", "slides/slide4.xml", id: "rId8");
            presentation.AddRelationship(Odr + "notesMaster", "notesMasters/notesMaster2.xml", id: "rId9");
            presentation.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId10");
            presentation.AddRelationship(Odr + "smartTags", "smartTags.xml", id: "rId11");
            presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster3.xml", id: "rId12");
            presentation.AddRelationship(Odr + "font", "fonts/font1.fntdata", id: "rId13");
            presentation.AddRelationship(Odr + "tags", "tags/tag1.xml", id: "rId14");
        }
        else
        {
            foreach (Relationship relationship in relationships)
            {
                presentation.AddRelationship(relationship.Type, relationship.Target, id: relationship.Id);
            }
        }

        builder.AddPart(presentation);
        builder.AddPart(new BuilderPart("/ppt/slideMasters/slideMaster1.xml", Pml + "slideMaster+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/slideMasters/slideMaster2.xml", Pml + "slideMaster+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/slideMasters/slideMaster3.xml", Pml + "slideMaster+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/notesMasters/notesMaster1.xml", Pml + "notesMaster+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/notesMasters/notesMaster2.xml", Pml + "notesMaster+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/handoutMasters/handoutMaster1.xml", Pml + "handoutMaster+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", Pml + "slide+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/slides/slide2.xml", Pml + "slide+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/slides/slide3.xml", Pml + "slide+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/slides/slide4.xml", Pml + "slide+xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/smartTags.xml", "application/xml", "<x/>"));
        builder.AddPart(new BuilderPart("/ppt/fonts/font1.fntdata", "application/x-fontdata", [1, 2, 3]));
        builder.AddPart(new BuilderPart("/ppt/tags/tag1.xml", Pml + "tags+xml", "<x/>"));
        return builder;
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    private static string Describe(PreservedPayload payload)
    {
        string name = string.IsNullOrEmpty(payload.Prefix) ? payload.LocalName : payload.Prefix + ":" + payload.LocalName;
        return payload.Kind + " " + name + " " + payload.Anchor;
    }

    private static string[] Describe(IEnumerable<PreservedPayload> payloads)
    {
        return payloads.Select(Describe).ToArray();
    }

    // A read of a package: the presentation, the result of the reader, and what keeps the package open.
    private sealed class Outcome : IDisposable
    {
        private readonly MemoryStream _source;
        private readonly OpcPackage _package;
        private readonly OperationScope _scope;

        private Outcome(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _package = OpcPackage.Open(_source, PackageReadOptions.Default, _scope);
            Node = PartGraph.Build(_package, _scope).GetNode(PartName.Parse(PresentationPart))!;
            Presentation = new Presentation();
            var context = new PptxReadContext(_scope);
            using PptxPartReader reader = context.OpenPart(Node.Part);
            Result = new PresentationPartReader(context, Presentation, Node).Read(reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PartGraphNode Node { get; }

        public Presentation Presentation { get; }

        public PresentationPartReadResult Result { get; }

        public static Outcome Read(OpcBuilder builder)
        {
            return new Outcome(builder);
        }

        public void Dispose()
        {
            _package.Dispose();
            _scope.Dispose();
            _source.Dispose();
        }
    }

    // Reads the fixture, writes it with the relationships of its source, and reads the output again with the planned relationships.
    private sealed class RoundTrip : IDisposable
    {
        private RoundTrip(Outcome first, PresentationPartRelationships plan, string xml, Outcome again)
        {
            First = first;
            Plan = plan;
            Xml = xml;
            Again = again;
        }

        public Outcome First { get; }

        public PresentationPartRelationships Plan { get; }

        public string Xml { get; }

        public Outcome Again { get; }

        public static RoundTrip Run(string body, string attributes = "", string namespaces = "")
        {
            var first = Outcome.Read(Package(Root(attributes, namespaces) + body + "</p:presentation>"));
            PresentationPartRelationships plan = PresentationPartWriterTests.Plan(first, [.. first.Node.Part.Relationships]);
            string xml = Write(first.Presentation, plan, OoxmlConformance.Transitional, first.Result.ExtensionLists);
            var again = Outcome.Read(Package(xml[Declaration.Length..], plan.Relationships));
            return new RoundTrip(first, plan, xml, again);
        }

        public void Dispose()
        {
            First.Dispose();
            Again.Dispose();
        }
    }
}
