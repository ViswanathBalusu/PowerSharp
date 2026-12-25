// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Charts.Effective;

/// <summary>TR-CHM-009, T16.16.03: the automatic colors and formats. The expected colors were read from pictures that PowerPoint 16.0 build 20625 made; two units of 255 are the error of the measurement.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-026")]
[Requirement("FR-CHM-048")]
[Requirement("FR-CHM-095")]
[Requirement("FR-CHM-109")]
public sealed class AutomaticColorTests
{
    private static void AssertClose(string expected, string actual)
    {
        string[] wanted = expected.Split(' ');
        string[] found = actual.Split(' ');
        Assert.HasCount(wanted.Length, found, actual);
        for (int i = 0; i < wanted.Length; i++)
        {
            (Rgb24 a, Rgb24 b) = (ColorSpec.FromHex(wanted[i]).Srgb, ColorSpec.FromHex(found[i]).Srgb);
            Assert.IsTrue(System.Math.Abs(a.R - b.R) <= 2 && System.Math.Abs(a.G - b.G) <= 2 && System.Math.Abs(a.B - b.B) <= 2, i + ": " + wanted[i] + " and " + found[i] + " in " + actual);
        }
    }

    private static string SeriesColors(Chart chart)
    {
        return string.Join(' ', chart.Series.Select(series => ChartStyleDeck.Hex(chart, series.GetAutomaticColor())));
    }

    [TestMethod]
    [DataRow(2, 1, "4472C4")]
    [DataRow(2, 7, "3B64AD D26E2A 929292 E2AA00 5089BC 62993E 8FA2D4")]
    [DataRow(3, 1, "4472C4")]
    [DataRow(3, 2, "3B64AD 8FA2D4")]
    [DataRow(3, 3, "375DA1 4472C4 A7B5DB")]
    [DataRow(3, 4, "335899 3F6AB7 7991CE B3BEDF")]
    [DataRow(3, 5, "315493 3B64AD 4472C4 8FA2D4 BAC4E2")]
    [DataRow(3, 7, "2E4F8B 375DA1 3D68B3 4472C4 8197D0 A7B5DB C3CCE5")]
    [DataRow(4, 3, "C46627 ED7D31 F4B9A4")]
    [DataRow(5, 3, "888888 A5A5A5 CBCBCB")]
    [DataRow(8, 3, "5B8E39 70AD47 B4CFA8")]
    [DataRow(1, 5, "616161 B3B3B3 818181 505050 959595")]
    [DataRow(1, 7, "555555 9E9E9E 727272 464646 838383 C1C1C1 9A9A9A")]
    public void Series_HaveTheColorsOfPowerPoint(int style, int count, string expected)
    {
        AssertClose(expected, SeriesColors(ChartStyleDeck.Load(count, style)));
    }

    [TestMethod]
    public void SixtySeries_SpreadOverElevenVariations()
    {
        string[] colors = SeriesColors(ChartStyleDeck.Load(60)).Split(' ');
        AssertClose("2B4A83 9F521D 6D6D6D AC8000 3A678F 49732D 315493", string.Join(' ', colors.Take(7)));
        AssertClose("BAC4E2 F5C7B8 D5D5D5 FFE0B5 BED1EA C3D8BB", string.Join(' ', colors.TakeLast(6)));
        Assert.HasCount(60, colors.Distinct().ToArray());
    }

    [TestMethod]
    public void TheHighestIndex_CountsNotTheNumberOfSeries()
    {
        Chart chart = ChartStyleDeck.Load("<c:style val=\"3\"/>", "<c:barChart><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/></c:ser><c:ser><c:idx val=\"4\"/><c:order val=\"1\"/></c:ser>" + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes);
        AssertClose("315493 BAC4E2", SeriesColors(chart));
        Assert.AreEqual(1, chart.Series[0].GetAutomaticColor().Transforms.Count);
        Assert.AreEqual(SchemeColor.Accent1, chart.Series[0].GetAutomaticColor().Scheme);
    }

    [TestMethod]
    [DataRow("pieChart", true, "375DA1 4472C4 A7B5DB")]
    [DataRow("doughnutChart", true, "375DA1 4472C4 A7B5DB")]
    [DataRow("ofPieChart", true, "335899 3F6AB7 7991CE")]
    [DataRow("lineChart", true, "375DA1 4472C4 A7B5DB")]
    [DataRow("barChart", true, "375DA1 4472C4 A7B5DB")]
    [DataRow("areaChart", true, "4472C4 4472C4 4472C4")]
    [DataRow("barChart", false, "4472C4 4472C4 4472C4")]
    [DataRow("pieChart", false, "4472C4 4472C4 4472C4")]
    public void Points_VaryInThePieFamilyAndInASingleSeries(string group, bool vary, string expected)
    {
        Chart chart = ChartStyleDeck.Load(1, 3, group, vary);
        AssertClose(expected, string.Join(' ', chart.Series[0].Points.Select(point => ChartStyleDeck.Hex(chart, point.GetAutomaticColor()))));
        EffectiveChartSeries series = chart.GetEffective().Series[0];
        AssertClose(expected, string.Join(' ', Enumerable.Range(0, 3).Select(index => ChartStyleDeck.Hex(chart, group == "lineChart" ? series.GetPoint(index).Format.Line.Fill.Value : series.GetPoint(index).Format.Fill.Value))));
    }

    [TestMethod]
    public void ThePointAfterTheLastOfAPieOfPie_StandsForTheSecondPlot()
    {
        Chart chart = ChartStyleDeck.Load(1, 3, "ofPieChart", vary: true);
        AssertClose("B3BEDF", ChartStyleDeck.Hex(chart, chart.GetEffective().Series[0].GetPoint(3).Format.Fill.Value));
    }

    [TestMethod]
    public void AbsentVaryColors_CountAsTrue()
    {
        Chart chart = ChartStyleDeck.Load(1, 3, "pieChart");
        chart.PlotArea.Groups[0].VaryColors = null;
        AssertClose("375DA1", ChartStyleDeck.Hex(chart, chart.Series[0].Points[0].GetAutomaticColor()));
    }

    [TestMethod]
    public void InvertedNegatives_AreWhiteWithALine()
    {
        Chart chart = ChartStyleDeck.Load(inSeries: "<c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></c:spPr><c:invertIfNegative val=\"1\"/>");
        ChartSeries series = chart.Series[0];
        Assert.AreEqual("FFFFFF", ChartStyleDeck.Hex(chart, series.Points[1].GetAutomaticColor()));
        EffectiveChartSeries effective = chart.GetEffective().Series[0];
        Assert.AreEqual(("FF0000", "FFFFFF", "000000", Length.FromPoints(0.5), "FF0000"), (
            ChartStyleDeck.Hex(chart, effective.GetPoint(0).Format.Fill.Value),
            ChartStyleDeck.Hex(chart, effective.GetPoint(1).Format.Fill.Value),
            ChartStyleDeck.Hex(chart, effective.GetPoint(1).Format.Line.Fill.Value),
            effective.GetPoint(1).Format.Line.Width.Value,
            ChartStyleDeck.Hex(chart, effective.GetPoint(2).Format.Fill.Value)));

        series.InvertedFillColor = ColorSpec.FromSrgb(0, 0, 255);
        Assert.AreEqual("0000FF", ChartStyleDeck.Hex(chart, chart.GetEffective().Series[0].GetPoint(1).Format.Fill.Value));
        Assert.AreEqual("0000FF", ChartStyleDeck.Hex(chart, series.Points[1].GetAutomaticColor()));
    }

    // Entry 3 of the fills of the theme is the color with half the light, and entry 3 of the effects has a shadow.
    [TestMethod]
    [DataRow(2, "4472C4", "NoFill", false)]
    [DataRow(10, "4472C4", "FFFFFF", false)]
    [DataRow(18, "2F528F", "NoFill", false)]
    [DataRow(26, "2F528F", "NoFill", true)]
    [DataRow(34, "4472C4", "2F528F", false)]
    [DataRow(42, "2F528F", "NoFill", true)]
    public void Rows_TakeTheirTreatmentFromTheTheme(int style, string fill, string line, bool hasShadow)
    {
        Chart chart = ChartStyleDeck.Load(1, style);
        EffectiveShapeFormat format = chart.Series[0].Format.GetEffective();
        AssertClose(fill, ChartStyleDeck.Hex(chart, format.Fill.Value));
        string found = ChartStyleDeck.Hex(chart, format.Line.Fill.Value);
        if (line == "NoFill")
        {
            Assert.AreEqual((line, false), (found, format.Line.IsVisible));
        }
        else
        {
            AssertClose(line, found);
        }

        Assert.AreEqual(hasShadow, format.Effects.Value is EffectList { OuterShadow: not null });
        Assert.AreEqual(SourceLevel.Automatic, format.Fill.Source);
    }

    [TestMethod]
    [DataRow(2, 1.5, 6)]
    [DataRow(10, 2.5, 8)]
    [DataRow(26, 3.5, 10)]
    [DataRow(42, 2.5, 8)]
    public void Lines_AreAMultipleOfTheFirstThemeLine(int style, double width, int markerSize)
    {
        Chart chart = ChartStyleDeck.Load(2, style, ChartStyleDeck.Lines);
        EffectiveChartSeries series = chart.GetEffective().Series[1];
        Assert.AreEqual((Length.FromPoints(width), true, markerSize, MarkerSymbol.Square), (series.Format.Line.Width.Value, series.Format.Line.IsVisible, series.Marker!.Size.Value, series.Marker.Symbol.Value));
        AssertClose("ED7D31", ChartStyleDeck.Hex(chart, series.Format.Line.Fill.Value));
        Assert.IsInstanceOfType<NoFill>(series.Format.Fill.Value);
    }

    [TestMethod]
    [DataRow(28575, 7)]
    [DataRow(12700, 5)]
    [DataRow(38100, 9)]
    public void AutomaticMarker_GrowsWithTheDeclaredLineWithoutTheFraction(int width, int size)
    {
        Chart chart = ChartStyleDeck.Load(group: ChartStyleDeck.Lines, inSeries: $"<c:spPr><a:ln w=\"{width}\"/></c:spPr>");
        EffectiveChartSeries series = chart.GetEffective().Series[0];
        Assert.AreEqual((size, size), (series.Marker!.Size.Value, series.GetPoint(0).Marker!.Size.Value));
        Assert.AreEqual((LineCap.Round, SourceLevel.Automatic), (series.Format.Line.Cap.Value, series.Format.Line.Cap.Source));
    }

    [TestMethod]
    public void VariedPointsOfALine_HaveTheSymbolOfTheirIndex()
    {
        const string SecondPoint = "<c:dPt><c:idx val=\"1\"/><c:spPr><a:ln w=\"12700\"/></c:spPr></c:dPt>";
        EffectiveChartSeries varied = ChartStyleDeck.Load(group: ChartStyleDeck.Lines, vary: true, afterSeries: SecondPoint).GetEffective().Series[0];
        Assert.AreEqual((MarkerSymbol.Diamond, MarkerSymbol.Square, MarkerSymbol.Triangle), (varied.GetPoint(0).Marker!.Symbol.Value, varied.GetPoint(1).Marker!.Symbol.Value, varied.GetPoint(2).Marker!.Symbol.Value));

        EffectiveChartSeries same = ChartStyleDeck.Load(group: ChartStyleDeck.Lines, afterSeries: SecondPoint).GetEffective().Series[0];
        Assert.AreEqual((MarkerSymbol.Diamond, MarkerSymbol.Diamond), (same.GetPoint(1).Marker!.Symbol.Value, same.GetPoint(2).Marker!.Symbol.Value));
    }

    [TestMethod]
    public void Markers_RepeatAfterNine()
    {
        Chart chart = ChartStyleDeck.Load(10, group: ChartStyleDeck.Lines);
        Assert.AreEqual("Diamond Square Triangle X Star Circle Plus Dot Dash Diamond", string.Join(' ', chart.GetEffective().Series.Select(static series => series.Marker!.Symbol.Value)));
        Assert.IsNull(ChartStyleDeck.Load().GetEffective().Series[0].Marker);
    }

    [TestMethod]
    [DataRow(2, "NoFill", "NoFill", "NoFill", "000000", "BCBCBC")]
    [DataRow(34, "FFFFFF", "898989", "E7E7E7", "000000", "BCBCBC")]
    [DataRow(35, "FFFFFF", "898989", "E9EBF5", "000000", "BCBCBC")]
    [DataRow(42, "000000", "NoFill", "3F3F3F", "FFFFFF", "595959")]
    public void Structure_HasTheColorsOfItsRow(int style, string area, string border, string plotArea, string axis, string minor)
    {
        Chart chart = ChartStyleDeck.Load(1, style);
        chart.PlotArea.Axes[1].SetGridlines(major: true, minor: true);
        EffectiveChart effective = chart.GetEffective();
        EffectiveChartAxis values = effective.Axes[1];
        string found = string.Join(' ', new[] { effective.ChartArea.Fill.Value, effective.ChartArea.Line.Fill.Value, effective.PlotArea.Fill.Value, values.Format.Line.Fill.Value, values.MajorGridlines!.Line.Fill.Value }.Select(fill => ChartStyleDeck.Hex(chart, fill)));
        Assert.AreEqual(string.Join(' ', area, border, plotArea, axis, axis), found);
        Assert.AreEqual(Length.FromPoints(0.5), values.MinorGridlines!.Line.Width.Value);
        Assert.AreEqual(minor, ChartStyleDeck.Hex(chart, values.MinorGridlines.Line.Fill.Value));
        Assert.AreEqual(effective.PlotArea.Fill, effective.BackWall.Fill);
    }

    [TestMethod]
    public void UpAndDownBars_AreALightAndADarkColor()
    {
        Chart chart = ChartStyleDeck.Load("<c:style val=\"3\"/>", "<c:lineChart>" + ChartDeck.Series + "<c:upDownBars><c:upBars/><c:downBars/></c:upDownBars><c:hiLowLines/>" + ChartDeck.AxisIds + "</c:lineChart>" + ChartDeck.Axes);
        var group = (LineChartGroup)chart.PlotArea.Groups[0];
        ColorSpec up = ((SolidFill)group.UpDownBars!.UpBars.GetEffective().Fill.Value).Color;
        ColorSpec down = ((SolidFill)group.UpDownBars.DownBars.GetEffective().Fill.Value).Color;
        Assert.AreEqual((ColorTransform.Tint(Ratio.FromPercent(25)), ColorTransform.Shade(Ratio.FromPercent(25))), (up.Transforms[0], down.Transforms[0]));
    }

    [TestMethod]
    public void SurfaceBands_UseThePaletteOverTheBands()
    {
        Chart chart = ChartStyleDeck.Load(1, 3);
        var appearance = ChartAppearance.Of(chart);
        AssertClose("375DA1 4472C4 A7B5DB", string.Join(' ', Enumerable.Range(0, 3).Select(band => ChartStyleDeck.Hex(chart, AutomaticColorResolver.BandColor(appearance, band, 3)))));
    }

    [TestMethod]
    [DataRow(ExtendedChartLayout.Waterfall, "Accent1 Accent2 Accent3 Accent1")]
    [DataRow(ExtendedChartLayout.Treemap, "Accent1 Accent1 Accent2 Accent2")]
    [DataRow(ExtendedChartLayout.Sunburst, "Accent1 Accent1 Accent2 Accent2")]
    [DataRow(ExtendedChartLayout.Histogram, "Accent1 Accent1 Accent1 Accent1")]
    [DataRow(ExtendedChartLayout.Funnel, "Accent1 Accent1 Accent1 Accent1")]
    [DataRow(ExtendedChartLayout.BoxWhisker, "Accent2 Accent2 Accent2 Accent2")]
    [DataRow(ExtendedChartLayout.Pareto, "Accent2 Accent2 Accent2 Accent2")]
    public void ExtendedLayouts_HaveTheirRules(ExtendedChartLayout layout, string expected)
    {
        var chart = new Chart(ChartKind.Extended);
        var group = new ExtendedChartGroup(layout);
        chart.PlotArea.GroupList.AttachLast(group);
        var series = new ChartSeries(1, 0);
        var numbers = new NumericValueStore(4);
        foreach (double value in (double[])[4, -1, 2, 3])
        {
            _ = numbers.TryAdd(numbers.Length, value);
        }

        series.Values.SetContent(ChartValueContent.OfNumbers(null, null, 4, numbers));
        series.Categories.SetContent(ChartValueContent.OfTexts(null, 4, ["a", "b", "c", "d"], ["A", null, "B", null]));
        group.SeriesList.AttachLast(series);
        if (layout == ExtendedChartLayout.Waterfall)
        {
            series.Points[2].IsSubtotal = true;
        }

        Assert.AreEqual(expected, string.Join(' ', series.Points.Select(static point => point.GetAutomaticColor().Scheme)));
    }
}
