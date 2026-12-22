// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-175")]
public sealed class HierarchyRootTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/hierarchy", "root-");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/hierarchy", name);
    }

    // A root of 20 by 10 and two reports beside each other, 44 wide with their gap. The frame is 160 by 100 and the chart, 44 by 26, is in its middle.
    [TestMethod]
    [DataRow("tL", 58, 37)]
    [DataRow("tR", 82, 37)]
    [DataRow("tCtrCh", 70, 37)]
    [DataRow("bL", 58, 53)]
    [DataRow("bCtrDes", 70, 53)]
    public void Root_StandsAtItsReports(string alignment, double left, double top)
    {
        using var diagram = new TestDiagram(Tree(alignment, "fromL"), [new SmartArtNodeSpec("A", [new SmartArtNodeSpec("B"), new SmartArtNodeSpec("C")])]);
        Assert.AreEqual(FormattableString.Invariant($"box {left} {top} 20 10"), diagram.Lay()[0]);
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
