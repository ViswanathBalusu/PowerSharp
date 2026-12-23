// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.View;

/// <summary><c>chart.layout.trace</c> and <c>chart.layout.readability</c> (T17.32.02, T17.32.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ChartTraceFieldsTests
{
    [TestMethod]
    [Requirement("FR-CHR-211")]
    public void Trace_IsThereAtTheLevelFull()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 40, width: 300);

        JsonElement layout = ChartViewDeck.Describe(deck, DetailLevel.Full).GetProperty("layout");

        JsonElement strategy = layout.GetProperty("trace").EnumerateArray().Single(static item => item.GetProperty("kind").GetString() == "labelStrategy");
        StringAssert.EndsWith(strategy.GetProperty("ref").GetString(), "/chart/axis:category");
        Assert.AreEqual(deck.GetLayout(chart).Axes[0].TickLabelSkip, strategy.GetProperty("measured").GetProperty("skip").GetInt32());
        Assert.IsGreaterThan(10, strategy.GetProperty("reason").GetString()!.Length);
        Assert.IsFalse(ChartViewDeck.Describe(deck, DetailLevel.Style).GetProperty("layout").TryGetProperty("trace", out _));
    }

    [TestMethod]
    [Requirement("FR-CHR-202")]
    public void Readability_IsThereAtTheLevelLayout()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 40, width: 300);

        JsonElement score = ChartViewDeck.Describe(deck, DetailLevel.Layout).GetProperty("layout").GetProperty("readability");

        ChartReadabilityScore expected = ChartReadability.Evaluate(deck.GetLayout(chart));
        Assert.AreEqual(expected.Score, score.GetProperty("score").GetInt32());
        Assert.AreEqual(expected.Factors.Count(static factor => factor.Penalty > 0), score.GetProperty("factors").GetArrayLength());
        Assert.IsTrue(score.GetProperty("factors").EnumerateArray().Any(static factor => factor.GetProperty("name").GetString() == "hiddenCategoryLabels"));
    }
}
