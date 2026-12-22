// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Defaults;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Tagging;

/// <summary>The structure of notes pages and handouts (T24.15.07, FR-SCN-409).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-409")]
public sealed class NotesHandoutTaggingTests
{
    [TestMethod]
    public void ANotesPage_HasAFigureOfItsSlideAndParagraphs()
    {
        using TestSceneEnvironment scene = NewScene();
        NotesSlide notes = scene.Presentation.Slides[0].EnsureNotes();
        notes.Text = "First\nSecond";

        string dump = Dump(scene, new RenderOptions { PageLayout = new NotesPageLayout(), Structure = StructureMode.Tagged });

        Assert.StartsWith("Sect title=\"Plan\"\n", dump);
        Assert.Contains("\n  Figure alt=\"Slide 1: Plan\"", dump);
        Assert.AreEqual(2, dump.Split("\n  P ").Length - 1, dump);
        Assert.DoesNotContain("H1", dump);
    }

    /// <summary>A slide of 960 by 540 points is shown at half its size on a letter page.</summary>
    [TestMethod]
    public void AHandout_HasAFigureForEachSlide()
    {
        using TestSceneEnvironment scene = NewScene();
        HandoutMaster master = DefaultTemplate.EnsureHandoutMaster(scene.Presentation);
        master.HeaderFooter = new HeaderFooterFlags(Header: false, DateTime: false, Footer: false);
        var layout = new HandoutPageLayout { Kind = HandoutKind.Two, PageSize = new Size2D(Length.FromPoints(612), Length.FromPoints(792)) };
        var options = new RenderOptions { PageLayout = layout, Structure = StructureMode.Tagged };

        string[] lines = [.. Dump(scene, options).Split('\n').Where(static line => line.Length > 0 && line.TrimStart(' ').Length + 2 >= line.Length)];

        string[] expected = ["Sect title=\"Handout 1\"", "  Artifact Pagination", "  Figure alt=\"Slide 1: Plan\"", "  Artifact Layout", "  Figure alt=\"Slide 2\"", "  Artifact Layout"];
        CollectionAssert.AreEquivalent(expected, lines);
        using RenderSession session = scene.NewSession(options);
        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
        RectangleF first = page.Commands(Opcode.BeginTag).ToArray().Select(tag => (StructureTag)page.DisplayList.Resources[tag.AsBeginTag().Tag]).First(static tag => tag.Role == StructureRole.Figure).BoundingBox!.Value;

        // A place is 550.8 by 344.52 points; a scale near a half is a half.
        Assert.AreEqual(66, first.X, 0.01f);
        Assert.AreEqual(88.74f, first.Y, 0.01f);
        Assert.AreEqual(480, first.Width, 0.01f);
        Assert.AreEqual(270, first.Height, 0.01f);
    }

    private static TestSceneEnvironment NewScene()
    {
        var scene = new TestSceneEnvironment(slides: 2) { Fonts = TestFonts.Provider };
        scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(0, 0, 200, 50), "Plan").Placeholder = new Placeholder(PlaceholderType.Title);
        return scene;
    }

    private static string Dump(TestSceneEnvironment scene, RenderOptions options)
    {
        using RenderSession session = scene.NewSession(options);
        return StructureDump.Of(session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]).DisplayList);
    }
}
