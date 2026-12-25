// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>A definition that reads <c>hierBranch</c>, with A over B and C, B over D, E and F, and C over G and H.</summary>
[TestClass]
[Requirement("FR-SMA-232")]
[Requirement("FR-SMA-233")]
public sealed class BranchLayoutTests
{
    // The places of A to H relative to B, in the order A, B, D, E, F, C, G, H.
    [TestMethod]
    [DataRow(OrgChartBranchStyle.Standard, "-24 16|0 16|24 16")]
    [DataRow(OrgChartBranchStyle.Initial, "-24 16|0 16|24 16")]
    [DataRow(OrgChartBranchStyle.RightHanging, "10 16|10 30|10 44")]
    [DataRow(OrgChartBranchStyle.LeftHanging, "-10 16|-10 30|-10 44")]
    [DataRow(OrgChartBranchStyle.BothHanging, "-12 16|12 16|-12 30")]
    public void Style_LaysOutTheReports(OrgChartBranchStyle style, string expected)
    {
        using TestDiagram diagram = Create();
        SmartArtNode node = diagram.Diagram.GetAllNodes()[1];
        node.SetBranchStyle(style);
        Assert.AreEqual(style, node.GetEffectiveBranchStyle());
        Assert.AreEqual(expected, Offsets(diagram, 1, 2, 3, 4));
    }

    [TestMethod]
    public void Style_LeavesTheOtherBranches()
    {
        using TestDiagram diagram = Create();
        string before = Offsets(diagram, 5, 6, 7);
        diagram.Diagram.GetAllNodes()[1].SetBranchStyle(OrgChartBranchStyle.RightHanging);
        Assert.AreEqual(before, Offsets(diagram, 5, 6, 7));
        Assert.AreEqual("-12 16|12 16", before);
    }

    [TestMethod]
    public void Style_OfAnAncestorCountsUntilANodeHasItsOwn()
    {
        using TestDiagram diagram = Create();
        IReadOnlyList<SmartArtNode> nodes = diagram.Diagram.GetAllNodes();
        nodes[0].SetBranchStyle(OrgChartBranchStyle.RightHanging);
        Assert.AreEqual(OrgChartBranchStyle.RightHanging, nodes[5].GetEffectiveBranchStyle());
        Assert.AreEqual("10 16|10 30", Offsets(diagram, 5, 6, 7));

        nodes[5].SetBranchStyle(OrgChartBranchStyle.LeftHanging);
        Assert.AreEqual("-10 16|-10 30", Offsets(diagram, 5, 6, 7));
        Assert.AreEqual("10 16|10 30|10 44", Offsets(diagram, 1, 2, 3, 4));

        nodes[5].SetBranchStyle(null);
        Assert.AreEqual("10 16|10 30", Offsets(diagram, 5, 6, 7));
    }

    private static TestDiagram Create()
    {
        return new TestDiagram(
            File.ReadAllText(RepositoryFiles.Path("tests/PowerSharp.Rendering.Tests/SmartArt/Fixtures/SyntheticOrgChart.xml")),
            [new SmartArtNodeSpec("A", [
                new SmartArtNodeSpec("B", [new SmartArtNodeSpec("D"), new SmartArtNodeSpec("E"), new SmartArtNodeSpec("F")]),
                new SmartArtNodeSpec("C", [new SmartArtNodeSpec("G"), new SmartArtNodeSpec("H")])])]);
    }

    // Where shapes are, seen from the first of them. The frame has room, so nothing shrinks.
    private static string Offsets(TestDiagram diagram, int from, params int[] shapes)
    {
        double[][] places = [.. diagram.Lay(400, 250).Select(static shape => shape.Split(' ')[1..3].Select(static value => double.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray())];
        return string.Join('|', shapes.Select(i => FormattableString.Invariant($"{Math.Round(places[i][0] - places[from][0], 1)} {Math.Round(places[i][1] - places[from][1], 1)}")));
    }
}
