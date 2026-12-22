// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The nodes whose text a layout does not show (T18.10.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-137")]
public sealed class HiddenNodeTests
{
    [TestMethod]
    public void NodesWithoutATextShape_AreHidden()
    {
        // C is shown, but not as text; F is below the levels of the layout.
        using var deck = new Deck("A{B{E{F}} C} D", Node("root", Each(On("ch", "node", count: "1"), Shown("item", On("self", "node")), Leaf("mark"), Shown("list", On("ch desOrSelf", "node node", count: "1 2")))));

        Assert.AreEqual("F C D", Hidden(deck.Diagram));
        Assert.IsFalse(deck.Diagram.Document.IsHidden);
        Assert.IsEmpty(deck.Data.Points.Where(static point => point.Type == PointType.Presentation), "Asking builds nothing into the model.");
    }

    [TestMethod]
    public void Edits_ChangeTheAnswer()
    {
        using var deck = new Deck("A B C", FirstTwo());
        SmartArtNode first = deck.Diagram.Nodes[0];
        Assert.AreEqual("C", Hidden(deck.Diagram));

        first.Remove();

        Assert.AreEqual(string.Empty, Hidden(deck.Diagram));
        Assert.IsFalse(first.IsHidden, "A removed node is not part of a diagram that could hide it.");
        deck.Use(Node("root"));
        Assert.AreEqual("B C", Hidden(deck.Diagram));
    }

    [TestMethod]
    public void Undo_RestoresTheAnswer()
    {
        using var deck = new Deck("A B C", FirstTwo());
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            deck.Diagram.Nodes[0].Remove();
            Assert.AreEqual(string.Empty, Hidden(deck.Diagram));
            transaction.Rollback();
        }

        Assert.AreEqual("C", Hidden(deck.Diagram));
    }

    [TestMethod]
    public void WithoutADefinition_ThePointsOfTheFileTellIt()
    {
        using var deck = new Deck("A B C", FirstTwo());
        Assert.IsTrue(deck.Diagram.RebuildPresentation());

        deck.Diagram.Definitions = null;

        Assert.AreEqual("C", Hidden(deck.Diagram));
    }

    private static LayoutNode FirstTwo()
    {
        return Node("root", Each(On("ch", "node", count: "2"), Shown("item", On("self", "node"))));
    }

    private static string Hidden(SmartArtDiagram diagram)
    {
        return string.Join(' ', diagram.GetAllNodes().Where(static node => node.IsHidden).Select(static node => node.ModelId));
    }
}
