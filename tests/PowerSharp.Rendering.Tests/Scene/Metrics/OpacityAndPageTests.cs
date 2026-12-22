// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Metrics;

/// <summary>What elements hide and how much of them is on the page (T24.16.03, FR-SCN-452, FR-SCN-453). A slide is 960 by 540 points.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OpacityAndPageTests
{
    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(200, 0, 0);

    [TestMethod]
    [Requirement("FR-SCN-453")]
    public void OnlyAnOpaqueSolidFillWithoutEffects_IsOpaque()
    {
        Assert.IsTrue(IsOpaque(static shape => shape.Format.Fill = Fill.Solid(s_red)));
        Assert.IsFalse(IsOpaque(static shape => shape.Format.Fill = Fill.Solid(s_red.WithAlpha(Ratio.FromPercent(99)))));
        Assert.IsFalse(IsOpaque(static shape => shape.Format.Fill = Fill.None));
        Assert.IsFalse(IsOpaque(static shape =>
        {
            shape.Format.Fill = Fill.Solid(s_red);
            shape.Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(5)));
        }));

        // The space between the brackets is open.
        Assert.IsFalse(IsOpaque(static shape => shape.Format.Fill = Fill.Solid(s_red), PresetShape.BracketPair));
    }

    /// <summary>The picture of the tests is a PNG file with an alpha channel; a fill behind it closes its holes.</summary>
    [TestMethod]
    [Requirement("FR-SCN-453")]
    public void APictureWithAnAlphaChannel_IsOpaqueOnlyOverAFill()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureFrame picture = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null)));

        Assert.IsFalse(Get(scene, picture).IsOpaque);
        picture.Format.Fill = Fill.Solid(s_red);
        Assert.IsTrue(Get(scene, picture).IsOpaque);
    }

    [TestMethod]
    [Requirement("FR-SCN-452")]
    [DataRow(100, 100, 0)]
    [DataRow(-50, 100, 0.25)]
    [DataRow(860, 490, 0.75)]
    [DataRow(1000, 0, 1)]
    [DataRow(0, 540, 1)]
    public void OffPageFraction_IsTheShareOfTheAreaOutside(double x, double y, double expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", x, y, 200, 100);
        shape.Format.Line = new LineProperties { Fill = new NoFill() };

        Assert.AreEqual((float)expected, Get(scene, shape).OffPageFraction, 0.0001f);
    }

    private static bool IsOpaque(Action<AutoShape> format, PresetShape preset = PresetShape.Rectangle)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(10, 10, 100, 50));
        format(shape);
        return Get(scene, shape).IsOpaque;
    }

    private static ElementMetrics Get(TestSceneEnvironment scene, Shape shape)
    {
        return scene.BuildSlide(0).Metrics.Find(ElementRef.Of(shape))!;
    }
}
