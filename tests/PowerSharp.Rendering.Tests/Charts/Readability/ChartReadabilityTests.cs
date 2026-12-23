// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Readability;

/// <summary>The factors of the readability score (T17.32.03). The penalties are those of spec 17 section 6.16.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-200")]
public sealed class ChartReadabilityTests
{
    private static SolidFill Rgb(byte red, byte green, byte blue)
    {
        return new SolidFill(ColorSpec.FromSrgb(red, green, blue));
    }

    /// <summary>Adds a chart that loses nothing.</summary>
    private static Chart AddGood(ChartTestDeck deck, int points = 3, double width = 500)
    {
        Chart chart = deck.AddColumns(series: 2, points, width);
        chart.Format.Fill = Rgb(255, 255, 255);
        chart.Series[0].Format.Fill = Rgb(0xC0, 0x40, 0x00);
        chart.Series[1].Format.Fill = Rgb(0x10, 0x20, 0x80);
        _ = chart.SetTitle("Sales");
        chart.Title!.TextFormat.DefaultRun.Fill = Rgb(0, 0, 0);
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.TextFormat.DefaultRun.Fill = Rgb(0, 0, 0);
        }

        return chart;
    }

    private static ChartReadabilityScore Evaluate(ChartTestDeck deck, Chart chart)
    {
        return ChartReadability.Evaluate(deck.GetLayout(chart));
    }

    private static ReadabilityFactor AssertOnly(ChartReadabilityScore score, string name, double penalty)
    {
        ReadabilityFactor factor = score.Factors.Single(static item => item.Penalty > 0);
        Assert.AreEqual(name, factor.Name);
        Assert.AreEqual(penalty, factor.Penalty, 0.01);
        Assert.AreEqual((int)Math.Round(100 - penalty, MidpointRounding.AwayFromZero), score.Score);
        return factor;
    }

    [TestMethod]
    public void GoodChart_LosesNothing()
    {
        using var deck = new ChartTestDeck();

        ChartReadabilityScore score = Evaluate(deck, AddGood(deck));

        Assert.AreEqual(100, score.Score, string.Join(", ", score.Factors));
        ChartTestDeck.AssertItems(
            "labelOverlap|hiddenCategoryLabels|labelRotation|legendTruncation|colorDistinctness|smallText|textContrast|plotAreaFraction", score.Factors.Select(static factor => factor.Name));
    }

    [TestMethod]
    public void EqualCharts_HaveEqualScores()
    {
        using var deck = new ChartTestDeck();
        using var other = new ChartTestDeck();

        ChartReadabilityScore first = Evaluate(deck, AddGood(deck, points: 60));
        ChartReadabilityScore second = Evaluate(other, AddGood(other, points: 60));

        Assert.AreEqual(first.Score, second.Score);
        CollectionAssert.AreEqual(first.Factors.ToArray(), second.Factors.ToArray());
    }

    [TestMethod]
    public void OverlappingLabels_CostTheirShare()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGood(deck, points: 10);
        DataLabelSettings labels = chart.PlotArea.Groups[0].GetOrCreateDataLabels();
        (labels.ShowValue, labels.ShowSeriesName, labels.ShowCategoryName) = (true, true, true);
        labels.TextFormat.DefaultRun.Fill = Rgb(0, 0, 0);

        DataLabelLayout[] drawn = [.. deck.GetLayout(chart).Series.SelectMany(static series => series.Points).Select(static point => point.Label!)];
        double share = (double)drawn.Count(static label => label.Overlaps) / drawn.Length;

        Assert.IsGreaterThan(0, share);
        _ = AssertOnly(Evaluate(deck, chart), "labelOverlap", 25 * share);
    }

    [TestMethod]
    public void HiddenLabels_CostTheirShare_AndMoreAreWorse()
    {
        using var deck = new ChartTestDeck();
        Chart some = AddGood(deck, points: 60);
        Chart many = AddGood(deck, points: 200);
        foreach (Chart chart in new[] { some, many })
        {
            // A declared rotation is meant and costs nothing.
            chart.PlotArea.Axes[0].TickLabelRotation = Angle.FromDegrees(-90);
        }

        double share = deck.GetLayout(some).Axes[0].HiddenTickLabelCount / 60.0;
        Assert.IsGreaterThan(0, share);
        _ = AssertOnly(Evaluate(deck, some), "hiddenCategoryLabels", 20 * share);
        Assert.IsLessThan(Evaluate(deck, some).Score, Evaluate(deck, many).Score);
    }

    [TestMethod]
    public void TurnedLabels_CostFiveAndTen()
    {
        using var deck = new ChartTestDeck();
        Chart slanted = AddGood(deck, points: 6, width: 260);
        Chart upright = AddGood(deck, points: 30, width: 400);
        foreach (Chart chart in new[] { slanted, upright })
        {
            string[] names = [.. Enumerable.Range(0, chart == slanted ? 6 : 30).Select(static i => "abcdefgh" + (char)('a' + (i % 26)))];
            chart.Series[0].Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$A$19", names.Length, names));
        }

        Assert.AreEqual(-45, deck.GetLayout(slanted).Axes[0].TickLabelRotation.Degrees);
        Assert.AreEqual(-45, AssertOnly(Evaluate(deck, slanted), "labelRotation", 5).Measured);
        Assert.AreEqual(-90, deck.GetLayout(upright).Axes[0].TickLabelRotation.Degrees);
        Assert.AreEqual(10, Evaluate(deck, upright).Factors.Single(static factor => factor.Name == "labelRotation").Penalty);
    }

    [TestMethod]
    public void MissingLegendEntries_CostTheirShare()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGood(deck, points: 1);
        for (int i = 2; i < 40; i++)
        {
            // Points without a value draw nothing whose color could be mixed up.
            _ = ChartTestDeck.AddSeries(chart.PlotArea.Groups[0], i, "S" + i, (double?)null);
        }

        chart.ShowLegend(LegendPosition.Right).TextFormat.DefaultRun.Fill = Rgb(0, 0, 0);
        LegendLayout legend = deck.GetLayout(chart).Legend!;

        Assert.IsGreaterThan(0, legend.TruncatedEntryCount);
        _ = AssertOnly(Evaluate(deck, chart), "legendTruncation", 15 * legend.TruncatedEntryCount / 40.0);
    }

    [TestMethod]
    public void SimilarColors_Cost15()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGood(deck);
        chart.Series[1].Format.Fill = Rgb(0xC2, 0x42, 0x02);

        Assert.AreEqual(1, AssertOnly(Evaluate(deck, chart), "colorDistinctness", 15).Measured);
    }

    [TestMethod]
    public void SmallText_Costs10()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGood(deck);
        chart.PlotArea.Axes[1].TextFormat.DefaultRun.Size = Length.FromPoints(8);

        _ = AssertOnly(Evaluate(deck, chart), "smallText", 10);
        Assert.AreEqual(100, ChartReadability.Evaluate(deck.GetLayout(chart), new ChartReadabilityOptions { MinTextSize = 8 }).Score);
    }

    [TestMethod]
    public void PaleText_Costs10_WhereItsBackgroundIsKnown()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGood(deck);
        chart.Title!.TextFormat.DefaultRun.Fill = Rgb(200, 200, 200);

        _ = AssertOnly(Evaluate(deck, chart), "textContrast", 10);

        chart.Format.Fill = Fill.LinearGradient(Primitives.Angle.FromDegrees(0), new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(255, 255, 255)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 0)));
        Assert.AreEqual(100, Evaluate(deck, chart).Score, "A gradient is not one color.");
    }

    [TestMethod]
    public void TextWithoutAFillBehindIt_IsOnTheSlide_UnlessAShapeIsThere()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGood(deck);
        chart.Format.Fill = Fill.None;
        chart.Title!.TextFormat.DefaultRun.Fill = Rgb(250, 250, 250);
        Assert.AreEqual(90, Evaluate(deck, chart).Score);

        using var covered = new ChartTestDeck();
        _ = covered.Slide.Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Rectangle, Tests.Text.FitTestDeck.Bounds(90, 40, 100, 100));
        Chart above = AddGood(covered);
        above.Format.Fill = Fill.None;
        above.Title!.TextFormat.DefaultRun.Fill = Rgb(250, 250, 250);
        Assert.AreEqual(100, Evaluate(covered, above).Score);
    }

    [TestMethod]
    public void PaleLabelsInDarkColumns_AreGood_AndDarkOnesAreNot()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGood(deck);
        chart.Series[0].Format.Fill = Rgb(0x60, 0x10, 0x00);
        DataLabelSettings labels = chart.PlotArea.Groups[0].GetOrCreateDataLabels();
        (labels.ShowValue, labels.Position) = (true, DataLabelPosition.Center);
        labels.TextFormat.DefaultRun.Fill = Rgb(255, 255, 255);
        Assert.AreEqual(100, Evaluate(deck, chart).Score);

        labels.TextFormat.DefaultRun.Fill = Rgb(40, 40, 40);
        _ = AssertOnly(Evaluate(deck, chart), "textContrast", 10);
    }

    [TestMethod]
    [DataRow(0.3, 0.4)]
    [DataRow(0.2, 0.2)]
    public void SmallPlotArea_CostsWhatIsMissing(double width, double height)
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddGood(deck);
        chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.4, 0.4, width, height);

        ReadabilityFactor factor = AssertOnly(Evaluate(deck, chart), "plotAreaFraction", 10 * (0.3 - (width * height)) / 0.3);

        Assert.AreEqual(width * height, factor.Measured, 0.001);
    }
}
