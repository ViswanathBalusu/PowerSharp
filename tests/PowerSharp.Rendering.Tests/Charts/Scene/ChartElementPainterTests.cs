// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using GradientStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

/// <summary>Draws a bar of 40 x 80 pt at (30, 20) of a chart, which is at (100, 50) of the slide.</summary>
[TestClass]
public sealed class ChartElementPainterTests
{
    private static readonly ChartRect s_bar = new(30, 20, 40, 80);

    [TestMethod]
    public void Paint_SolidWithLine_KeepsTheShape()
    {
        ScenePage page = Paint(new ChartElementStyle(ChartTestDeck.Solid(9), Line(4)));

        // The line is centered on the edge: the path of both is the bar itself, so its value extent.
        ChartTestDeck.AssertItems("fill 130 70 40 80 r9|line 130 70 130 150 4 r10", TableDrawing.List(page));
        TestSceneEnvironment.AssertSnapshot(page, "solid");
    }

    [TestMethod]
    public void Paint_Gradient_IsRelativeToTheBar()
    {
        GradientFill fill = new([new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(1, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(2, 0, 0))], new LinearShading(Angle.FromDegrees(0), false), null, TileFlip.None, null);
        ScenePage page = Paint(new ChartElementStyle(fill));

        // From the left edge of the bar to its right one, in the space of its box.
        Command command = page.DisplayList.Commands.ToArray().Single(static command => command.Opcode == Opcode.FillPath);
        var gradient = (LinearGradientPaint)page.DisplayList.Resources.Paints[command.AsFillPath().Paint];
        Assert.AreEqual(0, gradient.Start.X, 0.01);
        Assert.AreEqual(40, gradient.End.X, 0.01);
        TestSceneEnvironment.AssertSnapshot(page, "gradient");
    }

    [TestMethod]
    public void Paint_Pattern_IsDrawn()
    {
        TestSceneEnvironment.AssertSnapshot(Paint(new ChartElementStyle(new PatternFill(PresetPattern.Cross, ColorSpec.FromSrgb(1, 0, 0), ColorSpec.FromSrgb(2, 0, 0)))), "pattern");
    }

    [TestMethod]
    public void Paint_Picture_FillsTheBar()
    {
        using var deck = new ChartTestDeck();
        PresentationImage image = deck.Presentation.Images.Add(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        ScenePage page = Paint(new ChartElementStyle(new PictureFill(new Blip(image.Reference), mode: new StretchMode(null))), deck);

        Command draw = page.DisplayList.Commands.ToArray().Single(static command => command.Opcode == Opcode.DrawImage);
        Assert.AreEqual(1, page.DisplayList.Resources.ImageCount);
        Assert.AreNotEqual(default, draw);
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void Paint_DashedLine_KeepsItsDashes()
    {
        ScenePage page = Paint(new ChartElementStyle(null, Line(2, LineDash.Preset(PresetLineDash.Dash))));

        Command command = page.DisplayList.Commands.ToArray().Single(static command => command.Opcode == Opcode.StrokePath);
        Assert.IsFalse(page.DisplayList.Resources.Strokes[command.AsStrokePath().Stroke].DashArray.IsEmpty);
        TestSceneEnvironment.AssertSnapshot(page, "dashed");
    }

    [TestMethod]
    public void Paint_Shadow_IsALayerWithTheBoundsOfTheBarOnThePage()
    {
        EffectList effects = EffectList.Empty with { OuterShadow = new OuterShadow(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(2), Length.FromPoints(3), Angle.FromDegrees(45), Ratio.One, Ratio.One, Angle.Zero, Angle.Zero, RectAlignment.TopLeft, false) };
        ScenePage page = Paint(new ChartElementStyle(ChartTestDeck.Solid(9), null, effects));

        LayerParams layer = page.DisplayList.Commands.ToArray().Where(static command => command.Opcode == Opcode.PushLayer).Select(command => command.AsPushLayer(page.DisplayList.Payloads).Parameters).Single(static layer => layer.Effects is { IsEmpty: false });
        Assert.AreEqual(new RectangleF(130, 70, 40, 80), layer.Bounds);
        ChartTestDeck.AssertItems("layer|fill 130 70 40 80 r9|end", TableDrawing.List(page));
        TestSceneEnvironment.AssertSnapshot(page, "shadow");
    }

    [TestMethod]
    public void Paint_NothingVisible_DrawsNothing()
    {
        Assert.IsEmpty(TableDrawing.List(Paint(new ChartElementStyle(Fill.None, new LineProperties(Length.FromPoints(1), fill: Fill.None)))));
        Assert.IsEmpty(TableDrawing.List(Paint(ChartElementStyle.None)));
    }

    private static LineProperties Line(double width, LineDash? dash = null)
    {
        return new LineProperties(Length.FromPoints(width), fill: ChartTestDeck.Solid(10), dash: dash);
    }

    private static ScenePage Paint(ChartElementStyle style, ChartTestDeck? deck = null)
    {
        using ChartTestDeck own = deck ?? new ChartTestDeck();
        Chart chart = own.AddChart();
        return own.Draw(chart, scene => new ChartScene(scene.Element, scene.ToPage, null!, null!, scene.Text, ChartRenderParameters.Default).Paint(ChartAreaLayout.GetOutline(s_bar), style));
    }
}
