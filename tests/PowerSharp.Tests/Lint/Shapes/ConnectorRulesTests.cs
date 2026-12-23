// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Lint.Shapes.ShapeLintDeck;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0903 and PSL0904: ends that miss a site or name none. The sites of a rectangle are top, left, bottom, right.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-450")]
public sealed class ConnectorRulesTests
{
    [TestMethod]
    public void AFreeEndNearASite_IsGluedToIt()
    {
        using var deck = new ShapeLintDeck();
        AutoShape target = deck.Rectangle(100, 100);
        Connector connector = deck.Shapes.AddLine(At(153, 125), At(300, 125));

        _ = deck.FixAndRecheck("PSL0903");

        Assert.AreEqual(new ConnectionEnd(target.Id, 3), connector.Start);
        Assert.IsNull(connector.End);
    }

    [TestMethod]
    public void AFreeEndFartherThanTheThreshold_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Rectangle(100, 100);
        _ = deck.Shapes.AddLine(At(160, 125), At(300, 125));

        Assert.IsEmpty(deck.Findings("PSL0903"));
    }

    [TestMethod]
    public void ASiteThatDoesNotExist_IsReplacedOnTheSameShape()
    {
        using var deck = new ShapeLintDeck();
        (Connector connector, AutoShape a, _) = Connected(deck);
        connector.SetEndsAsRead(new ConnectionEnd(a.Id, 99), connector.End);

        _ = deck.FixAndRecheck("PSL0904");

        Assert.AreEqual(a.Id, connector.Start!.Value.ShapeId);
    }

    [TestMethod]
    public void AShapeThatDoesNotExist_IsReplacedByTheNearestSite()
    {
        using var deck = new ShapeLintDeck();
        (Connector connector, _, AutoShape b) = Connected(deck);
        connector.SetEndsAsRead(connector.Start, new ConnectionEnd(999, 0));

        _ = deck.FixAndRecheck("PSL0904");

        Assert.AreEqual(b.Id, connector.End!.Value.ShapeId);
    }

    [TestMethod]
    public void AGluedConnector_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = Connected(deck);

        Assert.IsEmpty(deck.Findings("PSL0903"));
        Assert.IsEmpty(deck.Findings("PSL0904"));
    }

    private static (Connector Connector, AutoShape A, AutoShape B) Connected(ShapeLintDeck deck)
    {
        AutoShape a = deck.Rectangle(0, 0);
        AutoShape b = deck.Rectangle(200, 0);
        return (deck.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(a, 3), ConnectorEndpoint.To(b, 1)), a, b);
    }
}
