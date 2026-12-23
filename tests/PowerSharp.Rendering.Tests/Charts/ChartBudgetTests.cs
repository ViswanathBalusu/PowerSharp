// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>The size of the drawings of charts (T17.28.02, NFR-CHR-005). Times and allocations are in the chart benchmarks.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-CHR-005")]
public sealed class ChartBudgetTests
{
    [TestMethod]
    public void TypicalChart_HasFewerThan2000Commands()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 4, points: 12);
        _ = chart.SetTitle("Sales by region");
        _ = chart.ShowLegend(LegendPosition.Bottom);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;

        int commands = deck.Build().DisplayList.CommandCount;

        Assert.IsGreaterThan(48, commands, "One for each bar at least.");
        Assert.IsLessThan(2000, commands);
        Assert.HasCount(48, deck.GetLayout(chart).Series.SelectMany(static series => series.Points).Where(static point => point.Label is not null));
    }

    // A line is one path, however many points it has.
    [TestMethod]
    public void Line_HasNoCommandForEachPoint()
    {
        Assert.AreEqual(CountLine(10), CountLine(2000));

        static int CountLine(int points)
        {
            using var deck = new ChartTestDeck();
            LineChartGroup group = Families.FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
            _ = Families.FamilyTestChart.AddSeries(group, null, 10, [.. Enumerable.Range(0, points).Select(static i => (double?)(i % 10))]);
            Families.FamilyTestChart.HideMarkers(group);
            return deck.Build().DisplayList.CommandCount;
        }
    }
}
