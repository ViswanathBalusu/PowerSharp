// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Legends;

[TestClass]
public sealed class LegendEmitterTests
{
    [TestMethod]
    public void Emit_Columns_AreSquares()
    {
        using var deck = new ChartTestDeck();
        AssertLegend(deck, deck.AddColumns(series: 2), "columns");
    }

    [TestMethod]
    public void Emit_LinesWithMarkers_HaveASymbolOnTheLine()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        LineChartGroup group = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false));
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1, 2);
        _ = ChartTestDeck.AddSeries(group, 1, "B", 1, 2);
        AssertLegend(deck, chart, "lines");
    }

    // As measured in PowerPoint: a symbol of 30 pt is as large as the key of a bar, 5.4 pt, and one of 3 pt stays as it is.
    [TestMethod]
    public void Emit_ScatterWithoutLines_HasTheSymbolOnly()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ScatterChartGroup group = ChartTestDeck.AddGroup(chart, new ScatterChartGroup());
        foreach ((int index, int size) in new[] { (0, 30), (1, 3) })
        {
            ChartSeries series = ChartTestDeck.AddSeries(group, index, "S", 1, 2);
            series.Format.Line = new LineProperties(fill: Fill.None);
            series.LoadMarker(new Marker { Symbol = MarkerSymbol.Square, Size = size });
        }

        ScenePage page = Draw(deck, chart);

        float[] sizes = [.. page.DisplayList.Commands.ToArray()
            .Where(static command => command.Opcode == Opcode.FillPath)
            .Select(command => page.DisplayList.Resources.Paths[command.AsFillPath().Path].Bounds.Width)
            .Where(static width => width < 10)];
        Assert.HasCount(2, sizes);
        Assert.AreEqual(5.4, sizes[0], 0.01);
        Assert.AreEqual(3, sizes[1], 0.01);
        TestSceneEnvironment.AssertSnapshot(page, "scatter");
    }

    [TestMethod]
    public void Emit_Bubbles_AreCircles()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new BubbleChartGroup()), 0, "A", 1, 2);
        AssertLegend(deck, chart, "bubble");
    }

    [TestMethod]
    [DataRow(false, "surface")]
    [DataRow(true, "wireframe")]
    public void Emit_SurfaceBands_HaveTheirColors(bool isWireframe, string name)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new SurfaceChartGroup(is3D: true) { Wireframe = isWireframe }), 0, "A", 1, 5);
        AssertLegend(deck, chart, name, new SurfaceBands(0, 6, 2));
    }

    [TestMethod]
    public void Emit_RegionMap_IsAGradientBar()
    {
        using var deck = new ChartTestDeck();
        AssertLegend(deck, LegendItemOrderingTests.NewExtended(deck, ExtendedChartLayout.RegionMap), "regionmap");
    }

    // A single line whose points vary has the line and the symbol of each point.
    [TestMethod]
    public void Emit_VariedLine_HasTheSymbolOfEachPoint()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        LineChartGroup group = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false));
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1, 2, 3);
        group.VaryColors = true;
        _ = chart.ShowLegend();

        ChartLegendInput legend = ChartRenderInputBuilder.Build(chart).Legend!;

        ChartTestDeck.AssertItems("Diamond|Square|Triangle", legend.Entries.Select(static entry => entry.Marker!.Symbol));
        Assert.HasCount(3, legend.Entries.Select(static entry => entry.Style.Line!.Fill).Distinct());
    }

    [TestMethod]
    public void Emit_EntryWithItsOwnText_IsDrawnWithIt()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        Legend legend = chart.ShowLegend();
        legend.TextFormat.DefaultRun.Bold = true;
        legend.GetOrCreateEntry(1).GetOrCreateTextFormat().DefaultRun.Size = Primitives.Length.FromPoints(20);

        ChartLegendInput input = ChartRenderInputBuilder.Build(chart).Legend!;

        ChartTestDeck.AssertItems("10|20", input.Entries.Select(static entry => entry.Text.Style.Size));
        Assert.IsTrue(input.Entries.All(static entry => entry.Text.Style.IsBold));
    }

    private static void AssertLegend(ChartTestDeck deck, Chart chart, string name, SurfaceBands? bands = null)
    {
        TestSceneEnvironment.AssertSnapshot(Draw(deck, chart, bands), name);
    }

    private static ScenePage Draw(ChartTestDeck deck, Chart chart, SurfaceBands? bands = null)
    {
        chart.ShowLegend().Format.Line = new LineProperties(fill: ChartTestDeck.Solid(200));
        return deck.Draw(chart, scene =>
        {
            ChartRenderInput input = ChartRenderInputBuilder.Build(chart, bands: bands);
            ChartFrameLayout layout = ChartLayoutEngine.Layout(input, scene.Element.Size.Width, scene.Element.Size.Height, scene.Text, ChartRenderParameters.Default);
            LegendEmitter.Emit(new ChartScene(scene.Element, scene.ToPage, input, layout, scene.Text, ChartRenderParameters.Default), layout.Legend!);
        });
    }
}
