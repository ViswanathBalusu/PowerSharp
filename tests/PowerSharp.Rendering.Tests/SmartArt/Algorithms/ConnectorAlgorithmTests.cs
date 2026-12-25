// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-177")]
public sealed class ConnectorAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/routing", "");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/routing", name);
    }

    // Two boxes of 20 by 10 with 40 mm between them. Without constraints the connector leaves 0.22 and 0.25 of the way free.
    [TestMethod]
    public void Arrow_LeavesRoomAtBothEnds()
    {
        using var diagram = new TestDiagram(Pair("""<param type="dim" val="2D"/>"""), TestDiagram.Nodes(2));
        Assert.AreEqual("n 40 45 20 10|c 68.8 48 21.2 4|n 100 45 20 10", string.Join('|', diagram.Lay()));
    }

    [TestMethod]
    [DataRow("", "noArr", "arr", false, true)]
    [DataRow("""<param type="begSty" val="arr"/><param type="endSty" val="noArr"/>""", "arr", "noArr", true, false)]
    public void Line_HasTheArrowheads(string parameters, string begin, string end, bool atBegin, bool atEnd)
    {
        using var diagram = new TestDiagram(Pair("""<param type="dim" val="1D"/>""" + parameters), TestDiagram.Nodes(2));
        Assert.AreEqual((atBegin, atEnd), diagram.Run()[1].Arrowheads, begin + " " + end);
    }

    [TestMethod]
    public void UnknownNode_IsAsNone()
    {
        using var named = new TestDiagram(Pair("""<param type="srcNode" val="nobody"/>"""), TestDiagram.Nodes(2));
        using var plain = new TestDiagram(Pair(string.Empty), TestDiagram.Nodes(2));
        Assert.AreSequenceEqual(plain.Lay(), named.Lay());
    }

    [TestMethod]
    public void ConnectorOfNothing_IsNotDrawn()
    {
        using var diagram = new TestDiagram(
            """<layoutNode name="root"><alg type="lin"/><forEach axis="ch" ptType="node"><layoutNode name="n"><alg type="tx"/><shape type="rect"/><presOf axis="self"/></layoutNode><layoutNode name="c"><alg type="conn"/><shape type="conn"/><presOf/></layoutNode></forEach></layoutNode>""",
            TestDiagram.Nodes(2));
        Assert.HasCount(2, diagram.Lay());
    }

    private static string Pair(string parameters)
    {
        return $"""
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" forName="n" val="20"/><constr type="h" for="ch" forName="n" val="10"/>
            <constr type="w" for="ch" forName="c" val="40"/><constr type="h" for="ch" forName="c" val="4"/></constrLst>
            <forEach name="each" axis="ch" ptType="node"><layoutNode name="n"><alg type="tx"/><shape type="rect"/><presOf axis="self"/></layoutNode>
            <forEach name="next" axis="followSib" ptType="sibTrans" cnt="1"><layoutNode name="c"><alg type="conn">{parameters}</alg><shape type="conn"/><presOf axis="self"/></layoutNode></forEach></forEach></layoutNode>
            """;
    }
}
