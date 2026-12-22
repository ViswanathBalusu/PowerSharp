// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Notes;

/// <summary>Notes that continue on further pages, as in PowerPoint (FR-SCN-283, spec 24 section 6.12).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NotesContinuationTests
{
    /// <summary>
    /// PowerPoint divides 90 lines that are 14.4 points high into 19 in the placeholder and 42 on a page, whose box is 720 − 2 × 54 points high with insets of 3.6 points.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-283")]
    public void Lines_AreDividedAsInPowerPoint()
    {
        using TestSceneEnvironment scene = CreateDeck(90);
        using RenderSession session = scene.NewSession(NotesPageTests.Options);

        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];

        Assert.AreEqual("0.0 0.1 0.2", string.Join(' ', pages.Select(static page => $"{page.Index}.{page.SubPage}")));
        string[][] lines = [.. pages.Select(page => Lines(session.BuildPage(page)).Select(static line => line.Text).Where(static text => text[0] == 'n').ToArray())];
        Assert.AreEqual("19 42 29", string.Join(' ', lines.Select(static page => page.Length)));
        CollectionAssert.AreEqual(Enumerable.Range(1, 90).Select(static i => $"n{i}").ToArray(), lines.SelectMany(static page => page).ToArray());
        Assert.IsFalse(scene.Sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2411"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => session.BuildPage(pages[0] with { SubPage = 3 }));
    }

    /// <summary>A further page has the graphics of the master, the page number of the notes slide and a white box, but neither the slide nor other shapes.</summary>
    [TestMethod]
    [Requirement("FR-SCN-283")]
    public void AFurtherPage_HasMasterGraphicsAndPageNumber()
    {
        using TestSceneEnvironment scene = CreateDeck(30);
        NotesSlide notes = scene.Presentation.Slides[0].Notes!;
        TestSceneEnvironment.AddBox(scene.Presentation.NotesMaster!.Shapes.Shapes, "mark", 10, 10, 30, 30).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
        TestSceneEnvironment.AddBox(notes.Shapes.Shapes, "own", 100, 10, 30, 30).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 255));
        AutoShape number = TestSceneEnvironment.AddBox(notes.Shapes.Shapes, "number", 300, 690, 100, 20);
        number.Placeholder = new Placeholder(PlaceholderType.SlideNumber);
        number.EnsureTextBody().SetText("P7");
        using RenderSession session = scene.NewSession(NotesPageTests.Options);

        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[1]);

        string text = TestSceneEnvironment.Text(page);
        Assert.Contains("rgba(1 0 0 1)", text);
        Assert.DoesNotContain("rgba(0 0 1 1)", text);
        CollectionAssert.IsSubsetOf(Enumerable.Range(20, 11).Select(static i => $"n{i}").Append("P7").ToArray(), Lines(page).Select(static line => line.Text).ToArray());

        // The first line starts at the margin with the default insets.
        Assert.AreEqual(54 + 7.2f, Lines(page).First(static line => line.Text == "n20").Origin.X, 0.6f);
        Assert.Contains("M 54 54 L 486 54 L 486 666 L 54 666 Z", text);
    }

    /// <summary>11 lines of 14.4 points in the middle of a page of 720 points start at 360 − 79.2 instead of 57.6.</summary>
    [TestMethod]
    [Requirement("FR-SCN-283")]
    public void TheAnchor_IsKept()
    {
        using TestSceneEnvironment scene = CreateDeck(30);
        float top = FirstLine(scene);
        BodyOf(scene).Properties.Anchor = TextAnchor.Center;

        Assert.AreEqual(223.2f, FirstLine(scene) - top, 0.1f);

        static float FirstLine(TestSceneEnvironment scene)
        {
            using RenderSession session = scene.NewSession(NotesPageTests.Options);
            return Lines(session.BuildPage(session.GetPages(PageSelection.AllSlides)[1]))[0].Origin.Y;
        }
    }

    /// <summary>The words of a paragraph that is divided are laid out in the width of the box on the further page.</summary>
    [TestMethod]
    [Requirement("FR-SCN-283")]
    public void AParagraph_IsDividedBetweenLines()
    {
        using TestSceneEnvironment scene = CreateDeck(1);
        string[] words = [.. Enumerable.Range(1, 600).Select(static i => $"w{i}")];
        scene.Presentation.Slides[0].Notes!.Text = string.Join(' ', words);
        using RenderSession session = scene.NewSession(NotesPageTests.Options);

        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];

        Assert.IsGreaterThan(1, pages.Length);
        CollectionAssert.AreEqual(
            words,
            string.Join(' ', pages.SelectMany(page => Lines(session.BuildPage(page))).Select(static line => line.Text.Trim()).Where(static text => text.StartsWith('w'))).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    internal static (string Text, Vector2 Origin)[] Lines(ScenePage page)
    {
        var lines = new List<(string Text, Vector2 Origin)>();
        var matrices = new Stack<Matrix3x2>([Matrix3x2.Identity]);
        foreach (Command command in page.DisplayList.Commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    matrices.Push(command.AsPushTransform(page.DisplayList.Payloads).Transform * matrices.Peek());
                    break;
                case Opcode.PopTransform:
                    _ = matrices.Pop();
                    break;
                case Opcode.DrawGlyphRun:
                    var run = (GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun];
                    lines.Add((run.SourceText, Vector2.Transform(new Vector2(run.Origin.X, run.Origin.Y), matrices.Peek())));
                    break;
                default:
                    break;
            }
        }

        return [.. lines];
    }

    private static TextBody BodyOf(TestSceneEnvironment scene)
    {
        return scene.Presentation.Slides[0].Notes!.NotesText!;
    }

    // Lines n1, n2, ... of exactly 14.4 points.
    private static TestSceneEnvironment CreateDeck(int lines)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        scene.Presentation.Slides[0].EnsureNotes().Text = string.Join('\n', Enumerable.Range(1, lines).Select(static i => $"n{i}"));
        TextBody body = BodyOf(scene);
        body.Properties.Autofit = new Autofit.None();
        scene.Presentation.Slides[0].Notes!.Shapes.Shapes.OfType<AutoShape>().Single(shape => shape.TextBody == body).Transform = new DeclaredTransform(
            new Point2D(Length.FromPoints(54), Length.FromPoints(346.5)), new Size2D(Length.FromPoints(432), Length.FromPoints(283.5)), null, null, null);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            paragraph.Properties.LineSpacing = TextSpacing.FromPoints(Length.FromPoints(14.4));
            paragraph.Properties.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(0));
        }

        return scene;
    }
}
