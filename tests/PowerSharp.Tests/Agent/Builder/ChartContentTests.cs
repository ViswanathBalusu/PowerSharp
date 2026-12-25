// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>Chart content of outlines becomes charts (T38.13.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-184")]
public sealed class ChartContentTests
{
    [TestMethod]
    public void TypeCategoriesAndSeries_MapToTheChart()
    {
        DeckBuildResult result = Build("""{ "type": "clusteredColumn", "title": "Litres", "categories": ["Q1", "Q2"], "series": [ { "name": "North", "values": [1.5, null] }, { "name": "South", "values": [3, 4] } ] }""");
        using Presentation deck = result.Presentation!;
        Chart chart = ChartOf(deck);
        Assert.IsEmpty(result.Report.Warnings);
        Assert.AreEqual(ChartType.ClusteredColumn, chart.Type);
        Assert.AreEqual("Litres", chart.Title!.GetEffectiveText());
        Assert.AreEqual("North,South", string.Join(',', chart.Series.Select(static series => series.GetEffectiveName())));
        Assert.AreEqual("Q1,Q2", string.Join(',', Enumerable.Range(0, 2).Select(i => chart.Series[0].Categories[i].Text)));
        Assert.AreEqual(1.5, chart.Series[0].Values[0].Number);
        Assert.AreEqual(4, chart.Series[1].Values[1].Number);
        Assert.IsFalse(string.IsNullOrWhiteSpace(chart.Frame.AltText));
    }

    [TestMethod]
    public void ACombination_DrawsTheFurtherSeriesAsLines()
    {
        DeckBuildResult result = Build("""{ "type": "combination", "categories": ["a"], "series": [ { "name": "x", "values": [1] }, { "name": "y", "values": [2] } ] }""");
        using Presentation deck = result.Presentation!;
        Chart chart = ChartOf(deck);
        Assert.AreEqual(ChartType.Combination, chart.Type);
        Assert.HasCount(2, chart.PlotArea.Groups);
    }

    [TestMethod]
    public void NumericCategories_AreTheXValuesOfAScatterChart()
    {
        DeckBuildResult result = Build("""{ "type": "scatterWithMarkers", "categories": ["2", "5"], "series": [ { "name": "x", "values": [1, 3] } ] }""");
        using Presentation deck = result.Presentation!;
        Assert.AreEqual(5, ChartOf(deck).Series[0].Categories[1].Number);
    }

    [TestMethod]
    public void DataThatTheTypeCannotShow_IsATableWithAWarning()
    {
        // A bubble chart needs sizes, which an outline does not have.
        DeckBuildResult result = Build("""{ "type": "bubble", "categories": ["1"], "series": [ { "name": "x", "values": [1] } ] }""");
        using Presentation deck = result.Presentation!;
        Assert.AreEqual("/slides/0/chart", result.Report.Warnings.Single().JsonPointer);
        Assert.HasCount(1, deck.Slides[0].Shapes.Descendants().OfType<Table>().ToList());
    }

    private static Chart ChartOf(Presentation deck)
    {
        return deck.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single().Chart;
    }

    private static DeckBuildResult Build(string chart)
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson("""{ "slides": [ { "title": "Sales", "chart": ~ } ] }""".Replace("~", chart, System.StringComparison.Ordinal)));
        Assert.IsEmpty(result.Report.Errors.Select(static error => error.Message).ToArray());
        return result;
    }
}
