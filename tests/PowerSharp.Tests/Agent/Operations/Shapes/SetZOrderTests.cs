// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of setZOrder (T09.14.03, FR-SHP-417).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-417")]
[Requirement("TR-SHP-012")]
public sealed class SetZOrderTests
{
    // The boxes do not overlap, so a step moves by one position in both modes.
    [TestMethod]
    [DataRow(ZOrderAction.BringToFront, "A", null, "BCA")]
    [DataRow(ZOrderAction.SendToBack, "C", null, "CAB")]
    [DataRow(ZOrderAction.BringForward, "A", null, "BAC")]
    [DataRow(ZOrderAction.SendBackward, "C", null, "ACB")]
    [DataRow(ZOrderAction.BringToFront, "AB", null, "CAB")]
    [DataRow(ZOrderAction.SendToBack, "BC", null, "BCA")]
    [DataRow(ZOrderAction.MoveTo, "A", 1, "BAC")]
    [DataRow(ZOrderAction.MoveTo, "C", 0, "CAB")]
    [DataRow(ZOrderAction.MoveTo, "AC", 0, "ACB")]
    [DataRow(ZOrderAction.MoveTo, "AC", 1, "BAC")]
    [DataRow(ZOrderAction.MoveTo, "AB", 1, "CAB")]
    public void Apply_Reorders(ZOrderAction action, string targets, int? index, string expected)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = Three();
        var refs = new System.Collections.Generic.List<string>();
        foreach (char name in targets)
        {
            refs.Add(Ref(name == 'A' ? a : name == 'B' ? b : c));
        }

        _ = Kit.Apply(deck.Presentation, new SetZOrderOperation { Targets = refs, Action = action, Index = index }).Applied();

        Assert.AreEqual(expected, Order(deck));
    }

    [TestMethod]
    [DataRow(ZOrderStep.NextOverlapping, "BCA")]
    [DataRow(ZOrderStep.OnePosition, "BAC")]
    public void Apply_StepModes(ZOrderStep step, string expected)
    {
        (ShapeDeck deck, AutoShape a, _, AutoShape c) = Three();
        c.Transform = ShapeDeck.Full(150, 210, 50, 50);

        _ = Kit.Apply(deck.Presentation, new SetZOrderOperation { Targets = [Ref(a)], Action = ZOrderAction.BringForward, Step = step }).Applied();

        Assert.AreEqual(expected, Order(deck));
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new SetZOrderOperation { Targets = [Ref(deck.Slide.Shapes.Shapes[0])], Action = ZOrderAction.BringToFront });
    }

    [TestMethod]
    public void Apply_Errors()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        var group = new GroupShape();
        deck.Slide.Shapes.Shapes.Add(group);
        var child = new AutoShape { DeclaredTransform = ShapeDeck.Full(0, 0, 10, 10) };
        group.Shapes.Add(child);

        Assert.AreEqual("PSA0915", SingleError(deck, new SetZOrderOperation { Targets = RefsOf(a, child), Action = ZOrderAction.SendToBack }).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, new SetZOrderOperation { Targets = RefsOf(a, b), Action = ZOrderAction.MoveTo, Index = 3 }).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, new SetZOrderOperation { Targets = RefsOf(a, a), Action = ZOrderAction.SendToBack }).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, new SetZOrderOperation { Targets = [Ref(a)], Action = ZOrderAction.MoveTo, Index = -1 }).Code);
        Assert.AreEqual("PSA3805", SingleError(deck, new SetZOrderOperation { Targets = [Ref(a)], Action = ZOrderAction.MoveTo }).Code);
        Assert.AreEqual("PSA3805", SingleError(deck, new SetZOrderOperation { Targets = [Ref(a)], Action = ZOrderAction.SendToBack, Index = 0 }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new SetZOrderOperation { Targets = ["slide:999/shape:1"], Action = ZOrderAction.SendToBack }).Code);
        Assert.AreEqual(ApplyStatus.Rejected, Kit.RollsBack(deck.Presentation, new SetZOrderOperation { Targets = [], Action = ZOrderAction.SendToBack }).Result.Status);
    }
}
