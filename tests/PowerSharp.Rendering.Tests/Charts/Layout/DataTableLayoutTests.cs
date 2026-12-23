// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class DataTableLayoutTests
{
    // A row is 12 + 3.37 pt high, and the names of two characters take 10 + 1.5 pt.
    [TestMethod]
    public void Layout_Table_IsUnderThePlotAndStandsForItsLabels()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        chart.PlotArea.ShowDataTable().ShowLegendKeys = false;

        // The labels of the value axis would need more space than the names.
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.TickLabelPosition = TickLabelPosition.None;

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartPlacedDataTable table = layout.DataTable!;
        const double Height = 3 * 15.37;

        // The table ends 5 pt above the edge of the chart, and starts 17 pt from the left.
        ChartTestDeck.AssertRect(table.Bounds, 17, 295 - Height, 472, Height, 0.05);
        Assert.AreEqual(17 + 10 + 4.5, layout.PlotInner.X, 0.05);
        Assert.AreEqual(table.Bounds.Y, layout.PlotInner.Bottom, 1e-6);
        Assert.HasCount(4, table.Rows);
        Assert.IsEmpty(table.Keys);
        ChartTestDeck.AssertItems("C1|C2|C3|S1|1|2|3|S2|1|2|3", table.Texts.Select(static text => text.Text.Input.Text));
    }

    [TestMethod]
    public void Layout_CellsStandUnderTheirCategories()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = chart.PlotArea.ShowDataTable();

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartRect second = layout.DataTable!.Texts[1].Bounds;
        Assert.AreEqual(layout.PlotInner.CenterX, second.CenterX, 1e-6);
        Assert.AreEqual(layout.PlotInner.Width / 3, second.Width, 1e-6);
    }

    [TestMethod]
    public void Layout_Keys_WidenTheNames()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        chart.PlotArea.ShowDataTable().ShowLegendKeys = true;

        ChartPlacedDataTable table = deck.LayOut(chart).DataTable!;

        Assert.HasCount(2, table.Keys);

        // The names of 10 pt, the slot of the key of 10.8 pt and 3 pt.
        Assert.AreEqual(17 + 10 + 10.8 + 3, table.CellsLeft, 0.05);
        Assert.IsGreaterThan(table.Bounds.X, table.Keys[0].X);
        Assert.IsLessThan(table.Texts[3].Bounds.X, table.Keys[0].Right, "The key is before the name.");
    }

    [TestMethod]
    [DataRow(true, false, false, 2)]
    [DataRow(false, true, false, 3)]
    [DataRow(false, false, true, 6)]
    [DataRow(true, true, true, 11)]
    [DataRow(false, false, false, 0)]
    public void Draw_Borders_FollowTheFlags(bool horizontal, bool vertical, bool outline, int lines)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        ChartDataTable table = chart.PlotArea.ShowDataTable();
        (table.ShowHorizontalBorder, table.ShowVerticalBorder, table.ShowOutline, table.ShowLegendKeys) = (horizontal, vertical, outline, false);
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            axis.IsDeleted = true;
        }

        ScenePage page = deck.Build();

        // One path has all lines, each with two points.
        int points = page.DisplayList.Commands.ToArray()
            .Where(static command => command.Opcode == Graphics.Commands.Opcode.StrokePath)
            .Sum(command => page.DisplayList.Resources.Paths[command.AsStrokePath().Path].Points.Length);
        Assert.AreEqual(2 * lines, points);
    }
}
