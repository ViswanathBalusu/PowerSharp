// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Testing;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Composition;

/// <summary>
/// Empty placeholders, header and footer placeholders and hidden shapes (T24.01.05, T07.22.02, FR-SCN-043, 044, 046, RR-DOM-003, 006).
/// </summary>
[TestClass]
public sealed class PlaceholderVisibilityTests
{
    [TestMethod]
    public void EmptyTitle_DrawsNothing()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out List<string> drawn);
        _ = AddTitle(slide);

        ScenePage page = scene.Build(slide);

        Assert.IsEmpty(drawn);
        Assert.DoesNotContain("BeginElement", TestSceneEnvironment.Text(page));
    }

    [TestMethod]
    public void EmptyTitle_WithRenderEmptyPlaceholders_DrawsFillPromptAndOutline()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out List<string> drawn);
        _ = AddTitle(slide);
        string prompt = LayoutTitle(slide).PromptText!;

        _ = scene.Build(slide, new RenderOptions { RenderEmptyPlaceholders = true });

        Assert.AreEqual($"fill|line|text {prompt}", string.Join('|', drawn));
    }

    [TestMethod]
    public void CustomPrompt_IsTheTextOfTheLayoutPlaceholder()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out List<string> drawn);
        _ = AddTitle(slide);
        AutoShape layoutTitle = LayoutTitle(slide);
        layoutTitle.Placeholder = layoutTitle.Placeholder!.Value with { HasCustomPrompt = true };
        layoutTitle.TextBody!.SetText("Name the quarter");

        _ = scene.Build(slide, new RenderOptions { RenderEmptyPlaceholders = true });

        Assert.Contains("text Name the quarter", drawn);
    }

    [TestMethod]
    public void Title_WithText_DrawsItsOwnText()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out List<string> drawn);
        AddTitle(slide).TextBody!.SetText("Results");

        _ = scene.Build(slide);

        Assert.AreEqual("fill|line|text Results", string.Join('|', drawn));
    }

    [TestMethod]
    [Requirement("RR-DOM-006")]
    public void LayoutFooter_IsNotDrawnOnASlideWithoutOne()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out List<string> drawn);
        SlideLayout layout = slide.Layout!;
        AutoShape footer = TestSceneEnvironment.AddBox(layout.Shapes.Shapes, "footer");
        footer.Placeholder = new Placeholder(PlaceholderType.Footer);
        footer.EnsureTextBody().SetText("Confidential");
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "own");

        string text = TestSceneEnvironment.Text(scene.Build(slide));

        Assert.AreEqual(1, text.Split("BeginElement").Length - 1);
        Assert.IsFalse(drawn.Any(entry => entry.Contains("Confidential")));
    }

    [TestMethod]
    public void HiddenGroup_HidesItsVisibleChild()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out List<string> drawn);
        _ = AddHidden(slide);

        _ = scene.Build(slide);

        Assert.IsEmpty(drawn);
    }

    [TestMethod]
    public void RenderHiddenShapes_DrawsShapeAndGroup()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out List<string> drawn);
        _ = AddHidden(slide);

        _ = scene.Build(slide, new RenderOptions { RenderHiddenShapes = true });

        Assert.AreEqual(3, drawn.Count(entry => entry == "fill"));
    }

    // A hidden group with a visible child, and a hidden shape.
    private static GroupShape AddHidden(Slide slide)
    {
        GroupShape group = slide.Shapes.Group([TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "child"), TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "other")]);
        group.IsHidden = true;
        TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "hidden").IsHidden = true;
        return group;
    }

    private static AutoShape AddTitle(Slide slide)
    {
        AutoShape title = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "title");
        title.Placeholder = new Placeholder(PlaceholderType.Title);
        _ = title.EnsureTextBody();
        return title;
    }

    private static AutoShape LayoutTitle(Slide slide)
    {
        return slide.Layout!.Shapes.Shapes.OfType<AutoShape>().Single(shape => shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle);
    }

    private static TestSceneEnvironment CreateDeck(out Slide slide, out List<string> drawn)
    {
        List<string> log = [];
        var components = new SceneComponents
        {
            Filter = SceneComponents.Default.Filter,
            Fill = new TestPart(_ => log.Add("fill")),
            Text = new TestPart(element => log.Add("text " + string.Join('\n', element.TextBody?.Paragraphs.Select(p => p.Text) ?? []))),
            Line = new TestPart(_ => log.Add("line")),
        };
        var scene = new TestSceneEnvironment { Builder = new SceneBuilder(components) };
        slide = scene.AddSlide();
        drawn = log;
        return scene;
    }
}
