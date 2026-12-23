// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

/// <summary>T17.15.06, RR-CHR-172 and SR-CHR-045. The picture has 20 x 10 points.</summary>
[TestClass]
public sealed class ChartPictureFillTests
{
    private const string Pixels = "iVBORw0KGgoAAAANSUhEUgAAABQAAAAKCAIAAAA7N+mxAAAACXBIWXMAAAsTAAALEwEAmpwYAAAAFUlEQVR42mM4YSRCNmIY1TyqmRACAO2n0vH5D6QfAAAAAElFTkSuQmCC";

    internal static PictureFill NewPicture(ChartTestDeck deck)
    {
        PresentationImage image = deck.Presentation.Images.Add(Convert.FromBase64String(Pixels));
        return new PictureFill(new Blip(image.Reference), mode: new StretchMode(null));
    }

    // A bar of 100 x 200 points has pictures of 100 x 50, so four; with a unit of 30 points, a picture is 30 high. Horizontal bars turn both around.
    [TestMethod]
    [DataRow(PictureFormat.Stretch, 100.0, 200.0, false, 0.0, 0.0, 0.0)]
    [DataRow(PictureFormat.Stack, 100.0, 200.0, false, 0.0, 100.0, 50.0)]
    [DataRow(PictureFormat.StackScale, 100.0, 200.0, false, 30.0, 100.0, 30.0)]
    [DataRow(PictureFormat.StackScale, 100.0, 200.0, false, 0.0, 100.0, 50.0)]
    [DataRow(PictureFormat.Stack, 200.0, 50.0, true, 0.0, 100.0, 50.0)]
    [DataRow(PictureFormat.StackScale, 200.0, 50.0, true, 40.0, 40.0, 50.0)]
    public void Get_Format_GivesTheSizeOfAPicture(PictureFormat format, double width, double height, bool isHorizontal, double unit, double expectedWidth, double expectedHeight)
    {
        using var deck = new ChartTestDeck();
        PictureFill picture = NewPicture(deck);
        PictureFill? result = null;

        _ = deck.Draw(deck.AddChart(), scene => result = ChartPictureFill.Get(new ChartScene(scene.Element, scene.ToPage, null!, null!, scene.Text, ChartRenderParameters.Default), picture, new PictureOptions { Format = format }, width, height, isHorizontal, unit));

        if (expectedWidth == 0)
        {
            Assert.AreSame(picture, result);
            return;
        }

        var tile = (TileMode)result!.Mode!;
        Assert.AreEqual(expectedWidth, 20 * tile.ScaleX.ToFraction(), 0.02);
        Assert.AreEqual(expectedHeight, 10 * tile.ScaleY.ToFraction(), 0.02);
        Assert.AreEqual(RectAlignment.BottomLeft, tile.Alignment);
    }

    // The bars of 5 and 10 on an axis up to 10 are 120 and 240 points high and 80 wide: pictures of 80 x 40, or of 2 units with 48 points.
    [TestMethod]
    [DataRow(PictureFormat.Stack, 4.0)]
    [DataRow(PictureFormat.StackScale, 4.8)]
    public void Draw_FlatBars_StackThePictures(PictureFormat format, double expectedScale)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        ChartSeries series = FamilyTestChart.AddSeries(group, null, null, 5, 10);
        series.Format.Fill = NewPicture(deck);
        series.PictureOptions = new PictureOptions { Format = format, StackUnit = 2 };

        ScenePage page = deck.Build();

        ImagePaint[] paints = [.. page.DisplayList.Commands.ToArray().Where(static command => command.Opcode == Opcode.FillPath).Select(command => page.DisplayList.Resources.Paints[command.AsFillPath().Paint]).OfType<ImagePaint>()];
        Assert.HasCount(2, paints);
        foreach (ImagePaint paint in paints)
        {
            Assert.AreEqual(expectedScale, paint.ScaleY, 0.01);
        }

        deck.Sink.AssertNone();
    }

    // A box shows its front, its right side and its top. Those without the picture are black.
    [TestMethod]
    [DataRow(true, true, true, 0)]
    [DataRow(true, false, false, 2)]
    [DataRow(false, true, false, 2)]
    [DataRow(false, false, true, 2)]
    public void Draw_Solid_FillsTheChosenFaces(bool front, bool sides, bool end, int expectedBlack)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: true));
        ChartSeries series = FamilyTestChart.AddSeries(group, null, null, 5);
        series.Format.Fill = NewPicture(deck);
        series.PictureOptions = new PictureOptions { ApplyToFront = front, ApplyToSides = sides, ApplyToEnd = end };
        View3D view = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.View3D;
        (view.RotationX, view.RotationY, view.RightAngleAxes) = (15, 20, true);

        ScenePage page = deck.Build();

        Assert.AreEqual(3 - expectedBlack, page.DisplayList.Commands.ToArray().Count(static command => command.Opcode == Opcode.DrawImage));
        Assert.AreEqual(expectedBlack, page.DisplayList.Commands.ToArray().Count(command => command.Opcode == Opcode.FillPath && page.DisplayList.Resources.Paints[command.AsFillPath().Paint] is SolidPaint { Color: { R: 0, G: 0, B: 0, A: 1 } }));
    }
}
