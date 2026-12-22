// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Thumbnails;

/// <summary>The image of a single shape of every kind is the region of its slide (FR-SCN-380, FR-SCN-383).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapePageRegionTests
{
    /// <summary>One pixel is one point. Every frame is 200 × 100 points at (300, 200), so that turned by 90° it is 100 × 200 points at (350, 150).</summary>
    [TestMethod]
    [Requirement("FR-SCN-380")]
    [Requirement("FR-SCN-383")]
    [DataRow("box", 0)]
    [DataRow("box", 90)]
    [DataRow("group", 0)]
    [DataRow("group", 90)]
    [DataRow("group in a group", 0)]
    [DataRow("group in a group", 90)]
    [DataRow("SmartArt", 0)]
    [DataRow("SmartArt", 90)]
    [DataRow("SmartArt in a group", 0)]
    [DataRow("SmartArt in a group", 90)]
    [DataRow("table", 0)]
    [DataRow("OLE", 0)]
    [DataRow("OLE", 90)]
    [DataRow("video", 0)]
    [DataRow("video", 90)]
    [DataRow("audio", 0)]
    public void TheImageOfAShape_IsTheRegionOfTheSlide(string kind, int degrees)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Slide slide = scene.Presentation.Slides[0];
        Shape shape = Add(kind, scene, slide);
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(degrees) };
        var raster = new RasterOptions { Dpi = 72 };
        using RenderedImage whole = slide.RenderToImage(raster);

        using RenderedImage sameSize = shape.RenderToImage(new ShapeImageOptions { Bounds = ShapeImageBounds.Slide, IncludeBackground = true, Raster = raster });
        using RenderedImage alone = shape.RenderToImage(new ShapeImageOptions { Bounds = ShapeImageBounds.Frame, IncludeBackground = true, Raster = raster });

        Assert.IsGreaterThan(500, CountInk(whole));
        AssertRegion(whole, sameSize, 0, 0, 960, 540);

        // A SmartArt frame of its own ignores its rotation, on the slide as well.
        (int x, int y, int width, int height) = degrees == 90 && kind != "SmartArt" ? (350, 150, 100, 200) : (300, 200, 200, 100);
        AssertRegion(whole, alone, x, y, width, height);
    }

    /// <summary>The drawing reaches 60 points to the left of the frame and 40 below it. The slide shows it, and so does the page with the appearance.</summary>
    [TestMethod]
    [Requirement("FR-SCN-381")]
    public void ASmartArtDrawing_IsNotCutOffAtItsFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        SmartArtFrame frame = AddSmartArt(slide, TestSceneEnvironment.Box(-60, 20, 100, 120));
        var raster = new RasterOptions { Dpi = 72 };
        using RenderedImage whole = slide.RenderToImage(raster);

        using RenderedImage alone = frame.RenderToImage(new ShapeImageOptions { Bounds = ShapeImageBounds.Appearance, IncludeBackground = true, Raster = raster });

        AssertRegion(whole, alone, 240, 200, 260, 140);
    }

    private static Shape Add(string kind, TestSceneEnvironment scene, Slide slide)
    {
        switch (kind)
        {
            case "box":
                return AddBox(slide, 300, 200, 200, 100);
            case "group":
                return slide.Shapes.Group([AddBox(slide, 300, 200, 80, 40), AddBox(slide, 420, 260, 80, 40)]);
            case "group in a group":
                GroupShape inner = slide.Shapes.Group([AddBox(slide, 300, 200, 80, 40), AddBox(slide, 400, 220, 40, 40)]);
                return slide.Shapes.Group([inner, AddBox(slide, 420, 260, 80, 40)]);
            case "SmartArt":
                return AddSmartArt(slide, TestSceneEnvironment.Box(10, 20, 80, 40));
            case "SmartArt in a group":
                return slide.Shapes.Group([AddSmartArt(slide, TestSceneEnvironment.Box(10, 20, 80, 40)), AddBox(slide, 480, 200, 20, 20)]);
            case "table":
                Table table = FrameScene.Add(slide, new Table([Length.FromPoints(120), Length.FromPoints(80)], [Length.FromPoints(40), Length.FromPoints(60)]), 300, 200, 200, 100);
                _ = TableTestDeck.Write(table[0, 0], "Head");
                table[1, 1].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0, 128, 0));
                return table;
            case "OLE":
                var ole = new OleObjectFrame(new LinkedOle(new Uri("https://example.invalid/media.bin"), UpdateAutomatically: false)) { Preview = Picture(scene) };
                return FrameScene.Add(slide, ole, 300, 200, 200, 100);
            case "video":
                return FrameScene.Add(slide, new VideoFrame(new LinkedMedia(new Uri("https://example.invalid/media.bin"))) { Fill = Picture(scene) }, 300, 200, 200, 100);
            default:
                return FrameScene.Add(slide, new AudioFrame(new LinkedMedia(new Uri("https://example.invalid/media.bin"))), 300, 200, 200, 100);
        }
    }

    private static PictureFill Picture(TestSceneEnvironment scene)
    {
        return new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null));
    }

    private static AutoShape AddBox(Slide slide, double x, double y, double width, double height)
    {
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.RightTriangle, TestSceneEnvironment.Box(x, y, width, height));
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 0, 0));
        box.Format.Line = new LineProperties { Fill = Fill.None };
        return box;
    }

    private static SmartArtFrame AddSmartArt(Slide slide, Rect2D box)
    {
        SmartArtFrame frame = FrameScene.Add(slide, new SmartArtFrame(), 300, 200, 200, 100);
        var properties = new SmartArtShapeProperties
        {
            Transform = new DeclaredTransform(box.Location, box.Size, null, null, null),
            Geometry = new PresetGeometry(PresetShape.RightTriangle, []),
        };
        properties.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 200));
        frame.Diagram.LoadDrawing(new SmartArtDrawing([new SmartArtDrawingShape("{1}", "one", properties)]));
        return frame;
    }

    private static int CountInk(RenderedImage image)
    {
        int count = 0;
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.Pixels.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                count += row[4 * x] + row[(4 * x) + 1] + row[(4 * x) + 2] < 700 ? 1 : 0;
            }
        }

        return count;
    }

    private static void AssertRegion(RenderedImage slide, RenderedImage shape, int left, int top, int width, int height)
    {
        Assert.AreEqual((width, height), (shape.Width, shape.Height));
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> expected = slide.Pixels.GetRowSpan(top + y).Slice(4 * left, 4 * width);
            ReadOnlySpan<byte> actual = shape.Pixels.GetRowSpan(y)[..(4 * width)];
            for (int i = 0; i < expected.Length; i++)
            {
                // Edges of other sub-pixel sums differ a little.
                if (Math.Abs(expected[i] - actual[i]) > 8)
                {
                    Assert.Fail($"({i / 4}, {y}) of {width} × {height}: {expected[i]} on the slide and {actual[i]} alone.");
                }
            }
        }
    }
}
