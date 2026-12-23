// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Legends;

/// <summary>
/// Entries S1 to S9 are 10 pt wide and the ones after them 15 pt, with a key of 5.4 pt in a slot of 10.8 pt; a row is 18 pt high. The chart is 500 x 300 pt
/// with a margin of 6 pt.
/// </summary>
[TestClass]
public sealed class LegendLayouterTests
{
    // 288 pt hold 16 rows.
    [TestMethod]
    [DataRow(3, 20.8 + 6, 54.0, 0)]
    [DataRow(12, 25.8 + 6, 216.0, 0)]
    [DataRow(60, 25.8 + 6, 288.0, 44)]
    public void Layout_Vertical_IsOneColumn(int series, double width, double height, int truncated)
    {
        using var deck = new ChartTestDeck();

        ChartPlacedLegend legend = LayOut(deck, series, LegendPosition.Right);

        Assert.AreEqual(width, legend.Bounds.Width, 0.05);
        Assert.AreEqual(height, legend.Bounds.Height, 0.05);
        Assert.AreEqual(truncated, legend.TruncatedEntryCount);
        Assert.HasCount(series - truncated, legend.Entries);
        Assert.HasCount(1, legend.Entries.Select(static entry => Math.Round(entry.Text.Bounds.X, 3)).Distinct());
    }

    // One row of up to 450 pt has a fifth more than its entries need: 3 x 20.8, or 9 x 20.8 + 3 x 25.8. For 60 entries 17 columns of 25.8 pt fit, which
    // makes 4 rows, for which 15 columns are enough.
    [TestMethod]
    [DataRow(3, 1.2 * 62.4, 18.0, 3)]
    [DataRow(12, 1.2 * 264.6, 18.0, 12)]
    [DataRow(60, 15 * 25.8, (4 * 18) - 1.5, 15)]
    public void Layout_Horizontal_IsAGridFilledByRows(int series, double width, double height, int columns)
    {
        using var deck = new ChartTestDeck();

        ChartPlacedLegend legend = LayOut(deck, series, LegendPosition.Bottom);

        Assert.AreEqual(width, legend.Bounds.Width, 0.1);
        Assert.AreEqual(height, legend.Bounds.Height, 0.05);
        Assert.AreEqual(0, legend.TruncatedEntryCount);
        double first = legend.Entries[0].Bounds.Y;
        Assert.AreEqual(columns, legend.Entries.Count(entry => Math.Abs(entry.Bounds.Y - first) < 0.01));
        ChartTestDeck.AssertItems(string.Join('|', Enumerable.Range(1, series).Select(static i => "S" + i)), legend.Entries.Select(static entry => entry.Text.Text.Input.Text));
    }

    // 100 x 120 pt at (50, 30): three columns of 33.3 pt, and four rows of 30 pt with the entry in the middle.
    [TestMethod]
    [DataRow(LegendPosition.Right)]
    [DataRow(LegendPosition.Bottom)]
    public void Layout_ManualRectangle_IsFilled(LegendPosition position)
    {
        using var deck = new ChartTestDeck();

        ChartPlacedLegend legend = LayOut(deck, 12, position, new ManualLayout(LayoutTarget.Outer, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.1, 0.1, 0.2, 0.4));

        ChartTestDeck.AssertRect(legend.Bounds, 50, 30, 100, 120);
        Assert.HasCount(12, legend.Entries);
        ChartTestDeck.AssertRect(legend.Entries[0].Bounds, 50 + 3.767, 39, 20.8, 12);
        ChartTestDeck.AssertRect(legend.Entries[4].Bounds, 50 + 33.333 + 3.767, 69, 20.8, 12);
    }

    private static ChartPlacedLegend LayOut(ChartTestDeck deck, int series, LegendPosition position, ManualLayout? layout = null)
    {
        Chart chart = deck.AddColumns(series, points: 1);
        chart.ShowLegend(position).Layout = layout;
        return deck.LayOut(chart).Legend!;
    }
}
