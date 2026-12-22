// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using DrawnEffects = PowerSharp.Graphics.Images.Effects;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>Images of a page (T24.05.02, FR-SCN-211, RR-SCN-020).</summary>
[TestClass]
public sealed class ImageResourceFactoryTests
{
    [TestMethod]
    public void SamePicture_IsOneImage_AndAnotherCropIsASecond()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var fill = new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null));
        for (int i = 0; i < 3; i++)
        {
            _ = PictureScene.AddPicture(scene, fill, x: i * 210);
        }

        _ = PictureScene.AddPicture(scene, fill with { SourceRect = PictureScene.Percent(10, 0, 0, 0) }, y: 200);

        ScenePage page = scene.BuildSlide(0);

        CollectionAssert.AreEqual(
            new List<int> { 0, 0, 0, 1 },
            page.Commands(Opcode.DrawImage).Select(command => command.AsDrawImage(page.DisplayList.Payloads).Image.Index).ToList());
        Assert.AreEqual(2, page.DisplayList.Resources.Images.Count);
    }

    [TestMethod]
    public void Image_HasTheFactsOfTheFile()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference reference = PictureScene.AddImage(scene, 200, 100, pixelsPerMeter: 5906);

        ImageResource image = Draw(scene, new PictureFill(new Blip(reference), PictureScene.Percent(-10, 20, 30, 0), new StretchMode(null)));

        Assert.AreEqual(reference.Id, image.Source);
        Assert.AreEqual((ImageFormat.Png, new Size2I(200, 100)), (image.Format, image.PixelSize));
        Assert.AreEqual(150f, image.DpiX, 0.02f);
        Assert.AreEqual(150f, image.DpiY, 0.02f);
        GradientScene.AssertBox(0, 0.2, 0.7, 0.8, image.Crop);
        Assert.IsTrue(image.Effects.IsEmpty);
    }

    [TestMethod]
    public void Effects_KeepTheirOrderAndValues()
    {
        var red = ColorSpec.FromSrgb(255, 0, 0);
        var blue = ColorSpec.FromSrgb(0, 0, 255);
        using var scene = new TestSceneEnvironment(slides: 1);
        var blip = new Blip(PictureScene.AddImage(scene), effects:
        [
            new LuminanceEffect(new Ratio(20_000), new Ratio(-40_000)),
            new GrayscaleEffect(),
            new DuotoneEffect(red, blue),
            new AlphaModulateFixedEffect(new Ratio(50_000)),
            new HslEffect(Angle.FromDegrees(90), new Ratio(10_000), new Ratio(-10_000)),
            new BlurImageEffect(Length.FromPoints(3), Grow: false),
            new ColorChangeEffect(red, blue, useAlpha: false),
            new AlphaModulateEffect(new EffectContainer(children: [new DagImageEffect(new BiLevelEffect(new Ratio(30_000)))])),
            new FillOverlayImageEffect(Fill.Solid(blue), BlendMode.Screen),
        ]);

        ImageResource image = Draw(scene, new PictureFill(blip, mode: new StretchMode(null)));

        // The blur is not among the effects of the drawn image: it is a layer around the draw.
        var redColor = new ColorF(1, 0, 0, 1);
        var blueColor = new ColorF(0, 0, 1, 1);
        Assert.AreEqual(
            DrawnEffects.ImageEffectChain.Create(
                new DrawnEffects.LuminanceEffect(0.2f, -0.4f),
                new DrawnEffects.GrayscaleEffect(),
                new DrawnEffects.DuotoneEffect(redColor, blueColor),
                new DrawnEffects.AlphaModulateFixedEffect(0.5f),
                new DrawnEffects.HslEffect(Angle.FromDegrees(90), 0.1f, -0.1f),
                new DrawnEffects.ColorChangeEffect(redColor, blueColor, false),
                new DrawnEffects.AlphaModulateEffect(DrawnEffects.ImageEffectChain.Create(new DrawnEffects.BiLevelEffect(0.3f))),
                new DrawnEffects.FillOverlayImageEffect(new(0), Graphics.Layers.BlendMode.Screen)),
            image.Effects);
    }

    /// <summary>
    /// The faces of a cube. PowerPoint shows (132, 75, 101) at the top where the picture is (102, 32, 64), and leaves transparent pixels transparent.
    /// </summary>
    [TestMethod]
    public void PathModes_ArePartOfTheEffects()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShapeWithPicture(scene, PresetShape.Cube);

        ScenePage page = scene.BuildSlide(0);

        ColorF overlay = page.Paints<SolidPaint>().Single(static paint => paint.Color.R == 1).Color;
        Assert.AreEqual(132, 102 + ((255 - 102) * overlay.A), 0.5);
        Assert.AreEqual(101, 64 + ((255 - 64) * overlay.A), 0.8);
        Assert.AreEqual(3, page.DisplayList.Resources.Images.Count);
        Assert.HasCount(3, page.Commands(Opcode.DrawImage));
    }

    private static void AutoShapeWithPicture(TestSceneEnvironment scene, PresetShape preset)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(0, 0, 200, 100));
        shape.Format.Fill = new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null));
        shape.Format.Line = new LineProperties(fill: Fill.None);
    }

    private static ImageResource Draw(TestSceneEnvironment scene, PictureFill fill)
    {
        _ = PictureScene.AddPicture(scene, fill);
        ScenePage page = scene.BuildSlide(0);
        scene.Sink.AssertNone();
        return (ImageResource)page.DisplayList.Resources.Images.AsSpan().ToArray()[0];
    }
}
