// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using DrawnEffects = PowerSharp.Graphics.Images.Effects;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>Baked image layers and the limits of image effects in the scene (T10.11.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImageLayerRenderingTests
{
    [TestMethod]
    [Requirement("FR-FMT-169")]
    public void ImageLayer_DrawsTheBakedPicture_AndIsReportedOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var layer = new ImageLayerInfo(null, [new BrightnessContrastCorrection(new Ratio(40_000))]);
        var blip = new Blip(PictureScene.AddImage(scene), effects: [new GrayscaleEffect()]) { ImageLayer = layer };

        ImageResource image = Draw(scene, blip);

        // Only the effects of the blip are applied: those of the layer are in the pixels of its picture.
        Assert.AreEqual(blip.Image.GetValueOrDefault().Id, image.Source);
        Assert.AreEqual(DrawnEffects.ImageEffectChain.Create(new DrawnEffects.GrayscaleEffect()), image.Effects);
        scene.Sink.AssertCodes("PS1009");
    }

    [TestMethod]
    [Requirement("FR-FMT-300")]
    [DataRow(64, 64, false)]
    [DataRow(65, 64, true)]
    public void Effects_OverTheLimitAreLeftOut(int declared, int drawn, bool isReported)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var blip = new Blip(PictureScene.AddImage(scene), effects: [.. Enumerable.Repeat<ImageEffect>(new GrayscaleEffect(), declared)]);

        Assert.AreEqual(drawn, Draw(scene, blip).Effects.Count);
        Check(scene, isReported);
    }

    [TestMethod]
    [Requirement("FR-FMT-304")]
    [DataRow(16384, false)]
    [DataRow(16385, true)]
    public void PictureOverThePixelBudget_IsDrawnWithoutItsEffects(int height, bool isReported)
    {
        // The budget is 268,435,456 pixels: 16,384 x 16,384.
        using var scene = new TestSceneEnvironment(slides: 1);
        var blip = new Blip(PictureScene.AddImage(scene, 16384, height), effects: [new GrayscaleEffect()]);

        Assert.AreEqual(isReported, Draw(scene, blip).Effects.IsEmpty);
        Check(scene, isReported);
    }

    [TestMethod]
    [Requirement("FR-FMT-155")]
    public void ContainerWithOtherEffects_KeepsItsImageEffects_AndIsReported()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var gray = new DagImageEffect(new BiLevelEffect(new Ratio(30_000)));
        var container = new EffectContainer(children: [new DagAlphaOutset(Length.FromPoints(2)), gray]);

        ImageResource image = Draw(scene, new Blip(PictureScene.AddImage(scene), effects: [new AlphaModulateEffect(container)]));

        var kept = DrawnEffects.ImageEffectChain.Create(new DrawnEffects.BiLevelEffect(0.3f));
        Assert.AreEqual(DrawnEffects.ImageEffectChain.Create(new DrawnEffects.AlphaModulateEffect(kept)), image.Effects);
        Check(scene, isReported: true);
    }

    private static ImageResource Draw(TestSceneEnvironment scene, Blip blip)
    {
        _ = PictureScene.AddPicture(scene, new PictureFill(blip, mode: new StretchMode(null)));
        return (ImageResource)scene.BuildSlide(0).DisplayList.Resources.Images.AsSpan().ToArray()[0];
    }

    private static void Check(TestSceneEnvironment scene, bool isReported)
    {
        if (isReported)
        {
            scene.Sink.AssertCodes("PS1011");
        }
        else
        {
            scene.Sink.AssertNone();
        }
    }
}
