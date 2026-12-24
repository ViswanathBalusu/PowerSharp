// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

/// <summary>The stored and the live previews of zooms (T24.07.06, FR-SCN-235).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-235")]
public sealed class ZoomFrameTests
{
    private static readonly Rect2D s_box = TestSceneEnvironment.Box(10, 20, 240, 135);

    private static SlideZoomFrame AddZoom(TestSceneEnvironment scene, int from, int to)
    {
        Presentation presentation = scene.Presentation;
        SlideZoomFrame zoom = presentation.Slides[from].Shapes.Shapes.AddSlideZoom(presentation.Slides[to], s_box);
        zoom.Image = ObjectTestScene.Picture(scene);
        return zoom;
    }

    [TestMethod]
    public void ByDefault_TheStoredImageIsDrawn()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        _ = AddZoom(scene, 0, 1);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.DrawImage));
        Assert.AreEqual(0, ObjectTestScene.Count(page, Opcode.DrawList));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void Live_TheTargetIsASubListScaledIntoTheFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        _ = AddZoom(scene, 0, 1);
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[1].Shapes.Shapes, "target");

        ScenePage page = scene.BuildSlide(0, new RenderOptions { RenderZoomTargetsLive = true });

        // The slide of 960 by 540 points is a quarter as large in the frame.
        Matrix3x2 matrix = page.Commands(Opcode.DrawList).Single().AsDrawList(page.DisplayList.Payloads).Transform;
        Assert.AreEqual(0.25f, matrix.M11, 1e-5f);
        Assert.AreEqual(0.25f, matrix.M22, 1e-5f);
        Assert.AreEqual(new Vector2(10, 20), matrix.Translation);
        Assert.AreEqual(0, ObjectTestScene.Count(page, Opcode.DrawImage));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void ACycle_IsCutWithTheStoredImage()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        _ = AddZoom(scene, 0, 1);
        _ = AddZoom(scene, 1, 0);

        ScenePage page = scene.BuildSlide(0, new RenderOptions { RenderZoomTargetsLive = true });

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.DrawList));
        Assert.AreEqual(1, page.DisplayList.Resources.SubLists.AsSpan().ToArray().Sum(static list => list.Commands.ToArray().Count(static command => command.Opcode == Opcode.DrawImage)));
        scene.Sink.AssertCodes("PS2408");
    }

    [TestMethod]
    public void AZoomInAZoom_IsCutAtTheDepthOfTheLimits()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        _ = AddZoom(scene, 0, 1);
        _ = AddZoom(scene, 1, 2);
        var options = new RenderOptions { RenderZoomTargetsLive = true };

        _ = scene.BuildSlide(0, options with { Limits = options.Limits with { MaxZoomDepth = 2 } });
        scene.Sink.AssertNone();

        ScenePage page = scene.BuildSlide(0, options);

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.DrawList));
        scene.Sink.AssertCodes("PS2408");
    }
}
