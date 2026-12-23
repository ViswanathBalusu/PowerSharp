// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

[TestClass]
public sealed class ChartFormatCacheTests
{
    [TestMethod]
    public void Get_PointWithFill_HasTheLineOfItsSeries()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartSeries source = chart.Series[0];
        source.Format.Fill = ChartTestDeck.Solid(1);
        source.Format.Line = new Formatting.LineProperties(Length.FromPoints(3), fill: ChartTestDeck.Solid(2));
        source.GetOrCreatePointFormat(1).Format.Fill = ChartTestDeck.Solid(9);
        PlottedSeries series = ChartRenderInputBuilder.Build(chart).Groups[0].Series[0];
        var cache = new ChartFormatCache();

        ChartElementStyle point = cache.Get(series, 1).Style;

        Assert.AreEqual(ChartTestDeck.Solid(9), point.Fill);
        Assert.AreEqual(3, point.Line!.Width!.Value.ToPoints(), 1e-9);
        Assert.AreEqual(ChartTestDeck.Solid(2), point.Line.Fill);
        Assert.AreEqual(ChartTestDeck.Solid(1), cache.Get(series, 0).Style.Fill);
        Assert.AreSame(point, cache.Get(series, 1).Style);
    }

    // A member of a line that the point leaves out is that of the series.
    [TestMethod]
    public void Get_PointWithLineColor_KeepsTheWidthOfItsSeries()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartSeries source = chart.Series[0];
        source.Format.Line = new Formatting.LineProperties(Length.FromPoints(3), fill: ChartTestDeck.Solid(2));
        source.GetOrCreatePointFormat(0).Format.Line = new Formatting.LineProperties(fill: ChartTestDeck.Solid(5));

        Formatting.LineProperties line = new ChartFormatCache().Get(ChartRenderInputBuilder.Build(chart).Groups[0].Series[0], 0).Style.Line!;

        Assert.AreEqual(ChartTestDeck.Solid(5), line.Fill);
        Assert.AreEqual(3, line.Width!.Value.ToPoints(), 1e-9);
    }

    [TestMethod]
    public void Get_PointsOfAPie_HaveColorsOfTheirOwn()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ChartSeries source = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new PieChartGroup(is3D: false)), 0, "A", 1, 2, 3);
        source.GetOrCreatePointFormat(2).Format.Fill = ChartTestDeck.Solid(9);
        PlottedSeries series = ChartRenderInputBuilder.Build(chart).Groups[0].Series[0];
        var cache = new ChartFormatCache();

        Assert.AreEqual(ChartAutomaticFormat.Color(ChartAppearance.Of(chart), 0), ((Formatting.SolidFill)cache.Get(series, 0).Style.Fill!).Color);
        Assert.AreEqual(ChartAutomaticFormat.Color(ChartAppearance.Of(chart), 1), ((Formatting.SolidFill)cache.Get(series, 1).Style.Fill!).Color);
        Assert.AreEqual(ChartTestDeck.Solid(9), cache.Get(series, 2).Style.Fill);
    }

    [TestMethod]
    public void Draw_HundredEqualMarkers_ShareOnePathAndPaint()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ScenePage page = deck.Draw(chart, static context =>
        {
            var scene = new ChartScene(context.Element, context.ToPage, null!, null!, context.Text, ChartRenderParameters.Default);
            scene.DrawShapes(static shapes =>
            {
                for (int i = 0; i < 100; i++)
                {
                    Graphics.Paths.Path square = shapes.Formats.GetPath(5, static size => ChartAreaLayout.GetOutline(new ChartRect(-size / 2.0, -size / 2.0, size, size)));
                    ChartFormatCache.Draw(shapes, square, new Vector2(i * 3, i), ChartTestDeck.Filled(4));
                }
            });
        });

        FillPathView[] fills = [.. page.DisplayList.Commands.ToArray().Where(static command => command.Opcode == Opcode.FillPath).Select(static command => command.AsFillPath())];
        Assert.HasCount(100, fills);
        Assert.HasCount(1, fills.Select(static fill => fill.Path).Distinct().ToArray());
        Assert.HasCount(1, fills.Select(static fill => fill.Paint).Distinct().ToArray());
        Assert.AreEqual("fill 394.5 146.5 5 5 r4", Tests.Scene.Tables.TableDrawing.List(page)[^1]);
    }
}
