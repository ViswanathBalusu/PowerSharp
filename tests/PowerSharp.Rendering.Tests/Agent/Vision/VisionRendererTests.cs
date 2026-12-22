// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Slides rendered for vision models (T38.05.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class VisionRendererTests
{
    [TestMethod]
    [Requirement("FR-AIX-060")]
    [Requirement("FR-AIX-170")]
    public void AnImage_SaysWhatItShows()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = VisionScene.AddBox(scene.Presentation.Slides[0], "red", 480, 270, 480, 270);

        VisionImage image = scene.Render();

        Assert.AreEqual((1429, 804, "image/png"), (image.Width, image.Height, image.MediaType));
        Assert.AreEqual(1429f / 960f, image.Scale);
        Assert.AreEqual(scene.Presentation.Version, image.DeckVersion);
        Assert.AreEqual("slide:" + scene.Presentation.Slides[0].Id, image.Slide!.ToString());
        using RasterImage pixels = VisionScene.Decode(image);
        Assert.AreEqual((1429, 804), (pixels.Width, pixels.Height));
        Assert.AreEqual((255, 0, 0), VisionScene.Pixel(pixels, 1100, 600));
        Assert.AreEqual((255, 255, 255), VisionScene.Pixel(pixels, 300, 200));
    }

    [TestMethod]
    [Requirement("FR-AIX-170")]
    public void Jpeg_FollowsTheQuality()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = VisionScene.AddBox(scene.Presentation.Slides[0], "red", 100, 100, 300, 200);

        VisionImage good = scene.Render(new VisionRenderOptions { Format = VisionImageFormat.Jpeg });
        VisionImage small = scene.Render(new VisionRenderOptions { Format = VisionImageFormat.Jpeg, JpegQuality = 20 });

        Assert.AreEqual("image/jpeg", good.MediaType);
        CollectionAssert.AreEqual(new byte[] { 0xFF, 0xD8, 0xFF }, good.Data[..3].ToArray());
        Assert.IsLessThan(good.Data.Length, small.Data.Length);
    }

    [TestMethod]
    [Requirement("FR-AIX-060")]
    public void TheSameSlide_GivesTheSameBytesAndIsNotChanged()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = VisionScene.AddBox(scene.Presentation.Slides[0], "red", 100, 100, 300, 200);
        long version = scene.Presentation.Version;

        VisionImage first = scene.Render();
        VisionImage second = scene.Render();

        Assert.IsTrue(first.Data.Span.SequenceEqual(second.Data.Span));
        Assert.AreEqual(first.Marks.ToJson(), second.Marks.ToJson());
        Assert.AreEqual(version, scene.Presentation.Version);
    }
}
