// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class PieColorTests
{
    [TestMethod]
    public void Draw_VariedColors_AreOnePerPoint()
    {
        string[] varied = Fills(static group => group.VaryColors = true);
        string[] uniform = Fills(static group => group.VaryColors = false);

        Assert.HasCount(3, varied.Distinct());
        Assert.HasCount(1, uniform.Distinct());

        // The color of the first series is that of the first point.
        Assert.AreEqual(varied[0], uniform[0]);
    }

    // The fill of the series is stronger than varied colors, and that of a point stronger than both.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Draw_DeclaredFills_AreStronger(bool varies)
    {
        string[] fills = Fills(group =>
        {
            group.VaryColors = varies;
            group.Series[0].Format.Fill = ChartTestDeck.Solid(7);
            group.Series[0].GetOrCreatePointFormat(1).Format.Fill = ChartTestDeck.Solid(8);
        });

        ChartTestDeck.AssertItems("070000|080000|070000", fills);
    }

    private static string[] Fills(Action<PieChartGroup> change)
    {
        using var deck = new ChartTestDeck();
        PieChartGroup group = FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false));
        _ = FamilyTestChart.AddSeries(group, null, null, 1, 2, 3);
        change(group);
        return [.. FamilyTestChart.List(deck.Build()).Where(static item => item.StartsWith("fill", StringComparison.Ordinal)).Select(static item => item[5..11])];
    }
}
