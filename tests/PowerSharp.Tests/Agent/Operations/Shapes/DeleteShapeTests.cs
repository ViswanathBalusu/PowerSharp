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

/// <summary>Tests of deleteElement for shapes (T09.13.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-412")]
[Requirement("TR-SHP-012")]
public sealed class DeleteShapeTests
{
    [TestMethod]
    public void Apply_Group_ReportsDescendantsAndRemovesAll()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        var group = new GroupShape();
        deck.Slide.Shapes.Shapes.Add(group);
        var child = new AutoShape { Name = "D", DeclaredTransform = ShapeDeck.Full(0, 0, 10, 10) };
        group.Shapes.Add(child);
        string[] expected = [Ref(group), Ref(child)];

        ApplyResult result = Kit.Apply(deck.Presentation, new DeleteElementOperation { Targets = [Ref(group), Ref(child)] }).Applied().Result;

        CollectionAssert.AreEqual(expected, result.Operations[0].Deleted.Select(static r => r.ToString()).ToArray());
        Assert.AreEqual("ABC", Order(deck));
    }

    [TestMethod]
    public void Apply_LastChildOfGroup_DeletesTheGroupToo()
    {
        (ShapeDeck deck, _, _, _) = Three();
        var group = new GroupShape();
        deck.Slide.Shapes.Shapes.Add(group);
        var child = new AutoShape { DeclaredTransform = ShapeDeck.Full(0, 0, 10, 10) };
        group.Shapes.Add(child);
        string[] expected = [Ref(child), Ref(group)];

        ApplyResult result = Kit.Apply(deck.Presentation, new DeleteElementOperation { Targets = [Ref(child)] }).Applied().Result;

        CollectionAssert.AreEqual(expected, result.Operations[0].Deleted.Select(static r => r.ToString()).ToArray());
        Assert.AreEqual(3, deck.Slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void Apply_ConnectedShape_FreesTheEndAndReportsTheConnector()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        _ = Kit.Apply(deck.Presentation, new ConnectShapesOperation { Start = new() { Shape = Ref(a) }, End = new() { Shape = Ref(b) } }).Applied();
        Connector connector = deck.Slide.Shapes.Shapes.OfType<Connector>().Single();

        ApplyResult result = Kit.Apply(deck.Presentation, new DeleteElementOperation { Targets = [Ref(a)] }).Applied().Result;

        Assert.IsNull(connector.Start);
        Assert.IsNotNull(connector.End);
        CollectionAssert.AreEqual(new[] { Ref(connector) }, result.Operations[0].Changed.Select(static r => r.ToString()).ToArray());
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new DeleteElementOperation { Targets = [Ref(deck.Slide.Shapes.Shapes[0])] });
    }

    [TestMethod]
    public void Apply_Errors()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        a.Locks = ShapeLockFlags.Select;

        Assert.AreEqual("PSA0905", SingleError(deck, new DeleteElementOperation { Targets = [Ref(a)] }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new DeleteElementOperation { Targets = ["slide:999/shape:1"] }).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, new DeleteElementOperation { Targets = [Ref(a), Ref(a)], OverrideLocks = true }).Code);
        Assert.AreEqual(ApplyStatus.Rejected, Kit.RollsBack(deck.Presentation, new DeleteElementOperation { Targets = [] }).Result.Status);
        _ = Kit.Apply(deck.Presentation, new DeleteElementOperation { Targets = [Ref(a)], OverrideLocks = true }).Applied();
        Assert.AreEqual("BC", Order(deck));
    }
}
