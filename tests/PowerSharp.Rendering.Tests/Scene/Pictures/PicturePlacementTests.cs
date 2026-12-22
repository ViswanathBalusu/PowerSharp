// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>Where pictures are drawn (T24.05.01, FR-SCN-210, FR-SCN-213, RR-SCN-012, RR-SCN-019).</summary>
[TestClass]
public sealed class PicturePlacementTests
{
    /// <summary>The box is 200 by 100 at (20, 30). Expected: the drawn rectangle, then the source rectangle.</summary>
    [TestMethod]
    [DataRow(0, 0, 0, 0, 20, 30, 200, 100, 0, 0, 1, 1)]
    [DataRow(10, 0, 0, 0, 20, 30, 200, 100, 0.1, 0, 0.9, 1)]
    [DataRow(0, 10, 0, 0, 20, 30, 200, 100, 0, 0.1, 1, 0.9)]
    [DataRow(0, 0, 10, 0, 20, 30, 200, 100, 0, 0, 0.9, 1)]
    [DataRow(0, 0, 0, 10, 20, 30, 200, 100, 0, 0, 1, 0.9)]
    [DataRow(-25, 0, 0, 0, 60, 30, 160, 100, 0, 0, 1, 1)] // The picture covers 1 of 1.25 parts, behind a padding of 40.
    [DataRow(-100, 0, 50, 50, 153.3333, 30, 66.6667, 100, 0, 0, 0.5, 0.5)] // 1.5 parts of 133.33, of which the first is padding.
    public void Crop_GivesTheDrawnPart(int left, int top, int right, int bottom, double x, double y, double width, double height, double sourceX, double sourceY, double sourceWidth, double sourceHeight)
    {
        var placement = PicturePlacement.Of(new RectangleF(20, 30, 200, 100), RelativeRect.None, PictureScene.Percent(left, top, right, bottom));

        Assert.IsFalse(placement.IsEmpty);
        GradientScene.AssertBox(sourceX, sourceY, sourceWidth, sourceHeight, placement.Source);
        GradientScene.AssertMatrix(new Matrix3x2((float)width, 0, 0, (float)height, (float)x, (float)y), placement.Transform);
    }

    [TestMethod]
    public void WholeImage_ReachesBeyondTheBoxWithACrop()
    {
        var placement = PicturePlacement.Of(new RectangleF(0, 0, 200, 100), RelativeRect.None, PictureScene.Percent(25, 0, 25, 50));

        GradientScene.AssertBox(-100, 0, 400, 200, placement.Image);
    }

    [TestMethod]
    public void Insets_ShrinkTheDestination()
    {
        var placement = PicturePlacement.Of(new RectangleF(20, 30, 200, 100), PictureScene.Percent(25, 25, 25, 25), RelativeRect.None);

        GradientScene.AssertBox(70, 55, 100, 50, placement.Destination);
        GradientScene.AssertBox(70, 55, 100, 50, placement.Visible);
    }

    [TestMethod]
    [DataRow(50, 0, 50, 0)]
    [DataRow(60, 0, 60, 0)]
    [DataRow(110, 0, -50, 0)]
    [DataRow(0, 0, 0, 100)]
    public void CropOfEverything_DrawsNothing(int left, int top, int right, int bottom)
    {
        RelativeRect crop = PictureScene.Percent(left, top, right, bottom);
        Assert.IsTrue(PicturePlacement.Of(new RectangleF(20, 30, 200, 100), RelativeRect.None, crop).IsEmpty);

        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), crop, new StretchMode(null)));

        Assert.AreEqual(string.Empty, PictureScene.Order(scene.BuildSlide(0)));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void Picture_FillThenImageThenLine_InOneLayer()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureFrame picture = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), PictureScene.Percent(-25, 0, 0, 0), new StretchMode(null)));
        picture.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 255, 0));
        picture.Format.Line = new LineProperties(Length.FromPoints(4), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));
        picture.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(255, 0, 0), Length.FromPoints(5)));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushLayer FillPath DrawImage StrokePath PopLayer", PictureScene.Order(page));
        GradientScene.AssertMatrix(new Matrix3x2(160, 0, 0, 100, 60, 30), PictureScene.ImageToPage(page));
        Assert.AreEqual(new RectangleF(16, 26, 208, 108), page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.DisplayList.Payloads).Parameters.Bounds);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void OtherGeometry_ClipsTheImage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureFrame picture = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null)));
        picture.Geometry = new PresetGeometry(PresetShape.Ellipse, []);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushClip DrawImage PopClip", PictureScene.Order(page));
        Assert.IsTrue(page.Commands(Opcode.PushClip).Single().AsPushClip().Antialias);
    }

    /// <summary>A picture that a frame cannot hold is cut at the frame.</summary>
    [TestMethod]
    public void NegativeInsets_AreClipped()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(PictureScene.Percent(-25, -25, -25, -25))));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushClip DrawImage PopClip", PictureScene.Order(page));
        GradientScene.AssertMatrix(new Matrix3x2(300, 0, 0, 150, -30, 5), PictureScene.ImageToPage(page));
    }

    [TestMethod]
    public void MissingImage_IsReportedAndMarked()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip()));

        Assert.AreEqual("FillPath StrokePath FillPath", PictureScene.Order(scene.BuildSlide(0)));
        scene.Sink.AssertCount("PS1406", 1);
    }
}
