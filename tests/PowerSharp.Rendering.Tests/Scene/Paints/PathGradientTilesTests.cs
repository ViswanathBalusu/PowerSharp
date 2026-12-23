// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using DeclaredStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Scene.Paints;

/// <summary>Path gradients with a tile rectangle that is smaller than the box (T10.07.05, RR-FMT-007). The box is 200 × 100.</summary>
[TestClass]
public sealed class PathGradientTilesTests
{
    /// <summary>The right half of the box is the tile: a mirror image fills the left half, whatever the flip says.</summary>
    [TestMethod]
    [DataRow(TileFlip.None)]
    [DataRow(TileFlip.X)]
    [DataRow(TileFlip.Y)]
    [DataRow(TileFlip.XY)]
    public void Rectangle_RepeatsAsItsMirrorImage(TileFlip flip)
    {
        ScenePage page = Draw(PathShadeKind.Rectangle, new RelativeRect(new Ratio(50_000), default, default, default), flip);

        Assert.AreEqual(2, CountFills(page));
        string text = TestSceneEnvironment.Text(page);
        Assert.Contains("PushTransform [-1 0 0 1 200 0]", text);
        Assert.Contains("RectGradient", text);
    }

    /// <summary>The circle around a tile of 60 × 80 has the diameter 100: the cells are squares of 100 from x = 20 on, of which three meet the box.</summary>
    [TestMethod]
    public void Circle_RepeatsInTheSquareAroundIt()
    {
        ScenePage page = Draw(PathShadeKind.Circle, new RelativeRect(new Ratio(20_000), new Ratio(10_000), new Ratio(50_000), new Ratio(10_000)), TileFlip.None);

        Assert.AreEqual(3, CountFills(page));
        string text = TestSceneEnvironment.Text(page);
        Assert.Contains("M 20 50", text);
        Assert.Contains("PushTransform [-1 0 0 1 40 0]", text);
        Assert.Contains("PushTransform [-1 0 0 1 240 0]", text);
    }

    /// <summary>One paint is enough when the tile covers the box, and one is drawn when there would be more than a page can use.</summary>
    [TestMethod]
    [DataRow(-100_000, 0)]
    [DataRow(99_990, 0)]
    public void OtherTiles_AreOnePaint(int left, int right)
    {
        ScenePage page = Draw(PathShadeKind.Rectangle, new RelativeRect(new Ratio(left), new Ratio(left), new Ratio(right), new Ratio(right)), TileFlip.None);

        Assert.AreEqual(1, CountFills(page));
    }

    private static int CountFills(ScenePage page)
    {
        return page.DisplayList.Commands.ToArray().Count(static command => command.Opcode == Opcode.FillPath);
    }

    private static ScenePage Draw(PathShadeKind kind, RelativeRect tile, TileFlip flip)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 30, 40, 200, 100);
        shape.Format.Fill = new GradientFill(
            [new DeclaredStop(new Ratio(0), ColorSpec.FromSrgb(255, 0, 0)), new DeclaredStop(new Ratio(100_000), ColorSpec.FromSrgb(0, 0, 255))],
            new PathShading(kind, GradientFocus.Center.Focus),
            tile,
            flip,
            null);
        shape.Format.Line = new LineProperties(fill: Fill.None);
        ScenePage page = scene.BuildSlide(0);
        scene.Sink.AssertNone();
        return page;
    }
}
