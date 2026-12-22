// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>The svgPath parameter of setCustomGeometry (T09.22.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-421")]
public sealed class SetCustomGeometrySvgTests
{
    private static GeometryPoint At(long x, long y)
    {
        return new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y));
    }

    [TestMethod]
    public void SvgPath_IsScaledFromTheViewBoxToTheShape()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        _ = Kit.Apply(deck.Presentation, new SetCustomGeometryOperation { Target = Ref(a), SvgPath = "M 10 20 L 60 20 L 110 70 Z", ViewBox = [10, 20, 100, 50] }).Applied();

        // Shape A is 400 by 100 EMU: x is (x - 10) * 4 and y is (y - 20) * 2.
        GeometryPath path = ((CustomGeometry)a.Geometry!).Paths[0];
        Assert.AreEqual((400L, 100L), (path.Width, path.Height));
        Assert.AreEqual(new MoveToCommand(At(0, 0)), path.Commands[0]);
        Assert.AreEqual(new LineToCommand(At(200, 0)), path.Commands[1]);
        Assert.AreEqual(new LineToCommand(At(400, 100)), path.Commands[2]);
    }

    [TestMethod]
    [DataRow("M 0 0 L x", 8)]
    [DataRow("L 0 0", 0)]
    [DataRow("M 0 0 A 1 1 0 2 0 5 5", 14)]
    public void ABadPath_ReportsPsa0916WithTheOffset(string data, int offset)
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        OpError error = SingleError(deck, new SetCustomGeometryOperation { Target = Ref(a), SvgPath = data, ViewBox = [0, 0, 10, 10] });

        Assert.AreEqual("PSA0916", error.Code);
        Assert.AreEqual("/ops/0/svgPath", error.JsonPointer);
        StringAssert.Contains(error.Message, "at character " + offset.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void APathOverTheLimit_SaysSo()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        OpError error = SingleError(deck, new SetCustomGeometryOperation { Target = Ref(a), SvgPath = "M" + new string(' ', 1_048_576) });

        Assert.AreEqual("PSA0916", error.Code);
        StringAssert.Contains(error.Message, "shorter path data", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void ABadViewBox_IsRefused()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        OpError error = SingleError(deck, new SetCustomGeometryOperation { Target = Ref(a), SvgPath = "M 0 0", ViewBox = [0, 0, 0, 10] });

        Assert.AreEqual("/ops/0/viewBox", error.JsonPointer);
    }

    [TestMethod]
    public void AViewBoxTooLargeForAShapeWithoutASize_IsRefused()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        a.Transform = ShapeDeck.Full(100, 200, 0, 0);

        OpError error = SingleError(deck, new SetCustomGeometryOperation { Target = Ref(a), SvgPath = "M 0 0 L 1 1", ViewBox = [0, 0, 1e300, 1e300] });

        Assert.AreEqual("/ops/0/viewBox", error.JsonPointer);
    }
}
