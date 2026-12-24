// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Modes;

/// <summary>T17.33.01, FR-CHR-205: the patterns, dash styles and symbols of spec 17 section 6.18.</summary>
[TestClass]
[Requirement("FR-CHR-205")]
public sealed class ColorVisionSafeOverlaysTests
{
    [TestMethod]
    public void Areas_TakeThePatternsInTurn()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 10);

        PlottedGroup group = Build(chart).Groups[0];

        ChartTestDeck.AssertItems(
            "|WideUpwardDiagonal|DarkHorizontal|WideDownwardDiagonal|DarkVertical|DiagonalCross|SmallGrid|DottedDiamond||WideUpwardDiagonal",
            group.Series.Select(static series => series.Style.Overlay?.Pattern));
        PlottedGroup plain = ChartRenderInputBuilder.Build(chart).Groups[0];
        CollectionAssert.AreEqual(plain.Series.Select(static series => series.Style.Fill).ToArray(), group.Series.Select(static series => series.Style.Fill).ToArray(), "the colors stay");
    }

    [TestMethod]
    public void Lines_TakeTheDashesAndSymbolsInTurn()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        LineChartGroup group = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false), 1, 2);
        for (int i = 0; i < 10; i++)
        {
            ChartSeries series = ChartTestDeck.AddSeries(group, i, "S" + i, 1, 2, 3);
            series.Format.Line = new LineProperties(Length.FromPoints(2), fill: ChartTestDeck.Solid(9), dash: LineDash.Preset(PresetLineDash.Dot));
        }

        PlottedGroup plotted = Build(chart).Groups[0];

        ChartTestDeck.AssertItems(
            "Solid|Dash|SystemDot|DashDot|LargeDash|LargeDashDot|SystemDash|LargeDashDotDot|Solid|Dash",
            plotted.Series.Select(static series => ((PresetDash)series.Style.Line!.Dash!).Value));
        ChartTestDeck.AssertItems("Circle|Square|Triangle|Diamond|X|Star|Plus|Dash|Circle|Square", plotted.Series.Select(static series => series.Marker!.Symbol));
        Assert.IsTrue(plotted.Series.All(static series => series.Style.Overlay is null && series.Style.Line!.Width == Length.FromPoints(2)));

        // Strokes have a line and nothing to fill, and shapes have a fill, whatever the automatic symbol was.
        Assert.IsTrue(plotted.Series.All(static series => ChartAutomaticFormat.IsStroked(series.Marker!.Symbol) ? series.Marker.Style is { Fill: null, Line.Fill: SolidFill } : series.Marker.Style.Fill is SolidFill));
        Assert.AreEqual(PresetLineDash.Dot, ((PresetDash)group.Series[0].Format.Line!.Dash!).Value, "the deck stays as it is");
    }

    [TestMethod]
    public void APointOfALine_HasTheDashAndTheSymbolOfItsSeries()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        LineChartGroup group = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false), 1, 2);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1, 2);
        ChartSeries second = ChartTestDeck.AddSeries(group, 1, "B", 1, 2);
        second.GetOrCreatePointFormat(1).Format.Line = new LineProperties(Length.FromPoints(3), fill: ChartTestDeck.Solid(7), dash: LineDash.Preset(PresetLineDash.Dot));

        (ChartElementStyle style, PlottedMarker? marker) = ChartFormatCache.Resolve(Build(chart).Groups[0].Series[1], 1);

        Assert.AreEqual(PresetLineDash.Dash, ((PresetDash)style.Line!.Dash!).Value);
        Assert.AreEqual(Length.FromPoints(3), style.Line.Width);
        Assert.AreEqual(MarkerSymbol.Square, marker!.Symbol);
    }

    [TestMethod]
    public void VariedPoints_TakeThePatternsOfTheirLegendEntries()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        PieChartGroup group = ChartTestDeck.AddGroup(chart, new PieChartGroup(is3D: false));
        _ = ChartTestDeck.AddSeries(group, 0, "A", 3, 2, 1);
        _ = chart.ShowLegend();

        ChartRenderInput input = Build(chart);

        const string Expected = "|WideUpwardDiagonal|DarkHorizontal";
        ChartTestDeck.AssertItems(Expected, Enumerable.Range(0, 3).Select(point => ChartFormatCache.Resolve(input.Groups[0].Series[0], point).Style.Overlay?.Pattern));
        ChartTestDeck.AssertItems(Expected, input.Legend!.Entries.Select(static entry => entry.Style.Overlay?.Pattern));
    }

    // 60% of the lightness; a dark color gets 40% of white on top.
    [TestMethod]
    [DataRow(200, 200, 200, 120)]
    [DataRow(128, 128, 128, 77)]
    [DataRow(120, 120, 120, 174)]
    [DataRow(0, 0, 0, 102)]
    public void TheLines_AreDarkerOrLighterThanTheFill(int red, int green, int blue, int expected)
    {
        var overlay = new ChartOverlay(PresetPattern.DarkHorizontal, ColorSpec.FromSrgb(255, 0, 0));
        using var deck = new ChartTestDeck();
        Themes.EffectiveTheme theme = deck.Slide.GetEffectiveTheme();

        PatternFill fill = overlay.GetFill(Fill.Solid(ColorSpec.FromSrgb((byte)red, (byte)green, (byte)blue)), theme.Resolve);

        ColorF color = theme.Resolve(fill.Foreground!);
        Assert.AreEqual(expected, color.R * 255, 1.0);
        Assert.AreEqual(expected, color.B * 255, 1.0);
        Assert.AreEqual(0, theme.Resolve(fill.Background!).A);
    }

    private static ChartRenderInput Build(Chart chart)
    {
        return ChartRenderInputBuilder.Build(chart, hasOverlays: true);
    }
}
