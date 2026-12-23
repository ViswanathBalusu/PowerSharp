// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>Ink strokes (T15.15.05, RR-MED-010, 011, 013).</summary>
[TestClass]
public sealed class InkRendererTests
{
    [TestMethod]
    public void Pen_IsStroked_PressureAndRectangleTipsAreFilled_HighlighterIsALayer()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk(
        [
            ObjectTestScene.Trace(ObjectTestScene.Brush(), (10, 10, null), (50, 30, null), (90, 10, null)),
            ObjectTestScene.Trace(ObjectTestScene.Brush(curve: true), (10, 50, 0.2f), (50, 70, 0.9f)),
            ObjectTestScene.Trace(ObjectTestScene.Brush(8, highlighter: true, tip: InkTip.Rectangle), (10, 90, null), (90, 90, null)),
        ]);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.StrokePath));
        Assert.AreEqual(2, ObjectTestScene.Count(page, Opcode.FillPath));
        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.PushLayer));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void OutlineOfATraceWithPressure_HasTheWidthOfThePressure()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk(
            [ObjectTestScene.Trace(ObjectTestScene.Brush(10), (100, 100, 1f), (200, 100, 1f))]);

        ScenePage page = scene.BuildSlide(0);

        // 0.244 + 1.511 at full pressure: the stroke is 17.55 points high.
        PowerSharp.Graphics.Paths.Path path = page.DisplayList.Resources.Paths[new PowerSharp.Graphics.Resources.PathId(0)];
        Assert.AreEqual(17.55, path.Bounds.Height, 0.05);
    }
}
