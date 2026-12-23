// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>OLE previews, controls, 3D models and camera feeds (T15.15.03, RR-MED-004, 005, 014, 015).</summary>
[TestClass]
public sealed class ObjectFrameRendererTests
{
    [TestMethod]
    public void Preview_IsDrawnStretched()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var ole = new OleObjectFrame(new LinkedOle(ObjectTestScene.Link, UpdateAutomatically: false)) { Preview = ObjectTestScene.Picture(scene) };
        _ = FrameScene.Add(scene.Presentation.Slides[0], ole);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.DrawImage));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void Control_DrawsItsNameOverTheShapes_AndItsPictureWhenItHasOne()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Slide slide = scene.Presentation.Slides[0];
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "below");
        ActiveXControl control = slide.Controls.AddWindowsMediaPlayer(TestSceneEnvironment.Box(10, 20, 200, 100), ObjectTestScene.Link);

        // A new control has a picture; a control of a file may have none.
        control.Fallback = null;

        ScenePage page = scene.BuildSlide(0);

        Assert.IsGreaterThan(0, ObjectTestScene.Count(page, Opcode.DrawGlyphRun), control.Name);
        Assert.AreEqual(0, ObjectTestScene.Count(page, Opcode.DrawImage));
        TestSceneEnvironment.AssertSnapshot(page, "control");

        control.Fallback = ObjectTestScene.Picture(scene);
        Assert.AreEqual(1, ObjectTestScene.Count(scene.BuildSlide(0), Opcode.DrawImage));
    }

    [TestMethod]
    public void CameraFeed_DrawsItsStoredPicture()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = FrameScene.Add(scene.Presentation.Slides[0], new CameraFeedFrame(null!) { Fill = ObjectTestScene.Picture(scene) });

        Assert.AreEqual(1, ObjectTestScene.Count(scene.BuildSlide(0), Opcode.DrawImage));
    }

    [TestMethod]
    public void Model_DrawsItsPoster_ElseTheCube()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Model3DFrame model = scene.Presentation.Slides[0].Shapes.Shapes.AddModel3D(
            new MemoryStream(Glb()), TestSceneEnvironment.Box(0, 0, 100, 100), ObjectTestScene.Picture(scene));

        Assert.AreEqual(1, ObjectTestScene.Count(scene.BuildSlide(0), Opcode.DrawImage));
        Assert.IsNotNull(model.Poster);

        model.Poster = null;
        ScenePage without = scene.BuildSlide(0);
        Assert.AreEqual(0, ObjectTestScene.Count(without, Opcode.DrawImage));
        Assert.IsGreaterThanOrEqualTo(3, ObjectTestScene.Count(without, Opcode.StrokePath));
        TestSceneEnvironment.AssertSnapshot(without, "model3d");
    }

    // The smallest binary glTF: the header and a JSON chunk with the version.
    internal static byte[] Glb()
    {
        byte[] json = System.Text.Encoding.ASCII.GetBytes("{\"asset\":{\"version\":\"2.0\"}} ");
        json = [.. json, .. Enumerable.Repeat((byte)' ', (4 - (json.Length % 4)) % 4)];
        return [.. "glTF"u8, .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(20 + json.Length), .. BitConverter.GetBytes(json.Length), .. "JSON"u8, .. json];
    }
}
