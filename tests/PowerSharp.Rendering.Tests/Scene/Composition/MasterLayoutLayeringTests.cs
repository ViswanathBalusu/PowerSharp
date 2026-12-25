// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Composition;

/// <summary>Master and layout content on slides and on their own pages (T24.01.04, FR-SCN-040 to 043, 045).</summary>
[TestClass]
public sealed class MasterLayoutLayeringTests
{
    [TestMethod]
    [DataRow(true, true, "SlideShows_LayoutShows")]
    [DataRow(true, false, "SlideShows_LayoutHides")]
    [DataRow(false, true, "SlideHides_LayoutShows")]
    [DataRow(false, false, "SlideHides_LayoutHides")]
    public void SlidePage_ShowMasterShapes(bool onSlide, bool onLayout, string snapshot)
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        slide.ShowMasterShapes = onSlide;
        slide.Layout!.ShowMasterShapes = onLayout;

        TestSceneEnvironment.AssertSnapshot(scene.Build(slide), snapshot);
    }

    [TestMethod]
    [DataRow(true, "LayoutPage_WithMaster")]
    [DataRow(false, "LayoutPage_WithoutMaster")]
    [Requirement("RR-DOM-002")]
    public void LayoutPage_DrawsItsPlaceholders(bool showsMaster, string snapshot)
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        slide.Layout!.ShowMasterShapes = showsMaster;

        TestSceneEnvironment.AssertSnapshot(scene.Build(slide.Layout), snapshot);
    }

    [TestMethod]
    public void MasterPage_DrawsItsPlaceholdersOutsideArtifacts()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        SlideMaster master = slide.Layout!.Master!;

        string text = TestSceneEnvironment.Text(scene.Build(master));

        Assert.AreEqual(master.Shapes.Shapes.Count, text.Split("BeginElement").Length - 1);
        Assert.IsGreaterThan(1, master.Shapes.Shapes.Count);
        Assert.DoesNotContain("Artifact", text);
    }

    [TestMethod]
    public void SlidePage_InheritedPlaceholders_AreNeverDrawn()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        slide.Layout!.Master!.Shapes.Shapes.RemoveAt(slide.Layout.Master.Shapes.Shapes.Count - 1);
        slide.Layout.Shapes.Shapes.RemoveAt(slide.Layout.Shapes.Shapes.Count - 1);
        Assert.IsTrue(slide.Layout.Master.Shapes.Shapes.Any(shape => shape.Placeholder?.Type == PlaceholderType.Title));

        string text = TestSceneEnvironment.Text(scene.Build(slide));

        Assert.AreEqual(1, text.Split("BeginElement").Length - 1);
        Assert.DoesNotContain("Artifact", text);
    }

    [TestMethod]
    public void SlidePage_WithoutLayout_DrawsItsOwnShapes()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes) };
        var slide = new Slide(scene.Presentation);

        Assert.AreEqual(new MasterContentVisibility(true, true), MasterContentVisibility.Of(slide));
    }

    // One box on each of the master, the layout and the slide, next to the placeholders that the master and layout have.
    private static TestSceneEnvironment CreateDeck(out Slide slide)
    {
        var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes) };
        slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Layout!.Master!.Shapes.Shapes, "master", x: 1);
        _ = TestSceneEnvironment.AddBox(slide.Layout.Shapes.Shapes, "layout", x: 2);
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "slide", x: 3);
        return scene;
    }
}
