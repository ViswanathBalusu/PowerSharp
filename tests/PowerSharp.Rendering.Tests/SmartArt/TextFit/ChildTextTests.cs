// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.TextFit;

[TestClass]
[Requirement("FR-SMA-195")]
public sealed class ChildTextTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/text", "child-");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Text_IsThatOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/text", name);
    }

    // The level of each paragraph and its bullet. The sizes are 12 and 9 pt.
    [TestMethod]
    [DataRow("", "A 0|B 1*|C 2*|D 1*")]
    [DataRow("""<param type="stBulletLvl" val="1"/>""", "A 1*|B 2*|C 3*|D 2*")]
    [DataRow("""<param type="stBulletLvl" val="3"/>""", "A 0|B 1*|C 2*|D 1*")]
    public void Levels_HaveBullets(string parameters, string expected)
    {
        using var diagram = new TestDiagram(
            Box(parameters, presents: "all"), [new SmartArtNodeSpec("A", [new SmartArtNodeSpec("B", [new SmartArtNodeSpec("C")]), new SmartArtNodeSpec("D")])]);
        OutputShape shape = diagram.Run().Single();
        Assert.AreEqual(expected, string.Join('|', shape.Text.Select(static paragraph => paragraph.Point.TextBody!.GetPlainText() + " " + paragraph.Level + (paragraph.HasBullet ? "*" : string.Empty))));
        Assert.AreEqual((12d, 9d), (shape.Block.PrimaryPt, shape.Block.SecondaryPt));
    }

    [TestMethod]
    [DataRow(11, 4.5f)]
    [DataRow(12, 9f)]
    [DataRow(16, 13.5f)]
    [DataRow(27, 18f)]
    [DataRow(28, 22.5f)]
    public void Indent_GrowsWithTheSize(int size, float expected)
    {
        Assert.AreEqual(expected, PowerSharp.Rendering.SmartArt.TextFit.ChildTextComposer.GetIndent(size));
    }
    // One shape of 60 by 30 in the middle of the frame, with margins of 0.
    private static string Box(string parameters, string shape = "", string presents = "self")
    {
        string points = presents == "self" ? "axis=\"self\"" : "axis=\"desOrSelf\" ptType=\"node\"";
        return $"""
            <layoutNode name="root"><alg type="composite"/><constrLst><constr type="w" for="ch" val="60"/><constr type="h" for="ch" val="30"/></constrLst>
            <forEach axis="ch" ptType="node" cnt="1"><layoutNode name="t"><alg type="tx">{parameters}</alg><shape type="rect" {shape}/><presOf {points}/>
            <constrLst><constr type="primFontSz" val="12"/><constr type="secFontSz" val="9"/><constr type="lMarg"/><constr type="tMarg"/><constr type="rMarg"/><constr type="bMarg"/></constrLst></layoutNode></forEach></layoutNode>
            """;
    }
}
