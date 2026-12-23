// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Defaults;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using DrawnPageKind = PowerSharp.Graphics.PageKind;

namespace PowerSharp.Rendering.Tests.Scene.Notes;

/// <summary>Notes pages from the notes master (T24.09.02, FR-SCN-280, FR-SCN-326, RR-SCN-009).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-DOM-007")]
[Requirement("RR-DOM-009")]
public sealed class NotesPageTests
{
    internal static RenderOptions Options { get; } = new() { PageLayout = new NotesPageLayout() };

    [TestMethod]
    [Requirement("FR-SCN-280")]
    public void ANotesPage_HasMasterGraphicsSlideAndNotes()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Slide slide = scene.Presentation.Slides[0];
        TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "red", 0, 0, 480, 270).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
        slide.EnsureNotes().Text = "Short notes";
        TestSceneEnvironment.AddBox(scene.Presentation.NotesMaster!.Shapes.Shapes, "mark", 10, 10, 30, 30);

        ScenePage page = Build(scene);

        Assert.AreEqual(new SizeF(540, 720), page.DisplayList.PageSize);
        Assert.AreEqual(DrawnPageKind.NotesPage, page.DisplayList.Info.Kind);
        Assert.AreEqual("1", page.DisplayList.Info.Label);
        TestSceneEnvironment.AssertSnapshot(page, "ShortNotes");
    }

    /// <summary>A slide of 720 × 540 in 320 × 180 points is 240 × 180 points large, 40 points from the left.</summary>
    [TestMethod]
    [Requirement("FR-SCN-280")]
    public void ANarrowSlide_IsFittedAndCentered()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.SetSlideSize(new SlideSize(Length.FromPoints(720), Length.FromPoints(540)), SlideSizeScaling.DoNotScale);
        AutoShape image = SlideImageOf(scene.Presentation.Slides[0].EnsureNotes());
        image.Transform = new DeclaredTransform(
            new Point2D(Length.FromPoints(100), Length.FromPoints(60)), new Size2D(Length.FromPoints(320), Length.FromPoints(180)), null, null, null);

        ScenePage page = Build(scene);

        Matrix3x2 drawn = page.Commands(Opcode.DrawList).Single().AsDrawList(page.DisplayList.Payloads).Transform;
        Assert.AreEqual(Vector2.Zero, Vector2.Transform(new Vector2(-120, 0), drawn));
        Assert.AreEqual(new Vector2(280, 180), Vector2.Transform(new Vector2(720, 540), drawn));
    }

    /// <summary>The page has the commands of the slide page, not a picture of them.</summary>
    [TestMethod]
    [Requirement("FR-SCN-326")]
    [Requirement("RR-SCN-009")]
    public void TheSlide_IsTheSubListOfTheSlidePage()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        box.EnsureTextBody().SetText("On the slide");
        _ = scene.Presentation.Slides[0].EnsureNotes();
        ScenePage slide = scene.BuildSlide(0);

        ScenePage page = Build(scene);

        SubList drawn = page.DisplayList.Resources.SubLists[page.Commands(Opcode.DrawList).Single().AsDrawList(page.DisplayList.Payloads).SubList];
        Assert.Contains("glyphs On the", ContentOf(slide.DisplayList, slide.DisplayList.Commands, slide.DisplayList.Payloads));
        Assert.AreEqual(ContentOf(slide.DisplayList, slide.DisplayList.Commands, slide.DisplayList.Payloads), ContentOf(page.DisplayList, drawn.Commands, drawn.Payloads));
        Assert.IsEmpty(page.Commands(Opcode.DrawImage));
    }

    [TestMethod]
    [Requirement("FR-SCN-280")]
    public void Backgrounds_ComeFromTheNotesSlideElseTheMasterAndTheSlide()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        NotesSlide own = scene.Presentation.Slides[0].EnsureNotes();
        _ = scene.Presentation.Slides[1].EnsureNotes();
        own.Background.Properties = Background(1, 0, 0);
        scene.Presentation.NotesMaster!.Background.Properties = Background(0, 1, 0);
        scene.Presentation.Slides[0].Background.Properties = Background(0, 0, 1);

        Assert.AreEqual(new ColorF(1, 0, 0, 1), Build(scene).DisplayList.Background);
        Assert.AreEqual(new ColorF(0, 1, 0, 1), Build(scene, 1).DisplayList.Background);
        Assert.Contains("rgba(0 0 1 1)", TestSceneEnvironment.Text(Build(scene)));
    }

    [TestMethod]
    [Requirement("FR-SCN-280")]
    public void HiddenMasterShapes_AreNotDrawn()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        NotesSlide notes = scene.Presentation.Slides[0].EnsureNotes();
        TestSceneEnvironment.AddBox(scene.Presentation.NotesMaster!.Shapes.Shapes, "mark", 10, 10, 30, 30).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
        int shown = Build(scene).Commands(Opcode.DrawList).Length;

        notes.ShowMasterShapes = false;

        Assert.AreEqual(2, shown);
        Assert.HasCount(1, Build(scene).Commands(Opcode.DrawList));
    }

    /// <summary>Overlays belong to the notes page, and its structure is not mixed with that of the slide.</summary>
    [TestMethod]
    public void TheOverlay_IsDrawnOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var overlay = new CountingOverlay();

        ScenePage page = Build(scene, 0, Options with { Overlay = overlay, Structure = StructureMode.Tagged });

        Assert.AreEqual(ScenePageKind.NotesPage, overlay.Pages.Single().Kind);
        Assert.HasCount(1, page.Commands(Opcode.BeginTag).Where(tag => ((PowerSharp.Graphics.Tags.StructureTag)page.DisplayList.Resources[tag.AsBeginTag().Tag]).Role == PowerSharp.Graphics.Tags.StructureRole.Sect).ToArray());
    }

    [TestMethod]
    [Requirement("FR-SCN-280")]
    public void RenderPages_GivesOneImageForEachSlide()
    {
        using var scene = new TestSceneEnvironment(slides: 3);

        RenderedImage[] images = [.. scene.Presentation.RenderPages(PageSelection.AllSlides, new RasterOptions { Width = 54 }, Options)];

        Assert.HasCount(3, images);
        Assert.IsTrue(images.All(static image => image is { Width: 54, Height: 72 }));
        foreach (RenderedImage image in images)
        {
            image.Dispose();
        }
    }

    internal static ScenePage Build(TestSceneEnvironment scene, int slide = 0, RenderOptions? options = null)
    {
        using RenderSession session = scene.NewSession(options ?? Options);
        return session.BuildPage(session.GetPages(PageSelection.Slides(slide))[0]);
    }

    internal static AutoShape SlideImageOf(NotesSlide notes)
    {
        return (AutoShape)notes.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderType.SlideImage);
    }

    private static BackgroundProperties Background(byte red, byte green, byte blue)
    {
        return new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb((byte)(255 * red), (byte)(255 * green), (byte)(255 * blue))));
    }

    // The commands with their resources instead of the numbers that these have in the list.
    internal static string ContentOf(DisplayList list, ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        var content = new System.Text.StringBuilder();
        foreach (Command command in commands)
        {
            _ = content.Append(command.Opcode).Append(' ').AppendLine(command.Opcode switch
            {
                Opcode.FillPath => $"{Describe(list.Resources[command.AsFillPath().Path])} {list.Resources[command.AsFillPath().Paint]}",
                Opcode.StrokePath => $"{Describe(list.Resources[command.AsStrokePath().Path])} {list.Resources[command.AsStrokePath().Paint]}",
                Opcode.PushTransform => command.AsPushTransform(payloads).Transform.ToString(),
                Opcode.DrawGlyphRun => "glyphs " + ((PowerSharp.Graphics.Text.GlyphRun)list.Resources.GlyphRuns[command.AsDrawGlyphRun(payloads).GlyphRun]).SourceText,
                _ => string.Empty,
            });
        }

        return content.ToString();
    }

    private static string Describe(PowerSharp.Graphics.Paths.Path path)
    {
        return string.Join(',', path.Points.ToArray());
    }

    private sealed class CountingOverlay : ISceneOverlay
    {
        public List<PageRef> Pages { get; } = [];

        public void Render(PowerSharp.Graphics.Building.DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
        {
            Pages.Add(page);
        }
    }
}
