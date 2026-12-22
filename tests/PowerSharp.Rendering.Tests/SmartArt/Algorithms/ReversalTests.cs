// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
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
