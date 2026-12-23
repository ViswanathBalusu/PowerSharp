// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.ChartEx;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

/// <summary>What a layout says about its decisions (T17.32.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-210")]
[Requirement("FR-CHR-212")]
public sealed class ChartLayoutTraceTests
{
    private static readonly ChartLayoutOptions s_traced = new() { IncludeTrace = true };

    private static ChartLayoutDecision[] Find(ChartTestDeck deck, Chart chart, ChartDecisionKind kind, string? element = null, ChartRenderLimits? limits = null)
    {
        ChartLayout layout = deck.GetLayout(chart, limits is null ? s_traced : s_traced with { Limits = limits });
        return [.. layout.Trace.Where(decision => decision.Kind == kind && (element is null || string.Join('/', decision.RefSteps) == element))];
    }

    private static Chart AddLabeled(ChartTestDeck deck, params double?[] values)
    {
        Chart chart = deck.AddColumns(series: 0);
        _ = ChartTestDeck.AddSeries(chart.PlotArea.Groups[0], 0, "S", values);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;
        return chart;
    }

    [TestMethod]
    public void CrowdedCategories_HaveTheirStrategy()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 40, width: 300);

        ChartLayoutDecision decision = Find(deck, chart, ChartDecisionKind.LabelStrategy, "chart/axis:category").Single();

        ChartLayout layout = deck.GetLayout(chart);
        Assert.AreEqual(layout.PlotAreaInner.Width.ToPoints() / 40, decision.Measured["slot"], 0.01);
        Assert.AreEqual(layout.Axes[0].TickLabelSkip, decision.Measured["skip"]);
        Assert.AreEqual(layout.Axes[0].TickLabelRotation.Degrees, decision.Measured["rotation"]);
        Assert.AreEqual(12, decision.Measured["lineHeight"], 0.01);

        // The widest label has three characters of 5 points.
        Assert.AreEqual(15, decision.Measured["widest"], 0.01);
        StringAssert.EndsWith(decision.Reason, ".");
    }

    [TestMethod]
    [DataRow(3, 1)]
    [DataRow(12, 2)]
    [DataRow(60, 3)]
    public void Strategy_IsTheStepThatFits(int points, int step)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: points);
        chart.PlotArea.Groups[0].Series[0].Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$A$99", points, ["abcdefghijklmno", .. Enumerable.Repeat("b", points - 1)]));

        Assert.AreEqual(step, Find(deck, chart, ChartDecisionKind.LabelStrategy).Single().Measured["step"]);
    }

    [TestMethod]
    public void TruncatedLegend_HasTheRoomThatItNeeds()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 20, points: 1, width: 600, height: 150);
        _ = chart.ShowLegend(LegendPosition.Right);

        ChartLayoutDecision decision = Find(deck, chart, ChartDecisionKind.LegendTruncated, "chart/legend").Single();

        Assert.AreEqual(deck.GetLayout(chart).Legend!.TruncatedEntryCount, decision.Measured["cut"]);
        Assert.AreEqual(20, decision.Measured["cut"] + decision.Measured["shown"]);
        Assert.IsGreaterThan(decision.Measured["available"], decision.Measured["needed"]);
    }

    // Spec 17 section 6.3.2: an axis starts at zero when the values differ by more than a sixth of the largest.
    [TestMethod]
    [DataRow("1,2,3", 1, 0.5)]
    [DataRow("95,97,100", 2, 16.6667)]
    [DataRow("-1,-2,-3", 3, 0.5)]
    [DataRow("-95,-97,-100", 4, 16.6667)]
    [DataRow("-1,2,3", 5, 0.5)]
    [DataRow("4,4,4", 6, double.NaN)]
    public void Bounds_HaveTheRowOfTheTable(string values, int row, double threshold)
    {
        using var deck = new ChartTestDeck();
        double?[] numbers = [.. values.Split(',').Select(static text => (double?)double.Parse(text, CultureInfo.InvariantCulture))];
        Chart chart = AddLabeled(deck, numbers);

        ChartLayoutDecision decision = Find(deck, chart, ChartDecisionKind.ScaleRule, "chart/axis:value").Single();

        Assert.AreEqual(row, decision.Measured["row"]);
        Assert.AreEqual(numbers.Min(), decision.Measured["dataMinimum"]);
        Assert.AreEqual(numbers.Max(), decision.Measured["dataMaximum"]);
        Assert.AreEqual((double)(numbers.Max() - numbers.Min())!, decision.Measured["range"], 1e-9);
        Assert.AreEqual(!double.IsNaN(threshold), decision.Measured.ContainsKey("threshold"));
        if (!double.IsNaN(threshold))
        {
            Assert.AreEqual(threshold, decision.Measured["threshold"], 0.001);
        }
    }

    [TestMethod]
    public void MajorUnit_HasItsBudget_UnlessTheFileFixesIt()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();

        ChartLayoutDecision decision = Find(deck, chart, ChartDecisionKind.IntervalBudget, "chart/axis:value").Single();

        ChartLayout layout = deck.GetLayout(chart);
        // The unit is chosen for the area before the ends of the labels take their room.
        Assert.IsGreaterThanOrEqualTo(layout.PlotAreaInner.Height.ToPoints() - 0.01, decision.Measured["axisLength"]);
        Assert.IsLessThanOrEqualTo(layout.PlotAreaOuter.Height.ToPoints() + 0.01, decision.Measured["axisLength"]);
        Assert.AreEqual(layout.Axes[1].Scale.MajorUnit, decision.Measured["unit"]);
        Assert.IsLessThanOrEqualTo(decision.Measured["unit"], decision.Measured["rawStep"]);

        chart.PlotArea.Axes[1].MajorUnit = 1;
        chart.PlotArea.Axes[1].Scaling = chart.PlotArea.Axes[1].Scaling with { Minimum = 0, Maximum = 4 };
        Assert.IsEmpty(Find(deck, chart, ChartDecisionKind.IntervalBudget));
        Assert.IsEmpty(Find(deck, chart, ChartDecisionKind.ScaleRule));
    }

    [TestMethod]
    public void LabelsThatAreNotDrawn_HaveTheirReason()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddLabeled(deck, 1, null, 9);
        chart.PlotArea.Axes[1].Scaling = chart.PlotArea.Axes[1].Scaling with { Maximum = 5 };
        chart.ShowDataLabelsOverMaximum = false;

        ChartLayoutDecision[] hidden = Find(deck, chart, ChartDecisionKind.LabelHidden);

        ChartTestDeck.AssertItems("chart/series:0/point:1|chart/series:0/point:2", hidden.Select(static item => string.Join('/', item.RefSteps)).Order(StringComparer.Ordinal));
        Assert.AreEqual(9, hidden.Single(static item => item.RefSteps[^1] == "point:2").Measured["value"]);
        Assert.IsEmpty(hidden.Single(static item => item.RefSteps[^1] == "point:1").Measured, "There is no value.");
    }

    [TestMethod]
    [DataRow(ChartType.Treemap)]
    [DataRow(ChartType.Sunburst)]
    public void NamesWithoutRoom_AreHidden(ChartType type)
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.AddWhole(deck, type, [new NewChartSeries("Size", [10_000, 1])], ExtendedTestChart.Level("a,a long name"));

        ChartLayoutDecision hidden = Find(deck, chart, ChartDecisionKind.LabelHidden).Single();

        Assert.AreEqual("chart/series:0/point:1", string.Join('/', hidden.RefSteps));
        Assert.IsTrue(hidden.Measured.ContainsKey("room"));
    }

    [TestMethod]
    public void MovedLabelsOfAPie_HaveTheirDistance()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(300, 200);
        PieChartGroup group = ChartTestDeck.AddGroup(chart, new PieChartGroup(is3D: false));
        _ = ChartTestDeck.AddSeries(group, 0, "S", [100, .. Enumerable.Repeat((double?)1, 8)]);
        DataLabelSettings labels = group.GetOrCreateDataLabels();
        (labels.ShowValue, labels.ShowCategoryName, labels.Position) = (true, true, DataLabelPosition.BestFit);

        ChartLayoutDecision[] moved = Find(deck, chart, ChartDecisionKind.LabelMoved);

        Assert.IsNotEmpty(moved);
        Assert.IsTrue(moved.All(static item => item.Measured["distance"] > 0 && item.Measured["leaderLine"] is 0 or 1));
    }

    [TestMethod]
    public void UnusablePlaces_HaveWhatWasUsedInstead()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.5, 0.1, 0.9, 0.8);

        ChartLayoutDecision place = Find(deck, chart, ChartDecisionKind.LayoutFallback, "chart/plotArea").Single();

        Assert.AreEqual(0.9, place.Measured["width"]);
        Assert.AreEqual(0.5, place.Measured["x"]);
        Assert.IsTrue(place.Measured["usedX"] < 0.5 || place.Measured["usedWidth"] < 0.9);
        Assert.IsLessThanOrEqualTo(1.0001, place.Measured["usedX"] + place.Measured["usedWidth"]);
    }

    // The model refuses such bounds; only a file can have them.
    [TestMethod]
    public void BoundsWithoutARange_HaveTheAutomaticOnes()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);
        ChartAxisInput[] axes = [.. input.Axes.Select(static axis => axis.Role == AxisRole.PrimaryValue ? axis with { Options = axis.Options with { Minimum = 8, Maximum = 2 } } : axis)];
        var trace = new ChartLayoutTrace();

        ChartFrameLayout layout = ChartLayoutEngine.Layout(input with { Axes = [.. axes] }, 500, 300, deck.NewMeasurer(chart), ChartRenderParameters.Default, trace);

        ChartLayoutDecision bounds = trace.GetDecisions().Single(static decision => decision.Kind == ChartDecisionKind.LayoutFallback);
        Assert.AreEqual("chart/axis:value", string.Join('/', bounds.RefSteps));
        Assert.AreEqual(8, bounds.Measured["minimum"]);
        Assert.AreEqual(2, bounds.Measured["maximum"]);
        Assert.AreEqual(layout.Axes!.PrimaryValue!.Scale!.Maximum, bounds.Measured["usedMaximum"]);
    }

    [TestMethod]
    public void Passes_AreCountedOnce()
    {
        using var deck = new ChartTestDeck();

        ChartLayoutDecision decision = Find(deck, deck.AddColumns(), ChartDecisionKind.IterationSummary).Single();

        Assert.AreEqual(1, decision.Measured["converged"]);
        Assert.IsGreaterThanOrEqualTo(1, decision.Measured["passes"]);
    }

    [TestMethod]
    public void Limits_HaveTheActualCount()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, points: 7);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;

        string Limit(ChartRenderLimits limits)
        {
            ChartLayoutDecision decision = Find(deck, chart, ChartDecisionKind.LimitApplied, null, limits).Single();
            return decision.Reason.Split(' ')[0] + " " + decision.Measured["limit"] + " " + decision.Measured["actual"];
        }

        Assert.AreEqual("MaxSeriesPerChart 2 3", Limit(new ChartRenderLimits { MaxSeriesPerChart = 2 }));
        Assert.AreEqual("MaxPlottedPointsPerChart 10 21", Limit(new ChartRenderLimits { MaxPlottedPointsPerChart = 10 }));
        Assert.AreEqual("MaxDataLabels 4 21", Limit(new ChartRenderLimits { MaxDataLabels = 4 }));
    }

    [TestMethod]
    public void TrendlineWithoutNumbers_HasItsPoints()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 0);
        ChartSeries series = ChartTestDeck.AddSeries(chart.PlotArea.Groups[0], 0, "S", -1, 2, 0, 4);
        _ = series.AddTrendline(TrendlineType.Linear);
        _ = series.AddTrendline(TrendlineType.Exponential);

        ChartLayoutDecision decision = Find(deck, chart, ChartDecisionKind.TrendlineSkipped).Single();

        Assert.AreEqual("chart/series:0/trendline:1", string.Join('/', decision.RefSteps));
        Assert.AreEqual(4, decision.Measured["points"]);
        Assert.AreEqual(2, decision.Measured["offending"]);
    }

    [TestMethod]
    public void ManyDecisions_AreCut()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddLabeled(deck, [1, .. new double?[1500]]);

        ChartLayoutDecision[] hidden = Find(deck, chart, ChartDecisionKind.LabelHidden);

        Assert.HasCount(1001, hidden);
        Assert.AreEqual(500, hidden[^1].Measured["leftOut"]);
    }

    [TestMethod]
    public void WithoutTheOption_NothingIsRecorded_AndTheLayoutIsTheSame()
    {
        foreach (Chart chart in CreateCharts(out IDisposable owner, out ChartTestDeck deck))
        {
            ChartLayout plain = deck.GetLayout(chart);
            ChartLayout traced = deck.GetLayout(chart, s_traced);

            Assert.IsEmpty(plain.Trace);
            Assert.IsNull(plain.Run!.Trace);
            Assert.AreEqual(traced.Axes.Count > 0, traced.Trace.Count > 0, "Only axes have to decide something here.");
            Assert.AreNotSame(plain.Run, traced.Run);
            Assert.AreEqual(Dump(plain), Dump(traced), chart.Type.ToString());
            GC.KeepAlive(owner);
        }
    }

    [TestMethod]
    public void TracedLayout_AlsoAnswersWithoutTheTrace()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartLayout traced = deck.GetLayout(chart, s_traced);

        ChartLayout plain = deck.GetLayout(chart);

        Assert.AreSame(traced.Run, plain.Run);
        Assert.IsEmpty(plain.Trace);
    }

    private static List<Chart> CreateCharts(out IDisposable owner, out ChartTestDeck deck)
    {
        deck = new ChartTestDeck();
        owner = deck;
        Chart columns = AddLabeled(deck, 3, null, 8, 2);
        _ = columns.ShowLegend(LegendPosition.Right);
        List<Chart> charts = [columns, deck.AddColumns(series: 3, points: 60, width: 200)];
        foreach (ChartType type in new[] { ChartType.Pie, ChartType.StackedBar, ChartType.LineWithMarkers, ChartType.Column3D, ChartType.Treemap, ChartType.Waterfall })
        {
            charts.Add(ExtendedTestChart.AddWhole(deck, type, [new NewChartSeries("Size", [4, 1, 7, 2])], ExtendedTestChart.Level("a,b,c,d")));
        }

        return charts;
    }

    // The records have lists, which are equal only when they are the same object.
    private static string Dump(ChartLayout layout)
    {
        IEnumerable<string?> axes = layout.Axes.Select(static axis => axis.Scale + " " + axis.BandBounds + string.Join(';', axis.TickLabels));
        IEnumerable<string> points = layout.Series.SelectMany(static series => series.Points).Select(static point => point.ToString());
        IEnumerable<string>? entries = layout.Legend?.Entries.Select(static entry => entry.ToString());
        return string.Join('\n', [layout.PlotAreaInner.ToString(), layout.PlotAreaOuter.ToString(), layout.Title?.ToString(), .. axes, .. points, .. entries ?? [], .. layout.Notes.Select(static note => note.ToString())]);
    }
}
