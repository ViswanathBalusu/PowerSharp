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
using PowerSharp.Graphics.Paints;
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

    /// <summary>The frame of 200 by 100 points at (20, 30) shows the 72 by 36 points of the metafile.</summary>
    [TestMethod]
    [Requirement("FR-SCN-212")]
    public void Metafile_IsASubListScaledToTheFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, Metafile(scene));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("DrawList", PictureScene.Order(page));
        Command[] commands = page.DisplayList.Commands.ToArray();
        Matrix3x2 place = commands.Single(static command => command.Opcode == Opcode.PushTransform).AsPushTransform(page.DisplayList.Payloads).Transform;
        Matrix3x2 matrix = commands.Single(static command => command.Opcode == Opcode.DrawList).AsDrawList(page.DisplayList.Payloads).Transform * place;
        GradientScene.AssertMatrix(new Matrix3x2(200f / TestMetafile.Width, 0, 0, 100f / TestMetafile.Height, 20, 30), matrix);
        scene.Sink.AssertNone();
        using RasterIsland pixels = Render(scene, new RenderOptions());
        Assert.AreEqual((0, 255, 0), At(pixels, 60, 80));
        Assert.AreEqual((0, 0, 255), At(pixels, 180, 80));
    }

    /// <summary>A header that is cut off leaves nothing to draw, so the placeholder is seen: its fill is #F2F2F2.</summary>
    [TestMethod]
    [Requirement("FR-SCN-212")]
    [Requirement("FR-SCN-215")]
    public void DamagedMetafile_IsThePlaceholder()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, Metafile(scene, TestMetafile.Create()[..60]));

        Assert.AreEqual("FillPath FillPath StrokePath", string.Join(" ", PictureScene.Order(scene.BuildSlide(0)).Split(' ').Order()));
    }

    [TestMethod]
    [Requirement("FR-SCN-212")]
    [DataRow(true, 255)]
    [DataRow(false, 0)]
    public void SvgOfAMetafile_FollowsPreferSvg(bool preferSvg, int red)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"80\" height=\"40\"><rect width=\"80\" height=\"40\" fill=\"#FF0000\"/></svg>";
        ImageReference metafile = scene.Presentation.Images.Add(TestMetafile.Create()).Reference;
        ImageReference vector = scene.Presentation.Images.Add(Encoding.UTF8.GetBytes(Svg)).Reference;
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(metafile, svgImage: vector), mode: new StretchMode(null)));

        using RasterIsland pixels = Render(scene, new RenderOptions { PreferSvg = preferSvg });

        Assert.AreEqual((red, 255 - red, 0), At(pixels, 60, 80));
    }

    /// <summary>A QuickDraw picture of 40 by 20 points whose left half is painted red; nothing is painted in the other half.</summary>
    [TestMethod]
    [Requirement("FR-IMG-384")]
    [DataRow(false)]
    [DataRow(true)]
    public void PictureOfQuickDraw_IsDrawnLikeAMetafile(bool asImage)
    {
        byte[] data = Convert.FromHexString(
            "0000" + "0000000000140028" + "001102FF" + "0C00FFFFFFFF" + new string('0', 40) + "001AFFFF00000000" + "00310000000000140014" + "00FF");
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, Metafile(scene, data));
        var options = new RenderOptions { MetafilesAsImages = asImage };

        using RasterIsland pixels = Render(scene, options);

        Assert.AreEqual((255, 0, 0), At(pixels, 60, 80));
        Assert.AreEqual((255, 255, 255), At(pixels, 180, 80));
        Assert.AreEqual(asImage ? "DrawImage" : "DrawList", PictureScene.Order(scene.BuildSlide(0, options)));
        scene.Sink.AssertCount("PS1404", 0);
    }

    /// <summary>A cell of a hatch is 0.75 points wide on the page, whatever the size of the picture (measured in PowerPoint).</summary>
    [TestMethod]
    [Requirement("FR-SCN-212")]
    public void HatchOfAMetafile_DoesNotGrowWithThePicture()
    {
        // The first brush of the file becomes a hatched one: BS_HATCHED and HS_HORIZONTAL in its record, which starts at the 26th number.
        byte[] data = TestMetafile.Create();
        data[28 * 4] = 2;
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, Metafile(scene, data));

        ScenePage page = scene.BuildSlide(0);

        PatternPaint pattern = page.DisplayList.Resources.Paints.AsSpan().ToArray().OfType<PatternPaint>().Single();

        // A device pixel of the file is 0.72 points and the picture is drawn at 200 / 72 by 100 / 36 of its size.
        Assert.AreEqual(8f, pattern.TileRect.Width);
        Assert.AreEqual(0.75f, pattern.Transform.M11 * 0.72f * 200f / TestMetafile.Width, 1e-4f);
        Assert.AreEqual(0.75f, pattern.Transform.M22 * 0.72f * 100f / TestMetafile.Height, 1e-4f);
    }

    /// <summary>For exports that draw metafiles as pixels, the picture is an image that names its format and its crop.</summary>
    [TestMethod]
    [Requirement("FR-XPS-085")]
    [DataRow(25, "0.25 0.75")]
    [DataRow(-100, "0 1")]
    public void MetafilesAsImages_IsAnImageOfTheVisiblePart(int left, string crop)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, Metafile(scene) with { SourceRect = PictureScene.Percent(left, 0, 0, 0) });
        var options = new RenderOptions { MetafilesAsImages = true };

        ScenePage page = scene.BuildSlide(0, options);

        Assert.AreEqual("DrawImage", PictureScene.Order(page));
        var image = (Graphics.Images.ImageResource)page.DisplayList.Resources.Images.AsSpan()[0];
        Assert.AreEqual(Graphics.Images.ImageFormat.Emf, image.Format);
        Assert.AreEqual(crop, FormattableString.Invariant($"{image.Crop.X} {image.Crop.Width}"));

        // A quarter cropped: green ends at a third of 200 points. As much added as there is: the picture has the right half.
        using RasterIsland pixels = Render(scene, options);
        Assert.AreEqual((0, 255, 0), At(pixels, left > 0 ? 80 : 160, 80));
        Assert.AreEqual((0, 0, 255), At(pixels, left > 0 ? 94 : 180, 80));
        Assert.AreEqual(left > 0 ? (0, 255, 0) : (255, 255, 255), At(pixels, 30, 80));
    }

    private static PictureFill Metafile(TestSceneEnvironment scene, byte[]? data = null)
    {
        return new PictureFill(new Blip(scene.Presentation.Images.Add(data ?? TestMetafile.Create()).Reference), mode: new StretchMode(null));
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
