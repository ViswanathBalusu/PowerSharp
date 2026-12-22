// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Backends;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>Pictures and picture fills of a deck in the pixels of a page, with the materializer of the session (T25.03.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PicturePixelTests
{
    [TestMethod]
    [Requirement("FR-RAS-138")]
    public void APictureAndATiledFill_ShowTheirImage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference image = scene.Presentation.Images.Add(CreatePng()).Reference;
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(image), mode: new StretchMode(null)), 20, 30, 200, 100);
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "tiles", 300, 30, 60, 60);
        box.Format.Fill = new PictureFill(new Blip(image), mode: TileMode.Default);

        using RenderSession session = scene.NewSession();
        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
        var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = session.ImageMaterializer });
        using RasterIsland pixels = backend.Render(IslandRequest.ForPage(page.DisplayList, new RectangleF(0, 0, 400, 200), 72), CancellationToken.None);

        // The left half of the image is red, the right half is blue.
        Assert.AreEqual((255, 0, 0, 255), At(pixels, 60, 80));
        Assert.AreEqual((0, 0, 255, 255), At(pixels, 180, 80));

        // An image of 20 pixels at 96 DPI is 15 points wide: the tiles change color every 7.5 points.
        Assert.AreEqual((255, 0, 0, 255), At(pixels, 303, 40));
        Assert.AreEqual((0, 0, 255, 255), At(pixels, 311, 40));
        Assert.AreEqual((255, 0, 0, 255), At(pixels, 318, 40));
        Assert.AreEqual((0, 0, 255, 255), At(pixels, 341, 60));
    }

    private static byte[] CreatePng()
    {
        using var image = RasterImage.Create(20, 20, PixelFormat.Rgba32);
        for (int y = 0; y < 20; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 20; x++)
            {
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = x < 10 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)255, (byte)255);
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }

    private static (int R, int G, int B, int A) At(RasterIsland island, int x, int y)
    {
        ReadOnlySpan<byte> pixel = island.Image.Pixels.Slice((y * island.Image.Stride) + (x * 4), 4);
        return (pixel[0], pixel[1], pixel[2], pixel[3]);
    }
}