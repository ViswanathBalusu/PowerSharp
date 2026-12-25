// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Images of the parts of a chart (T17.24.06, FR-CHR-174, PSA1701, PSA1702).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-174")]
public sealed class ChartCropResolverTests
{
    private const int Padding = 16;

    [TestMethod]
    public void Legend_IsShownWithItsPadding()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        _ = chart.ShowLegend(LegendPosition.Right);
        ChartBox box = deck.GetLayout(chart).Legend!.Bounds;

        VisionImage image = Render(deck, chart, "/legend");

        double margin = Padding / image.Scale;
        Assert.AreEqual(100 + box.X.ToPoints() - margin, image.Region.X, 0.1);
        Assert.AreEqual(50 + box.Y.ToPoints() - margin, image.Region.Y, 0.1);
        Assert.AreEqual(box.Width.ToPoints() + (2 * margin), image.Region.Width, 0.2);
        Assert.AreEqual(box.Height.ToPoints() + (2 * margin), image.Region.Height, 0.2);
    }

    [TestMethod]
    [DataRow("/plotArea")]
    [DataRow("/title")]
    [DataRow("/legend/legendEntry:1")]
    [DataRow("/axis:category")]
    [DataRow("/axis:value")]
    [DataRow("/series:1")]
    [DataRow("/series:1/point:2")]
    [DataRow("/series:1/point:2/dataLabels")]
    [DataRow("/series:1/dataLabels")]
    [DataRow("/series:0/trendline:0")]
    [DataRow("/series:0/errorBars:y")]
    public void EachPart_IsInItsImage_WhichIsSmallerThanTheChart(string part)
    {
        using var deck = new ChartTestDeck();
        Chart chart = CreateFull(deck);

        VisionImage image = Render(deck, chart, part);

        Assert.IsLessThan(500 * 300, image.Region.Width * image.Region.Height);
        Assert.IsTrue(image.Region.X > 80 && image.Region.Y > 30 && image.Region.Right < 620 && image.Region.Bottom < 370, image.Region.ToString());
    }

    [TestMethod]
    [DataRow("/axis:value", "the axis is deleted")]
    [DataRow("/legend", "the legend is hidden")]
    [DataRow("/legend/legendEntry:0", "the legend is hidden")]
    [DataRow("/title", "the chart has no title")]
    [DataRow("/dataTable", "the chart has no data table")]
    [DataRow("/axis:category/title", "the axis has no title")]
    [DataRow("/series:0/point:1", "the point is blank or beyond the ends of the axis")]
    [DataRow("/series:0/dataLabels", "the series has no labels")]
    public void PartThatIsNotDrawn_IsPSA1701_WithTheReason(string part, string reason)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 1, points: 3);
        chart.PlotArea.Axes.Single(static axis => axis.Kind == AxisKind.Value).IsDeleted = true;
        chart.Series[0].Values.SetContent(ChartTestDeck.Numbers(1, null, 3));

        ChartElementException error = Assert.ThrowsExactly<ChartElementException>(() => Render(deck, chart, part));

        Assert.AreEqual("PSA1701", error.Code.Value);
        Assert.AreEqual(reason, error.Found);
        Assert.AreEqual("plotArea axis:category series:0", string.Join(' ', error.Expected));
        Assert.EndsWith(part, error.ElementReference!);
    }

    [TestMethod]
    public void TruncatedAndDeletedLegendEntries_ArePSA1701()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 40, points: 1);
        _ = chart.ShowLegend(LegendPosition.Right);
        chart.Legend!.HideEntry(0);

        Assert.AreEqual("the legend entry is deleted", Assert.ThrowsExactly<ChartElementException>(() => Render(deck, chart, "/legend/legendEntry:0")).Found);
        Assert.AreEqual("the legend has no room for this entry", Assert.ThrowsExactly<ChartElementException>(() => Render(deck, chart, "/legend/legendEntry:39")).Found);
    }

    [TestMethod]
    [DataRow(ChartType.Pie, "/axis:value")]
    [DataRow(ChartType.ClusteredColumn, "/axis:secondaryValue")]
    [DataRow(ChartType.ClusteredColumn, "/legend/legendEntry:9")]
    [DataRow(ChartType.ClusteredColumn, "/series:9")]
    [DataRow(ChartType.ClusteredColumn, "/series:0/point:9")]
    [DataRow(ChartType.ClusteredColumn, "/floor")]
    [DataRow(ChartType.ClusteredColumn, "/workbook")]
    public void PartThatTheChartCannotHave_IsPSA1702_WithTheValidSteps(ChartType type, string part)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.Slide.Shapes.Shapes.AddChart(type, Tests.Text.FitTestDeck.Bounds(100, 50, 500, 300), ChartSampleData.Get(type)).Chart;
        _ = chart.ShowLegend(LegendPosition.Right);

        ChartElementException error = Assert.ThrowsExactly<ChartElementException>(() => Render(deck, chart, part));

        Assert.AreEqual("PSA1702", error.Code.Value);
        Assert.AreEqual(part[1..], error.Found);
        CollectionAssert.Contains(error.Expected.ToArray(), "legend");
        Assert.AreEqual(type != ChartType.Pie, error.Expected.Contains("axis:value"));
    }

    [TestMethod]
    public void WholeChart_IsShownAsItsFrame()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();

        VisionImage image = Render(deck, chart, string.Empty);

        Assert.IsTrue(image.Region.X <= 100 && image.Region.Y <= 50 && image.Region.Right >= 600 && image.Region.Bottom >= 350);
    }

    private static Chart CreateFull(ChartTestDeck deck)
    {
        Chart chart = deck.AddColumns(series: 2, points: 3);
        _ = chart.SetTitle("Sales");
        _ = chart.ShowLegend(LegendPosition.Right);
        chart.Series[1].GetOrCreateDataLabels().ShowValue = true;
        _ = chart.Series[0].AddTrendline(TrendlineType.Linear);
        _ = chart.Series[0].SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1);
        return chart;
    }

    private static VisionImage Render(ChartTestDeck deck, Chart chart, string part)
    {
        Assert.IsTrue(ElementRef.TryParse(ElementRef.Of(chart) + part, out ElementRef? crop));
        return VisionRenderer.Render(deck.Slide, new VisionRenderOptions { Crop = crop, CropPaddingPx = Padding, MaxLongEdge = 400, Marks = false }, deck.Fonts, default);
    }
}
