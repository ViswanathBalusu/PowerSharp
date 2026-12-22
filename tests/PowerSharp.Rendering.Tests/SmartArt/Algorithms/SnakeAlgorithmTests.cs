// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-172")]
public sealed class SnakeAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/snake");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/snake", name);
    }

    public static IEnumerable<object[]> Counts => Enumerable.Range(1, 12).SelectMany(static n => new object[][] { [n, 120.0], [n, 480.0] });

    // The items keep their proportions, so their size tells the number of the lines: it is the largest that any number gives.
    [TestMethod]
    [DynamicData(nameof(Counts))]
    public void Lines_AreAsManyAsMakeTheItemsLargest(int nodes, double width)
    {
        double expected = Enumerable.Range(1, nodes).Max(lines => Math.Min(120.0 / lines, width / Math.Ceiling((double)nodes / lines)));
        using var diagram = new TestDiagram(Layout(string.Empty, 200), TestDiagram.Nodes(nodes));
        double actual = diagram.Run(width, 120)[0].Bounds.Width.Emu / LayoutUnits.EmuPerMillimeter;
        Assert.AreEqual(expected, actual, 0.5);
    }

    // Three items of 60 by 20 mm for each line that is 160 mm wide give lines of two.
    [TestMethod]
    [DataRow("sameDir", "20 20|80 20|20 40|80 40|20 60|80 60")]
    [DataRow("revDir", "20 20|80 20|80 40|20 40|20 60|80 60")]
    public void Continuation_RunsBackInEveryOtherLine(string direction, string expected)
    {
        Assert.AreEqual(expected, Places($"<param type=\"contDir\" val=\"{direction}\"/>", 6));
    }

    [TestMethod]
    [DataRow("tL", "20 30|80 30|20 50|80 50")]
    [DataRow("tR", "80 30|20 30|80 50|20 50")]
    [DataRow("bL", "20 50|80 50|20 30|80 30")]
    [DataRow("bR", "80 50|20 50|80 30|20 30")]
    public void GrowDirection_TellsTheFirstCorner(string direction, string expected)
    {
        Assert.AreEqual(expected, Places($"<param type=\"grDir\" val=\"{direction}\"/>", 4));
    }

    [TestMethod]
    [DataRow("ctr", "20 30|80 30|50 50")]
    [DataRow("off", "20 30|80 30|20 50")]
    public void LastLine_IsCenteredOnRequest(string offset, string expected)
    {
        Assert.AreEqual(expected, Places($"<param type=\"off\" val=\"{offset}\"/>", 3));
    }

    [TestMethod]
    public void FixedBreak_HasTheGivenNumberInEachLine()
    {
        Assert.AreEqual("50 20|50 40|50 60", Places("<param type=\"bkpt\" val=\"fixed\"/><param type=\"bkPtFixedVal\" val=\"1\"/>", 3));
    }

    private static string Places(string parameters, int nodes)
    {
        return string.Join('|', TestDiagram.Lay(Layout(parameters, 60, 20), nodes).Select(static shape => string.Join(' ', shape.Split(' ')[1..3])));
    }

    private static string Layout(string parameters, int width, int height = 200)
    {
        return FormattableString.Invariant(
            $"""
            <layoutNode name="root"><alg type="snake">{parameters}</alg><constrLst><constr type="w" for="ch" val="{width}"/><constr type="h" for="ch" val="{height}"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
            """);
    }
}
