// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using BoundsOperation = PowerSharp.AgentInterface.Operations.Shapes.SetBoundsOperation;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of the lock enforcement of the shape operations (T09.15.04, FR-SHP-042, FR-SHP-043, FR-SHP-433): each change against a shape with the matching lock, with and without the override.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-042")]
[Requirement("FR-SHP-433")]
[Requirement("TR-SHP-012")]
public sealed class LockGuardTests
{
    [TestMethod]
    [DataRow("move", ShapeLockFlags.Move)]
    [DataRow("resize", ShapeLockFlags.Resize)]
    [DataRow("rotate", ShapeLockFlags.Rotate)]
    [DataRow("flip", ShapeLockFlags.Rotate)]
    [DataRow("align", ShapeLockFlags.Move)]
    [DataRow("distribute", ShapeLockFlags.Move)]
    [DataRow("group", ShapeLockFlags.Grouping)]
    [DataRow("delete", ShapeLockFlags.Select)]
    [DataRow("shapeType", ShapeLockFlags.ChangeShapeType)]
    [DataRow("adjust", ShapeLockFlags.AdjustHandles)]
    [DataRow("points", ShapeLockFlags.EditPoints)]
    public void LockedShape_IsRejectedUnlessOverridden(string change, ShapeLockFlags flag)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = Three();
        if (change == "adjust")
        {
            _ = Kit.Apply(deck.Presentation, new SetGeometryOperation { Target = Ref(a), Preset = "roundRect" }).Applied();
        }

        a.Locks = flag;

        Assert.AreEqual("PSA0905", SingleError(deck, Operation(change, a, b, c, overrideLocks: false)).Code);
        _ = Kit.Apply(deck.Presentation, Operation(change, a, b, c, overrideLocks: true)).Applied();
    }

    [TestMethod]
    public void UngroupingLock_IsRejectedUnlessOverridden()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        GroupShape group = deck.Slide.Shapes.Group([a, b]);
        group.Locks = ShapeLockFlags.Ungrouping;

        Assert.AreEqual("PSA0905", SingleError(deck, new UngroupOperation { Target = Ref(group) }).Code);
        _ = Kit.Apply(deck.Presentation, new UngroupOperation { Target = Ref(group), OverrideLocks = true }).Applied();
    }

    [TestMethod]
    public void MoveLockOfAConnector_HoldsForConnectingAndRerouting()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = Three();
        _ = Kit.Apply(deck.Presentation, new ConnectShapesOperation { Start = new() { Shape = Ref(a), Site = 3 }, End = new() { Shape = Ref(b), Site = 1 } }).Applied();
        var connector = (Connector)deck.Slide.Shapes.Shapes[3];
        connector.Locks = ShapeLockFlags.Move;
        string target = Ref(connector);

        Assert.AreEqual("PSA0905", SingleError(deck, new ConnectShapesOperation { Connector = target, End = new() { Shape = Ref(c), Site = 1 } }).Code);
        Assert.AreEqual("PSA0905", SingleError(deck, new RerouteConnectorOperation { Targets = [target] }).Code);
        _ = Kit.Apply(deck.Presentation, new ConnectShapesOperation { Connector = target, End = new() { Shape = Ref(c), Site = 1 }, OverrideLocks = true }).Applied();
        _ = Kit.Apply(deck.Presentation, new RerouteConnectorOperation { Targets = [target], OverrideLocks = true }).Applied();
    }

    [TestMethod]
    [Requirement("FR-SHP-043")]
    public void AspectRatioLock_KeepsTheRatioWithAWarning()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        a.Locks = ShapeLockFlags.AspectRatio;

        ApplyResult result = Kit.Apply(deck.Presentation, new BoundsOperation { Target = Ref(a), Width = LengthJson.FromEmu(800) }).Applied().Result;

        Assert.HasCount(1, result.Operations[0].Diagnostics);
        Assert.AreEqual("PSA0905", result.Operations[0].Diagnostics[0].Code);
        Assert.AreEqual(Sized(800, 200), a.Transform!.Extent);
    }

    private static DeckOperation Operation(string change, AutoShape a, AutoShape b, AutoShape c, bool overrideLocks)
    {
        return change switch
        {
            "move" => new BoundsOperation { Target = Ref(a), X = LengthJson.FromEmu(5), OverrideLocks = overrideLocks },
            "resize" => new BoundsOperation { Target = Ref(a), Width = LengthJson.FromEmu(900), OverrideLocks = overrideLocks },
            "rotate" => new SetRotationOperation { Target = Ref(a), Degrees = 10, OverrideLocks = overrideLocks },
            "flip" => new SetFlipOperation { Target = Ref(a), Horizontal = true, OverrideLocks = overrideLocks },
            "align" => new AlignShapesOperation { Targets = RefsOf(b, a), Alignment = ShapeAlignment.Right, OverrideLocks = overrideLocks },
            "distribute" => new DistributeShapesOperation { Targets = RefsOf(a, b, c), Direction = DistributeDirection.Horizontal, OverrideLocks = overrideLocks },
            "group" => new GroupOperation { Targets = RefsOf(a, b), OverrideLocks = overrideLocks },
            "delete" => new DeleteElementOperation { Targets = [Ref(a)], OverrideLocks = overrideLocks },
            "shapeType" => new SetGeometryOperation { Target = Ref(a), Preset = "ellipse", OverrideLocks = overrideLocks },
            "adjust" => new SetGeometryOperation { Target = Ref(a), Adjustments = new Dictionary<string, long> { ["adj"] = 25_000 }, OverrideLocks = overrideLocks },
            _ => new SetCustomGeometryOperation { Target = Ref(a), SvgPath = "M 0 0 L 10 0 L 10 10 Z", ViewBox = [0, 0, 10, 10], OverrideLocks = overrideLocks },
        };
    }
}
