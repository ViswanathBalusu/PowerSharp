// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-180")]
public sealed class ReversalTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/reversal");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/reversal", name);
    }

    // A definition asks for the direction and chooses the parameters itself.
    [TestMethod]
    [DataRow("lin", "linDir", "fromL", "fromR")]
    [DataRow("snake", "grDir", "tL", "tR")]
    [DataRow("cycle", "spanAng", "360", "-360")]
    public void ReversedDiagram_IsMirrored(string algorithm, string parameter, string normal, string reversed)
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="root"><varLst><dir/></varLst><choose><if func="var" arg="dir" op="equ" val="norm"><alg type="{algorithm}"><param type="{parameter}" val="{normal}"/></alg></if>
            <else><alg type="{algorithm}"><param type="{parameter}" val="{reversed}"/></alg></else></choose>
            <constrLst><constr type="w" for="ch" val="30"/><constr type="h" for="ch" val="20"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
            """,
            TestDiagram.Nodes(4));
        double[] before = [.. diagram.Run().Select(static shape => LayoutUnits.FromEmu(shape.Bounds.X.Emu))];
        diagram.Diagram.SetReversed(true);

        // The items are 30 mm wide in a box of 160 mm.
        double[] after = [.. diagram.Run().Select(static shape => 130 - LayoutUnits.FromEmu(shape.Bounds.X.Emu))];

        for (int i = 0; i < before.Length; i++)
        {
            Assert.AreEqual(before[i], after[i], 0.001);
        }
    }

    // The definition mirrors the alignment and the direction; the root goes from the left of its reports to the right.
    [TestMethod]
    public void ReversedHierarchy_IsMirrored()
    {
        using var diagram = new TestDiagram(
            """
            <layoutNode name="chart"><varLst><dir/></varLst><alg type="hierChild"/>
            <constrLst><constr type="w" for="des" forName="box" val="20"/><constr type="h" for="des" forName="box" val="10"/><constr type="sibSp" for="des" forName="kids" val="4"/><constr type="sp" for="des" forName="unit" val="6"/></constrLst>
            <forEach name="tops" axis="ch" ptType="node"><forEach name="rep" axis="self"><layoutNode name="unit">
            <choose><if func="var" arg="dir" op="equ" val="norm"><alg type="hierRoot"><param type="hierAlign" val="tL"/></alg></if><else><alg type="hierRoot"><param type="hierAlign" val="tR"/></alg></else></choose>
            <layoutNode name="box"><alg type="tx"/><shape type="rect"/></layoutNode>
            <layoutNode name="kids"><choose><if func="var" arg="dir" op="equ" val="norm"><alg type="hierChild"/></if><else><alg type="hierChild"><param type="linDir" val="fromR"/></alg></else></choose>
            <forEach name="each" axis="ch" ptType="node"><forEach name="next" ref="rep"/></forEach></layoutNode></layoutNode></forEach></forEach></layoutNode>
            """,
            [new SmartArtNodeSpec("A", [.. TestDiagram.Nodes(3)])]);
        Assert.AreEqual("box 46 37 20 10|box 46 53 20 10|box 70 53 20 10|box 94 53 20 10", string.Join('|', diagram.Lay()));
        diagram.Diagram.SetReversed(true);
        Assert.AreEqual("box 94 37 20 10|box 94 53 20 10|box 70 53 20 10|box 46 53 20 10", string.Join('|', diagram.Lay()));
    }

    [TestMethod]
    public void ReversedDiagram_StaysWhenItsDefinitionDoesNotAsk()
    {
        using var diagram = new TestDiagram(
            """
            <layoutNode name="root"><varLst><dir/></varLst><alg type="lin" rev="1"/><constrLst><constr type="w" for="ch" val="30"/><constr type="h" for="ch" val="20"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
            """,
            TestDiagram.Nodes(2));
        diagram.Diagram.SetReversed(true);
        Assert.AreEqual("a 50 40 30 20|a 80 40 30 20", string.Join('|', diagram.Lay()));
    }
}
