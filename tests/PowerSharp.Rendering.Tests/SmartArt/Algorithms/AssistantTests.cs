// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-234")]
public sealed class AssistantTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/hierarchy", "aide-");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/hierarchy", name);
    }

    [TestMethod]
    [DataRow("nonAsst", 2)]
    [DataRow("node", 3)]
    [DataRow("asst", 2)]
    public void Assistants_ShowAsTheFilterSays(string filter, int shapes)
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="chart"><alg type="hierChild"/><constrLst><constr type="w" for="des" forName="box" val="20"/><constr type="h" for="des" forName="box" val="10"/></constrLst>
            <forEach name="tops" axis="ch" ptType="node"><forEach name="rep" axis="self"><layoutNode name="unit"><alg type="hierRoot"/>
            <layoutNode name="box"><alg type="tx"/><shape type="rect"/></layoutNode>
            <layoutNode name="kids"><alg type="hierChild"/><forEach name="each" axis="ch" ptType="{filter}"><forEach name="next" ref="rep"/></forEach></layoutNode>
            </layoutNode></forEach></forEach></layoutNode>
            """,
            [new SmartArtNodeSpec("A", [new SmartArtNodeSpec("B", null, true), new SmartArtNodeSpec("C")])]);
        Assert.HasCount(shapes, diagram.Lay());
    }
}
