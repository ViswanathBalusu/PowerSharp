// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.ColorModes;

/// <summary>The black-and-white mode that a shape is drawn with (T24.13.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlackWhiteModeResolverTests
{
    [TestMethod]
    [Requirement("FR-SCN-341")]
    public void TheMode_ComesFromTheShapeAndNotFromItsGroup()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        var outer = new GroupShape();
        shapes.Add(outer);
        AutoShape plain = TestSceneEnvironment.AddBox(outer.Shapes, "plain");
        AutoShape black = TestSceneEnvironment.AddBox(outer.Shapes, "black");
        outer.BlackWhiteMode = BlackWhiteMode.LightGray;
        black.BlackWhiteMode = BlackWhiteMode.Black;

        Assert.AreEqual(BlackWhiteMode.LightGray, BlackWhiteModeResolver.Resolve(outer));
        Assert.AreEqual(BlackWhiteMode.Automatic, BlackWhiteModeResolver.Resolve(plain));
        Assert.AreEqual(BlackWhiteMode.Black, BlackWhiteModeResolver.Resolve(black));
    }

    [TestMethod]
    [Requirement("FR-SCN-342")]
    [DataRow(OutputColorMode.Color, 1)]
    [DataRow(OutputColorMode.Grayscale, 0)]
    [DataRow(OutputColorMode.BlackAndWhite, 0)]
    public void AHiddenShape_IsLeftOutOfPagesWithoutColors(OutputColorMode output, int fills)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
        box.BlackWhiteMode = BlackWhiteMode.Hidden;

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ColorMode = output });

        Assert.HasCount(fills, page.Commands(Opcode.FillPath));
    }

    [TestMethod]
    [Requirement("FR-SCN-345")]
    public void AColorPage_IgnoresTheMode()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
        string plain = TestSceneEnvironment.Text(scene.BuildSlide(0));

        foreach (BlackWhiteMode mode in Enum.GetValues<BlackWhiteMode>().Where(static mode => mode != BlackWhiteMode.Unknown))
        {
            box.BlackWhiteMode = mode;
            Assert.AreEqual(plain, TestSceneEnvironment.Text(scene.BuildSlide(0)), mode.ToString());
        }
    }
}
