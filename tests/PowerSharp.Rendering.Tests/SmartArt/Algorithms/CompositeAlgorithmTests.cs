// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-170")]
public sealed class CompositeAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/composite");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/composite", name);
    }

    [TestMethod]
    [DataRow("l=10 t=20 w=40 h=30", "a 10 20 40 30")]
    [DataRow("l=10 t=20 r=50 b=50", "a 10 20 40 30")]
    [DataRow("r=50 b=50 w=40 h=30", "a 10 20 40 30")]
    [DataRow("ctrX=30 ctrY=35 w=40 h=30", "a 10 20 40 30")]
    [DataRow("l=10 ctrX=30 t=20 ctrY=35", "a 10 20 40 30")]
    [DataRow("w=40 h=30", "a 0 0 40 30")]
    [DataRow("", "a 0 0 160 100")]
    public void Edges_CentersAndSizes_GiveTheBox(string constraints, string expected)
    {
        string list = string.Concat(constraints.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static constraint =>
            $"<constr type=\"{constraint.Split('=')[0]}\" for=\"ch\" forName=\"a\" val=\"{constraint.Split('=')[1]}\"/>"));

        // The second child fills the box, so the content does not move when the children are aligned.
        string[] shapes = TestDiagram.Lay(
            $"<layoutNode name=\"root\"><alg type=\"composite\"/><constrLst>{list}</constrLst><layoutNode name=\"a\"><alg type=\"tx\"/><shape type=\"rect\"/></layoutNode><layoutNode name=\"b\"><alg type=\"tx\"/><shape type=\"rect\"/></layoutNode></layoutNode>",
            1);
        Assert.AreEqual(expected + "|b 0 0 160 100", string.Join('|', shapes));
    }

    [TestMethod]
    [Requirement("FR-SMA-182")]
    [DataRow(160, 100, "a 30 0 100 100", DisplayName = "wide")]
    [DataRow(60, 100, "a 0 20 60 60", DisplayName = "tall")]
    [DataRow(80, 80, "a 0 0 80 80", DisplayName = "square")]
    public void AspectRatio_IsKeptInTheMiddleOfTheFrame(double width, double height, string expected)
    {
        Assert.AreEqual(expected, TestDiagram.Lay(
            "<layoutNode name=\"root\"><alg type=\"composite\"><param type=\"ar\" val=\"1\"/></alg><layoutNode name=\"a\"><alg type=\"tx\"/><shape type=\"rect\"/></layoutNode></layoutNode>", 1, width, height).Single());
    }

    [TestMethod]
    [DataRow(100, 60, 2, 100, 50)]
    [DataRow(100, 20, 2, 40, 20)]
    [DataRow(100, 20, 0, 100, 20)]
    [DataRow(100, 20, double.NaN, 100, 20)]
    public void FitAspect_GivesTheLargestBox(double width, double height, double ratio, double expectedWidth, double expectedHeight)
    {
        Assert.AreEqual((expectedWidth, expectedHeight), FrameFitter.FitAspect(width, height, ratio));
    }

    [TestMethod]
    [Requirement("FR-SMA-178")]
    public void Space_TakesPlaceAndDrawsNothing()
    {
        string[] shapes = TestDiagram.Lay(
            """
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" val="30"/><constr type="h" for="ch" val="20"/></constrLst>
            <layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode><layoutNode name="gap"><alg type="sp"/></layoutNode><layoutNode name="b"><alg type="tx"/><shape type="rect"/></layoutNode></layoutNode>
            """,
            1);
        Assert.AreEqual("a 35 40 30 20|b 95 40 30 20", string.Join('|', shapes));
    }
}
