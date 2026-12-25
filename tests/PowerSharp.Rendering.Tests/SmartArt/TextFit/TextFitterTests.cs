// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.TextFit;

/// <summary>The characters of the test font are half as wide as the font size, and its lines are as high as the font size at the line spacing of 100 %.</summary>
[TestClass]
[Requirement("FR-SMA-191")]
[Requirement("FR-SMA-192")]
public sealed class TextFitterTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/text", "fit-");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Text_IsThatOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/text", name);
    }

    // The box is 100 mm wide, 283.46 pt, and 30 mm high, 85.04 pt.
    [TestMethod]
    [DataRow("aaaaaaaaaa", 50, 5, 50f, false)]
    [DataRow("aaaaaaaaaa", 60, 5, 56f, false)]
    [DataRow("aaaaaaaaaa", 60, 58, 58f, true)]
    [DataRow("aaaaaaaaaa bbbbbbbbbb", 60, 5, 42f, false)]
    [DataRow("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", 60, 5, 14f, false)]
    public void Text_ShrinksToTheGreatestSizeThatFits(string text, int size, int floor, float expected, bool overflows)
    {
        using var diagram = new TestDiagram(
            Row($"""<constr type="w" for="ch" val="100"/><constr type="h" for="ch" val="30"/><constr type="primFontSz" for="ch" val="{size}"/>""", $"""<rule type="primFontSz" val="{floor}"/>"""),
            [new SmartArtNodeSpec(text)]);
        _ = diagram.Run();
        Assert.AreEqual((expected, overflows), (diagram.Fit[0].FontSizePt, diagram.Fit[0].Overflows));
        Assert.AreEqual(overflows ? "PS1813" : string.Empty, diagram.Codes);
    }

    [TestMethod]
    public void Text_KeepsItsSizeWithoutARule()
    {
        using var diagram = new TestDiagram(
            Row("""<constr type="w" for="ch" val="100"/><constr type="h" for="ch" val="10"/><constr type="primFontSz" for="ch" val="40"/>""", string.Empty), [new SmartArtNodeSpec("aaa")]);
        _ = diagram.Run();

        // One line of 40 pt in 28.35 pt.
        Assert.AreEqual((40f, true), (diagram.Fit[0].FontSizePt, diagram.Fit[0].Overflows));
        Assert.AreEqual(11.65, diagram.Fit[0].OverflowPt, 0.05);
    }
    // Shapes beside each other, with margins of 0.
    private static string Row(string constraints, string rules)
    {
        return $"""
            <layoutNode name="root"><alg type="lin"/><constrLst>{constraints}</constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="t"><alg type="tx"><param type="lnSpPar" val="100"/></alg><shape type="rect"/><presOf axis="self"/>
            <constrLst><constr type="lMarg"/><constr type="tMarg"/><constr type="rMarg"/><constr type="bMarg"/></constrLst><ruleLst>{rules}</ruleLst></layoutNode></forEach></layoutNode>
            """;
    }
}
