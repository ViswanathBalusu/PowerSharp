// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>Live zoom previews (T15.16.02, FR-MED-167, FR-SCN-235).</summary>
[TestClass]
public sealed class ZoomLivePreviewTests
{
    [TestMethod]
    public void Live_DrawsTheTargetInPlaceOfTheImage()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        Presentation presentation = scene.Presentation;
        _ = TestSceneEnvironment.AddBox(presentation.Slides[1].Shapes.Shapes, "target");
        _ = presentation.Slides[0].Shapes.Shapes.AddSlideZoom(presentation.Slides[1], TestSceneEnvironment.Box(10, 20, 160, 90));

        ScenePage stored = scene.BuildSlide(0);
        ScenePage live = scene.BuildSlide(0, new RenderOptions { RenderZoomTargetsLive = true });

        Assert.AreEqual(0, ObjectTestScene.Count(stored, Opcode.DrawList));
        Assert.AreEqual(1, ObjectTestScene.Count(live, Opcode.DrawList));
    }

    [TestMethod]
    public void ZoomsThatLeadToEachOther_AreCutAtTheDepth()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        Presentation presentation = scene.Presentation;
        _ = presentation.Slides[0].Shapes.Shapes.AddSlideZoom(presentation.Slides[1], TestSceneEnvironment.Box(10, 20, 160, 90));
        _ = presentation.Slides[1].Shapes.Shapes.AddSlideZoom(presentation.Slides[0], TestSceneEnvironment.Box(10, 20, 160, 90));

        _ = scene.BuildSlide(0, new RenderOptions { RenderZoomTargetsLive = true });

        scene.Sink.AssertCount("PS2408", 1);
    }
}
