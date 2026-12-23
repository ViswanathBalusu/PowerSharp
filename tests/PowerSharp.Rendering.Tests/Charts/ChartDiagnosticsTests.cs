// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>The limits of charts and what a drawing reports (T17.26.01, spec 17 sections 8.1 and 8.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-185")]
public sealed class ChartDiagnosticsTests
{
    private static readonly RenderOptions s_default = new();

    // Draws the slide and gets "code count-or-detail-message" of every diagnostic, in the order of the codes.
    private static string Report(ChartTestDeck deck, ChartRenderLimits? limits = null)
    {
        _ = deck.Build(s_default with { ChartLimits = limits ?? ChartRenderLimits.Default });
        return string.Join('|', deck.Sink.Diagnostics.OrderBy(static item => item.Code.ToString(), StringComparer.Ordinal).Select(static item => item.Code + " " + item.Message));
    }

    [TestMethod]
    public void Limits_HaveTheDefaultsOfTheSpec()
    {
        ChartRenderLimits limits = ChartRenderLimits.Default;

        ChartTestDeck.AssertItems(
            "1048576|4096|1000000|100000|64|10000|100000|10000|2048|2000",
            new[]
            {
                limits.MaxPlottedPointsPerChart, limits.MaxSeriesPerChart, limits.MaxSurfaceCells, limits.MaxHierarchyNodes, limits.MaxHierarchyDepth, limits.MaxHistogramBins, limits.MaxDataLabels,
                limits.MaxLegendEntries, limits.MaxLabelTextLength, limits.MaxTrendlineSamples,
            }.Select(static limit => limit.ToString(CultureInfo.InvariantCulture)));
        Assert.AreEqual("MaxDataLabels", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => limits with { MaxDataLabels = 0 }).ParamName);
    }

    [TestMethod]
    public void TwoLimits_AreOneDiagnosticWithBothNames()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, points: 4);
        _ = chart.SetTitle("A title that is long");

        Assert.AreEqual(
            "PS1707 The chart has more content than a rendering limit lets through, and the rest is not drawn: MaxLabelTextLength (10), MaxSeriesPerChart (2).",
            Report(deck, new ChartRenderLimits { MaxSeriesPerChart = 2, MaxLabelTextLength = 10 }));
    }

    [TestMethod]
    [DataRow(true, 40, "PS1707 The chart has more content than a rendering limit lets through, and the rest is not drawn: MaxSurfaceCells (40).")]
    [DataRow(true, 81, "")]
    [DataRow(false, 40, "PS1707 The chart has more content than a rendering limit lets through, and the rest is not drawn: MaxSurfaceCells (40).")]
    public void Surface_OfTooManyCells_NamesTheLimit(bool is3D, int limit, string expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        SurfaceChartGroup group = ChartTestDeck.AddGroup(chart, new SurfaceChartGroup(is3D), 1, 2, 3);
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        _ = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        _ = ChartTestDeck.AddAxis(chart, 3, AxisKind.Series, 1, AxisPosition.Bottom);
        for (int i = 0; i < 10; i++)
        {
            _ = ChartTestDeck.AddSeries(group, i, "S", [.. Enumerable.Range(1, 10).Select(value => (double?)(value + i))]);
        }

        Assert.AreEqual(expected, Report(deck, new ChartRenderLimits { MaxSurfaceCells = limit }));
    }

    [TestMethod]
    public void TrendlinesThatFail_AreCounted_AndTheOnlyOneIsNamed()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        _ = FamilyTestChart.AddSeries(group, 1, null, 2, 5, 3);
        ChartSeries failing = FamilyTestChart.AddSeries(group, 2, null, -2, 5, 3);
        _ = failing.AddTrendline(TrendlineType.Linear);
        _ = failing.AddTrendline(TrendlineType.Exponential);

        Assert.AreEqual("PS1703 1 trendlines could not be computed (non-positive data for their type, too few distinct x values, singular fit).", Report(deck));
        StringAssert.EndsWith(deck.Sink.Diagnostics.Single().ElementRef, "/chart/series:1/trendline:1");

        _ = failing.AddTrendline(TrendlineType.Power);
        deck.Sink.Clear();

        StringAssert.StartsWith(Report(deck), "PS1703 2 trendlines");
    }

    [TestMethod]
    public void EveryChart_ReportsForItself()
    {
        using var deck = new ChartTestDeck();
        for (int i = 0; i < 2; i++)
        {
            Chart chart = deck.AddColumns();
            chart.Frame.DeclaredTransform = chart.Frame.DeclaredTransform! with { Rotation = Angle.FromDegrees(30) };
        }

        _ = Report(deck);

        deck.Sink.AssertCount("PS1708", 2);
        Assert.AreEqual(2, deck.Sink.Diagnostics.Select(static item => item.ElementRef).Distinct().Count());
        Assert.IsTrue(deck.Sink.Diagnostics.All(static item => item.Location?.PageIndex == 0));
    }
}
