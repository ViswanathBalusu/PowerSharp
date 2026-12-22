// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Thumbnails;

/// <summary>The background of the pages of single shapes (T24.14.02, FR-SCN-382).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeImageBackgroundTests
{
    [TestMethod]
    [Requirement("FR-SCN-382")]
    public void APage_IsTransparentUnlessTheBackgroundIsAskedFor()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.Slides[0].Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(0, 0, 255)));
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 100, 50);

        Assert.IsNull(ShapeImagePageTests.Build(scene, shape, ShapeImageBounds.Shape).DisplayList.Background);
        Assert.AreEqual(new ColorF(0, 0, 1, 1), ShapeImagePageTests.Build(scene, shape, new ShapePageOptions(ShapeImageBounds.Shape, IncludeBackground: true)).DisplayList.Background);
    }

    /// <summary>The gradient has the box of the slide, which is 960 × 540 points, and the shape is at (100, 50).</summary>
    [TestMethod]
    [Requirement("FR-SCN-382")]
    public void AGradient_IsThatPartOfTheSlide()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.Slides[0].Background.Properties = new BackgroundProperties(new GradientFill(
            [new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(0, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(255, 255, 255))], null, null, TileFlip.None, null));
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 100, 50);

        Assert.IsEmpty(ShapeImagePageTests.Build(scene, shape, ShapeImageBounds.Shape).Commands(Opcode.BeginArtifact));
        ScenePage page = ShapeImagePageTests.Build(scene, shape, new ShapePageOptions(ShapeImageBounds.Shape, IncludeBackground: true));

        Opcode[] first = [.. page.DisplayList.Commands.ToArray().Take(5).Select(static command => command.Opcode)];
        CollectionAssert.AreEqual(new[] { Opcode.PushClip, Opcode.PushTransform, Opcode.BeginArtifact, Opcode.FillPath, Opcode.EndArtifact }, first);
        Assert.AreEqual(new RectangleF(0, 0, 100, 50), page.DisplayList.Resources[page.Commands(Opcode.PushClip)[0].AsPushClip().Path].Bounds);
        Assert.AreEqual(Matrix3x2.CreateTranslation(-100, -50), page.Commands(Opcode.PushTransform)[0].AsPushTransform(page.DisplayList.Payloads).Transform);
        Assert.AreEqual(new RectangleF(0, 0, 960, 540), page.DisplayList.Resources[page.Commands(Opcode.FillPath)[0].AsFillPath().Path].Bounds);
    }
}
