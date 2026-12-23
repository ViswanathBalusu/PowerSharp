// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Smart routing through connectShapes and rerouteConnector (T09.25.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-423")]
[Requirement("FR-SHP-190")]
public sealed class SmartRoutingOperationTests
{
    private const long M = 1_000_000;
    private const long Padding = 76_200;

    // A, a blocker and B in a row, in the middle of the slide. The sites of a rectangle are top 0, left 1, bottom 2, right 3.
    private static (ShapeDeck Deck, AutoShape A, AutoShape B) Row(bool enclosed = false)
    {
        var deck = new ShapeDeck(true);
        AutoShape a = ShapeDeck.Add(deck.Slide, new AutoShape { Name = "A" }, transform: ShapeDeck.Full(M, 2 * M, M, M));
        AutoShape b = ShapeDeck.Add(deck.Slide, new AutoShape { Name = "B" }, transform: ShapeDeck.Full(5 * M, 2 * M, M, M));
        _ = ShapeDeck.Add(deck.Slide, new AutoShape { Name = "Wall" }, transform: ShapeDeck.Full(3 * M, M + (M / 2), M / 2, 2 * M));
        if (enclosed)
        {
            _ = ShapeDeck.Add(deck.Slide, new AutoShape { Name = "Cover" }, transform: ShapeDeck.Full(4 * M, M, 3 * M, 3 * M));
        }

        return (deck, a, b);
    }

    private static ConnectShapesOperation Connect(Shape a, Shape b)
    {
        return new ConnectShapesOperation { Start = new() { Shape = Ref(a), Site = 3 }, End = new() { Shape = Ref(b), Site = 1 }, Routing = ConnectorRouting.Smart };
    }

    private static Connector The(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes.OfType<Connector>().Single();
    }

    [TestMethod]
    public void Connect_Smart_GoesAroundTheWall_AndKeepsTheConnections()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b) = Row();

        ApplyResult result = Kit.Apply(deck.Presentation, Connect(a, b)).Applied().Result;

        Connector connector = The(deck);
        Assert.IsEmpty(result.Operations[0].Diagnostics);
        Assert.AreEqual(new ConnectionEnd(a.Id, 3), connector.Start);
        Assert.AreEqual(new ConnectionEnd(b.Id, 1), connector.End);
        var geometry = (PresetGeometry)connector.CurrentGeometry;
        Assert.AreEqual(PresetShape.BentConnector5, geometry.Preset);

        // Both ends are at y = 2.5 M, so the second corner, adj2 of the height, is the level of the detour: clear of the wall, which spans 1.5 M to 3.5 M.
        ShapeFrame frame = connector.GetEffectiveFrame().Value;
        long adj2 = ValueGeometry(geometry, "adj2");
        double level = frame.FlipVertical
            ? frame.Y.Emu + frame.Height.Emu - (adj2 / 100_000.0 * frame.Height.Emu)
            : frame.Y.Emu + (adj2 / 100_000.0 * frame.Height.Emu);
        Assert.IsTrue(level <= M + (M / 2) - Padding + 100 || level >= (3 * M) + (M / 2) + Padding - 100, level.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void Connect_Smart_WithoutARoute_FallsBackToTheElbow_AndWarns()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b) = Row(enclosed: true);

        ApplyResult result = Kit.Apply(deck.Presentation, Connect(a, b)).Applied().Result;

        Assert.AreEqual("PSA0918", result.Operations[0].Diagnostics.Single().Code);
        Assert.AreEqual(ConnectorRouting.Elbow, ConnectorRouter.GetRouting(The(deck).CurrentGeometry));
    }

    [TestMethod]
    public void Reroute_Smart_RoutesAroundTheWall_AndUndoRestores()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b) = Row();
        _ = Kit.Apply(deck.Presentation, Connect(a, b) with { Routing = ConnectorRouting.Straight }).Applied();
        Connector connector = The(deck);

        ApplyResult result = Kit.Apply(deck.Presentation, new RerouteConnectorOperation { Targets = [Ref(connector)], Mode = RerouteMode.Smart }).Applied().Result;

        Assert.IsEmpty(result.Operations[0].Diagnostics);
        Assert.AreEqual(PresetShape.BentConnector5, ((PresetGeometry)connector.CurrentGeometry).Preset);
        Assert.IsNotNull(deck.Presentation.History!.Undo());
        Assert.AreEqual(PresetShape.StraightConnector1, ((PresetGeometry)The(deck).CurrentGeometry).Preset);
    }

    [TestMethod]
    public void AddShape_Smart_AndTheApi_UseTheRouter()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b) = Row();
        string json = $$"""{ "ops": [ { "op": "addShape", "parent": "{{ElementRef.Of(deck.Slide)}}", "kind": "connector", "start": { "shape": "{{Ref(a)}}", "site": 3 }, "end": { "shape": "{{Ref(b)}}", "site": 1 }, "routing": "smart" } ] }""";

        ApplyResult result = Kit.ApplyJson(deck.Presentation, json).Applied().Result;

        Assert.IsEmpty(result.Operations[0].Diagnostics);
        Connector connector = The(deck);
        Assert.AreEqual(PresetShape.BentConnector5, ((PresetGeometry)connector.CurrentGeometry).Preset);

        connector.Reroute(new RerouteOptions { Routing = ConnectorRouting.Straight });
        connector.Reroute(new RerouteOptions { Routing = ConnectorRouting.Smart });
        Assert.AreEqual(PresetShape.BentConnector5, ((PresetGeometry)connector.CurrentGeometry).Preset);
    }

    private static long ValueGeometry(PresetGeometry geometry, string name)
    {
        return geometry.Adjustments.Single(guide => guide.Name == name).Formula.A.Literal;
    }
}
