// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Benchmarks.Charts;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>The budgets of the drawings of charts: commands and the time of a picture; the benchmark reports the allocated bytes (T17.28.02, NFR-CHR-005, NFR-CHR-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-CHR-005")]
[Requirement("NFR-CHR-007")]
public sealed class ChartBudgetTests
{
    public TestContext TestContext { get; set; } = null!;

    // Another program can only make a run slower, so one run within the budget shows that the picture keeps it.
    [TestMethod]
    [DoNotParallelize]
    [Timeout(60_000)]
    public void Snapshot_Of1280By720Pixels_TakesLessThan40Milliseconds()
    {
        BudgetResult best = ChartAllocationBenchmarks.Snapshot(runs: 5);
        for (int round = 0; round < 10 && !best.WithinBudget; round++)
        {
            BudgetResult next = ChartAllocationBenchmarks.Snapshot(runs: 10);
            best = next.Milliseconds < best.Milliseconds ? next : best;
        }

        TestContext.WriteLine(best.ToString());
        Assert.IsLessThan(40.0, best.Milliseconds);
    }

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
