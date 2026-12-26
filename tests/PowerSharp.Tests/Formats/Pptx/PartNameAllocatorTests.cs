// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the part naming allocator (<see cref="PartNameAllocator"/>, T21.02.02): the Preserve and Normalize behaviours of spec 21 section 6.4
/// for every naming family. The expected names are typed from the name patterns of the part table in section 5.2, not built with the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-063")]
public sealed class PartNameAllocatorTests
{
    private static PartName N(string value)
    {
        return PartName.Parse(value);
    }

    private static void AssertNames(string[] expected, string[] actual)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static string[] Names(ImmutableArray<PartName> names)
    {
        return [.. names.Select(static name => name.Value)];
    }

    // ----- Preserve ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Allocate_InAnEmptyPackage_StartsAtOneInEveryNumberedFamily()
    {
        (PartKind Kind, string Expected)[] cases =
        [
            (PartKind.Slide, "/ppt/slides/slide1.xml"),
            (PartKind.SlideLayout, "/ppt/slideLayouts/slideLayout1.xml"),
            (PartKind.SlideMaster, "/ppt/slideMasters/slideMaster1.xml"),
            (PartKind.NotesSlide, "/ppt/notesSlides/notesSlide1.xml"),
            (PartKind.NotesMaster, "/ppt/notesMasters/notesMaster1.xml"),
            (PartKind.HandoutMaster, "/ppt/handoutMasters/handoutMaster1.xml"),
            (PartKind.Theme, "/ppt/theme/theme1.xml"),
            (PartKind.ThemeOverride, "/ppt/theme/themeOverride1.xml"),
            (PartKind.LegacyComments, "/ppt/comments/comment1.xml"),
            (PartKind.Tags, "/ppt/tags/tag1.xml"),
            (PartKind.CustomXmlItem, "/customXml/item1.xml"),
            (PartKind.CustomXmlProperties, "/customXml/itemProps1.xml"),
            (PartKind.Chart, "/ppt/charts/chart1.xml"),
            (PartKind.ChartEx, "/ppt/charts/chartEx1.xml"),
            (PartKind.ChartStyle, "/ppt/charts/style1.xml"),
            (PartKind.ChartColorStyle, "/ppt/charts/colors1.xml"),
            (PartKind.ChartUserShapes, "/ppt/drawings/drawing1.xml"),
            (PartKind.DiagramData, "/ppt/diagrams/data1.xml"),
            (PartKind.DiagramLayout, "/ppt/diagrams/layout1.xml"),
            (PartKind.DiagramQuickStyle, "/ppt/diagrams/quickStyle1.xml"),
            (PartKind.DiagramColors, "/ppt/diagrams/colors1.xml"),
            (PartKind.DiagramDrawing, "/ppt/diagrams/drawing1.xml"),
            (PartKind.EmbeddedFont, "/ppt/fonts/font1.fntdata"),
            (PartKind.Ink, "/ppt/ink/ink1.xml"),
            (PartKind.VmlDrawing, "/ppt/drawings/vmlDrawing1.vml"),
        ];

        foreach ((PartKind kind, string expected) in cases)
        {
            var allocator = new PartNameAllocator();

            Assert.AreEqual(expected, allocator.Allocate(kind).Value, kind.ToString());
        }
    }

    [TestMethod]
    public void Allocate_TakesTheSmallestFreeNumber_FillingGapsBeforeGrowing()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/slides/slide1.xml"));
        allocator.Reserve(N("/ppt/slides/slide3.xml"));
        allocator.Reserve(N("/ppt/slides/slide4.xml"));
        allocator.Reserve(N("/ppt/slides/slide7.xml"));

        string[] allocated = [allocator.Allocate(PartKind.Slide).Value, allocator.Allocate(PartKind.Slide).Value, allocator.Allocate(PartKind.Slide).Value, allocator.Allocate(PartKind.Slide).Value];

        AssertNames(
            ["/ppt/slides/slide2.xml", "/ppt/slides/slide5.xml", "/ppt/slides/slide6.xml", "/ppt/slides/slide8.xml"],
            allocated);
    }

    [TestMethod]
    public void Allocate_ReservedNamesComparedIgnoringCase_OccupyTheirNumber()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/PPT/Slides/SLIDE1.XML"));
        allocator.Reserve(N("/ppt/slides/Slide2.xml"));

        Assert.AreEqual("/ppt/slides/slide3.xml", allocator.Allocate(PartKind.Slide).Value);
    }

    [TestMethod]
    public void Reserve_ANameEqualIgnoringCase_IsRefusedAndContainsFindsBothSpellings()
    {
        var allocator = new PartNameAllocator();

        Assert.IsTrue(allocator.Reserve(N("/ppt/slides/slide1.xml")));
        Assert.IsFalse(allocator.Reserve(N("/ppt/slides/SLIDE1.xml")));
        Assert.IsTrue(allocator.Contains(N("/PPT/slides/slide1.XML")));
        Assert.IsFalse(allocator.Contains(N("/ppt/slides/slide2.xml")));
        Assert.IsFalse(allocator.Reserve(default));
    }

    [TestMethod]
    public void Allocate_AllocatedNamesAreTaken_SoARepeatedCallMovesOn()
    {
        var allocator = new PartNameAllocator();

        PartName first = allocator.Allocate(PartKind.Theme);
        PartName second = allocator.Allocate(PartKind.Theme);

        Assert.AreEqual("/ppt/theme/theme1.xml", first.Value);
        Assert.AreEqual("/ppt/theme/theme2.xml", second.Value);
        Assert.IsTrue(allocator.Contains(first));
        Assert.IsTrue(allocator.Contains(second));
    }

    [TestMethod]
    public void Allocate_FamiliesWithACommonStemStartAreIndependent()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/theme/theme1.xml"));
        allocator.Reserve(N("/ppt/theme/themeOverride1.xml"));
        allocator.Reserve(N("/ppt/theme/themeOverride2.xml"));
        allocator.Reserve(N("/ppt/charts/chart1.xml"));
        allocator.Reserve(N("/ppt/charts/chartEx1.xml"));
        allocator.Reserve(N("/ppt/charts/chartEx2.xml"));
        allocator.Reserve(N("/ppt/charts/chartEx3.xml"));
        allocator.Reserve(N("/ppt/drawings/drawing1.xml"));
        allocator.Reserve(N("/ppt/diagrams/drawing1.xml"));

        Assert.AreEqual("/ppt/theme/theme2.xml", allocator.Allocate(PartKind.Theme).Value);
        Assert.AreEqual("/ppt/theme/themeOverride3.xml", allocator.Allocate(PartKind.ThemeOverride).Value);
        Assert.AreEqual("/ppt/charts/chart2.xml", allocator.Allocate(PartKind.Chart).Value);
        Assert.AreEqual("/ppt/charts/chartEx4.xml", allocator.Allocate(PartKind.ChartEx).Value);
        Assert.AreEqual("/ppt/drawings/drawing2.xml", allocator.Allocate(PartKind.ChartUserShapes).Value);
        Assert.AreEqual("/ppt/diagrams/drawing2.xml", allocator.Allocate(PartKind.DiagramDrawing).Value);
        Assert.AreEqual("/ppt/drawings/vmlDrawing1.vml", allocator.Allocate(PartKind.VmlDrawing).Value);
    }

    [TestMethod]
    public void Allocate_ANameWithALeadingZeroOrAnotherSuffix_TakesNoNumber()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/slides/slide01.xml"));
        allocator.Reserve(N("/ppt/slides/slide0.xml"));
        allocator.Reserve(N("/ppt/slides/slide1.rels"));
        allocator.Reserve(N("/ppt/slides/slide1xml"));
        allocator.Reserve(N("/ppt/slides/slideX.xml"));
        allocator.Reserve(N("/ppt/slides/slide1234567890.xml"));

        Assert.AreEqual("/ppt/slides/slide1.xml", allocator.Allocate(PartKind.Slide).Value);
    }

    [TestMethod]
    public void Allocate_MediaNumbersAreSharedAcrossExtensions_AndByAudioVideoAndMediaFile()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/media/image1.png"));
        allocator.Reserve(N("/ppt/media/image3.JPEG"));
        allocator.Reserve(N("/ppt/media/media2.mp4"));

        Assert.AreEqual("/ppt/media/image2.jpeg", allocator.Allocate(PartKind.Image, "jpeg").Value);
        Assert.AreEqual("/ppt/media/image4.png", allocator.Allocate(PartKind.Image, "PNG").Value);
        Assert.AreEqual("/ppt/media/media1.mp3", allocator.Allocate(PartKind.Audio, "mp3").Value);
        Assert.AreEqual("/ppt/media/media3.mp4", allocator.Allocate(PartKind.Video, "mp4").Value);
        Assert.AreEqual("/ppt/media/media4.m4a", allocator.Allocate(PartKind.MediaFile, "m4a").Value);
    }

    [TestMethod]
    public void Allocate_AMediaPartWithoutAnExtension_GetsBin()
    {
        var allocator = new PartNameAllocator();

        Assert.AreEqual("/ppt/media/image1.bin", allocator.Allocate(PartKind.Image).Value);
        Assert.AreEqual("/ppt/media/image2.bin", allocator.Allocate(PartKind.Image, string.Empty).Value);
    }

    [TestMethod]
    [DataRow("p.ng")]
    [DataRow("pn/g")]
    [DataRow("pn%67")]
    [DataRow(".png")]
    [DataRow("png-1")]
    [DataRow("abcdefghijklmnopqrstuvwxyz0123456")]
    public void Allocate_AnInvalidExtension_IsRefused(string extension)
    {
        var allocator = new PartNameAllocator();

        Assert.ThrowsExactly<ArgumentException>(() => allocator.Allocate(PartKind.Image, extension));
    }

    [TestMethod]
    public void Allocate_AFixedName_IsGivenOnceThenRefused()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/viewProps.xml"));

        Assert.AreEqual("/ppt/presProps.xml", allocator.Allocate(PartKind.PresentationProperties).Value);
        Assert.ThrowsExactly<InvalidOperationException>(() => allocator.Allocate(PartKind.PresentationProperties));
        Assert.ThrowsExactly<InvalidOperationException>(() => allocator.Allocate(PartKind.ViewProperties));
        Assert.AreEqual("/ppt/commentAuthors.xml", allocator.Allocate(PartKind.CommentAuthors).Value);
    }

    /// <summary>In a damaged file a part that nothing knows can have the name.</summary>
    [TestMethod]
    [Requirement("NFR-NFR-153")]
    public void AllocateFixedOrNumbered_ATakenName_GivesTheNextNumber()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/viewProps.xml"));
        allocator.Reserve(N("/ppt/viewProps2.xml"));

        Assert.AreEqual("/ppt/viewProps3.xml", allocator.AllocateFixedOrNumbered(PartKind.ViewProperties).Value);
        Assert.AreEqual("/ppt/presProps.xml", allocator.AllocateFixedOrNumbered(PartKind.PresentationProperties).Value);
        Assert.ThrowsExactly<ArgumentException>(() => allocator.AllocateFixedOrNumbered(PartKind.Slide));
    }

    [TestMethod]
    public void Allocate_AKindWhoseNameIsNotGenerated_IsRefused()
    {
        PartKind[] kinds =
        [
            PartKind.Unknown,
            PartKind.PrinterSettings,
            PartKind.SlideUpdateInfo,
            PartKind.OleObject,
            PartKind.EmbeddedPackage,
            PartKind.ActiveXControl,
            PartKind.ActiveXBinary,
            PartKind.SignatureOrigin,
            PartKind.Signature,
            PartKind.ModernComments,
        ];

        foreach (PartKind kind in kinds)
        {
            var allocator = new PartNameAllocator();

            Assert.ThrowsExactly<ArgumentException>(() => allocator.Allocate(kind), kind.ToString());
        }
    }

    [TestMethod]
    public void Allocate_AValueThatIsNoKind_IsRefused()
    {
        var allocator = new PartNameAllocator();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => allocator.Allocate((PartKind)9999));
    }

    [TestMethod]
    public void AllocateModernComment_UsesTheZeroBasedIndexOfTheFamily()
    {
        var allocator = new PartNameAllocator();

        Assert.AreEqual("/ppt/comments/modernComment_256_00000000.xml", allocator.AllocateModernComment(256).Value);
        Assert.AreEqual("/ppt/comments/modernComment_300_00000001.xml", allocator.AllocateModernComment(300).Value);
        Assert.AreEqual("/ppt/comments/modernComment_2147483647_00000002.xml", allocator.AllocateModernComment(2147483647).Value);
    }

    [TestMethod]
    public void AllocateModernComment_SkipsIndexesOfLoadedNamesWhatEverTheirSlideAndCase()
    {
        var allocator = new PartNameAllocator();
        allocator.Reserve(N("/ppt/comments/modernComment_999_00000000.xml"));
        allocator.Reserve(N("/ppt/comments/modernComment_256_0000000b.xml"));
        allocator.Reserve(N("/ppt/comments/modernComment_257_5E3F5A2C.xml"));
        allocator.Reserve(N("/ppt/comments/modernComment_258_000000.xml"));
        allocator.Reserve(N("/ppt/comments/modernComment_x_00000001.xml"));
        allocator.Reserve(N("/ppt/comments/modernComment__00000001.xml"));
        allocator.Reserve(N("/ppt/comments/modernComment_259_0000000g.xml"));

        Assert.AreEqual("/ppt/comments/modernComment_300_00000001.xml", allocator.AllocateModernComment(300).Value);
        Assert.AreEqual("/ppt/comments/modernComment_301_00000002.xml", allocator.AllocateModernComment(301).Value);
        for (int i = 3; i <= 10; i++)
        {
            allocator.AllocateModernComment(400);
        }

        Assert.AreEqual("/ppt/comments/modernComment_302_0000000C.xml", allocator.AllocateModernComment(302).Value);
    }

    [TestMethod]
    public void AllocateModernComment_AZeroSlideId_IsRefused()
    {
        var allocator = new PartNameAllocator();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => allocator.AllocateModernComment(0));
    }

    [TestMethod]
    public void Allocate_TheSameCallsInTheSameOrder_GiveTheSameNames()
    {
        string[] Run()
        {
            var allocator = new PartNameAllocator();
            allocator.Reserve(N("/ppt/slides/slide2.xml"));
            allocator.Reserve(N("/ppt/media/image1.png"));
            return
            [
                allocator.Allocate(PartKind.Slide).Value,
                allocator.Allocate(PartKind.Image, "jpg").Value,
                allocator.AllocateModernComment(256).Value,
                allocator.Allocate(PartKind.Slide).Value,
                allocator.Allocate(PartKind.Chart).Value,
            ];
        }

        AssertNames(
            ["/ppt/slides/slide1.xml", "/ppt/media/image2.jpg", "/ppt/comments/modernComment_256_00000000.xml", "/ppt/slides/slide3.xml", "/ppt/charts/chart1.xml"],
            Run());
        AssertNames(Run(), Run());
    }

    // ----- Normalize --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Normalize_NumbersSlidesByPosition_NotByCurrentName()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.Slide, N("/ppt/slides/slide9.xml"), Position: 2),
            new(PartKind.Slide, N("/ppt/slides/slide2.xml"), Position: 0),
            new(PartKind.Slide, N("/ppt/slides/slide5.xml"), Position: 1),
        ];

        AssertNames(
            ["/ppt/slides/slide3.xml", "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml"],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_NumbersLayoutsByMasterThenLayoutAndMastersByOrder()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.SlideLayout, N("/ppt/slideLayouts/slideLayout8.xml"), Position: 1, SubPosition: 0),
            new(PartKind.SlideLayout, N("/ppt/slideLayouts/slideLayout3.xml"), Position: 0, SubPosition: 1),
            new(PartKind.SlideLayout, N("/ppt/slideLayouts/slideLayout1.xml"), Position: 0, SubPosition: 0),
            new(PartKind.SlideLayout, N("/ppt/slideLayouts/slideLayout5.xml"), Position: 1, SubPosition: 1),
            new(PartKind.SlideMaster, N("/ppt/slideMasters/slideMaster4.xml"), Position: 1),
            new(PartKind.SlideMaster, N("/ppt/slideMasters/slideMaster2.xml"), Position: 0),
        ];

        AssertNames(
            [
                "/ppt/slideLayouts/slideLayout3.xml",
                "/ppt/slideLayouts/slideLayout2.xml",
                "/ppt/slideLayouts/slideLayout1.xml",
                "/ppt/slideLayouts/slideLayout4.xml",
                "/ppt/slideMasters/slideMaster2.xml",
                "/ppt/slideMasters/slideMaster1.xml",
            ],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_NumbersNotesSlidesAndLegacyCommentsByTheirSlide_AndThemesByFirstReference()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.NotesSlide, N("/ppt/notesSlides/notesSlide4.xml"), Position: 3),
            new(PartKind.NotesSlide, N("/ppt/notesSlides/notesSlide1.xml"), Position: 0),
            new(PartKind.LegacyComments, N("/ppt/comments/comment7.xml"), Position: 2),
            new(PartKind.LegacyComments, N("/ppt/comments/comment6.xml"), Position: 1),
            new(PartKind.Theme, N("/ppt/theme/theme3.xml"), Position: 2),
            new(PartKind.Theme, N("/ppt/theme/theme1.xml"), Position: 0),
            new(PartKind.Theme, N("/ppt/theme/theme2.xml"), Position: 1),
            new(PartKind.ThemeOverride, N("/ppt/theme/themeOverride5.xml"), Position: 1),
            new(PartKind.ThemeOverride, N("/ppt/theme/themeOverride4.xml"), Position: 0),
            new(PartKind.Tags, N("/ppt/tags/tag9.xml"), Position: 0),
        ];

        AssertNames(
            [
                "/ppt/notesSlides/notesSlide2.xml",
                "/ppt/notesSlides/notesSlide1.xml",
                "/ppt/comments/comment2.xml",
                "/ppt/comments/comment1.xml",
                "/ppt/theme/theme3.xml",
                "/ppt/theme/theme1.xml",
                "/ppt/theme/theme2.xml",
                "/ppt/theme/themeOverride2.xml",
                "/ppt/theme/themeOverride1.xml",
                "/ppt/tags/tag1.xml",
            ],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_NumbersMediaByFirstReference_KeepingExtensions_AndSharesTheMediaStem()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.Image, N("/ppt/media/image9.PNG"), Position: 3),
            new(PartKind.Video, N("/ppt/media/media5.mp4"), Position: 1),
            new(PartKind.Image, N("/ppt/media/photo.jpeg"), Position: 0),
            new(PartKind.Audio, N("/ppt/media/media2.wav"), Position: 0),
            new(PartKind.MediaFile, N("/ppt/media/media7.m4a"), Position: 2),
            new(PartKind.Image, N("/ppt/media/noextension"), Position: 5),
            new(PartKind.Image, N("/ppt/media/odd~name.p%C3%A9"), Position: 6),
        ];

        AssertNames(
            [
                "/ppt/media/image2.png",
                "/ppt/media/media2.mp4",
                "/ppt/media/image1.jpeg",
                "/ppt/media/media1.wav",
                "/ppt/media/media3.m4a",
                "/ppt/media/image3.bin",
                "/ppt/media/image4.bin",
            ],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_NumbersModernCommentsByIndexInSlideOrder_UsingTheSlideId()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.ModernComments, N("/ppt/comments/modernComment_258_AAAAAAAA.xml"), Position: 2, SlideId: 258),
            new(PartKind.ModernComments, N("/ppt/comments/modernComment_256_BBBBBBBB.xml"), Position: 0, SlideId: 256),
            new(PartKind.ModernComments, N("/ppt/comments/modernComment_300_CCCCCCCC.xml"), Position: 1, SlideId: 300),
        ];

        AssertNames(
            [
                "/ppt/comments/modernComment_258_00000002.xml",
                "/ppt/comments/modernComment_256_00000000.xml",
                "/ppt/comments/modernComment_300_00000001.xml",
            ],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_KeepsFixedPreservedAndOwnerDefinedNames()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.Presentation, N("/ppt/Presentation2.xml")),
            new(PartKind.CoreProperties, N("/docProps/core.xml")),
            new(PartKind.PrinterSettings, N("/ppt/printerSettings/printerSettings9.bin")),
            new(PartKind.Unknown, N("/ppt/Whatever/Thing.dat")),
            new(PartKind.OleObject, N("/ppt/embeddings/oleObject12.bin")),
            new(PartKind.EmbeddedPackage, N("/ppt/embeddings/Microsoft_Excel_Worksheet3.xlsx")),
            new(PartKind.ActiveXControl, N("/ppt/activeX/activeX4.xml")),
            new(PartKind.Signature, N("/_xmlsignatures/sig3.xml")),
        ];

        AssertNames(
            [
                "/ppt/Presentation2.xml",
                "/docProps/core.xml",
                "/ppt/printerSettings/printerSettings9.bin",
                "/ppt/Whatever/Thing.dat",
                "/ppt/embeddings/oleObject12.bin",
                "/ppt/embeddings/Microsoft_Excel_Worksheet3.xlsx",
                "/ppt/activeX/activeX4.xml",
                "/_xmlsignatures/sig3.xml",
            ],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_SkipsTheNumbersOfPartsThatKeepTheirNames_IgnoringCase()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.Slide, N("/ppt/slides/slide4.xml"), Position: 0),
            new(PartKind.Unknown, N("/PPT/Slides/SLIDE2.XML")),
            new(PartKind.Slide, N("/ppt/slides/slide6.xml"), Position: 1),
            new(PartKind.Slide, N("/ppt/slides/slide7.xml"), Position: 2),
            new(PartKind.PrinterSettings, N("/ppt/slides/slide3.xml")),
            new(PartKind.Image, N("/ppt/media/a.png"), Position: 0),
            new(PartKind.Unknown, N("/ppt/media/Image1.JPG")),
        ];

        AssertNames(
            [
                "/ppt/slides/slide1.xml",
                "/PPT/Slides/SLIDE2.XML",
                "/ppt/slides/slide4.xml",
                "/ppt/slides/slide5.xml",
                "/ppt/slides/slide3.xml",
                "/ppt/media/image2.png",
                "/ppt/media/Image1.JPG",
            ],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_ModernCommentIndexSkipsTheIndexOfAKeptName()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.ModernComments, N("/ppt/comments/modernComment_256_000000AA.xml"), Position: 0, SlideId: 256),
            new(PartKind.Unknown, N("/ppt/comments/MODERNCOMMENT_256_00000000.XML")),
        ];

        // The kept part takes index zero (whatever its slide), so the renumbered part takes index one.
        AssertNames(
            ["/ppt/comments/modernComment_256_00000001.xml", "/ppt/comments/MODERNCOMMENT_256_00000000.XML"],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_EqualPositions_KeepTheOrderOfTheEntries()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.Chart, N("/ppt/charts/chart8.xml"), Position: 4),
            new(PartKind.Chart, N("/ppt/charts/chart3.xml"), Position: 4),
            new(PartKind.Chart, N("/ppt/charts/chart5.xml"), Position: 4),
        ];

        AssertNames(
            ["/ppt/charts/chart1.xml", "/ppt/charts/chart2.xml", "/ppt/charts/chart3.xml"],
            Names(PartNameAllocator.Normalize(entries)));
    }

    [TestMethod]
    public void Normalize_ARepeatedRun_GivesTheSameNames_AndAlreadyNormalizedNamesStayTheSame()
    {
        PartNamingEntry[] entries =
        [
            new(PartKind.Slide, N("/ppt/slides/slide3.xml"), Position: 2),
            new(PartKind.Slide, N("/ppt/slides/slide1.xml"), Position: 0),
            new(PartKind.Slide, N("/ppt/slides/slide2.xml"), Position: 1),
            new(PartKind.Image, N("/ppt/media/image2.png"), Position: 1),
            new(PartKind.Image, N("/ppt/media/image1.png"), Position: 0),
            new(PartKind.Presentation, N("/ppt/presentation.xml")),
        ];

        string[] first = Names(PartNameAllocator.Normalize(entries));
        string[] second = Names(PartNameAllocator.Normalize(entries));

        CollectionAssert.AreEqual(first, second);
        AssertNames(
            ["/ppt/slides/slide3.xml", "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml", "/ppt/media/image2.png", "/ppt/media/image1.png", "/ppt/presentation.xml"],
            first);
    }

    [TestMethod]
    public void Normalize_AnEmptyList_GivesAnEmptyResult()
    {
        Assert.IsTrue(PartNameAllocator.Normalize([]).IsEmpty);
    }

    [TestMethod]
    public void Normalize_InvalidEntries_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PartNameAllocator.Normalize(null!));
        Assert.ThrowsExactly<ArgumentException>(() => PartNameAllocator.Normalize([new PartNamingEntry(PartKind.Slide, default)]));
        Assert.ThrowsExactly<ArgumentException>(() => PartNameAllocator.Normalize([new PartNamingEntry(PartKind.ModernComments, N("/ppt/comments/c.xml"))]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PartNameAllocator.Normalize([new PartNamingEntry((PartKind)9999, N("/ppt/a.xml"))]));
    }
}
