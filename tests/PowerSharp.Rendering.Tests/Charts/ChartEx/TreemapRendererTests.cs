// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-121")]
public sealed class TreemapRendererTests
{
    // Two branches of 3:1 share 400 × 240: 300 and 100 points wide. The first one has leaves of 2:1, the second one a single leaf.
    private static PlottedHierarchy LayOut(ParentLabelLayout parents)
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Treemap, [2, 1, 1], ExtendedTestChart.Level("a,b,c"), ExtendedTestChart.Level("X,,Y"));
        ((TreemapSettings)chart.Series[0].Extended!).ParentLabelLayout = parents;
        chart.Series[0].GetOrCreateDataLabels().ShowCategoryName = true;
        return ExtendedTestChart.LayOut<PlottedHierarchy>(deck, chart);
    }

    private static string Tiles(IEnumerable<TreemapTile> tiles)
    {
        return string.Join('|', tiles.Select(static tile => ExtendedTestChart.Text(tile.Bounds)));
    }

    private static string Names(PlottedHierarchy treemap)
    {
        return string.Join('|', treemap.Labels.Select(static label => label.Text.Input.Text));
    }

    [TestMethod]
    public void Layout_NoParentLabels_NamesOnlyTheLeaves()
    {
        PlottedHierarchy treemap = LayOut(ParentLabelLayout.None);

        Assert.AreEqual("50 30 200 240|250 30 100 240|350 30 100 240", Tiles(treemap.Tiles));
        Assert.IsEmpty(treemap.Banners);
        Assert.AreEqual("a|b|c", Names(treemap));

        // A leaf has its name at the lower left, 3.6 points from the edges.
        ChartRect name = treemap.Labels[0].Bounds;
        Assert.AreEqual(53.6, name.X, 0.01);
        Assert.AreEqual(270 - 3.6, name.Bottom, 0.01);
    }

    [TestMethod]
    public void Layout_OverlappingParentLabels_LieOverTheTiles()
    {
        PlottedHierarchy treemap = LayOut(ParentLabelLayout.Overlapping);

        Assert.AreEqual("50 30 200 240|250 30 100 240|350 30 100 240", Tiles(treemap.Tiles));
        Assert.IsEmpty(treemap.Banners);
        Assert.AreEqual("X|a|b|Y|c", Names(treemap));
        Assert.AreEqual((53.6, 33.6), (Math.Round(treemap.Labels[0].Bounds.X, 2), Math.Round(treemap.Labels[0].Bounds.Y, 2)));
    }

    [TestMethod]
    public void Layout_Banners_TakeTheirHeightFromTheTiles()
    {
        PlottedHierarchy treemap = LayOut(ParentLabelLayout.Banner);

        // A line of the test font is 1.2 times as high as its size.
        double height = treemap.Labels[0].Bounds.Height + 7.2;
        Assert.AreEqual(2, treemap.Banners.Length);
        ChartTestDeck.AssertRect(treemap.Banners[0].Bounds, 50, 30, 300, height);
        ChartTestDeck.AssertRect(treemap.Banners[1].Bounds, 350, 30, 100, height);
        ChartTestDeck.AssertRect(treemap.Tiles[0].Bounds, 50, 30 + height, 200, 240 - height);
        ChartTestDeck.AssertRect(treemap.Tiles[1].Bounds, 250, 30 + height, 100, 240 - height);
        ChartTestDeck.AssertRect(treemap.Tiles[2].Bounds, 350, 30 + height, 100, 240 - height);
        Assert.AreEqual("X|a|b|Y|c", Names(treemap));
    }

    [TestMethod]
    public void Layout_SmallTile_HasNoLabel()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Treemap, [1000, 1], ExtendedTestChart.Level("a,b"));
        chart.Series[0].GetOrCreateDataLabels().ShowCategoryName = true;

        Assert.AreEqual("a", Names(ExtendedTestChart.LayOut<PlottedHierarchy>(deck, chart)));
    }
}
