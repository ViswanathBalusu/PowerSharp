// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>
/// The debug marks of vision renders (RR-SHP-018, T09.26.03). A green rounded rectangle at (60, 60) and one at (60, 300), each 160 by 100 points, on a
/// slide 960 points wide: their left edges share a guide.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-SHP-018")]
public sealed class ShapeDebugMarksTests
{
    [TestMethod]
    public void WhenAsked_SitesHandlesAndGuidesAreDrawn()
    {
        using TestSceneEnvironment scene = CreateDeck();

        VisionImage image = scene.Render(new VisionRenderOptions { Marks = false, DebugMarks = true });

        using RasterImage pixels = VisionScene.Decode(image);
        double scale = pixels.Width / 960.0;

        // The connection site in the middle of the left edge of the first box.
        Assert.AreEqual((209, 26, 26), VisionScene.Pixel(pixels, (int)(60 * scale), (int)(110 * scale)));

        // The adjust handle of the corner radius: 16.667% of the shorter side along the top edge.
        Assert.AreEqual((255, 204, 0), VisionScene.Pixel(pixels, (int)((60 + 16.667) * scale), (int)(60 * scale)));

        // The guide of the left edges runs on below the boxes.
        (byte red, byte green, byte blue) = VisionScene.Pixel(pixels, (int)(60 * scale), (int)(500 * scale));
        Assert.IsTrue(green < red && green < blue, $"({red}, {green}, {blue})");
    }

    [TestMethod]
    public void WithoutAsking_NothingIsDrawn()
    {
        using TestSceneEnvironment scene = CreateDeck();

        VisionImage image = scene.Render(new VisionRenderOptions { Marks = false });

        using RasterImage pixels = VisionScene.Decode(image);
        double scale = pixels.Width / 960.0;
        Assert.AreEqual((0, 128, 0), VisionScene.Pixel(pixels, (int)(61 * scale), (int)(110 * scale)));
        Assert.AreEqual((255, 255, 255), VisionScene.Pixel(pixels, (int)(60 * scale), (int)(500 * scale)));
    }

    private static TestSceneEnvironment CreateDeck()
    {
        var scene = new TestSceneEnvironment(slides: 1);
        foreach (int y in new[] { 60, 300 })
        {
            AutoShape box = VisionScene.AddBox(scene.Presentation.Slides[0], "box " + y, 60, y, 160, 100, red: 0, green: 128);
            box.DeclaredGeometry = new PresetGeometry(PresetShape.RoundRectangle, []);
        }

        return scene;
    }
}
