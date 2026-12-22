// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using DrawnPageKind = PowerSharp.Graphics.PageKind;

namespace PowerSharp.Rendering.Tests.Scene.Session;

/// <summary>Page selection, enumeration, size and description (T24.01.02, FR-SCN-003, 004, 006, 020 to 023).</summary>
[TestClass]
public sealed class PageEnumerationTests
{
    [TestMethod]
    [DataRow(false, false, "0,2")]
    [DataRow(true, false, "0,1,2")]
    [DataRow(false, true, "0,1,2")]
    public void GetPages_HiddenSlide_IsListedWhenEitherFlagAsksForIt(bool inOptions, bool inSelection, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        scene.Presentation.Slides[1].Hidden = true;
        using RenderSession session = scene.NewSession(new RenderOptions { IncludeHiddenSlides = inOptions });

        IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides with { IncludeHidden = inSelection });

        Assert.AreEqual(expected, string.Join(',', pages.Select(page => page.Index)));
        foreach (PageRef page in pages)
        {
            Assert.AreEqual(new PageRef(ScenePageKind.Slide, page.Index, ElementRef.Of(scene.Presentation.Slides[page.Index])), page);
            _ = session.BuildPage(page);
        }
    }

    [TestMethod]
    public void GetPages_Selections_KeepTheirOrder()
    {
        using var scene = new TestSceneEnvironment(slides: 4);
        using RenderSession session = scene.NewSession();

        Assert.AreEqual("1,2", Indices(PageSelection.SlideRange(1, 2)));
        Assert.AreEqual("3,0", Indices(PageSelection.Slides(3, 0, 3)));
        Assert.AreEqual(string.Empty, Indices(PageSelection.Slides()));
        foreach (PageSelection wrong in new[] { PageSelection.SlideRange(1, 4), PageSelection.Slides(4), PageSelection.SlideRange(0, int.MaxValue) })
        {
            Assert.AreEqual("selection", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => session.GetPages(wrong)).ParamName);
        }

        string Indices(PageSelection selection)
        {
            return string.Join(',', session.GetPages(selection).Select(page => page.Index));
        }
    }

    [TestMethod]
    public void PageSelection_WrongPositions_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PageSelection.Slides(0, -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PageSelection.SlideRange(-1, 2));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PageSelection.SlideRange(2, 1));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PageSelection.Slides(null!));
    }

    [TestMethod]
    public void PageSelection_Equality_ComparesPositions()
    {
        Assert.AreEqual(PageSelection.Slides(1, 2), PageSelection.Slides(1, 2));
        Assert.AreEqual(PageSelection.Slides(1, 2).GetHashCode(), PageSelection.Slides(1, 2).GetHashCode());
        Assert.AreNotEqual(PageSelection.Slides(1, 2), PageSelection.Slides(2, 1));
        Assert.AreNotEqual(PageSelection.Slides(), PageSelection.AllSlides);
        Assert.AreNotEqual(PageSelection.AllSlides, PageSelection.AllSlides with { IncludeHidden = true });
    }

    [TestMethod]
    public void GetPages_AfterAChangeOrDisposal_Throws()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        RenderSession session = scene.NewSession();
        scene.Presentation.FirstSlideNumber = 3;
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => session.GetPages(PageSelection.AllSlides));

        session.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => session.GetPages(PageSelection.AllSlides));
    }

    [TestMethod]
    public void BuildPage_LabelsCountHiddenSlidesFromTheFirstNumber()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        scene.Presentation.FirstSlideNumber = 5;
        scene.Presentation.Slides[1].Hidden = true;
        using RenderSession session = scene.NewSession(new RenderOptions { IncludeHiddenSlides = true });

        string labels = string.Join(',', session.GetPages(PageSelection.AllSlides).Select(page => session.BuildPage(page).DisplayList.Info.Label));

        Assert.AreEqual("5,6,7", labels);
    }

    [TestMethod]
    [DataRow("de-DE", "de-DE")]
    [DataRow("not a language", "en-US")]
    [DataRow(null, "en-US")]
    public void BuildPage_Language_IsTheDefaultOfThePresentation(string? declared, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ParagraphProperties level = scene.Presentation.DefaultTextStyle.GetOrCreateLevel(0);
        level.DefaultRunProperties.SetLanguageFromFile(declared);

        Assert.AreEqual(expected, scene.BuildSlide(0).DisplayList.Info.Language);
    }

    [TestMethod]
    [DataRow(0L, 0L, 720f, 540f)]
    [DataRow(-5L, 6_858_000L, 720f, 540f)]
    [DataRow(60_000_000L, 1L, 4032f, 72f)]
    public void BuildPage_InvalidSlideSize_IsReplacedOrClampedAndReportedOnce(long width, long height, float expectedWidth, float expectedHeight)
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        scene.Presentation.SlideSize = new SlideSize(new Length(width), new Length(height));
        using RenderSession session = scene.NewSession();

        foreach (PageRef page in session.GetPages(PageSelection.AllSlides))
        {
            Assert.AreEqual(new SizeF(expectedWidth, expectedHeight), session.BuildPage(page).DisplayList.PageSize);
        }

        session.Dispose();
        scene.Sink.AssertCount("PS2410", 1);
    }

    [TestMethod]
    public void BuildPage_NotesMaster_HasTheNotesSize()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.NotesSize = new Size2D(new Length(6_858_000), new Length(9_144_000));
        var master = new NotesMaster(scene.Presentation);
        _ = scene.Presentation.SetNotesMaster(master);
        using RenderSession session = scene.NewSession();

        DisplayList list = session.BuildPage(new PageRef(ScenePageKind.NotesMaster, 0, ElementRef.Of(master))).DisplayList;

        Assert.AreEqual(new SizeF(540, 720), list.PageSize);
        Assert.AreEqual(DrawnPageKind.NotesPage, list.Info.Kind);
        Assert.AreEqual(string.Empty, list.Info.Label);
        scene.Sink.AssertNone("PS2410");
    }

    [TestMethod]
    public void PageLayouts_DefaultsAndChecks()
    {
        Assert.AreSame(SlidePageLayout.Default, new RenderOptions().PageLayout);
        Assert.AreEqual(new HandoutPageLayout { Kind = HandoutKind.SixHorizontal, FrameSlides = true }, new HandoutPageLayout());
        Assert.AreEqual(NotesPlacement.BelowFull, new NotesPageLayout().Notes);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HandoutPageLayout { Kind = (HandoutKind)9 });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HandoutPageLayout { PageSize = default(Size2D) });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CommentsAreaOptions(Width: default(Length)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new RenderOptions { PageLayout = null! });
    }

    [TestMethod]
    public void GetPages_NotesAndHandouts_AreNotSupportedYet()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout() });

        _ = Assert.ThrowsExactly<NotSupportedException>(() => session.GetPages(PageSelection.AllSlides));
    }
}
