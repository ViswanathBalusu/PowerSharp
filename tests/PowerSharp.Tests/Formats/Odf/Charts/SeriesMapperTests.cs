// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SeriesMapperTests
{
    [TestMethod]
    [Requirement("FR-ODP-273")]
    public void Series_OfAnotherClassOnTheSecondaryAxis_MakesACombination()
    {
        using var run = OdfChartRun.Plot(
            "bar",
            "chart:stacked=\"true\"",
            ["|", "|", "chart:class=\"chart:line\" chart:attached-axis=\"secondary-y\"|"],
            "<chart:axis chart:dimension=\"x\" chart:name=\"primary-x\"/><chart:axis chart:dimension=\"y\" chart:name=\"primary-y\"/><chart:axis chart:dimension=\"y\" chart:name=\"secondary-y\"/>");

        IReadOnlyList<ChartSeries> series = run.Chart.Series;
        Assert.AreEqual(ChartType.Combination, run.Chart.Type);
        Assert.AreEqual(ChartType.StackedColumn, series[1].Type);
        Assert.AreEqual(ChartType.Line, series[2].Type);
        Assert.AreEqual(AxisGroup.Secondary, series[2].Group.AxisGroup);
        Assert.IsFalse(run.Chart.PlotArea.GetAxis(AxisRole.SecondaryValue)!.IsDeleted);
        CollectionAssert.AreEqual((double?[])[21, 22, 23], OdfChartRun.Numbers(series[2].Values));
    }

    [TestMethod]
    [Requirement("FR-ODP-273")]
    public void DataPoints_AreRepeatedAndOverrideTheSeries()
    {
        using var run = OdfChartRun.Plot(
            "bar",
            series: ["chart:style-name=\"s\"|<chart:data-point chart:repeated=\"2\"/><chart:data-point chart:style-name=\"p\"/>"],
            styles: OdfChartRun.Style("s", "", "draw:fill=\"solid\" draw:fill-color=\"#112233\"") + OdfChartRun.Style("p", "", "draw:fill=\"solid\" draw:fill-color=\"#ff0000\""));

        ChartSeries series = run.Chart.Series[0];
        Assert.AreEqual("112233", ColorOf(series.Format.Fill));
        Assert.HasCount(1, series.PointFormats);
        Assert.AreEqual(2, series.PointFormats[0].Index);
        Assert.AreEqual("FF0000", ColorOf(series.PointFormats[0].Format.Fill));
    }

    [TestMethod]
    [Requirement("FR-ODP-277")]
    public void Line_HasItsStrokeAndSymbol()
    {
        using var run = OdfChartRun.Plot(
            "line",
            series: ["chart:style-name=\"s\"|"],
            styles: OdfChartRun.Style(
                "s",
                "chart:symbol-type=\"named-symbol\" chart:symbol-name=\"diamond\" chart:symbol-width=\"0.25cm\" chart:symbol-height=\"0.25cm\"",
                "draw:stroke=\"solid\" svg:stroke-width=\"0.1cm\" svg:stroke-color=\"#00aa00\" draw:fill-color=\"#0000ff\""));

        ChartSeries series = run.Chart.Series[0];
        Assert.AreEqual(MarkerSymbol.Diamond, series.Marker!.Symbol);
        Assert.AreEqual(7, series.Marker.Size);
        Assert.AreEqual("0000FF", ColorOf(series.Marker.Format.Fill));
        Assert.AreEqual("00AA00", ColorOf(series.Format.Line!.Fill));
        Assert.AreEqual(36_000L, series.Format.Line.Width!.Value.Emu);
        Assert.AreEqual(ChartType.LineWithMarkers, series.Type);
    }

    [TestMethod]
    [DataRow("value", "false", "false", true, false, false, false)]
    [DataRow("percentage", "false", "false", false, true, false, false)]
    [DataRow("value-and-percentage", "true", "false", true, true, true, false)]
    [DataRow("none", "true", "true", false, false, true, true)]
    [Requirement("FR-ODP-273")]
    public void Labels_ShowWhatTheStyleSays(string number, string text, string symbol, bool value, bool percentage, bool category, bool key)
    {
        using var run = OdfChartRun.Plot(
            "circle",
            series: ["chart:style-name=\"s\"|"],
            styles: OdfChartRun.Style("s", "chart:data-label-number=\"" + number + "\" chart:data-label-text=\"" + text + "\" chart:data-label-symbol=\"" + symbol + "\" chart:label-position=\"outside\"", children: "<chart:label-separator><text:p>; </text:p></chart:label-separator>"));

        DataLabelSettings labels = run.Chart.Series[0].DataLabels!;
        Assert.AreEqual((value, percentage, category, key), (labels.ShowValue, labels.ShowPercentage, labels.ShowCategoryName, labels.ShowLegendKey));
        Assert.AreEqual("; ", labels.Separator);
        Assert.AreEqual(DataLabelPosition.OutsideEnd, labels.Position);
    }

    [TestMethod]
    [Requirement("FR-ODP-273")]
    public void Label_OfAPoint_HasItsOwnText()
    {
        using var run = OdfChartRun.Plot("bar", series: ["|<chart:data-point/><chart:data-point><chart:data-label><text:p>Peak</text:p></chart:data-label></chart:data-point>"]);

        DataLabel label = run.Chart.Series[0].DataLabels!.Labels.Single();
        Assert.AreEqual(1, label.Index);
        Assert.AreEqual("Peak", label.GetText());
    }

    [TestMethod]
    [DataRow("linear", "", TrendlineType.Linear)]
    [DataRow("logarithmic", "", TrendlineType.Logarithmic)]
    [DataRow("exponential", "", TrendlineType.Exponential)]
    [DataRow("power", "", TrendlineType.Power)]
    [DataRow("polynomial", "chart:regression-max-degree=\"4\"", TrendlineType.Polynomial)]
    [DataRow("moving-average", "chart:regression-period=\"3\"", TrendlineType.MovingAverage)]
    [Requirement("FR-ODP-273")]
    public void RegressionCurve_OfEachType_IsATrendline(string type, string more, TrendlineType expected)
    {
        using var run = OdfChartRun.Plot(
            "line",
            series: ["|<chart:regression-curve chart:style-name=\"r\"><chart:equation chart:display-equation=\"true\" chart:display-r-square=\"true\"/></chart:regression-curve>"],
            styles: OdfChartRun.Style("r", "chart:regression-type=\"" + type + "\" " + more, "draw:stroke=\"solid\" svg:stroke-color=\"#ff0000\""));

        Trendline line = run.Chart.Series[0].Trendlines.Single();
        Assert.AreEqual(expected, line.Type);
        Assert.IsTrue(line.DisplayEquation);
        Assert.IsTrue(line.DisplayRSquared);
        Assert.AreEqual("FF0000", ColorOf(line.Format.Line!.Fill));
        Assert.AreEqual(expected == TrendlineType.Polynomial ? 4 : 2, line.Order);
        Assert.AreEqual(expected == TrendlineType.MovingAverage ? 3 : 2, line.Period);
    }

    [TestMethod]
    [Requirement("FR-ODP-273")]
    public void RegressionCurve_WithExtrapolationAndIntercept_KeepsThem()
    {
        using var run = OdfChartRun.Plot(
            "line",
            series: ["|<chart:regression-curve chart:style-name=\"r\"/>"],
            styles: OdfChartRun.Style("r", "chart:regression-type=\"linear\" loext:regression-name=\"Trend\" loext:regression-extrapolate-forward=\"1.5\" loext:regression-extrapolate-backward=\"0.5\" loext:regression-force-intercept=\"true\" loext:regression-intercept-value=\"2\""));

        Trendline line = run.Chart.Series[0].Trendlines.Single();
        Assert.AreEqual(("Trend", 1.5, 0.5, (double?)2), (line.Name, line.Forward, line.Backward, line.Intercept));
    }

    [TestMethod]
    [DataRow("constant", "chart:error-upper-limit=\"0.5\" chart:error-lower-limit=\"0.5\"", ErrorBarValueType.Fixed, 0.5)]
    [DataRow("percentage", "chart:error-percentage=\"5\"", ErrorBarValueType.Percentage, 5d)]
    [DataRow("standard-deviation", "", ErrorBarValueType.StandardDeviation, 1d)]
    [DataRow("standard-error", "", ErrorBarValueType.StandardError, 0d)]
    [DataRow("variance", "", ErrorBarValueType.Fixed, 2d / 3)]
    [DataRow("error-margin", "chart:error-margin=\"10\"", ErrorBarValueType.Fixed, 0.3)]
    [Requirement("FR-ODP-273")]
    public void ErrorIndicator_OfEachCategory_IsAnErrorBar(string category, string more, ErrorBarValueType expected, double value)
    {
        using var run = OdfChartRun.Plot(
            "line",
            series: ["|<chart:error-indicator chart:dimension=\"y\" chart:style-name=\"e\"/>"],
            styles: OdfChartRun.Style("e", "chart:error-category=\"" + category + "\" chart:error-upper-indicator=\"true\" chart:error-lower-indicator=\"false\" " + more));

        ErrorBars bars = run.Chart.Series[0].ErrorBars.Single();
        Assert.AreEqual(expected, bars.ValueType);
        Assert.AreEqual(ErrorBarType.Plus, bars.Type);
        Assert.AreEqual(value, bars.Value, 1e-9);
        Assert.AreEqual(category is "variance" or "error-margin" ? 1 : 0, run.Read.Count("PS2325"));
    }

    [TestMethod]
    [Requirement("FR-ODP-273")]
    public void ErrorIndicator_WithCellRanges_HasTheValuesOfTheTable()
    {
        using var run = OdfChartRun.Open(
            "chart:class=\"chart:line\"",
            "<chart:plot-area><chart:series chart:values-cell-range-address=\"local-table.$B$2:.$B$4\"><chart:error-indicator chart:dimension=\"y\" chart:style-name=\"e\"/></chart:series></chart:plot-area>" + OdfChartRun.Table(3),
            OdfChartRun.Style("e", "chart:error-category=\"cell-range\" chart:error-upper-indicator=\"true\" chart:error-lower-indicator=\"true\" chart:error-upper-range=\"local-table.$C$2:.$C$4\" chart:error-lower-range=\"local-table.$D$2:.$D$4\""));

        ErrorBars bars = run.Chart.Series[0].ErrorBars.Single();
        Assert.AreEqual(ErrorBarValueType.Custom, bars.ValueType);
        CollectionAssert.AreEqual((double?[])[11, 12, 13], OdfChartRun.Numbers(bars.Plus!));
        CollectionAssert.AreEqual((double?[])[21, 22, 23], OdfChartRun.Numbers(bars.Minus!));
    }

    [TestMethod]
    [Requirement("FR-ODP-273")]
    [Requirement("FR-ODP-279")]
    public void MeanValue_HasNoFormAndIsReported()
    {
        using var run = OdfChartRun.Plot("line", series: ["|<chart:mean-value/>"]);

        Assert.IsInstanceOfType<ChartFrame>(run.Shape);
        Assert.AreEqual(1, run.Read.Count("PS2325"));
    }

    private static string? ColorOf(Fill? fill)
    {
        return (fill as SolidFill)?.Color.Srgb.ToHex().TrimStart('#').ToUpperInvariant();
    }
}
