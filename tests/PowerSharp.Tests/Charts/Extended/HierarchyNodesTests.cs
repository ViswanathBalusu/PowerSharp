// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts.Extended;

/// <summary>The numbers of the nodes of a treemap or sunburst, as PowerPoint 16.0 build 20625 gave them for the same categories.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-106")]
public sealed class HierarchyNodesTests
{
    private static HierarchyNodes Nodes(string leaves, params string[] parents)
    {
        string?[][] levels = [.. parents.Prepend(leaves).Select(static texts => texts.Select(static text => text == '-' ? null : text.ToString()).ToArray())];
        return new HierarchyNodes(ChartValueContent.OfTexts("Sheet1!$A$2:$C$5", leaves.Length, levels));
    }

    /// <summary>Each level is a text with one letter for each row; a hyphen is an empty cell. The expected text has the nodes by number.</summary>
    [TestMethod]
    [DataRow("ABCD", "PPQQ", "", "PABQCD")]
    [DataRow("ABCD", "P-Q-", "", "PABQCD")]
    [DataRow("ABCD", "PQPQ", "", "PAQBPCQD")]
    [DataRow("ABCD", "P-Q-", "X---", "XPABQCD")]
    [DataRow("AACD", "PPQQ", "", "PAAQCD")]
    [DataRow("A-CD", "PPQQ", "", "PAQCD")]
    [DataRow("A-CD", "PQRR", "", "PAQRCD")]
    [DataRow("ABCD", "P-QQ", "XYYY", "XPAYBQCD")]
    [DataRow("ABCD", "-PPQ", "", "APBCQD")]
    [DataRow("-BCD", "PPQQ", "", "PBQCD")]
    [DataRow("ABCD", "PPPP", "XXYY", "XPABYPCD")]
    [DataRow("A-CD", "PQPP", "", "PAQPCD")]
    public void Nodes_AreNumberedInTheOrderOfTheRows(string leaves, string parents, string outer, string expected)
    {
        string[] levels = outer.Length == 0 ? [leaves, parents] : [leaves, parents, outer];
        HierarchyNodes nodes = Nodes(leaves, levels[1..]);
        for (int number = 0; number < expected.Length; number++)
        {
            (int row, int level) = nodes.Find(number)!.Value;
            Assert.AreEqual(expected[number], levels[level][row]);
            Assert.AreEqual(number, nodes.GetNumber(row, level));
        }

        Assert.IsNull(nodes.Find(expected.Length));
        Assert.IsNull(nodes.Find(-1));
    }

    [TestMethod]
    public void EveryPointKnowsTheFirstOneOfItsBranch()
    {
        HierarchyNodes nodes = Nodes("ABCD", "P-Q-", "X---");
        Assert.AreEqual((0, 2, 0), (nodes.GetStart(1, 1), nodes.GetStart(3, 1), nodes.GetStart(3, 2)));
        Assert.IsNull(nodes.GetStart(4, 1));
        Assert.IsNull(nodes.GetStart(0, 3));
        Assert.IsNull(nodes.GetNumber(4, 0));
    }

    [TestMethod]
    public void WithoutTexts_APointIsItsOwnNumber()
    {
        var nodes = new HierarchyNodes(ChartValueContent.Empty);
        Assert.AreEqual((7, 0), nodes.Find(7));
        Assert.AreEqual(7, nodes.GetNumber(7, 0));
        Assert.IsNull(nodes.GetNumber(7, 1));
    }
}
