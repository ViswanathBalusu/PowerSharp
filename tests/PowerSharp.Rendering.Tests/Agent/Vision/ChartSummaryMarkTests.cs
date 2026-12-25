// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>What a mark map says about a chart in words and numbers (T17.31.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-198")]
public sealed class ChartSummaryMarkTests
{
    [TestMethod]
    public void ChartMark_HasTheSummaryAndTheData()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 3);

        MarkMap marks = Render(deck, chart, new VisionRenderOptions()).Marks;

        ChartSummary summary = chart.CreateSummary();
        string[] lines = marks.Entries.Single().Summary!.Split('\n');
        Assert.HasCount(1 + 1 + 2, lines);
        Assert.AreEqual(summary.AltText, lines[0]);
        Assert.AreEqual(string.Join(" | ", summary.Table.Header), lines[1]);
        Assert.AreEqual(string.Join(" | ", summary.Table.Rows[1]), lines[3]);
        Assert.Contains("\"summary\":", marks.ToJson());
    }

    [TestMethod]
    public void Parts_OnlyTheFirstHasTheSummary()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);

        MarkMap marks = Render(deck, chart, new VisionRenderOptions { MarkScope = MarkScope.ChartElements }).Marks;

        Assert.StartsWith(chart.CreateSummary().AltText, marks.Entries[0].Summary);
        Assert.IsGreaterThan(5, marks.Entries.Count);
        Assert.IsTrue(marks.Entries.Skip(1).All(static entry => entry.Summary is null));
    }

    [TestMethod]
    [DataRow(MarkScope.TopLevelShapes)]
    [DataRow(MarkScope.ChartElements)]
    public void Crop_HasTheSummary(MarkScope scope)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        _ = chart.ShowLegend(LegendPosition.Right);
        var options = new VisionRenderOptions { MarkScope = scope, Crop = ElementRef.Parse(ElementRef.Of(chart) + "/legend") };

        MarkMap marks = Render(deck, chart, options).Marks;

        Assert.StartsWith(chart.CreateSummary().AltText, marks.Entries.Single(static entry => entry.Summary is not null).Summary);
    }

    [TestMethod]
    public void Text_IsCutAtTheBudget()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, points: 10);

        string whole = Render(deck, chart, new VisionRenderOptions()).Marks.Entries[0].Summary!;
        string cut = Render(deck, chart, new VisionRenderOptions { MaxSummaryLength = 40 }).Marks.Entries[0].Summary!;

        Assert.AreEqual(whole[..39] + "\u2026", cut);
        Assert.AreEqual(whole, Render(deck, chart, new VisionRenderOptions { MaxSummaryLength = whole.Length }).Marks.Entries[0].Summary);
        MarkMap none = Render(deck, chart, new VisionRenderOptions { MaxSummaryLength = 0 }).Marks;
        Assert.IsNull(none.Entries[0].Summary);
        Assert.DoesNotContain("summary", none.ToJson());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Render(deck, chart, new VisionRenderOptions { MaxSummaryLength = -1 }));
    }

    private static VisionImage Render(ChartTestDeck deck, Chart chart, VisionRenderOptions options)
    {
        Assert.IsNotNull(chart.Frame);
        return VisionRenderer.Render(deck.Slide, options with { MaxLongEdge = 400 }, deck.Fonts, default);
    }
}
