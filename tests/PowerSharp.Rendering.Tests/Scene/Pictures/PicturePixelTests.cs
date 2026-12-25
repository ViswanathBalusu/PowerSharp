// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Backends;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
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

    /// <summary>Measured in PowerPoint: the line of a picture lies outside of its frame, that of a shape with a picture fill on its edge.</summary>
    [TestMethod]
    [Requirement("FR-SCN-099")]
    public void TheLineOfAPicture_LiesOutsideOfItsFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference image = scene.Presentation.Images.Add(CreatePng()).Reference;
        var fill = new PictureFill(new Blip(image), mode: new StretchMode(null));
        LineProperties line = new(Length.FromPoints(12), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), alignment: PenAlignment.Inset);
        PictureFrame picture = PictureScene.AddPicture(scene, fill, 30, 40, 100, 50);
        picture.Format.Line = line;
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 230, 40, 100, 50);
        box.Format.Fill = fill;
        box.Format.Line = line with { Alignment = PenAlignment.Center };

        using RasterIsland pixels = Render(scene);

        Assert.AreEqual((255, 0, 0, 255), At(pixels, 31, 60), "inside of the frame");
        Assert.AreEqual((0, 0, 0, 255), At(pixels, 28, 60));
        Assert.AreEqual((0, 0, 0, 255), At(pixels, 19, 60), "12 points outside of it");
        Assert.AreEqual((255, 255, 255, 255), At(pixels, 16, 60));
        Assert.AreEqual((0, 0, 0, 255), At(pixels, 234, 60));
        Assert.AreEqual((255, 255, 255, 255), At(pixels, 222, 60));
    }

    /// <summary>
    /// The blur of a blip is a Gaussian of sigma radius / 2 of what is drawn (spec 10 section 6.14). At 72 DPI a pixel is a point, so with a radius of
    /// 6 points the pixel 1.5 points outside of the left edge is covered by Phi(-0.5) = 0.309 of the picture: red over white gives green and blue
    /// 255 x 0.691 = 176. A blur that does not grow stays inside of the frame.
    /// </summary>
    [TestMethod]
    [Requirement("FR-IMG-633")]
    [DataRow(true, 176)]
    [DataRow(false, 255)]
    public void TheBlurOfAPicture_IsDrawn(bool grow, int outside)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference image = scene.Presentation.Images.Add(CreatePng()).Reference;
        var blip = new Blip(image, effects: [new Formatting.BlurImageEffect(Length.FromPoints(6), grow)]);
        _ = PictureScene.AddPicture(scene, new PictureFill(blip, mode: new StretchMode(null)), 20, 30, 200, 100);

        using RasterIsland pixels = Render(scene);

        (int r, int g, int b, _) = At(pixels, 18, 80);
        Assert.AreEqual(255, r, 2);
        Assert.AreEqual(outside, g, 8);
        Assert.AreEqual(outside, b, 8);

        // Where red meets blue at x = 120, each is about half.
        (r, _, b, _) = At(pixels, 119, 80);
        Assert.AreEqual(255 * 0.566, r, 10);
        Assert.AreEqual(255 * 0.434, b, 10);
        Assert.AreEqual((255, 0, 0, 255), At(pixels, 60, 80), "far from every edge");
    }

    /// <summary>A fill overlay in the blip paints over the picture; measured in PowerPoint, "over" is the mode overlay.</summary>
    [TestMethod]
    [Requirement("FR-IMG-633")]
    [DataRow(Formatting.BlendMode.Over, 255, 0, 0)]
    [DataRow(Formatting.BlendMode.Screen, 255, 128, 0)]
    public void AFillOverlayOfABlip_BlendsWithThePicture(Formatting.BlendMode mode, int red, int green, int blue)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference image = scene.Presentation.Images.Add(CreatePng()).Reference;
        var blip = new Blip(image, effects: [new Formatting.FillOverlayImageEffect(Fill.Solid(ColorSpec.FromSrgb(0, 128, 0)), mode)]);
        _ = PictureScene.AddPicture(scene, new PictureFill(blip, mode: new StretchMode(null)), 20, 30, 200, 100);

        using RasterIsland pixels = Render(scene);

        (int r, int g, int b, _) = At(pixels, 60, 80);
        Assert.AreEqual(red, r, 2);
        Assert.AreEqual(green, g, 2);
        Assert.AreEqual(blue, b, 2);
    }

    /// <summary>The path of a geometry darkens or lightens the pixels of a picture as it does a color (RR-SHP-005): red moves by 102/255 or 50/255 to black or white.</summary>
    [TestMethod]
    [Requirement("RR-SHP-005")]
    [DataRow(PathFillMode.Normal, 255, 0)]
    [DataRow(PathFillMode.Darken, 153, 0)]
    [DataRow(PathFillMode.DarkenLess, 205, 0)]
    [DataRow(PathFillMode.Lighten, 255, 102)]
    [DataRow(PathFillMode.LightenLess, 255, 50)]
    public void ThePathOfAGeometry_ChangesThePixelsOfAPicture(PathFillMode mode, int red, int others)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference image = scene.Presentation.Images.Add(CreatePng()).Reference;
        var size = Length.FromPoints(100);
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 20, 30, 200, 100);
        box.Geometry = CustomGeometry.CreateBuilder().BeginPath(size, size, mode)
            .MoveTo(default, default).LineTo(size, default).LineTo(size, size).LineTo(default, size).Close().EndPath().Build();
        box.Format.Fill = new PictureFill(new Blip(image), mode: new StretchMode(null));

        using RasterIsland pixels = Render(scene);

        (int r, int g, int b, int a) = At(pixels, 60, 80);
        Assert.AreEqual(red, r, 1);
        Assert.AreEqual(others, g, 1);
        Assert.AreEqual(others, b, 1);
        Assert.AreEqual(255, a);
    }

    /// <summary>The colors follow from the formulas of W3C Compositing and Blending; PowerPoint draws <c>over</c> with the mode "overlay".</summary>
    [TestMethod]
    [Requirement("FR-SCN-181")]
    [DataRow(Formatting.BlendMode.Multiply, 79, 98, 0)]
    [DataRow(Formatting.BlendMode.Darken, 128, 128, 0)]
    [DataRow(Formatting.BlendMode.Lighten, 157, 195, 230)]
    [DataRow(Formatting.BlendMode.Over, 157, 195, 205)]
    public void FillOverlay_BlendsWithTheFillAndNotWithTheLine(Formatting.BlendMode mode, int red, int green, int blue)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 30, 40, 100, 50);
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(157, 195, 230));
        box.Format.Line = LineProperties.Solid(ColorSpec.FromSrgb(192, 0, 0), Length.FromPoints(12));
        box.Format.Effects = new EffectList(FillOverlay: new FillOverlay(Fill.Solid(ColorSpec.FromSrgb(128, 128, 0)), mode));

        using RasterIsland pixels = Render(scene);

        (int r, int g, int b, _) = At(pixels, 80, 65);
        Assert.AreEqual(red, r, 1);
        Assert.AreEqual(green, g, 1);
        Assert.AreEqual(blue, b, 1);
        Assert.AreEqual((192, 0, 0, 255), At(pixels, 27, 65));
    }

    /// <summary>A picture fill in an overlay is laid out as the fill of the shape is; without a fill nothing is drawn.</summary>
    [TestMethod]
    [Requirement("FR-SCN-181")]
    public void FillOverlay_WithAPicture_ShowsItsImage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference image = scene.Presentation.Images.Add(CreatePng()).Reference;
        var effects = new EffectList(FillOverlay: new FillOverlay(new PictureFill(new Blip(image), mode: new StretchMode(null)), Formatting.BlendMode.Multiply));
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 30, 40, 100, 50);
        AutoShape hollow = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "hollow", 230, 40, 100, 50);
        (box.Format.Fill, hollow.Format.Fill) = (Fill.Solid(ColorSpec.FromSrgb(255, 128, 255)), Fill.None);
        (box.Format.Line, hollow.Format.Line) = (new LineProperties(fill: Fill.None), new LineProperties(fill: Fill.None));
        (box.Format.Effects, hollow.Format.Effects) = (effects, effects);

        using RasterIsland pixels = Render(scene);

        Assert.AreEqual((255, 0, 0, 255), At(pixels, 50, 65));
        Assert.AreEqual((0, 0, 255, 255), At(pixels, 110, 65));
        Assert.AreEqual((255, 255, 255, 255), At(pixels, 280, 65));
    }

    private static RasterIsland Render(TestSceneEnvironment scene)
    {
        using RenderSession session = scene.NewSession();
        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
        var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = session.ImageMaterializer });
        return backend.Render(IslandRequest.ForPage(page.DisplayList, new RectangleF(0, 0, 400, 200), 72), CancellationToken.None);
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
