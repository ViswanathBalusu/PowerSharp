// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-122")]
public sealed class BranchColorsTests
{
    [TestMethod]
    [DataRow(ChartType.Treemap)]
    [DataRow(ChartType.Sunburst)]
    public void Apply_ThreeBranchesAndAnOverride_HaveTheirColors(ChartType type)
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, type, [4, 3, 2, 1], ExtendedTestChart.Level("a,b,c,d"), ExtendedTestChart.Level("X,,Y,Z"));
        chart.Series[0].Points[1].GetOrCreateFormat().Format.Fill = ChartTestDeck.Solid(9);

        PlottedSeries nodes = ChartRenderInputBuilder.Build(chart).Groups[0].Series[0];

        // The nodes are X, a, b, Y, c, Z and d.
        Fill[] accents = [.. new[] { SchemeColor.Accent1, SchemeColor.Accent2, SchemeColor.Accent3 }.Select(static accent => Fill.Solid(ColorSpec.FromScheme(accent)))];
        Fill[] expected = [accents[0], accents[0], ChartTestDeck.Solid(9), accents[1], accents[1], accents[2], accents[2]];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], ChartFormatCache.Resolve(nodes, i).Style.Fill, "node " + i);
        }
    }

    // What a branch declares holds for all below it that declare nothing.
    [TestMethod]
    public void Apply_FormatOfABranch_IsInherited()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Sunburst, [4, 3, 2], ExtendedTestChart.Level("a,b,c"), ExtendedTestChart.Level("X,,Y"));
        ChartSeries series = chart.Series[0];
        var branch = new HierarchyLevelFormat(pointIndex: 0, level: 1);
        branch.Format.Fill = ChartTestDeck.Solid(7);
        Assert.IsTrue(series.HierarchyFormats.Add(branch));
        series.Points[1].GetOrCreateFormat().Format.Fill = ChartTestDeck.Solid(9);

        PlottedSeries nodes = ChartRenderInputBuilder.Build(chart).Groups[0].Series[0];

        Assert.AreEqual(ChartTestDeck.Solid(7), ChartFormatCache.Resolve(nodes, 0).Style.Fill);
        Assert.AreEqual(ChartTestDeck.Solid(7), ChartFormatCache.Resolve(nodes, 1).Style.Fill);
        Assert.AreEqual(ChartTestDeck.Solid(9), ChartFormatCache.Resolve(nodes, 2).Style.Fill);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2)), ChartFormatCache.Resolve(nodes, 3).Style.Fill);
    }
}
