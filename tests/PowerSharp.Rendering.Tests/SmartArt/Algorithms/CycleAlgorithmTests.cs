// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-173")]
public sealed class CycleAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/cycle");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Layout_GivesTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/cycle", name);
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    public void Items_ShareTheCircleClockwiseFromTheTop(int nodes)
    {
        AssertAngles(Run(string.Empty, nodes), nodes, 0, 360.0 / nodes);
    }

    [TestMethod]
    [DataRow(90, 360)]
    [DataRow(0, -360)]
    public void StartAndSpan_TurnTheItems(double start, double span)
    {
        AssertAngles(Run(FormattableString.Invariant($"<param type=\"stAng\" val=\"{start}\"/><param type=\"spanAng\" val=\"{span}\"/>"), 4), 4, start, span / 4);
    }

    [TestMethod]
    public void PartialSpan_EndsWithTheLastItem()
    {
        // From the left over the top to the right: the outer two are at the same height, with the circle's center between them.
        (double X, double Y)[] centers = [.. Run("<param type=\"stAng\" val=\"270\"/><param type=\"spanAng\" val=\"180\"/>", 3).Select(static shape => shape.Center)];
        Assert.AreEqual(centers[0].Y, centers[2].Y, 0.01);
        Assert.AreEqual((centers[0].X + centers[2].X) / 2, centers[1].X, 0.01);
        Assert.AreEqual((centers[2].X - centers[0].X) / 2, centers[0].Y - centers[1].Y, 0.01);
    }

    [TestMethod]
    public void FirstNode_CanBeInTheCenter()
    {
        List<((double X, double Y) Center, double Rotation)> shapes = Run("<param type=\"ctrShpMap\" val=\"fNode\"/>", 5);
        AssertAngles(shapes[1..], 4, 0, 90);
        Assert.AreEqual(shapes.Skip(1).Average(static shape => shape.Center.X), shapes[0].Center.X, 0.01);
        Assert.AreEqual(shapes.Skip(1).Average(static shape => shape.Center.Y), shapes[0].Center.Y, 0.01);
    }

    [TestMethod]
    public void RotationPath_TurnsTheItemsWithTheCircle()
    {
        Assert.AreSequenceEqual(new double[] { 0, 90, 180, 270 }, Run("<param type=\"rotPath\" val=\"alongPath\"/>", 4).Select(static shape => shape.Rotation).ToArray());
    }

    private static void AssertAngles(List<((double X, double Y) Center, double Rotation)> shapes, int nodes, double start, double step)
    {
        Assert.HasCount(nodes, shapes);
        double x = shapes.Average(static shape => shape.Center.X);
        double y = shapes.Average(static shape => shape.Center.Y);
        double radius = y - shapes.Min(static shape => shape.Center.Y);
        if (nodes % 2 == 1)
        {
            radius = Math.Sqrt(Math.Pow(shapes[0].Center.X - x, 2) + Math.Pow(shapes[0].Center.Y - y, 2));
        }

        Assert.IsGreaterThan(5, radius);
        for (int i = 0; i < nodes; i++)
        {
            (double sin, double cos) = Math.SinCos((start + (i * step)) * Math.PI / 180);
            Assert.AreEqual(x + (radius * sin), shapes[i].Center.X, 0.01);
            Assert.AreEqual(y - (radius * cos), shapes[i].Center.Y, 0.01);
        }
    }

    private static List<((double X, double Y) Center, double Rotation)> Run(string parameters, int nodes)
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="root"><alg type="cycle">{parameters}</alg><constrLst><constr type="w" for="ch" val="10"/><constr type="h" for="ch" val="10"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="rect"/></layoutNode></forEach></layoutNode>
            """,
            TestDiagram.Nodes(nodes));
        return [.. diagram.Run().Select(static shape => (
            ((shape.Bounds.X.Emu + (shape.Bounds.Width.Emu / 2.0)) / LayoutUnits.EmuPerMillimeter, (shape.Bounds.Y.Emu + (shape.Bounds.Height.Emu / 2.0)) / LayoutUnits.EmuPerMillimeter),
            shape.Rotation.Degrees))];
    }
}
