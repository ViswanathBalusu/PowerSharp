// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Rendering.Tests.Charts.Scene;
using GradientStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>T17.14.04, RR-CHR-153 and RR-CHR-157.</summary>
[TestClass]
public sealed class FaceShadingTests
{
    private static FaceShading NewShading(double elevation, double rotation, bool isRightAngle, SceneLightKind kind = SceneLightKind.Solids)
    {
        var projection = ChartProjection.Fit(ChartView.Create(elevation, rotation, 30, isRightAngle), new SceneCell(0, 1, 0, 1, 0, 1).GetCorners(), new ChartRect(0, 0, 100, 100));
        return new FaceShading(projection, kind, new ChartGeometryParameters());
    }

    // Colors of PowerPoint 16.0 build 20625 for the accents 4472C4 and ED7D31 with the default view: the front keeps its color, the top is 0.757 and the right side 0.639 of it.
    [TestMethod]
    [DataRow(0, 0, -1, 0x44, 0x72, 0xc4)]
    [DataRow(0, 1, 0, 0x33, 0x56, 0x94)]
    [DataRow(1, 0, 0, 0x2b, 0x49, 0x7d)]
    public void Get_FacesOfABox_HaveTheColorsOfPowerPoint(int x, int y, int z, int red, int green, int blue)
    {
        FaceLight light = NewShading(15, 20, isRightAngle: true).Get(new ScenePoint(0.5, 0.5, 0.5), new ScenePoint(x, y, z));

        ColorF color = Resolve(FaceShading.Shade(ColorSpec.FromSrgb(0x44, 0x72, 0xc4), light, Resolve));

        Assert.AreEqual(red, color.R * 255, 3);
        Assert.AreEqual(green, color.G * 255, 3);
        Assert.AreEqual(blue, color.B * 255, 3);
    }

    // The light of the bars turns with the chart, but stays on the side of the viewer; that of a pie does not turn.
    [TestMethod]
    public void Get_TurnedChart_KeepsTheLightOfItsFaces()
    {
        var up = new ScenePoint(0, 1, 0);
        double top = NewShading(15, 20, false).Get(default, up).Factor;

        Assert.AreEqual(0.4 + (0.7476 * 0.4775), top, 1e-9);
        Assert.AreEqual(top, NewShading(15, 200, false).Get(default, up).Factor, 1e-9);
        Assert.AreEqual(NewShading(15, 20, false).Get(default, new ScenePoint(0, 0, -1)).Factor, NewShading(15, 200, false).Get(default, new ScenePoint(0, 0, 1)).Factor, 1e-9);
        Assert.AreEqual(0.4 + (0.7476 / Math.Sqrt(3)), NewShading(0, 0, false, SceneLightKind.Pie).Get(default, new ScenePoint(-1, 0, 0)).Factor, 1e-9);
        Assert.AreEqual(0.4, NewShading(0, 0, false, SceneLightKind.Pie).Get(default, new ScenePoint(1, 0, 0)).Factor, 1e-9);
    }

    // The overlay is the same light: over a color c it gives c x factor + highlight.
    [TestMethod]
    [DataRow(0.6, 0.0)]
    [DataRow(0.7, 0.1)]
    [DataRow(0.9, 0.1)]
    public void GetOverlay_Light_IsTheSameOverAnyColor(double factor, double highlight)
    {
        (byte gray, double opacity) = new FaceLight(factor, highlight).GetOverlay()!.Value;

        Assert.AreEqual(factor, 1 - opacity, 1e-9);
        Assert.AreEqual(255 * highlight, gray * opacity, 0.5);
        Assert.IsNull(FaceLight.None.GetOverlay());
    }

    [TestMethod]
    public void Shade_Gradient_ChangesItsStops()
    {
        var gradient = new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(200, 100, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 100))], null, null, TileFlip.None, null);

        var shaded = (GradientFill)FaceShading.Shade(gradient, new FaceLight(0.5, 0), Resolve)!;

        Assert.AreEqual(100, Resolve(shaded.Stops[0].Color).R * 255, 0.6);
        Assert.AreEqual(50, Resolve(shaded.Stops[1].Color).B * 255, 0.6);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Draw_GradientOrPicture_HasNoLayers(bool isPicture)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: true));
        ChartSeries series = FamilyTestChart.AddSeries(group, null, null, 5, 8);
        series.Format.Fill = isPicture
            ? ChartPictureFillTests.NewPicture(deck)
            : new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(200, 100, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 100))], null, null, TileFlip.None, null);

        Opcode[] codes = [.. deck.Build().DisplayList.Commands.ToArray().Select(static command => command.Opcode)];

        Assert.IsFalse(codes.Contains(Opcode.PushLayer));
        Assert.IsGreaterThan(4, codes.Count(static code => code == Opcode.FillPath));
        deck.Sink.AssertNone();
    }

    private static ColorF Resolve(ColorSpec color)
    {
        return new ColorF(color.Srgb.R / 255f, color.Srgb.G / 255f, color.Srgb.B / 255f, 1);
    }
}
