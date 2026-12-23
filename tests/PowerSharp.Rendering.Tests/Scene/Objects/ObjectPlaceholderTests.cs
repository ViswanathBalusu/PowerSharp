// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>The placeholders of spec 15 section 6.13 (T15.15.01, RR-MED-002, FR-MED-082).</summary>
[TestClass]
public sealed class ObjectPlaceholderTests
{
    [TestMethod]
    public void Video_IsADarkRectangleWithATriangle()
    {
        ScenePage page = Draw(new VideoFrame(new LinkedMedia(ObjectTestScene.Link)));

        Assert.AreEqual(2, ObjectTestScene.Count(page, Opcode.FillPath));
        TestSceneEnvironment.AssertSnapshot(page, "video");
    }

    [TestMethod]
    public void Ole_ShowsAGlyphAndItsName()
    {
        ScenePage page = Draw(new OleObjectFrame(new LinkedOle(ObjectTestScene.Link, UpdateAutomatically: false)) { Name = "Budget" }, "PS1505");

        Assert.IsGreaterThan(0, ObjectTestScene.Count(page, Opcode.DrawGlyphRun));
        Assert.AreEqual(3, ObjectTestScene.Count(page, Opcode.StrokePath));
        TestSceneEnvironment.AssertSnapshot(page, "ole");
    }

    [TestMethod]
    public void EveryPlaceholder_IsVector()
    {
        foreach (Shape shape in new Shape[] { new AudioFrame(new LinkedMedia(ObjectTestScene.Link)), new CameraFeedFrame(null!) })
        {
            ScenePage page = Draw(shape);

            Assert.AreEqual(0, ObjectTestScene.Count(page, Opcode.DrawImage), shape.Kind.ToString());
            Assert.IsGreaterThan(0, page.DisplayList.Commands.Length, shape.Kind.ToString());
            TestSceneEnvironment.AssertSnapshot(page, shape is AudioFrame ? "audio" : "camera");
        }
    }

    private static ScenePage Draw(Shape shape, params string[] codes)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        _ = FrameScene.Add(scene.Presentation.Slides[0], shape, x: 10, y: 20, width: 200, height: 100);
        ScenePage page = scene.BuildSlide(0);
        if (codes.Length == 0)
        {
            scene.Sink.AssertNone();
        }
        else
        {
            scene.Sink.AssertCodes(codes);
        }

        return page;
    }
}
