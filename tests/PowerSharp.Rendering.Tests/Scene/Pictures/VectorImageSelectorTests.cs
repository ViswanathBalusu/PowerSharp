// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>The choice between the SVG and the raster image of a picture (FR-SCN-212, T24.05.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class VectorImageSelectorTests
{
    // 80 by 40 pixels are 60 by 30 points; the left half is lime, the right half blue.
    private const string Halves = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"80\" height=\"40\"><rect width=\"40\" height=\"40\" fill=\"#00FF00\"/><rect x=\"40\" width=\"40\" height=\"40\" fill=\"#0000FF\"/></svg>";

    /// <summary>The frame of 200 by 100 points at (20, 30) shows 60 by 30 points, so the scale is 10/3.</summary>
    [TestMethod]
    [Requirement("FR-SCN-212")]
    [Requirement("RR-IMG-001")]
    public void PreferSvg_DrawsTheSubListScaledToTheFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, Stretched(scene, Halves));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("DrawList", PictureScene.Order(page));
        Command[] commands = page.DisplayList.Commands.ToArray();
        Matrix3x2 place = commands.Single(static command => command.Opcode == Opcode.PushTransform).AsPushTransform(page.DisplayList.Payloads).Transform;
        Matrix3x2 matrix = commands.Single(static command => command.Opcode == Opcode.DrawList).AsDrawList(page.DisplayList.Payloads).Transform * place;
        GradientScene.AssertMatrix(new Matrix3x2(200f / 60, 0, 0, 100f / 30, 20, 30), matrix);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-SCN-212")]
    [DataRow(true, 0, 255, 0)]
    [DataRow(false, 255, 0, 0)]
    public void PreferSvg_DecidesWhichPixelsAreSeen(bool preferSvg, int red, int green, int blue)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, Stretched(scene, Halves));

        using RasterIsland pixels = Render(scene, new RenderOptions { PreferSvg = preferSvg });

        Assert.AreEqual((red, green, blue), At(pixels, 60, 80));
    }

    [TestMethod]
    [Requirement("FR-SCN-212")]
    public void DamagedSvg_FallsBackToTheRasterImage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, Stretched(scene, "<svg xmlns=\"http://www.w3.org/2000/svg\" width="));

        Assert.AreEqual("DrawImage", PictureScene.Order(scene.BuildSlide(0)));
    }

    /// <summary>The effects of images work on pixels, so a picture that has some shows its raster image.</summary>
    [TestMethod]
    public void ImageEffects_AreDrawnOnTheRasterImage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureFill fill = Stretched(scene, Halves);
        _ = PictureScene.AddPicture(scene, fill with { Blip = fill.Blip.WithEffect(new GrayscaleEffect()) });

        Assert.AreEqual("DrawImage", PictureScene.Order(scene.BuildSlide(0)));
    }

    /// <summary>A crop of 50% from the left shows the blue half, and nothing of it reaches out of the frame.</summary>
    [TestMethod]
    [Requirement("FR-SCN-212")]
    public void Crop_ShowsAPartOfTheSubList()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureFill fill = Stretched(scene, Halves) with { SourceRect = PictureScene.Percent(50, 0, 0, 0) };
        _ = PictureScene.AddPicture(scene, fill, 100, 30, 100, 100);

        using RasterIsland pixels = Render(scene, new RenderOptions());

        Assert.AreEqual((0, 0, 255), At(pixels, 105, 80));
        Assert.AreEqual((255, 255, 255), At(pixels, 90, 80));
    }

    /// <summary>Two pictures of one SVG share its sub-list.</summary>
    [TestMethod]
    public void TheSameSvgTwice_IsOneSubList()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureFill fill = Stretched(scene, Halves);
        _ = PictureScene.AddPicture(scene, fill);
        _ = PictureScene.AddPicture(scene, fill, 240, 30, 100, 50);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("DrawList DrawList", PictureScene.Order(page));
        Assert.AreEqual(1, page.DisplayList.Resources.SubLists.Count);
    }

    private static PictureFill Stretched(TestSceneEnvironment scene, string svg)
    {
        ImageReference raster = scene.Presentation.Images.Add(CreateRedPng()).Reference;
        ImageReference vector = scene.Presentation.Images.Add(Encoding.UTF8.GetBytes(svg)).Reference;
        return new PictureFill(new Blip(raster, svgImage: vector), mode: new StretchMode(null));
    }

    private static byte[] CreateRedPng()
    {
        using var image = RasterImage.Create(8, 4, PixelFormat.Rgba32);
        for (int y = 0; y < 4; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 8; x++)
            {
                (row[x * 4], row[(x * 4) + 3]) = (255, 255);
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }

    private static RasterIsland Render(TestSceneEnvironment scene, RenderOptions options)
    {
        using RenderSession session = scene.NewSession(options);
        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
        var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = session.ImageMaterializer });
        return backend.Render(IslandRequest.ForPage(page.DisplayList, new RectangleF(0, 0, 400, 200), 72), CancellationToken.None);
    }

    private static (int R, int G, int B) At(RasterIsland island, int x, int y)
    {
        ReadOnlySpan<byte> pixel = island.Image.Pixels.Slice((y * island.Image.Stride) + (x * 4), 4);
        return (pixel[0], pixel[1], pixel[2]);
    }
}