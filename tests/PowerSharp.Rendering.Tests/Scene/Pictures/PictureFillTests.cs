// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>Picture fills of shapes and backgrounds (T24.05.03, FR-SCN-074, FR-SCN-097, FR-SCN-214).</summary>
[TestClass]
public sealed class PictureFillTests
{
    /// <summary>
    /// 100 pixels at 96 DPI are 75 points, half of it 37.5. In a box of 200 by 100 the tile at the bottom right starts at (162.5, 62.5). Two tiles of 37.5
    /// further left and up the mirrored pattern repeats, so the area starts at (162.5 − 6 × 37.5, 62.5 − 2 × 37.5).
    /// </summary>
    [TestMethod]
    public void Tile_AtTheBottomRight_Mirrored()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddShape(scene, new TileMode(default, default, Half, Half, TileFlip.XY, RectAlignment.BottomRight));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushClip FillPath PopClip", PictureScene.Order(page));
        AssertTiles(page, ImageTileMode.FlipXY, 0.5f, -62.5, -12.5);
        Assert.AreEqual(Matrix3x2.Identity, page.Paints<ImagePaint>().Single().Transform);
        scene.Sink.AssertNone();
    }

    /// <summary>Measured: the offset is not scaled; one tile before the offset the area starts outside of the box.</summary>
    [TestMethod]
    public void Tile_Offset_IsNotScaled()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddShape(scene, new TileMode(Length.FromPoints(10), Length.FromPoints(5), Half, Half, TileFlip.None, RectAlignment.TopLeft));

        AssertTiles(scene.BuildSlide(0), ImageTileMode.Tile, 0.5f, -27.5, -32.5);
    }

    [TestMethod]
    public void Tile_FromTheCorner_NeedsNoClip()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddShape(scene, TileMode.Default);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("FillPath", PictureScene.Order(page));
        AssertTiles(page, ImageTileMode.Tile, 1, 0, 0);
    }

    /// <summary>Measured with 25 % cut from the left and the right: the tile keeps the size of the whole picture and shows the middle.</summary>
    [TestMethod]
    public void Tile_OfACroppedPicture_KeepsTheFullSize()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddShape(scene, TileMode.Default);
        shape.Format.Fill = ((PictureFill)shape.Format.Fill!) with { SourceRect = PictureScene.Percent(25, 0, 25, 0) };

        ScenePage page = scene.BuildSlide(0);

        ImagePaint paint = page.Paints<ImagePaint>().Single();
        Assert.AreEqual((2f, 1f), (paint.ScaleX, paint.ScaleY), "Half of the picture, twice as wide.");
    }

    /// <summary>Measured with −25 % at the left and tiles of 75 by 37.5 points: a tile every 60 points, the first at 15.</summary>
    [TestMethod]
    public void Tile_WithANegativeCrop_HasNoGaps()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddShape(scene, TileMode.Default);
        shape.Format.Fill = ((PictureFill)shape.Format.Fill!) with { SourceRect = PictureScene.Percent(-25, 0, 0, 0) };

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(0.8f, page.Paints<ImagePaint>().Single().ScaleX, 1e-6f);
        Assert.AreEqual(-45f, FillBounds(page).X, 1e-3f);
    }

    /// <summary>A shape turned by 90° whose fill does not turn: tiles start at the corner of the upright rectangle around it.</summary>
    [TestMethod]
    public void Tile_ThatDoesNotTurn_IsAlignedOnThePage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddShape(scene, TileMode.Default);
        shape.Format.Fill = ((PictureFill)shape.Format.Fill!) with { RotateWithShape = false };
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(90) };

        ScenePage page = scene.BuildSlide(0);

        Matrix3x2 toPage = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out _);
        Matrix3x2 current = page.Commands(Opcode.PushTransform).Last().AsPushTransform(page.DisplayList.Payloads).Transform;
        GradientScene.AssertMatrix(Matrix3x2.Identity, current * toPage);
        Assert.AreEqual(Matrix3x2.Identity, page.Paints<ImagePaint>().Single().Transform, "the first tile is placed against the bounds in the current space");
        Vector2 corner = FillPath(page).Points[0];
        GradientScene.AssertPoint(70, -20, new PointF(corner.X, corner.Y));
    }

    /// <summary>Measured: PowerPoint tiles when the file says neither <c>a:stretch</c> nor <c>a:tile</c>.</summary>
    [TestMethod]
    public void WithoutAMode_ThePictureIsTiled()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddShape(scene, null);

        AssertTiles(scene.BuildSlide(0), ImageTileMode.Tile, 1, 0, 0);
    }

    [TestMethod]
    public void Stretch_IsClippedToTheShape()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddShape(scene, new StretchMode(PictureScene.Percent(25, 0, 0, 0)), PresetShape.Ellipse);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushClip DrawImage PopClip", PictureScene.Order(page));
        GradientScene.AssertMatrix(new Matrix3x2(150, 0, 0, 100, 70, 30), PictureScene.ImageToPage(page));
        Path clip = page.DisplayList.Resources.Paths[page.Commands(Opcode.PushClip).Single().AsPushClip().Path];
        GradientScene.AssertBox(0, 0, 200, 100, clip.Bounds);
        CollectionAssert.Contains(clip.Verbs.ToArray(), PathVerb.CubicTo);
    }

    /// <summary>Measured: a picture that does not turn is upright and covers the upright rectangle around the turned shape.</summary>
    [TestMethod]
    public void Stretch_ThatDoesNotTurn_CoversTheUprightRectangle()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddShape(scene, new StretchMode(null));
        shape.Format.Fill = ((PictureFill)shape.Format.Fill!) with { RotateWithShape = false };
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(90), FlipHorizontal = true };

        ScenePage page = scene.BuildSlide(0);

        GradientScene.AssertMatrix(new Matrix3x2(100, 0, 0, 200, 70, -20), PictureScene.ImageToPage(page));
        Assert.HasCount(1, page.Commands(Opcode.PushClip));
    }

    [TestMethod]
    public void Background_IsStretchedOverThePage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.Slides[0].Background.Properties = new BackgroundProperties(
            new PictureFill(new Blip(PictureScene.AddImage(scene), effects: [new GrayscaleEffect()]), mode: new StretchMode(null)));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("BeginArtifact DrawImage EndArtifact", PictureScene.Order(page));
        DrawImageView draw = page.Commands(Opcode.DrawImage).Single().AsDrawImage(page.DisplayList.Payloads);
        GradientScene.AssertMatrix(new Matrix3x2(960, 0, 0, 540, 0, 0), draw.Transform);
        Assert.AreEqual(1, ((ImageResource)page.DisplayList.Resources.Images[draw.Image]).Effects.Count);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void MissingImage_IsReported()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AddShape(scene, null).Format.Fill = new PictureFill(new Blip());

        Assert.AreEqual(string.Empty, PictureScene.Order(scene.BuildSlide(0)));
        scene.Sink.AssertCount("PS2405", 1);
        scene.Sink.AssertArgument("PS2405", "contributor", "picture fill");
        scene.Sink.AssertArgument("PS2405", "exception", "none");
    }

    private static Ratio Half { get; } = new(50_000);

    private static AutoShape AddShape(TestSceneEnvironment scene, PictureFillMode? mode, PresetShape preset = PresetShape.Rectangle)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(20, 30, 200, 100));
        shape.Format.Fill = new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: mode, dpi: 192);
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    /// <summary>Checks the paint and where its first tile starts, which is the corner of the filled area.</summary>
    private static void AssertTiles(ScenePage page, ImageTileMode mode, float scale, double x, double y)
    {
        ImagePaint paint = page.Paints<ImagePaint>().Single();
        Assert.AreEqual((mode, ImageAlignment.TopLeft, scale, scale), (paint.TileMode, paint.Alignment, paint.ScaleX, paint.ScaleY));
        RectangleF bounds = FillBounds(page);
        GradientScene.AssertPoint(x, y, new PointF(bounds.X, bounds.Y));
        GradientScene.AssertPoint(200, 100, new PointF(bounds.Right, bounds.Bottom));
    }

    private static RectangleF FillBounds(ScenePage page)
    {
        return FillPath(page).Bounds;
    }

    private static Path FillPath(ScenePage page)
    {
        return page.DisplayList.Resources.Paths[page.Commands(Opcode.FillPath).Single().AsFillPath().Path];
    }
}
