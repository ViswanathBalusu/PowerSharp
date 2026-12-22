// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Scene.Notes;

/// <summary>The pages of slides with notes (T24.09.01, FR-SCN-003, FR-SCN-284, FR-SCN-285).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NotesPageEnumerationTests
{
    private static readonly RenderOptions s_below = new() { PageLayout = new NotesPageLayout { Source = NotesPageSource.SlideWithNotes } };

    [TestMethod]
    [Requirement("FR-SCN-003")]
    public void EverySlide_HasANotesPage()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        scene.Presentation.Slides[1].EnsureNotes().Text = string.Join('\n', Enumerable.Repeat("Line", 500));
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new NotesPageLayout() });

        PageRef[] expected = [.. scene.Presentation.Slides.Select(static slide => new PageRef(ScenePageKind.NotesPage, slide.Index, ElementRef.Of(slide)))];
        CollectionAssert.AreEqual(expected, session.GetPages(PageSelection.AllSlides).ToArray());
        using RenderSession below = scene.NewSession(s_below);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => below.BuildPage(expected[0]));
    }

    [TestMethod]
    [Requirement("FR-SCN-285")]
    public void LongNotes_ContinueOnFurtherPages()
    {
        using var scene = new TestSceneEnvironment(slides: 3) { Fonts = TestFonts.Provider };
        scene.Presentation.Slides[0].EnsureNotes().Text = "Short";

        // 3 x 540 points hold about 112 lines of 12 points at a line height of 1.2 to 1.4.
        scene.Presentation.Slides[1].EnsureNotes().Text = string.Join('\n', Enumerable.Repeat("Line", 150));
        using RenderSession session = scene.NewSession(s_below);
        using RenderSession truncated = scene.NewSession(
            new RenderOptions { PageLayout = new NotesPageLayout { Source = NotesPageSource.SlideWithNotes, Notes = NotesPlacement.BelowTruncated } });

        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];

        Assert.AreEqual("0.0 1.0 1.1 2.0", string.Join(' ', pages.Select(static page => $"{page.Index}.{page.SubPage}")));
        Assert.IsTrue(pages.All(static page => page.Kind == ScenePageKind.NotesPage));
        Assert.HasCount(3, truncated.GetPages(PageSelection.AllSlides));
    }

    [TestMethod]
    [Requirement("FR-SCN-004")]
    public void HiddenSlides_AreLeftOutUnlessAskedFor()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        scene.Presentation.Slides[1].Hidden = true;
        using RenderSession session = scene.NewSession(s_below);
        using RenderSession all = scene.NewSession(s_below with { IncludeHiddenSlides = true });

        Assert.AreEqual("0 2", string.Join(' ', session.GetPages(PageSelection.AllSlides).Select(static page => page.Index)));
        Assert.AreEqual("0 1 2", string.Join(' ', all.GetPages(PageSelection.AllSlides).Select(static page => page.Index)));
    }

    /// <summary>Lines of 10 points in 25: two on each page; a line that is too high has a page of its own.</summary>
    [TestMethod]
    [Requirement("FR-SCN-285")]
    public void Lines_AreNeverCut()
    {
        LayoutLine[] lines = [Line(0, 10), Line(10, 10), Line(20, 10), Line(30, 40), Line(70, 10)];

        NotesPart[] expected = [new(0, 2, 0, 20), new(2, 1, 20, 10), new(3, 1, 30, 40), new(4, 1, 70, 10)];
        CollectionAssert.AreEqual(expected, NotesPagination.Divide(lines, 25).ToArray());
        Assert.AreEqual(default, NotesPagination.Divide([], 25).Single());
    }

    private static LayoutLine Line(float top, float height)
    {
        return new LayoutLine(0, 0, 0, new RectangleF(0, top, 100, height), top + height, height, 0, default);
    }
}
