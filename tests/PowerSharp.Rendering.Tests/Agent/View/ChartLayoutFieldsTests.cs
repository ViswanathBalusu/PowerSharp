// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.View;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.View;

/// <summary>The fields of <c>chart.layout</c> at the level Layout (T17.24.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-170")]
[Requirement("FR-CHR-179")]
public sealed class ChartLayoutFieldsTests
{
    // Columns on the primary axes, and a line with a trendline on the secondary ones.
    private static Chart AddCombination(ChartTestDeck deck)
    {
        Chart chart = deck.AddColumns();
        LineChartGroup lines = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false), 3, 4);
        ChartAxis category = ChartTestDeck.AddAxis(chart, 3, AxisKind.Category, 4, AxisPosition.Bottom);
        category.IsDeleted = true;
        ChartAxis value = ChartTestDeck.AddAxis(chart, 4, AxisKind.Value, 3, AxisPosition.Right);
        category.Crosses = AxisCrosses.Maximum;
        value.Scaling = new AxisScaling(Minimum: 0, Maximum: 50);
        value.MajorUnit = 12.5;
        ChartSeries series = ChartTestDeck.AddSeries(lines, 1, "Line", 10, null, 30);
        Trendline trendline = series.AddTrendline(TrendlineType.Linear);
        (trendline.DisplayEquation, trendline.DisplayRSquared) = (true, true);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;
        _ = chart.SetTitle("Title");
        _ = chart.ShowLegend(LegendPosition.Bottom);
        return chart;
    }

    [TestMethod]
    public void Combination_HasEveryField()
    {
        using var deck = new ChartTestDeck();
        _ = AddCombination(deck);

        JsonElement layout = ChartViewDeck.Describe(deck, DetailLevel.Layout).GetProperty("layout");

        Assert.AreEqual("converged|plotArea|title|legend|axes|dataLabels|series|notes|readability", string.Join('|', layout.EnumerateObject().Select(static member => member.Name)));
        Assert.AreEqual("""{"drawn":3,"hidden":0,"overlapping":0}""", layout.GetProperty("dataLabels").GetRawText());
        JsonElement legend = layout.GetProperty("legend");
        Assert.AreEqual("horizontal", legend.GetProperty("flow").GetString());
        Assert.AreEqual(3, legend.GetProperty("entries").GetInt32(), "Two series and the trendline.");
        Assert.AreEqual(0, legend.GetProperty("truncated").GetInt32());

        JsonElement[] axes = [.. layout.GetProperty("axes").EnumerateArray()];
        JsonElement secondary = axes.Single(static axis => axis.GetProperty("role").GetString() == "secondaryValue");
        StringAssert.EndsWith(secondary.GetProperty("ref").GetString(), "/chart/axis:secondaryValue");
        Assert.AreEqual(50, secondary.GetProperty("max").GetDouble());
        Assert.AreEqual(12.5, secondary.GetProperty("majorUnit").GetDouble());
        Assert.AreEqual("""{"min":false,"max":false,"majorUnit":false,"minorUnit":true}""", secondary.GetProperty("auto").GetRawText());
        JsonElement primary = axes.Single(static axis => axis.GetProperty("role").GetString() == "value");
        Assert.IsTrue(primary.GetProperty("auto").GetProperty("max").GetBoolean());
        Assert.IsFalse(primary.TryGetProperty("logBase", out _));

        JsonElement line = layout.GetProperty("series").EnumerateArray().Last();
        StringAssert.EndsWith(line.GetProperty("ref").GetString(), "/chart/series:1");
        Assert.AreEqual(2, line.GetProperty("plotted").GetInt32());
        Assert.AreEqual(1, line.GetProperty("notPlotted").GetInt32());

        // A line through (1, 10) and (3, 30).
        JsonElement trendline = line.GetProperty("trendlines")[0];
        Assert.AreEqual("y = 10x", trendline.GetProperty("equation").GetString());
        Assert.AreEqual("R² = 1", trendline.GetProperty("rSquared").GetString());
    }

    [TestMethod]
    public void Notes_HaveCodesAndCounts()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        BarChartGroup group = ChartTestDeck.AddGroup(chart, new BarChartGroup(is3D: false), 1, 2);
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left).Scaling = new AxisScaling(LogBase: 10);
        _ = ChartTestDeck.AddSeries(group, 0, "S", 0, -5, 100);

        JsonElement notes = ChartViewDeck.Describe(deck, DetailLevel.Layout).GetProperty("layout").GetProperty("notes");

        Assert.AreEqual("""[{"code":"PS1702","kind":"valuesOffLogarithmicAxis","count":2}]""", notes.GetRawText());
    }

    [TestMethod]
    [DataRow(0.1 + 0.2, 0.3)]
    [DataRow(1e300, 1e300)]
    [DataRow(-12.345678901234567, -12.3456789012346)]
    public void Numbers_Have15Digits(double value, double expected)
    {
        Assert.AreEqual(expected, ChartLayoutViewContracts.Round(value));
    }

    [TestMethod]
    public void Boxes_AreScaledWithTheirFrame_AndPercentagesHaveOneDecimal()
    {
        static Length Pt(double points)
        {
            return Length.FromPoints(points);
        }

        DeckViewObject box = ChartLayoutViewContracts.Box(
            new Rendering.Charts.ChartBox(Pt(10), Pt(20), Pt(100), Pt(50)),
            new Rendering.Charts.ChartBox(Pt(0), Pt(0), Pt(300), Pt(200)),
            new PowerSharp.Primitives.Geometry.Rect2D(Pt(1), Pt(2), Pt(150), Pt(400))).AsObject();

        Assert.AreEqual("76200|533400|635000|1270000", string.Join('|', "x y w h".Split(' ').Select(name => box[name].AsInteger())));
        Assert.AreEqual("3.3|10|33.3|25", string.Join('|', "xPct yPct wPct hPct".Split(' ').Select(name => box[name].AsNumber().ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    [TestMethod]
    public void TheSameChart_HasTheSameText()
    {
        using var first = new ChartTestDeck();
        using var second = new ChartTestDeck();
        _ = AddCombination(first);
        _ = AddCombination(second);

        Assert.AreEqual(
            ChartViewDeck.Describe(first, DetailLevel.Full).GetProperty("layout").GetRawText(),
            ChartViewDeck.Describe(second, DetailLevel.Full).GetProperty("layout").GetRawText());
    }
}
