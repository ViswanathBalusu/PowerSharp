// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-124")]
public sealed class ChartHierarchyTests
{
    private static ChartHierarchy Build(double[] sizes, params string[] levels)
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Treemap, [.. sizes.Select(static size => (double?)(double.IsFinite(size) ? size : null))], [.. levels.Select(ExtendedTestChart.Level)]);
        return ChartHierarchy.Build(chart.Series[0].Categories.Content, sizes);
    }

    private static string List(ChartHierarchy tree)
    {
        return string.Join('|', tree.Nodes.Select((node, i) => FormattableString.Invariant($"{node.Name}:{node.Parent}:{node.Depth}:{node.Branch}={tree.GetSize(i)}")));
    }

    [TestMethod]
    public void Build_ThreeLevels_AddsUpTheSizes()
    {
        ChartHierarchy tree = Build([1, 2, 4, 8], "a,b,c,d", "S,,T,U", "X,,,Y");

        Assert.AreEqual("X:-1:1:0=7|S:0:2:0=3|a:1:3:0=1|b:1:3:0=2|T:0:2:0=4|c:4:3:0=4|Y:-1:1:1=8|U:6:2:1=8|d:7:3:1=8", List(tree));
        Assert.AreEqual(3, tree.Depth);
        ChartTestDeck.AssertItems("6|0", tree.GetChildren(-1).ToArray());
        ChartTestDeck.AssertItems("4|1", tree.GetChildren(0).ToArray());
        ChartTestDeck.AssertItems("3|2", tree.GetChildren(1).ToArray());
        Assert.IsTrue(tree.GetChildren(2).IsEmpty);
    }

    // The branch Y has no lower levels, so that it is a leaf in the first ring.
    [TestMethod]
    public void Build_RaggedBranch_IsALeafInItsRing()
    {
        ChartHierarchy tree = Build([1, 2, 4], "a,b,", "X,,Y");

        Assert.AreEqual("X:-1:1:0=3|a:0:2:0=1|b:0:2:0=2|Y:-1:1:1=4", List(tree));
        Assert.IsTrue(tree.GetChildren(3).IsEmpty);
    }

    [TestMethod]
    public void Build_EqualNames_AreOneNodeOnlyInSequence()
    {
        ChartHierarchy tree = Build([1, 2, 4, 8], "a,a,a,a", "X,X,Y,X");

        Assert.AreEqual("X:-1:1:0=3|a:0:2:0=1|a:0:2:0=2|Y:-1:1:1=4|a:3:2:1=4|X:-1:1:2=8|a:5:2:2=8", List(tree));
    }

    [TestMethod]
    public void Build_SixtyFourLevels_AreAllKept()
    {
        ChartHierarchy tree = Build([1, 2], [.. Enumerable.Range(0, 64).Select(static level => level == 0 ? "a,b" : "L" + level + ",")]);

        Assert.AreEqual(64, tree.Depth);
        Assert.HasCount(65, tree.Nodes);
        Assert.AreEqual(3.0, tree.GetSize(0));
        Assert.IsFalse(tree.IsLimited);
    }

    [TestMethod]
    public void Build_TooManyLevels_AreCut()
    {
        ChartHierarchy tree = Build([1, 2], [.. Enumerable.Range(0, 70).Select(static level => level == 0 ? "a,b" : "L" + level + ",")]);

        Assert.AreEqual(64, tree.Depth);
        Assert.AreEqual(3.0, tree.GetSize(0));
        Assert.IsTrue(tree.IsLimited);
    }

    [TestMethod]
    public void Build_SizesThatAreNotPositive_AreSkipped()
    {
        ChartHierarchy tree = Build([1, 0, -2, double.PositiveInfinity, double.NaN], "a,b,c,d,e");

        Assert.AreEqual(3, tree.SkippedCount);
        ChartTestDeck.AssertItems("0", tree.GetChildren(-1).ToArray());
    }

    [TestMethod]
    public void Build_TooManyNodes_IsLimited()
    {
        using var deck = new ChartTestDeck();
        Chart chart = ExtendedTestChart.Add(deck, ChartType.Treemap, [1, 2, 3], ExtendedTestChart.Level("a,b,c"));

        var tree = ChartHierarchy.Build(chart.Series[0].Categories.Content, [1, 2, 3], maxNodes: 2);

        Assert.HasCount(2, tree.Nodes);
        Assert.IsTrue(tree.IsLimited);
    }
}
