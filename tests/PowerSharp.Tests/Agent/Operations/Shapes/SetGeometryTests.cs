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

/// <summary>Tests of setGeometry (T09.13.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-420")]
[Requirement("TR-SHP-012")]
public sealed class SetGeometryTests
{
    private static (ShapeDeck Deck, AutoShape Shape) Round()
    {
        var deck = new ShapeDeck();
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 30_000);
        AutoShape shape = ShapeDeck.Add(deck.Slide, new AutoShape(), transform: ShapeDeck.Full(0, 0, 1_000_000, 1_000_000), geometry: geometry);
        return (deck, shape);
    }

    private static PresetGeometry Geometry(AutoShape shape)
    {
        return (PresetGeometry)shape.Geometry!;
    }

    [TestMethod]
    public void Apply_PresetChange_ResetsAdjustmentsAndKeepsTheFrame()
    {
        (ShapeDeck deck, AutoShape shape) = Round();
        DeclaredTransform? frame = shape.Transform;

        _ = Kit.Apply(deck.Presentation, new SetGeometryOperation { Target = Ref(shape), Preset = "ellipse" }).Applied();

        Assert.AreEqual(PresetShape.Ellipse, Geometry(shape).Preset);
        Assert.AreEqual(0, Geometry(shape).Adjustments.Count);
        Assert.AreEqual(frame, shape.Transform);
    }

    [TestMethod]
    public void Apply_AdjustmentOnlyAndReset()
    {
        (ShapeDeck deck, AutoShape shape) = Round();

        _ = Kit.ApplyJson(deck.Presentation, $$"""{ "ops": [ { "op": "setGeometry", "target": "{{Ref(shape)}}", "adjustments": { "adj": 10000 } } ] }""").Applied();
        Assert.AreEqual(10_000L, Geometry(shape).GetAdjustment("adj"));

        _ = Kit.Apply(deck.Presentation, new SetGeometryOperation { Target = Ref(shape), ResetAdjustments = true }).Applied();
        Assert.AreEqual(16_667L, Geometry(shape).GetAdjustment("adj"));
    }

    [TestMethod]
    public void Apply_FewerSites_FreesTheEndsThatLostTheirSite()
    {
        (ShapeDeck deck, AutoShape shape) = Round();
        AutoShape other = ShapeDeck.Add(deck.Slide, new AutoShape(), transform: ShapeDeck.Full(3_000_000, 0, 1_000_000, 1_000_000));
        _ = Kit.Apply(deck.Presentation, new ConnectShapesOperation { Start = new() { Shape = Ref(shape), Site = 3 }, End = new() { Shape = Ref(other) } }).Applied();
        Connector connector = deck.Slide.Shapes.Shapes.OfType<Connector>().Single();

        ApplyResult result = Kit.Apply(deck.Presentation, new SetGeometryOperation { Target = Ref(shape), Preset = "line" }).Applied().Result;

        Assert.IsNull(connector.Start);
        Assert.AreEqual(2, result.Operations[0].Changed.Count);
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new SetGeometryOperation { Target = Ref(deck.Slide.Shapes.Shapes[0]), Preset = "ellipse" });
    }

    [TestMethod]
    public void Apply_Errors()
    {
        (ShapeDeck deck, AutoShape shape) = Round();
        var group = new GroupShape();
        deck.Slide.Shapes.Shapes.Add(group);
        group.Shapes.Add(new AutoShape { DeclaredTransform = ShapeDeck.Full(0, 0, 10, 10) });
        string target = Ref(shape);

        OpError unknown = SingleError(deck, new SetGeometryOperation { Target = target, Preset = "roundRectangle" });
        Assert.AreEqual("PSA0901", unknown.Code);
        StringAssert.Contains(unknown.Hint, "roundRect (Rounded rectangle)", System.StringComparison.Ordinal);
        Assert.AreEqual("PSA0902", SingleError(deck, new SetGeometryOperation { Target = target, Adjustments = new System.Collections.Generic.Dictionary<string, long> { ["adj9"] = 1 } }).Code);
        Assert.AreEqual("PSA0902", SingleError(deck, new SetGeometryOperation { Target = target, Adjustments = new System.Collections.Generic.Dictionary<string, long> { ["adj"] = 50_001 } }).Code);
        Assert.AreEqual("PSA3804", SingleError(deck, new SetGeometryOperation { Target = Ref(group), Preset = "rect" }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new SetGeometryOperation { Target = "slide:999/shape:1", Preset = "rect" }).Code);
        Assert.AreEqual("PSA3805", SingleError(deck, new SetGeometryOperation { Target = target }).Code);
        shape.Locks = ShapeLockFlags.ChangeShapeType;
        Assert.AreEqual("PSA0905", SingleError(deck, new SetGeometryOperation { Target = target, Preset = "rect" }).Code);
        shape.Locks = ShapeLockFlags.AdjustHandles;
        Assert.AreEqual("PSA0905", SingleError(deck, new SetGeometryOperation { Target = target, ResetAdjustments = true }).Code);
    }
}
