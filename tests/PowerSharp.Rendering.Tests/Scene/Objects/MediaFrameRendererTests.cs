// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Media;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>Video posters, audio icons and hidden media (T15.15.02, RR-MED-001 to 003).</summary>
[TestClass]
public sealed class MediaFrameRendererTests
{
    [TestMethod]
    public void Poster_IsDrawnAsAPicture_AndNoControls()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var video = new VideoFrame(new LinkedMedia(ObjectTestScene.Link)) { Fill = ObjectTestScene.Picture(scene) };
        _ = FrameScene.Add(scene.Presentation.Slides[0], video);

        ScenePage page = scene.BuildSlide(0);

        _ = Assert.ContainsSingle(page.Paints<ImagePaint>());
        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.FillPath));
    }

    [TestMethod]
    public void HideWhenNotPlaying_IsOmittedOnlyForASlideShow()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AudioFrame audio = slide.Shapes.Shapes.AddAudio(new ReadOnlyMemory<byte>([0x49, 0x44, 0x33, 3, 0, 0, 0, 0, 0, 0]), TestSceneEnvironment.Box(10, 10, 40, 40), "audio/mpeg");
        audio.Playback = audio.Playback with { HideWhenNotPlaying = true };

        int shown = scene.BuildSlide(0).DisplayList.Commands.Length;
        int show = scene.BuildSlide(0, new RenderOptions { SlideShowSemantics = true }).DisplayList.Commands.Length;

        Assert.IsGreaterThan(show, shown);
        Assert.AreEqual(0, ObjectTestScene.Count(scene.BuildSlide(0, new RenderOptions { SlideShowSemantics = true }), Opcode.DrawList));
    }
}
