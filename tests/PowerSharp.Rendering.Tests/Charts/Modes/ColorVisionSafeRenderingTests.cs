// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Modes;

/// <summary>T17.33.02, FR-CHR-205, FR-CHR-206: shapes and their keys have the same pattern, dash style and symbol.</summary>
[TestClass]
[Requirement("FR-CHR-206")]
public sealed class ColorVisionSafeRenderingTests
{
    private static readonly RenderOptions s_mode = new() { Charts = new ChartRenderOptions { ColorVisionSafe = true } };

    [TestMethod]
    public void Columns_WithLegendAndDataTable()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, points: 2);
        _ = chart.ShowLegend();
        chart.PlotArea.ShowDataTable().ShowLegendKeys = true;

        TestSceneEnvironment.AssertSnapshot(deck.Build(s_mode), "columns");
    }

    [TestMethod]
    public void Lines_WithLegend()
    {
        using var deck = new ChartTestDeck();
        _ = AddLines(deck).ShowLegend();

        TestSceneEnvironment.AssertSnapshot(deck.Build(s_mode), "lines");
    }

    [TestMethod]
    public void Pie_WithLegendAndLabelKeys()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddPie(deck);
        DataLabelSettings labels = chart.Series[0].GetOrCreateDataLabels();
        (labels.ShowValue, labels.ShowLegendKey) = (true, true);
        _ = chart.ShowLegend();

        TestSceneEnvironment.AssertSnapshot(deck.Build(s_mode), "pie");
    }

    // The columns of a series are one path. One pattern is on them and one on the key; the first series has none.
    [TestMethod]
    public void AKey_HasThePatternOfItsSeries()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2, points: 3);
        _ = chart.ShowLegend();

        Assert.AreEqual(2, CountPatterns(deck.Build(s_mode)));
        Assert.AreEqual(0, CountPatterns(deck.Build()));
    }

    // The solids of 3D charts are drawn face by face.
    [TestMethod]
    [DataRow(ChartGroupKind.Bar3D)]
    [DataRow(ChartGroupKind.Area3D)]
    [DataRow(ChartGroupKind.Pie3D)]
    public void Solids_HaveThePatterns(ChartGroupKind kind)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ChartGroup group = kind switch
        {
            ChartGroupKind.Bar3D => new BarChartGroup(is3D: true),
            ChartGroupKind.Area3D => new AreaChartGroup(is3D: true),
            _ => new PieChartGroup(is3D: true),
        };
        _ = ChartTestDeck.AddGroup(chart, group, kind == ChartGroupKind.Pie3D ? [] : [1, 2]);
        AddAxes(chart);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 3, 2, 1);
        _ = ChartTestDeck.AddSeries(group, 1, "B", 3, 2, 1);

        Assert.IsGreaterThan(0, CountPatterns(deck.Build(s_mode)));
        Assert.AreEqual(0, CountPatterns(deck.Build()));
    }

    [TestMethod]
    [DataRow(ExtendedChartLayout.Treemap)]
    [DataRow(ExtendedChartLayout.Sunburst)]
    [DataRow(ExtendedChartLayout.Waterfall)]
    [DataRow(ExtendedChartLayout.Funnel)]
    public void ExtendedCharts_AreDrawnTwiceTheSame(ExtendedChartLayout layout)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(kind: ChartKind.Extended);
        ChartGroup group = ChartTestDeck.AddGroup(chart, new ExtendedChartGroup(layout), 1, 2);
        AddAxes(chart);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 3, -1, 2);
        _ = chart.ShowLegend();

        string first = TestSceneEnvironment.Text(deck.Build(s_mode));

        Assert.AreEqual(first, TestSceneEnvironment.Text(deck.Build(s_mode)));
        if (layout is ExtendedChartLayout.Waterfall)
        {
            // The first increase has none; the decrease and the keys of both others have one.
            Assert.IsGreaterThanOrEqualTo(3, CountPatterns(deck.Build(s_mode)));
        }
    }

    internal static Chart AddLines(ChartTestDeck deck)
    {
        Chart chart = deck.AddChart();
        LineChartGroup group = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false), 1, 2);
        AddAxes(chart);
        for (int i = 0; i < 3; i++)
        {
            _ = ChartTestDeck.AddSeries(group, i, "S" + i, i + 1, i + 3);
        }

        return chart;
    }

    internal static Chart AddPie(ChartTestDeck deck)
    {
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new PieChartGroup(is3D: false)), 0, "A", 3, 2, 1);
        return chart;
    }

    private static void AddAxes(Chart chart)
    {
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        _ = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
    }

    private static int CountPatterns(ScenePage page)
    {
        int count = 0;
        foreach (Command command in page.DisplayList.Commands)
        {
            if (command.Opcode == Opcode.FillPath && page.DisplayList.Resources.Paints[command.AsFillPath().Paint] is PatternPaint)
            {
                count++;
            }
        }

        return count;
    }
}
