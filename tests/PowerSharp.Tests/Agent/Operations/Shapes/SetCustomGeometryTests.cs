// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of setCustomGeometry (T09.13.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-421")]
[Requirement("TR-SHP-012")]
public sealed class SetCustomGeometryTests
{
    private const string Star = """[["M",50,0],["L",79,90],["L",2,35],["L",98,35],["L",21,90],["Z"]]""";

    private static string Request(Shape shape, string commands, string more = "")
    {
        return $$"""{ "ops": [ { "op": "setCustomGeometry", "target": "{{Ref(shape)}}", "paths": [ { "width": 100, "height": 100, "commands": {{commands}} } ]{{more}} } ] }""";
    }

    [TestMethod]
    public void Apply_Star()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        _ = Kit.ApplyJson(deck.Presentation, Request(a, Star, """, "textRect": { "l": 1, "t": 2, "r": 3, "b": 4 }, "connectionSites": [ { "x": 5, "y": 6, "angle": 90 } ]""")).Applied();

        var geometry = (CustomGeometry)a.Geometry!;
        GeometryPath path = geometry.Paths.Single();
        Assert.AreEqual((100L, 100L, PathFillMode.Normal, true), (path.Width, path.Height, path.Fill, path.Stroke));
        Assert.AreEqual(6, path.Commands.Count);
        Assert.AreEqual(new LineToCommand(new GeometryPoint(GeometryValue.Of(79), GeometryValue.Of(90))), path.Commands[1]);
        Assert.AreEqual(new GeometryTextRect(GeometryValue.Of(1), GeometryValue.Of(2), GeometryValue.Of(3), GeometryValue.Of(4)), geometry.TextRect);
        Assert.AreEqual(new ConnectionSite(GeometryValue.Of(5_400_000), new GeometryPoint(GeometryValue.Of(5), GeometryValue.Of(6))), geometry.ConnectionSites.Single());
    }

    [TestMethod]
    [DataRow("""[["L",1,1]]""", 0)]
    [DataRow("""[["M",0,0],["L",1]]""", 1)]
    [DataRow("""[["M",0,0],["X",1,1]]""", 1)]
    [DataRow("""[["M",0,0],["L","a",1]]""", 1)]
    [DataRow("""[["M",0,0],["A",-1,1,0,90]]""", 1)]
    [DataRow("""[["M",0,0],7]""", 1)]
    public void Apply_MalformedArrays(string commands, int command)
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        ApplyResult result = Kit.ApplyJson(deck.Presentation, Request(a, commands)).Result;

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA0909", result.Errors.Single().Code);
        Assert.AreEqual("/ops/0/paths/0/commands/" + command.ToString(System.Globalization.CultureInfo.InvariantCulture), result.Errors[0].JsonPointer);
    }

    [TestMethod]
    public void Apply_SvgPathAndErrors()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        string target = Ref(a);

        Assert.AreEqual("PSA0916", SingleError(deck, new SetCustomGeometryOperation { Target = target, SvgPath = "M 0 0 L x" }).Code);
        Assert.AreEqual("PSA3805", SingleError(deck, new SetCustomGeometryOperation { Target = target }).Code);
        Assert.AreEqual("PSA0909", SingleError(deck, new SetCustomGeometryOperation { Target = target, Paths = [] }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new SetCustomGeometryOperation { Target = "slide:999/shape:1", SvgPath = "M 0 0" }).Code);
        a.Locks = ShapeLockFlags.EditPoints;
        Assert.AreEqual("PSA0905", SingleError(deck, new SetCustomGeometryOperation { Target = target, SvgPath = "M 0 0" }).Code);
        _ = Kit.Apply(deck.Presentation, new SetCustomGeometryOperation { Target = target, SvgPath = "M 0 0 L 10 0 L 10 10 Z", ViewBox = [0, 0, 10, 10], OverrideLocks = true }).Applied();
        Assert.IsInstanceOfType<CustomGeometry>(a.Geometry);
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new SetCustomGeometryOperation { Target = Ref(deck.Slide.Shapes.Shapes[0]), SvgPath = "M 0 0 L 10 0 L 10 10 Z" });
    }
}
