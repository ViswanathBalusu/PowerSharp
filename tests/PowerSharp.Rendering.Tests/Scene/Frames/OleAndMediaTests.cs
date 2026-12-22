// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

/// <summary>OLE previews, media posters and the audio icon (T24.07.04, FR-SCN-231 to 233).</summary>
[TestClass]
public sealed class OleAndMediaTests
{
    private static readonly Uri s_link = new("https://example.invalid/media.bin");

    [TestMethod]
    public void OlePreview_IsScaledToTheFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var ole = new OleObjectFrame(new LinkedOle(s_link, UpdateAutomatically: false))
        {
            Preview = new PictureFill(new Blip(PictureScene.AddImage(scene))),
        };
        _ = FrameScene.Add(scene.Presentation.Slides[0], ole, x: 10, y: 20, width: 200, height: 100);

        ScenePage page = scene.BuildSlide(0);

        GradientScene.AssertMatrix(new Matrix3x2(200, 0, 0, 100, 10, 20), PictureScene.ImageToPage(page));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void VideoPoster_KeepsItsCrop()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var video = new VideoFrame(new LinkedMedia(s_link))
        {
            Fill = new PictureFill(new Blip(PictureScene.AddImage(scene)), PictureScene.Percent(10, 0, 0, 0), new StretchMode(null)),
        };
        _ = FrameScene.Add(scene.Presentation.Slides[0], video, x: 0, y: 0, width: 90, height: 50);

        ScenePage page = scene.BuildSlide(0);

        // The left tenth of the picture is cut off, and the rest fills the frame.
        GradientScene.AssertMatrix(new Matrix3x2(90, 0, 0, 50, 0, 0), PictureScene.ImageToPage(page));
        var image = (ImageResource)page.DisplayList.Resources.Images[new ImageId(0)];
        Assert.AreEqual(0.1f, image.Crop.X, 1e-4f);
    }

    [TestMethod]
    public void AudioWithoutPoster_DrawsTheIconInTheMiddle()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = FrameScene.Add(scene.Presentation.Slides[0], new AudioFrame(new LinkedMedia(s_link)), x: 10, y: 20, width: 200, height: 100);

        ScenePage page = scene.BuildSlide(0);

        Command draw = page.DisplayList.Commands.ToArray().Single(command => command.Opcode == Opcode.DrawList);
        Matrix3x2 transform = draw.AsDrawList(page.DisplayList.Payloads).Transform;
        Assert.AreEqual(new Vector2(60, 20), Vector2.Transform(Vector2.Zero, transform));
        Assert.AreEqual(new Vector2(160, 120), Vector2.Transform(new Vector2(100, 100), transform));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void LinkedPosterWithoutResolver_DrawsThePlaceholder()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var video = new VideoFrame(new LinkedMedia(s_link)) { Fill = new PictureFill(new Blip(link: new Uri("file:///poster.png"))) };
        _ = FrameScene.Add(scene.Presentation.Slides[0], video);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("FillPath StrokePath FillPath", FrameScene.Order(page));
        scene.Sink.AssertCodes("PS1405");
    }
}
