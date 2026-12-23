// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>Zoom images and links (T15.15.04, RR-MED-007, 008, 017).</summary>
[TestClass]
public sealed class ZoomRendererTests
{
    [TestMethod]
    public void SlideZoom_DrawsItsImage_WithALinkToTheTarget()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        SlideZoomFrame zoom = scene.Presentation.Slides[0].Shapes.Shapes.AddSlideZoom(scene.Presentation.Slides[1], TestSceneEnvironment.Box(10, 20, 160, 90));
        zoom.Image = ObjectTestScene.Picture(scene);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.DrawImage));
        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.Link));
    }

    [TestMethod]
    public void SummaryZoom_DrawsEveryItemAndLinksItToTheFirstSlideOfItsSection()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        Presentation presentation = scene.Presentation;
        Section first = presentation.Sections.Add("First", presentation.Slides[1]);
        Section second = presentation.Sections.Add("Second", presentation.Slides[2]);
        SummaryZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.AddSummaryZoom([first, second], TestSceneEnvironment.Box(0, 0, 400, 200));
        foreach (SummaryZoomItem item in zoom.Items)
        {
            item.Image = ObjectTestScene.Picture(scene);
        }

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(2, ObjectTestScene.Count(page, Opcode.DrawImage));
        Assert.AreEqual(2, ObjectTestScene.Count(page, Opcode.Link));
    }
}
