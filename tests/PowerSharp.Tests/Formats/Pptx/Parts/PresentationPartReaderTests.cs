// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Parts;

/// <summary>
/// Tests of <see cref="PresentationPartReader"/> (T21.04.01): the attributes, ID lists, sizes, custom shows, photo album, kinsoku and customer data of
/// <c>p:presentation</c> are read into the chapter 07 model; the children of the hand-off table without a handler, <c>p:smartTags</c> and unknown content
/// are preserved at the slots of SR-PPTX-020; ID repairs report PS0701, PS0702 and PS2109. Every deck is one hand-written package with fixed
/// relationships (see <see cref="Package"/>); the expected pages, IDs, anchors and codes are worked out by hand from the XML of each test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-130")]
[Requirement("FR-PPTX-131")]
[Requirement("SR-PPTX-024")]
[Requirement("SR-DOM-001")]
[Requirement("SR-DOM-002")]
[Requirement("SR-DOM-003")]
[Requirement("SR-DOM-004")]
[Requirement("SR-DOM-005")]
[Requirement("SR-DOM-006")]
[Requirement("SR-DOM-007")]
[Requirement("SR-DOM-008")]
[Requirement("SR-DOM-009")]
[Requirement("SR-DOM-010")]
[Requirement("SR-DOM-011")]
public sealed class PresentationPartReaderTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string X = "urn:test:x";
    private const string PresentationPart = "/ppt/presentation.xml";

    // ---- attributes -----------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_RootAttributes_MapToTheSettingsAndTheFirstSlideNumber()
    {
        using Outcome outcome = Read(
            string.Empty,
            "serverZoom=\"100000\" firstSlideNum=\"5\" showSpecialPlsOnTitleSld=\"0\" rtl=\"1\" removePersonalInfoOnSave=\"true\" compatMode=\"1\" "
            + "strictFirstAndLastChars=\"false\" embedTrueTypeFonts=\"1\" saveSubsetFonts=\"1\" autoCompressPictures=\"0\" bookmarkIdSeed=\"7\" conformance=\"transitional\"");

        PresentationSettings settings = outcome.Presentation.Settings;
        Assert.AreEqual(100.0, settings.ServerZoom!.Value.Percent);
        Assert.AreEqual(5, outcome.Presentation.FirstSlideNumber);
        Assert.IsFalse(settings.ShowSpecialPlaceholdersOnTitleSlide);
        Assert.IsTrue(settings.RightToLeft);
        Assert.IsTrue(settings.RemovePersonalInfoOnSave);
        Assert.IsTrue(settings.CompatibilityMode);
        Assert.IsFalse(settings.StrictFirstAndLastChars);
        Assert.IsTrue(settings.EmbedTrueTypeFonts);
        Assert.IsTrue(settings.SaveSubsetFonts);
        Assert.IsFalse(settings.AutoCompressPictures);
        Assert.AreEqual(7u, settings.BookmarkIdSeed);

        // conformance is known (the loader detects it, the writer writes it): nothing is preserved.
        Assert.IsFalse(settings.HasPreserved);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_EmptyPresentation_KeepsEveryDefault()
    {
        using Outcome outcome = Read(string.Empty);

        PresentationSettings settings = outcome.Presentation.Settings;
        Assert.IsNull(settings.ServerZoom);
        Assert.IsNull(settings.ShowSpecialPlaceholdersOnTitleSlide);
        Assert.IsNull(settings.RightToLeft);
        Assert.IsNull(settings.BookmarkIdSeed);
        Assert.AreEqual(1, outcome.Presentation.FirstSlideNumber);
        Assert.AreEqual(new SlideSize(new Length(12_192_000), new Length(6_858_000), SlideSizePreset.Widescreen), outcome.Presentation.SlideSize);
        Assert.AreEqual(0, outcome.Presentation.Slides.Count);
        Assert.AreEqual(0, outcome.Presentation.Masters.Count);
        Assert.IsNull(outcome.Presentation.NotesMaster);
        Assert.IsNull(outcome.Presentation.HandoutMaster);
        Assert.IsNull(outcome.Presentation.PhotoAlbum);
        Assert.IsNull(outcome.Presentation.Kinsoku);
        Assert.AreEqual(0, outcome.Presentation.CustomShows.Count);
        Assert.AreEqual(0, outcome.Result.ExtensionLists.Count);
        Assert.AreEqual(0, outcome.Presentation.PreservedContent.Items.Count);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_UnknownRootAttributes_ArePreservedOnTheSettings()
    {
        using Outcome outcome = Read(string.Empty, "rtl=\"1\" futureFlag=\"2\" x:extra=\"3\"", "xmlns:x=\"" + X + "\"");

        string[] payloads = Describe(outcome.Presentation.Settings.Preserved);
        AssertSequence(payloads, "Attribute futureFlag Attributes", "Attribute x:extra Attributes");
        Assert.IsTrue(outcome.Presentation.PreservedContent.Items.All(item => ReferenceEquals(item.Owner, outcome.Presentation.Settings)));
        Assert.AreEqual(2, outcome.Presentation.PreservedContent.Items.Count);
    }

    [TestMethod]
    public void Read_InvalidAttributeValue_IsReportedAndLeftUndeclared()
    {
        using Outcome outcome = Read(string.Empty, "rtl=\"maybe\" bookmarkIdSeed=\"x\"");

        Assert.IsNull(outcome.Presentation.Settings.RightToLeft);
        Assert.IsNull(outcome.Presentation.Settings.BookmarkIdSeed);
        Assert.AreEqual(1, outcome.Sink.With("PS0414").Count);
        Assert.AreEqual(1, outcome.Sink.With("PS0410").Count);
    }

    // ---- ID lists -----------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_IdLists_MakeThePagesInListOrder()
    {
        using Outcome outcome = Read(
            "<p:sldMasterIdLst><p:sldMasterId id=\"2147483649\" r:id=\"rId2\"/><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
            + "<p:notesMasterIdLst><p:notesMasterId r:id=\"rId3\"/></p:notesMasterIdLst>"
            + "<p:handoutMasterIdLst><p:handoutMasterId r:id=\"rId4\"/></p:handoutMasterIdLst>"
            + "<p:sldIdLst><p:sldId id=\"300\" r:id=\"rId7\"/><p:sldId id=\"256\" r:id=\"rId5\"/><p:sldId id=\"257\" r:id=\"rId6\"/></p:sldIdLst>");

        Presentation presentation = outcome.Presentation;
        PresentationPartReadResult result = outcome.Result;
        AssertSequence(result.Slides.Select(static s => s.Part.Name.Value).ToArray(), "/ppt/slides/slide3.xml", "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml");
        AssertSequence(result.Slides.Select(static s => s.RelationshipId).ToArray(), "rId7", "rId5", "rId6");
        AssertSequence<uint>(presentation.Slides.Select(static s => s.Id).ToArray(), 300, 256, 257);
        CollectionAssert.AreEqual(result.Slides.Select(static s => s.Page).ToArray(), presentation.Slides.ToArray());

        AssertSequence(result.Masters.Select(static m => m.Part.Name.Value).ToArray(), "/ppt/slideMasters/slideMaster2.xml", "/ppt/slideMasters/slideMaster1.xml");
        AssertSequence<uint>(presentation.Masters.Select(static m => m.Id).ToArray(), 2147483649, 2147483648);
        Assert.AreSame(presentation.FindById(300), result.Slides[0].Page);
        Assert.AreSame(presentation.FindById(2147483648), result.Masters[1].Page);

        Assert.IsNotNull(result.NotesMaster);
        Assert.AreSame(presentation.NotesMaster, result.NotesMaster.Value.Page);
        Assert.AreEqual("/ppt/notesMasters/notesMaster1.xml", result.NotesMaster.Value.Part.Name.Value);
        Assert.IsNotNull(result.HandoutMaster);
        Assert.AreSame(presentation.HandoutMaster, result.HandoutMaster.Value.Page);
        Assert.AreEqual("rId4", result.HandoutMaster.Value.RelationshipId);
        Assert.AreEqual(0, result.ExtraMasterParts.Count);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_SlideIdsRepeatedOrOutOfRange_GetNewIdsWithPS0701()
    {
        // 300 is kept for the first slide; the repeat, the 10 below the range and the missing id get 301, 302, 303 (one greater than the largest used).
        using Outcome outcome = Read(
            "<p:sldIdLst><p:sldId id=\"300\" r:id=\"rId5\"/><p:sldId id=\"300\" r:id=\"rId6\"/><p:sldId id=\"10\" r:id=\"rId7\"/><p:sldId r:id=\"rId8\"/></p:sldIdLst>");

        AssertSequence<uint>(outcome.Presentation.Slides.Select(static s => s.Id).ToArray(), 300, 301, 302, 303);
        Assert.AreEqual(1, outcome.Sink.With("PS0701").Count);
        outcome.Sink.AssertNone("PS0702");
    }

    [TestMethod]
    public void Read_MasterIdsRepeated_GetNewIdsWithPS0702_AndAMasterWithoutIdGetsOneSilently()
    {
        using Outcome outcome = Read(
            "<p:sldMasterIdLst><p:sldMasterId id=\"2147483650\" r:id=\"rId1\"/><p:sldMasterId id=\"2147483650\" r:id=\"rId2\"/>"
            + "<p:sldMasterId r:id=\"rId12\"/></p:sldMasterIdLst>");

        AssertSequence<uint>(outcome.Presentation.Masters.Select(static m => m.Id).ToArray(), 2147483650, 2147483651, 2147483652);
        Assert.AreEqual(1, outcome.Sink.With("PS0702").Count);
    }

    [TestMethod]
    public void Read_MasterIdBelowTheRange_IsRepairedWithPS0702()
    {
        using Outcome outcome = Read("<p:sldMasterIdLst><p:sldMasterId id=\"5\" r:id=\"rId1\"/></p:sldMasterIdLst>");

        Assert.AreEqual(2147483648u, outcome.Presentation.Masters[0].Id);
        Assert.AreEqual(1, outcome.Sink.With("PS0702").Count);
    }

    [TestMethod]
    public void Read_MasterWithoutId_GetsANewIdWithoutDiagnostic()
    {
        using Outcome outcome = Read("<p:sldMasterIdLst><p:sldMasterId r:id=\"rId1\"/></p:sldMasterIdLst>");

        Assert.AreEqual(2147483648u, outcome.Presentation.Masters[0].Id);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Read_EntryRepeatingATarget_IsDroppedWithPS2109(bool withReport)
    {
        // rId10 is a second relationship to slide1, which rId5 named first; the third entry repeats rId5 itself.
        using Outcome outcome = Read(
            "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/><p:sldId id=\"257\" r:id=\"rId10\"/><p:sldId id=\"258\" r:id=\"rId5\"/><p:sldId id=\"259\" r:id=\"rId6\"/></p:sldIdLst>",
            withReport: withReport);

        AssertSequence<uint>(outcome.Presentation.Slides.Select(static s => s.Id).ToArray(), 256, 259);
        AssertSequence(outcome.Result.Slides.Select(static s => s.Part.Name.Value).ToArray(), "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml");
        Assert.AreEqual(1, outcome.Sink.With("PS2109").Count);
        outcome.Sink.AssertNone("PS0701");
        if (withReport)
        {
            Assert.AreEqual(1, outcome.Report!.Repairs.Count);
        }
    }

    [TestMethod]
    public void Read_EntryWithMissingRelationshipOrOfAnotherKind_IsDroppedWithPS2104()
    {
        // rId99 is no relationship of the part; rId1 leads to a slide master, not a slide; the third entry has no r:id at all.
        using Outcome outcome = Read("<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId99\"/><p:sldId id=\"257\" r:id=\"rId1\"/><p:sldId id=\"258\"/><p:sldId id=\"259\" r:id=\"rId6\"/></p:sldIdLst>");

        AssertSequence<uint>(outcome.Presentation.Slides.Select(static s => s.Id).ToArray(), 259);
        Assert.AreEqual(1, outcome.Sink.With("PS2104").Count);
        Assert.AreEqual(1, outcome.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_SecondNotesMaster_IsLeftOutWithPS0723()
    {
        using Outcome outcome = Read("<p:notesMasterIdLst><p:notesMasterId r:id=\"rId3\"/><p:notesMasterId r:id=\"rId9\"/></p:notesMasterIdLst>");

        Assert.IsNotNull(outcome.Presentation.NotesMaster);
        Assert.AreEqual("/ppt/notesMasters/notesMaster1.xml", outcome.Result.NotesMaster!.Value.Part.Name.Value);
        AssertSequence(outcome.Result.ExtraMasterParts.Select(static p => p.Name.Value).ToArray(), "/ppt/notesMasters/notesMaster2.xml");
        Assert.AreEqual(1, outcome.Sink.With("PS0723").Count);
    }

    [TestMethod]
    public void Read_MoreSlidesThanTheLimit_Fails()
    {
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(
            "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/><p:sldId id=\"257\" r:id=\"rId6\"/></p:sldIdLst>",
            limits: ResourceLimits.Server with { MaxSlides = 1 }).Dispose());
    }

    // ---- sizes --------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("cx=\"9144000\" cy=\"6858000\" type=\"screen4x3\"", 9_144_000L, 6_858_000L, SlideSizePreset.Screen4x3, null)]
    [DataRow("cx=\"12192000\" cy=\"6858000\"", 12_192_000L, 6_858_000L, SlideSizePreset.Widescreen, null)]
    [DataRow("cx=\"9144000\" cy=\"5143500\"", 9_144_000L, 5_143_500L, SlideSizePreset.Custom, null)]
    [DataRow("cx=\"12192000\" cy=\"6858000\" type=\"custom\"", 12_192_000L, 6_858_000L, SlideSizePreset.Custom, null)]
    [DataRow("cx=\"9906000\" cy=\"6858000\" type=\"B5JIS\"", 9_906_000L, 6_858_000L, SlideSizePreset.B5Jis, null)]
    [DataRow("cx=\"10287000\" cy=\"6858000\" type=\"35mm\"", 10_287_000L, 6_858_000L, SlideSizePreset.Slide35mm, null)]
    [DataRow("cx=\"100\" cy=\"60000000\" type=\"A4\"", 914_400L, 51_206_400L, SlideSizePreset.A4, "PS0712")]
    [DataRow("cx=\"9144000\" cy=\"6858000\" type=\"Screen4x3\"", 9_144_000L, 6_858_000L, SlideSizePreset.Custom, "PS0410")]
    public void Read_SlideSize_MapsTheSidesAndThePreset(string attributes, long width, long height, SlideSizePreset preset, string? code)
    {
        using Outcome outcome = Read("<p:sldSz " + attributes + "/>");

        Assert.AreEqual(new SlideSize(new Length(width), new Length(height), preset), outcome.Presentation.SlideSize);
        if (code is null)
        {
            outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
        }
        else
        {
            Assert.AreEqual(1, outcome.Sink.With(code).Count);
        }
    }

    [TestMethod]
    public void Read_SlideSizeWithoutSides_KeepsTheDefaultWithPS0410()
    {
        using Outcome outcome = Read("<p:sldSz type=\"A4\"/>");

        Assert.AreEqual(new SlideSize(new Length(12_192_000), new Length(6_858_000), SlideSizePreset.Widescreen), outcome.Presentation.SlideSize);
        Assert.AreEqual(1, outcome.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_NotesSize_IsKeptAsRead()
    {
        using Outcome outcome = Read("<p:notesSz cx=\"6858000\" cy=\"9144001\"/>");

        Assert.AreEqual(6_858_000L, outcome.Presentation.NotesSize.Width.Emu);
        Assert.AreEqual(9_144_001L, outcome.Presentation.NotesSize.Height.Emu);
    }

    // ---- custom shows -------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_CustomShows_ResolveTheirSlidesThroughTheRelationships()
    {
        using Outcome outcome = Read(
            "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/><p:sldId id=\"257\" r:id=\"rId6\"/></p:sldIdLst>"
            + "<p:custShowLst><p:custShow name=\"Short\" id=\"4\"><p:sldLst><p:sld r:id=\"rId6\"/><p:sld r:id=\"rId5\"/><p:sld r:id=\"rId6\"/></p:sldLst></p:custShow>"
            + "<p:custShow name=\"Empty\" id=\"9\"><p:sldLst/></p:custShow></p:custShowLst>");

        CustomShowCollection shows = outcome.Presentation.CustomShows;
        Assert.AreEqual(2, shows.Count);
        Assert.AreEqual("Short", shows[0].Name);
        Assert.AreEqual(4u, shows[0].Id);
        Slide first = outcome.Presentation.Slides[0];
        Slide second = outcome.Presentation.Slides[1];
        AssertSequence(shows[0].Slides.ToArray(), second, first, second);
        Assert.AreEqual("Empty", shows[1].Name);
        Assert.AreEqual(9u, shows[1].Id);
        Assert.AreEqual(0, shows[1].Slides.Count);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_CustomShowListedBeforeTheSlides_StillResolves()
    {
        using Outcome outcome = Read(
            "<p:custShowLst><p:custShow name=\"S\" id=\"1\"><p:sldLst><p:sld r:id=\"rId6\"/></p:sldLst></p:custShow></p:custShowLst>"
            + "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/><p:sldId id=\"257\" r:id=\"rId6\"/></p:sldIdLst>");

        AssertSequence(outcome.Presentation.CustomShows[0].Slides.ToArray(), outcome.Presentation.Slides[1]);
    }

    [TestMethod]
    public void Read_CustomShowReferencesToMissingSlides_AreDroppedWithPS0706()
    {
        // rId7 leads to slide3, which p:sldIdLst does not list; rId99 is no relationship of the part.
        using Outcome outcome = Read(
            "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/></p:sldIdLst>"
            + "<p:custShowLst><p:custShow name=\"S\" id=\"1\"><p:sldLst><p:sld r:id=\"rId7\"/><p:sld r:id=\"rId5\"/><p:sld r:id=\"rId99\"/></p:sldLst></p:custShow></p:custShowLst>");

        AssertSequence(outcome.Presentation.CustomShows[0].Slides.ToArray(), outcome.Presentation.Slides[0]);
        Assert.AreEqual(1, outcome.Sink.With("PS0706").Count);
    }

    [TestMethod]
    public void Read_CustomShowNamesAndIdsInConflict_AreRepairedWithPS0706()
    {
        // The second show repeats the name (ignoring case) and the ID of the first: it becomes "s (2)" with the next ID, 2. The third has no name
        // and gets the first free generated name; its ID 5 is kept.
        using Outcome outcome = Read(
            "<p:custShowLst><p:custShow name=\"S\" id=\"1\"><p:sldLst/></p:custShow><p:custShow name=\"s\" id=\"1\"><p:sldLst/></p:custShow>"
            + "<p:custShow id=\"5\"><p:sldLst/></p:custShow></p:custShowLst>");

        CustomShowCollection shows = outcome.Presentation.CustomShows;
        AssertSequence(shows.Select(static s => s.Name).ToArray(), "S", "s (2)", "Custom Show 1");
        AssertSequence<uint>(shows.Select(static s => s.Id).ToArray(), 1, 2, 5);
        Assert.AreEqual(1, outcome.Sink.With("PS0706").Count);
    }

    [TestMethod]
    public void Read_CustomShowUnknownContent_IsPreservedOnTheShow()
    {
        using Outcome outcome = Read(
            "<p:custShowLst><p:custShow name=\"S\" id=\"1\" x:mark=\"1\"><p:sldLst/><x:note/>"
            + "<p:extLst><p:ext uri=\"{00000000-0000-0000-0000-000000000001}\"><x:data/></p:ext></p:extLst></p:custShow></p:custShowLst>",
            namespaces: "xmlns:x=\"" + X + "\"");

        CustomShow show = outcome.Presentation.CustomShows[0];
        AssertSequence(Describe(show.Preserved), "Attribute x:mark Attributes", "Element x:note BeforeChild(1)", "Extension p:ext ExtensionList");
        Assert.IsTrue(outcome.Result.ExtensionLists.ContainsKey(show));
        Assert.IsTrue(outcome.Presentation.PreservedContent.Items.Any(item => ReferenceEquals(item.Owner, show)));
    }

    // ---- photo album and kinsoku --------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_PhotoAlbum_MapsItsAttributes()
    {
        using Outcome outcome = Read("<p:photoAlbum bw=\"1\" showCaptions=\"1\" layout=\"2pic\" frame=\"frameStyle3\"/>");

        PhotoAlbumSettings album = outcome.Presentation.PhotoAlbum!;
        Assert.IsTrue(album.BlackAndWhite);
        Assert.IsTrue(album.ShowCaptions);
        Assert.AreEqual(PhotoAlbumLayout.TwoPictures, album.Layout);
        Assert.AreEqual(PhotoAlbumFrameShape.FrameStyle3, album.FrameShape);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_PhotoAlbumWithoutAttributes_HasTheSchemaDefaults()
    {
        using Outcome outcome = Read("<p:photoAlbum/>");

        PhotoAlbumSettings album = outcome.Presentation.PhotoAlbum!;
        Assert.IsNull(album.Layout);
        Assert.IsFalse(album.EffectiveBlackAndWhite);
        Assert.IsFalse(album.EffectiveShowCaptions);
        Assert.AreEqual(PhotoAlbumLayout.FitToSlide, album.EffectiveLayout);
        Assert.AreEqual(PhotoAlbumFrameShape.FrameStyle1, album.EffectiveFrameShape);
    }

    [TestMethod]
    public void Read_PhotoAlbumBadTokens_AreReportedAndLeftUndeclared()
    {
        using Outcome outcome = Read("<p:photoAlbum layout=\"5pic\" frame=\"round\"/>");

        Assert.IsNull(outcome.Presentation.PhotoAlbum!.Layout);
        Assert.IsNull(outcome.Presentation.PhotoAlbum.FrameShape);
        Assert.AreEqual(2, outcome.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_Kinsoku_MapsItsAttributes()
    {
        using Outcome outcome = Read("<p:kinsoku lang=\"ja-JP\" invalStChars=\"!)\" invalEndChars=\"(\"/>");

        KinsokuSettings kinsoku = outcome.Presentation.Kinsoku!;
        Assert.AreEqual("ja-JP", kinsoku.Language);
        Assert.AreEqual("!)", kinsoku.InvalidLineStartChars);
        Assert.AreEqual("(", kinsoku.InvalidLineEndChars);
        outcome.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_KinsokuWithoutItsLists_ReadsThemAsEmptyWithPS0410()
    {
        using Outcome outcome = Read("<p:kinsoku/>");

        KinsokuSettings kinsoku = outcome.Presentation.Kinsoku!;
        Assert.IsNull(kinsoku.Language);
        Assert.AreEqual(string.Empty, kinsoku.InvalidLineStartChars);
        Assert.AreEqual(string.Empty, kinsoku.InvalidLineEndChars);
        Assert.AreEqual(2, outcome.Sink.With("PS0410").Count);
    }

    // ---- hand-offs and preservation -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_UnregisteredHandOffsAndSmartTags_ArePreservedAtTheirSlots_AndTheVerifierGoesToTheSecuritySettings()
    {
        // The slots of SR-PPTX-020: p:smartTags 6, p:embeddedFontLst 7, p:modifyVerifier 13; p:defaultTextStyle 12 is mapped (T11.04.02).
        using Outcome outcome = Read(
            "<p:sldSz cx=\"9144000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/><p:smartTags r:id=\"rId11\"/>"
            + "<p:embeddedFontLst><p:embeddedFont><p:font typeface=\"F\"/><p:regular r:id=\"rId13\"/></p:embeddedFont></p:embeddedFontLst>"
            + "<p:defaultTextStyle><a:lvl1pPr/></p:defaultTextStyle>"
            + "<p:modifyVerifier cryptProviderType=\"rsaAES\" spinCount=\"100000\"/>");

        PresentationSettings settings = outcome.Presentation.Settings;
        AssertSequence(Describe(settings.Preserved), "Element p:smartTags BeforeChild(6)", "Element p:embeddedFontLst BeforeChild(7)");
        Assert.IsNotNull(outcome.Presentation.DefaultTextStyle.GetLevel(0));

        // p:modifyVerifier has a handler of chapter 32 (T32.04.03): it is in the security settings, not preserved.
        Assert.IsTrue(outcome.Presentation.Security.WriteProtection!.IsLegacyForm);
        Assert.AreEqual(100000, outcome.Presentation.Security.WriteProtection.SpinCount);

        // p:smartTags keeps its relationship (FR-PPTX-131).
        PreservedPayload smartTags = settings.Preserved[0];
        Assert.AreEqual(1, smartTags.RelationshipReferences.Count);
        Assert.AreEqual("rId11", smartTags.GetRelationshipId(smartTags.RelationshipReferences[0]));
        Assert.AreEqual(2, outcome.Presentation.PreservedContent.Items.Count);
    }

    [TestMethod]
    public void Read_RegisteredHandOff_GoesToItsHandlerWithThePresentation()
    {
        var owners = new List<object>();
        var table = new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow([PartKind.Presentation], null, "defaultTextStyle", 11, (context, reader, owner) => owners.Add(owner)),
            new PptxElementHandlerRow([PartKind.Presentation], null, "modifyVerifier", 32),
        ]);

        // The unknown element after p:defaultTextStyle sits after slot 12 (BeforeChild(13)), in front of p:modifyVerifier's payload.
        using Outcome outcome = Read(
            "<p:defaultTextStyle><a:lvl1pPr/></p:defaultTextStyle><x:after/><p:modifyVerifier spinCount=\"1\"/>",
            namespaces: "xmlns:x=\"" + X + "\"",
            table: table);

        Assert.AreEqual(1, owners.Count);
        Assert.AreSame(outcome.Presentation, owners[0]);
        AssertSequence(Describe(outcome.Presentation.Settings.Preserved), "Element x:after BeforeChild(13)", "Element p:modifyVerifier BeforeChild(13)");
    }

    [TestMethod]
    public void Read_UnknownElements_SitAfterTheLastElementOfTheSchemaInFrontOfThem()
    {
        using Outcome outcome = Read(
            "<x:first/><p:sldIdLst/><p:sldSz cx=\"9144000\" cy=\"6858000\"/><x:second/><p:notesSz cx=\"6858000\" cy=\"9144000\"/><p:unknownChild/>"
            + "<p:extLst/><x:last/>",
            namespaces: "xmlns:x=\"" + X + "\"");

        AssertSequence(Describe(outcome.Presentation.Settings.Preserved), "Element x:first BeforeChild(0)", "Element x:second BeforeChild(5)", "Element p:unknownChild BeforeChild(6)", "Element x:last BeforeChild(15)");
    }

    [TestMethod]
    public void Read_ExtensionList_PreservesUnknownExtensionsOnTheSettings()
    {
        using Outcome outcome = Read(
            "<p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:future/></p:ext></p:extLst>",
            namespaces: "xmlns:x=\"" + X + "\"");

        PresentationSettings settings = outcome.Presentation.Settings;
        AssertSequence(Describe(settings.Preserved), "Extension p:ext ExtensionList");
        Assert.AreEqual("{11111111-2222-3333-4444-555555555555}", settings.Preserved[0].ExtensionUri);
        Assert.AreEqual(1, outcome.Result.ExtensionLists[settings].Entries.Length);
    }

    [TestMethod]
    public void Read_CustomerDataWithoutItsMapper_IsPreservedAtSlot10()
    {
        using Outcome outcome = Read("<p:custDataLst><p:tags r:id=\"rId14\"/></p:custDataLst><p:kinsoku invalStChars=\"\" invalEndChars=\"\"/>");

        PreservedPayload payload = outcome.Presentation.Settings.Preserved.Single();
        Assert.AreEqual("Element p:custDataLst BeforeChild(10)", Describe(payload));
        Assert.AreEqual("rId14", payload.GetRelationshipId(payload.RelationshipReferences[0]));
    }

    [TestMethod]
    public void Read_CustomerDataWithItsMapper_GoesToTheMapper()
    {
        var seen = new List<string>();
        using Outcome outcome = Read(
            "<p:custDataLst><p:tags r:id=\"rId14\"/></p:custDataLst>",
            customerData: (context, reader, owner) =>
            {
                Assert.AreEqual("custDataLst", reader.LocalName);
                seen.Add(((Presentation)owner).GetType().Name);
            });

        AssertSequence(seen, "Presentation");
        Assert.IsFalse(outcome.Presentation.Settings.HasPreserved);
    }

    [TestMethod]
    public void Read_ReaderOnAnotherRoot_Throws()
    {
        var presentation = new Presentation();
        using var run = new Run(Package("<p:sld xmlns:p=\"" + P + "\"/>"), ResourceLimits.Server);
        var context = new PptxReadContext(run.Scope);
        using PptxPartReader reader = context.OpenPart(run.Node.Part);
        var partReader = new PresentationPartReader(context, presentation, run.Node);

        Assert.ThrowsExactly<ArgumentException>(() => partReader.Read(reader));
    }

    [TestMethod]
    public void Read_Twice_Throws()
    {
        var presentation = new Presentation();
        using var run = new Run(Package(Root(string.Empty, string.Empty) + "</p:presentation>"), ResourceLimits.Server);
        var context = new PptxReadContext(run.Scope);
        var partReader = new PresentationPartReader(context, presentation, run.Node);
        using (PptxPartReader reader = context.OpenPart(run.Node.Part))
        {
            _ = partReader.Read(reader);
        }

        using PptxPartReader again = context.OpenPart(run.Node.Part);
        Assert.ThrowsExactly<InvalidOperationException>(() => partReader.Read(again));
    }

    [TestMethod]
    [DataRow("screen4x3", SlideSizePreset.Screen4x3)]
    [DataRow("letter", SlideSizePreset.Letter)]
    [DataRow("A4", SlideSizePreset.A4)]
    [DataRow("35mm", SlideSizePreset.Slide35mm)]
    [DataRow("overhead", SlideSizePreset.Overhead)]
    [DataRow("banner", SlideSizePreset.Banner)]
    [DataRow("custom", SlideSizePreset.Custom)]
    [DataRow("ledger", SlideSizePreset.Ledger)]
    [DataRow("A3", SlideSizePreset.A3)]
    [DataRow("B4ISO", SlideSizePreset.B4Iso)]
    [DataRow("B5ISO", SlideSizePreset.B5Iso)]
    [DataRow("B4JIS", SlideSizePreset.B4Jis)]
    [DataRow("B5JIS", SlideSizePreset.B5Jis)]
    [DataRow("hagakiCard", SlideSizePreset.HagakiCard)]
    [DataRow("screen16x9", SlideSizePreset.Screen16x9)]
    [DataRow("screen16x10", SlideSizePreset.Screen16x10)]
    public void TryParseSlideSizeType_EveryTokenOfSection64_MapsToItsPreset(string token, SlideSizePreset expected)
    {
        Assert.IsTrue(PresentationPartReader.TryParseSlideSizeType(token, out SlideSizePreset preset));
        Assert.AreEqual(expected, preset);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------

    private static string Root(string attributes, string namespaces)
    {
        return "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" " + namespaces + " " + attributes + ">";
    }

    private static Outcome Read(
        string body,
        string attributes = "",
        string namespaces = "",
        PptxElementHandlerTable? table = null,
        PptxElementReadHandler? customerData = null,
        bool withReport = false,
        ResourceLimits? limits = null)
    {
        var run = new Run(Package(Root(attributes, namespaces) + body + "</p:presentation>"), limits ?? ResourceLimits.Server);
        try
        {
            var presentation = new Presentation();
            var context = new PptxReadContext(run.Scope);
            LoadReportBuilder? report = withReport ? new LoadReportBuilder(new RepairLog(run.Scope.Diagnostics)) : null;
            using PptxPartReader reader = context.OpenPart(run.Node.Part);
            PresentationPartReadResult result = new PresentationPartReader(context, presentation, run.Node, report, table, null, customerData).Read(reader);
            return new Outcome(run, presentation, result, report);
        }
        catch
        {
            run.Dispose();
            throw;
        }
    }

    // A package whose presentation part has the given XML and these relationships: rId1, rId2 and rId12 to slide masters 1, 2 and 3; rId3 and rId9 to notes
    // masters 1 and 2; rId4 to a handout master; rId5 to rId8 to slides 1 to 4; rId10 to slide 1 again; rId11 to a smart tags part, rId13 to a font and rId14
    // to a tags part.
    private static OpcBuilder Package(string presentationXml)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var presentation = new BuilderPart(PresentationPart, Pml + "presentation.main+xml", presentationXml);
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

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(OpcBuilder builder, ResourceLimits limits)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(limits, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Node = Graph.GetNode(PartName.Parse(PresentationPart))!;
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public PartGraphNode Node { get; }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }

    private sealed class Outcome : IDisposable
    {
        private readonly Run _run;

        public Outcome(Run run, Presentation presentation, PresentationPartReadResult result, LoadReportBuilder? report)
        {
            _run = run;
            Presentation = presentation;
            Result = result;
            Report = report;
        }

        public Presentation Presentation { get; }

        public PresentationPartReadResult Result { get; }

        public LoadReportBuilder? Report { get; }

        public RecordingDiagnosticsSink Sink => _run.Sink;

        public void Dispose()
        {
            _run.Dispose();
        }
    }
}
