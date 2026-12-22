// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Constraints;

/// <summary>The characters of the test font are half as wide as the font size.</summary>
[TestClass]
[Requirement("FR-SMA-158")]
public sealed class RuleApplierTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/rules");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Rules_GiveTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/rules", name);
    }

    [TestMethod]
    public void FontRule_ShrinksToTheGreatestSizeThatFits()
    {
        // Ten characters are 5 times the font size wide, and 50 mm are 141.73 pt.
        using TestDiagram diagram = Create("<rule type=\"primFontSz\" val=\"5\"/>");
        _ = diagram.Run();
        Assert.AreEqual((28f, false), (diagram.Fit[0].FontSizePt, diagram.Fit[0].Overflows));
        Assert.AreEqual(string.Empty, diagram.Codes);
    }

    [TestMethod]
    public void FontRule_EndsAtItsFloor()
    {
        using TestDiagram diagram = Create("<rule type=\"primFontSz\" val=\"40\"/>");
        _ = diagram.Run();
        Assert.AreEqual((40f, true), (diagram.Fit[0].FontSizePt, diagram.Fit[0].Overflows));
        Assert.AreEqual("PS1813", diagram.Codes);
    }

    [TestMethod]
    public void WidthRule_GrowsUntilTheTextFits()
    {
        // 60 pt make the word 300 pt wide, which is 105.8 mm.
        using TestDiagram diagram = Create("<rule type=\"w\" val=\"INF\"/>");
        double width = diagram.Run()[0].Bounds.Width.Emu / 36000.0;
        Assert.IsTrue(width is > 105.8 and < 108, width.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void WidthRule_EndsAtItsMaximum()
    {
        using TestDiagram diagram = Create("<rule type=\"w\" val=\"INF\" max=\"80\"/>");
        Assert.AreEqual(80 * 36000, diagram.Run()[0].Bounds.Width.Emu);
        Assert.AreEqual("PS1813", diagram.Codes);
    }

    [TestMethod]
    public void Rules_ComeOneAfterTheOther()
    {
        // The width goes to 80 mm, or 226.77 pt, and stays there; then the font size goes to a fifth of it.
        using TestDiagram diagram = Create("<rule type=\"w\" val=\"80\"/><rule type=\"primFontSz\" val=\"5\"/>");
        _ = diagram.Run();
        Assert.AreEqual(45f, diagram.Fit[0].FontSizePt);
    }

    [TestMethod]
    public void RuleOfTheContainer_ShrinksALengthOnlyAsFarAsNeeded()
    {
        // Three items of 80 mm fit in 160 mm when they are 53.3 mm wide.
        string[] shapes = TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" val="80"/><constr type="h" for="ch" val="40"/></constrLst><ruleLst><rule type="w" for="ch" val="10"/></ruleLst>
            <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
            """,
            3);
        Assert.AreEqual("a 0 30 53.3 40, a 53.3 30 53.3 40, a 106.7 30 53.3 40", string.Join(", ", shapes));
    }

    [TestMethod]
    [Requirement("RR-SMA-003")]
    public void Relayouts_EndAtTheLimit()
    {
        using TestDiagram diagram = Create(string.Empty);
        var root = LayoutItem.Create(PresentationTreeBuilder.Build(diagram.Diagram.Data, diagram.Diagram.Definitions!.Layout!).Root!);
        var solver = new ConstraintSolver(root, ResourceLimits.Server.SmartArtMaxConstraintEvaluations);
        var pass = new LayoutPass(solver, new TextMeasurer(() => diagram.Fonts, solver, CancellationToken.None), 2, CancellationToken.None);
        Assert.AreEqual((true, true, false, true), (pass.CountRelayout(), pass.CountRelayout(), pass.CountRelayout(), pass.IsOutOfRelayouts));
    }

    [TestMethod]
    [DataRow(10, 30.5, 1000, 30.625)]
    [DataRow(10, 25, 20, 20)]
    [DataRow(10, 11, 1000, 11.09375)]
    public void Grow_HalvesBackFromTheDouble(double from, double needed, double to, double expected)
    {
        Assert.AreEqual(expected, RuleApplier.Grow(from, to, length => needed - length));
    }

    [TestMethod]
    [DataRow(17, 17)]
    [DataRow(3, 5)]
    [DataRow(99, 40)]
    public void FindGreatest_StaysInItsRange(int fits, int expected)
    {
        Assert.AreEqual(expected, RuleApplier.FindGreatest(5, 40, size => size <= fits));
    }

    private static TestDiagram Create(string rules)
    {
        string layout = $"""
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" val="50"/><constr type="h" for="ch" val="90"/><constr type="primFontSz" for="ch" val="60"/></constrLst>
            <layoutNode name="a"><alg type="tx"/><shape type="rect"/><presOf axis="ch" ptType="node"/>
            <constrLst><constr type="lMarg" val="0"/><constr type="rMarg" val="0"/><constr type="tMarg" val="0"/><constr type="bMarg" val="0"/></constrLst><ruleLst>{rules}</ruleLst></layoutNode></layoutNode>
            """;
        return new TestDiagram(layout, [new SmartArtNodeSpec("Characters")]);
    }
}
