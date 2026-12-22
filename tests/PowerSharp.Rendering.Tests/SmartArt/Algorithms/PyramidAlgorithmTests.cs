// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-174")]
public sealed class PyramidAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/pyramid");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/pyramid", name);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    public void Levels_GetWiderTowardTheBase(int levels)
    {
        // The pyramid is as wide as the box, and all levels are equally high.
        string[] expected = [.. Enumerable.Range(1, levels).Select(i => FormattableString.Invariant(
            $"a {Math.Round(80 - (80.0 * i / levels), 1)} {Math.Round(100.0 * (i - 1) / levels, 1)} {Math.Round(160.0 * i / levels, 1)} {Math.Round(100.0 / levels, 1)}"))];
        Assert.AreSequenceEqual(expected, TestDiagram.Lay(Layout(string.Empty, 0, "<layoutNode name=\"a\"><alg type=\"tx\"/><shape type=\"trapezoid\"/></layoutNode>"), levels));
    }

    [TestMethod]
    public void Directions_TurnThePyramidAndItsOrder()
    {
        const string Level = "<layoutNode name=\"a\"><alg type=\"tx\"/><shape type=\"trapezoid\"/></layoutNode>";
        Assert.AreEqual("a 0 50 160 50|a 40 0 80 50", string.Join('|', TestDiagram.Lay(Layout("<param type=\"txDir\" val=\"fromB\"/>", 0, Level), 2)));
        Assert.AreEqual("a 0 0 160 50 r180|a 40 50 80 50 r180", string.Join('|', TestDiagram.Lay(Layout("<param type=\"linDir\" val=\"fromT\"/>", 0, Level), 2)));
    }

    // A quarter of the 160 mm is for the accents, so the pyramid is 120 mm wide; an accent starts at the middle of the slope of its level.
    [TestMethod]
    [DataRow("aft", "step", "level 30 0 60 50|accent 75 0 85 50|level 0 50 120 50|accent 105 50 55 50")]
    [DataRow("bef", "step", "level 70 0 60 50|accent 0 0 85 50|level 40 50 120 50|accent 0 50 55 50")]
    public void Accents_FillTheRestOfTheBox(string position, string margin, string expected)
    {
        string layout = Layout(
            $"<param type=\"pyraAcctPos\" val=\"{position}\"/><param type=\"pyraAcctTxMar\" val=\"{margin}\"/><param type=\"pyraAcctTxNode\" val=\"accent\"/><param type=\"pyraLvlNode\" val=\"level\"/>",
            0.25,
            "<layoutNode name=\"part\"><alg type=\"composite\"/><layoutNode name=\"level\"><alg type=\"tx\"/><shape type=\"trapezoid\"/></layoutNode><layoutNode name=\"accent\"><alg type=\"tx\"/><shape type=\"rect\"/></layoutNode></layoutNode>");
        Assert.AreEqual(expected, string.Join('|', TestDiagram.Lay(layout, 2)));
    }

    private static string Layout(string parameters, double ratio, string level)
    {
        return FormattableString.Invariant(
            $"<layoutNode name=\"root\"><alg type=\"pyra\">{parameters}</alg><constrLst><constr type=\"pyraAcctRatio\" val=\"{ratio}\"/></constrLst><forEach axis=\"ch\" ptType=\"node\">{level}</forEach></layoutNode>");
    }
}
