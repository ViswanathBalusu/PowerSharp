// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-137")]
[Requirement("RR-CHR-235")]
public sealed class FunnelTests
{
    // Each of the five categories has 48 points of the height, and the largest value the 400 points of the width.
    [TestMethod]
    public void Layout_FiveCategories_AreCentered()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Funnel, [100, 50, -5, 20, 25], ExtendedTestChart.Level("a,b,c,d,e"));
        chart.PlotArea.Axes[0].CategoryGapWidth = 0;

        ImmutableArray<PlottedBars> bars = ExtendedTestChart.LayOut<ImmutableArray<PlottedBars>>(deck, chart);

        ChartTestDeck.AssertItems("50 30 400 48|150 78 200 48|210 174 80 48|200 222 100 48", bars[0].Bars.Select(static bar => ExtendedTestChart.Text(bar.Bounds)));
        ChartTestDeck.AssertItems("0|1|3|4", bars[0].Bars.Select(static bar => bar.Point));
    }

    [TestMethod]
    public void Layout_CategoryLabels_AreAtTheLeftFromTopToBottom()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Funnel, [3, 2, 1], ExtendedTestChart.Level("a,b,c"));
        chart.PlotArea.Axes[0].IsDeleted = false;

        ChartFrameLayout layout = ExtendedTestChart.NewContext(deck, chart).Layout;

        ImmutableArray<ChartPlacedText> labels = layout.PlacedAxes.Single(static axis => axis.Axis.Role == AxisRole.PrimaryCategory).Labels;
        ChartTestDeck.AssertItems("a|b|c", labels.OrderBy(static label => label.Bounds.Y).Select(static label => label.Text.Input.Text));
        Assert.IsTrue(labels.All(label => label.Bounds.Right < layout.PlotInner.X));
    }
}
