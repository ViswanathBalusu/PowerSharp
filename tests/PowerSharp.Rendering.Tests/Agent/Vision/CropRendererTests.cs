// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Images of one element (T38.05.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-173")]
public sealed class CropRendererTests
{
    [TestMethod]
    public void ACrop_FillsTheBudgetWithTheElementAndItsPadding()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = VisionScene.AddBox(scene.Presentation.Slides[0], "red", 300, 200, 200, 100);

        VisionImage image = scene.Render(new VisionRenderOptions { Crop = ElementRef.Of(box), Marks = false });

        Assert.IsTrue(image.Width <= 1568 && (long)image.Width * image.Height is > 1_140_000 and <= 1_150_000, $"{image.Width}x{image.Height}");
        PixelBounds bounds = image.Marks.Entries[0].Bounds;
        int[] paddings = [bounds.X, bounds.Y, image.Width - bounds.Right, image.Height - bounds.Bottom];
        Assert.IsTrue(paddings.All(static padding => padding is 15 or 16), string.Join(',', paddings));
        using RasterImage pixels = VisionScene.Decode(image);
        Assert.AreEqual((255, 0, 0), VisionScene.Pixel(pixels, bounds.X + 1, bounds.Y + 1));
        Assert.AreEqual((255, 0, 0), VisionScene.Pixel(pixels, bounds.Right - 2, bounds.Bottom - 2));
        Assert.AreEqual((255, 255, 255), VisionScene.Pixel(pixels, bounds.X - 2, bounds.Y + 20));
    }

    [TestMethod]
    public void ACrop_EndsAtTheEdgesOfTheSlide()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = VisionScene.AddBox(scene.Presentation.Slides[0], "red", -50, -50, 150, 150);

        VisionImage image = scene.Render(new VisionRenderOptions { Crop = ElementRef.Of(box) });

        Assert.AreEqual((0f, 0f), (image.Region.X, image.Region.Y));
        Assert.IsTrue(image.Region.Right is > 100 and < 104);
        Assert.IsLessThan(0, image.Marks.Entries[0].Bounds.X);
        Assert.IsTrue(image.Marks.Entries[0].Badge is { X: >= 0, Y: >= 0 });
    }

    [TestMethod]
    public void AParagraph_ShowsItsShape()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = VisionScene.AddBox(scene.Presentation.Slides[0], "red", 300, 200, 200, 100);
        box.TextBody!.SetText("Text");
        var shape = ElementRef.Of(box);

        VisionImage ofText = scene.Render(new VisionRenderOptions { Crop = ElementRef.Of(box.TextBody.Paragraphs[0]) });
        VisionImage ofShape = scene.Render(new VisionRenderOptions { Crop = shape });

        Assert.IsTrue(ofText.Data.Span.SequenceEqual(ofShape.Data.Span));
    }

    [TestMethod]
    public void WhatIsNotOnTheSlide_IsRefused()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        AutoShape other = VisionScene.AddBox(scene.Presentation.Slides[1], "other", 0, 0, 10, 10);
        AutoShape outside = VisionScene.AddBox(scene.Presentation.Slides[0], "outside", 3000, 0, 10, 10);

        _ = Assert.Throws<ArgumentException>(() => scene.Render(new VisionRenderOptions { Crop = ElementRef.Of(other) }));
        _ = Assert.Throws<ArgumentException>(() => scene.Render(new VisionRenderOptions { Crop = ElementRef.Of(outside) }));
    }
}
