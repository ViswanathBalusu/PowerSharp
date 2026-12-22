// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Notes;

/// <summary>Slides with their notes below them (T24.09.05, FR-SCN-284, FR-SCN-285, spec 24 section 6.12). Slides are 960 × 540 points large.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideWithNotesTests
{
    /// <summary>Lines are 20 points high: 5 lines fit into the least height of 1.5 slides, 30 need 540 + 600 + 27 points.</summary>
    [TestMethod]
    [Requirement("FR-SCN-285")]
    [DataRow(NotesPlacement.None, 30, 540f)]
    [DataRow(NotesPlacement.BelowTruncated, 1, 837f)]
    [DataRow(NotesPlacement.BelowTruncated, 30, 837f)]
    [DataRow(NotesPlacement.BelowFull, 0, 810f)]
    [DataRow(NotesPlacement.BelowFull, 5, 810f)]
    [DataRow(NotesPlacement.BelowFull, 30, 1167f)]
    public void ThePage_IsAsHighAsItsContent(NotesPlacement placement, int lines, float height)
    {
        using TestSceneEnvironment scene = CreateDeck(lines);

        ScenePage page = NotesPageTests.Build(scene, options: Options(placement));

        Assert.AreEqual(960f, page.DisplayList.PageSize.Width);
        Assert.AreEqual(height, page.DisplayList.PageSize.Height, 0.05f);
    }

    [TestMethod]
    [Requirement("FR-SCN-284")]
    public void TheSlide_IsInFullSizeAboveItsNotes()
    {
        using TestSceneEnvironment scene = CreateDeck(2);

        ScenePage page = NotesPageTests.Build(scene, options: Options(NotesPlacement.BelowFull));

        Assert.AreEqual(Matrix3x2.Identity, page.Commands(Opcode.DrawList).Single().AsDrawList(page.DisplayList.Payloads).Transform);
        (string Text, Vector2 Origin)[] lines = NotesContinuationTests.Lines(page);
        Assert.AreEqual("n1 n2", string.Join(' ', lines.Select(static line => line.Text)));
        Assert.AreEqual(48f, lines[0].Origin.X, 0.6f);
        Assert.AreEqual(20f, lines[1].Origin.Y - lines[0].Origin.Y, 0.01f);
        Assert.IsGreaterThan(556.2f, lines[0].Origin.Y);
        Assert.IsLessThan(576.2f, lines[0].Origin.Y);
        TestSceneEnvironment.AssertSnapshot(page, "BelowFull");
    }

    /// <summary>270 points hold 13 lines of 20 points; the last one ends with an ellipsis.</summary>
    [TestMethod]
    [Requirement("FR-SCN-285")]
    public void CutNotes_EndWithAnEllipsis()
    {
        using TestSceneEnvironment scene = CreateDeck(30);

        ScenePage page = NotesPageTests.Build(scene, options: Options(NotesPlacement.BelowTruncated));

        string text = string.Concat(NotesContinuationTests.Lines(page).Select(static line => line.Text));
        Assert.EndsWith("n13\u2026", text);
        TestSceneEnvironment.AssertSnapshot(page, "BelowTruncated");
    }

    [TestMethod]
    [Requirement("FR-SCN-285")]
    public void WithoutNotes_ThePageIsTheSlide()
    {
        using TestSceneEnvironment scene = CreateDeck(3);

        ScenePage page = NotesPageTests.Build(scene, options: Options(NotesPlacement.None));

        Assert.IsEmpty(NotesContinuationTests.Lines(page));
        TestSceneEnvironment.AssertSnapshot(page, "None");
    }

    /// <summary>1620 points hold 81 lines of 20 points. The other 19 follow alone: 380 + 27 points, which is less than the least height.</summary>
    [TestMethod]
    [Requirement("FR-SCN-285")]
    public void LongNotes_ContinueWithoutTheSlide()
    {
        using TestSceneEnvironment scene = CreateDeck(100);
        using RenderSession session = scene.NewSession(Options(NotesPlacement.BelowFull));

        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];

        Assert.HasCount(2, pages);
        ScenePage first = session.BuildPage(pages[0]);
        ScenePage second = session.BuildPage(pages[1]);
        Assert.HasCount(81, NotesContinuationTests.Lines(first));
        Assert.AreEqual(540 + 1620 + 27, first.DisplayList.PageSize.Height, 0.05f);
        Assert.AreEqual("n82", NotesContinuationTests.Lines(second)[0].Text);
        Assert.HasCount(19, NotesContinuationTests.Lines(second));
        Assert.AreEqual(810f, second.DisplayList.PageSize.Height, 0.05f);
        Assert.IsEmpty(second.Commands(Opcode.DrawList));
        _ = Assert.ThrowsExactly<ArgumentException>(() => session.BuildPage(pages[0] with { SubPage = 2 }));
    }

    [TestMethod]
    [Requirement("FR-SCN-300")]
    public void Comments_StandBesideTheWholePage()
    {
        using TestSceneEnvironment scene = CreateDeck(30);
        var layout = new NotesPageLayout { Source = NotesPageSource.SlideWithNotes, Comments = CommentsPlacement.Right };

        ScenePage page = NotesPageTests.Build(scene, options: new RenderOptions { PageLayout = layout });

        Assert.AreEqual(1140f, page.DisplayList.PageSize.Width);
        Assert.AreEqual(1167f, page.DisplayList.PageSize.Height, 0.05f);
    }

    private static RenderOptions Options(NotesPlacement placement)
    {
        return new RenderOptions { PageLayout = new NotesPageLayout { Source = NotesPageSource.SlideWithNotes, Notes = placement } };
    }

    private static TestSceneEnvironment CreateDeck(int lines)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 20, 20);
        NotesSlide notes = scene.Presentation.Slides[0].EnsureNotes();
        notes.Text = string.Join('\n', Enumerable.Range(1, lines).Select(static i => $"n{i}"));
        foreach (Paragraph paragraph in notes.NotesText!.Paragraphs)
        {
            paragraph.Properties.LineSpacing = TextSpacing.FromPoints(Length.FromPoints(20));
            paragraph.Properties.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(0));
        }

        return scene;
    }
}
