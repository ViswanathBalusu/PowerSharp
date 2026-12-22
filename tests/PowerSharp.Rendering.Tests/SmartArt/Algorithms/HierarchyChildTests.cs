// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-176")]
public sealed class HierarchyChildTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/hierarchy", "child-");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/hierarchy", name);
    }

    [TestMethod]
    [DataRow("fromL", "box 58 53 20 10|box 82 53 20 10")]
    [DataRow("fromR", "box 82 53 20 10|box 58 53 20 10")]
    public void Reports_FollowTheDirection(string direction, string expected)
    {
        using var diagram = new TestDiagram(Tree("tCtrCh", direction), [new SmartArtNodeSpec("A", [new SmartArtNodeSpec("B"), new SmartArtNodeSpec("C")])]);
        Assert.AreEqual(expected, string.Join('|', diagram.Lay()[1..]));
    }

    // B has three reports and C none: C moves above the last report of B, so the chart is as wide as the reports of B.
    [TestMethod]
    public void UnevenSubtrees_AreClose()
    {
        using var diagram = new TestDiagram(
            Tree("tCtrCh", "fromL"),
            [new SmartArtNodeSpec("A", [new SmartArtNodeSpec("B", [new SmartArtNodeSpec("D"), new SmartArtNodeSpec("E"), new SmartArtNodeSpec("F")]), new SmartArtNodeSpec("C")])]);
        string[] shapes = diagram.Lay();
        Assert.AreEqual("box 46 61 20 10|box 70 61 20 10|box 94 61 20 10", string.Join('|', shapes.Where(static shape => shape.Contains(" 61 ", StringComparison.Ordinal))));
        Assert.Contains("box 94 45 20 10", shapes);
    }

    [TestMethod]
    public void ManyReports_ShrinkTogether()
    {
        using var diagram = new TestDiagram(Tree("tCtrCh", "fromL"), [new SmartArtNodeSpec("A", [.. TestDiagram.Nodes(14)])]);
        double[] widths = [.. diagram.Run().Select(static shape => shape.Bounds.Width.Emu / 36000.0)];

        // 14 boxes of 20 and 13 gaps of 4 are 332 mm, in a frame of 160.
        Assert.IsTrue(widths.All(static width => width is > 9.5 and < 9.65), string.Join(' ', widths));
    }
    private static string Tree(string rootAlignment, string direction, string kidsParameters = "")
    {
        return $"""
            <layoutNode name="chart"><alg type="hierChild"/><constrLst><constr type="w" for="des" forName="box" val="20"/><constr type="h" for="des" forName="box" val="10"/>
            <constr type="sibSp" for="des" forName="kids" val="4"/><constr type="sp" for="des" forName="unit" val="6"/></constrLst>
            <forEach name="tops" axis="ch" ptType="node"><forEach name="rep" axis="self"><layoutNode name="unit"><alg type="hierRoot"><param type="hierAlign" val="{rootAlignment}"/></alg>
            <layoutNode name="box"><alg type="tx"/><shape type="rect"/></layoutNode>
            <layoutNode name="kids"><alg type="hierChild"><param type="linDir" val="{direction}"/>{kidsParameters}</alg><forEach name="each" axis="ch" ptType="node"><forEach name="next" ref="rep"/></forEach></layoutNode>
            </layoutNode></forEach></forEach></layoutNode>
            """;
    }
}
