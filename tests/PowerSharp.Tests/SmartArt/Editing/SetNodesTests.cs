// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt.Editing;

/// <summary>Replacing the node tree (T18.09.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-052")]
[Requirement("FR-SMA-053")]
public sealed class SetNodesTests
{
    [TestMethod]
    public void Keys_ReorderTheNodesTheyName()
    {
        using var deck = new Deck("A{B} C D", Node("root", Each(On("des", "node"), Shown("item", On("self", "node")))));
        SmartArtDiagram diagram = deck.Diagram;
        Assert.IsTrue(diagram.RebuildPresentation());
        PointPropertySet formatted = deck.Data.Points.Single(static point => point.PropertySet?.PresentationAssociationId == "B").PropertySet!;
        formatted.CustomPlacement = new PointCustomPlacement { Angle = 60_000 };
        SmartArtNode b = diagram.Nodes[0].Children[0];
        long version = deck.Presentation.Version;

        diagram.SetNodes([Key(diagram, "D"), Key(diagram, "B", Key(diagram, "A"))]);

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual("D B{A}", EditingDeck.Outline(diagram));
        Assert.AreSame(b, diagram.Nodes[1]);
        Assert.IsNull(deck.Data.FindPoint("C"));
        Assert.AreEqual("Ac Bc Dc", string.Join(' ', deck.Data.Connections.Where(static connection => connection.Type == ConnectionType.ParentOf).Select(static connection => connection.ModelId).Order(StringComparer.Ordinal)));
        Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
        Assert.IsTrue(diagram.RebuildPresentation());
        Assert.AreEqual(60_000, deck.Data.Points.Single(static point => point.PropertySet?.PresentationAssociationId == "B").PropertySet!.CustomPlacement?.Angle);
    }

    [TestMethod]
    public void NewAndExistingNodes_CanBeMixed()
    {
        using var deck = new Deck("A B");
        SmartArtDiagram diagram = deck.Diagram;
        diagram.Nodes[0].SetText("old a");
        diagram.Nodes[1].SetText("old b");

        diagram.SetNodes(
        [
            new SmartArtNodeSpec("new", [Key(diagram, "B"), new SmartArtNodeSpec("helper", IsAssistant: true)]),
            new SmartArtNodeSpec("changed", Key: diagram.Nodes[0].Key),
            new SmartArtNodeSpec(null),
        ]);

        Assert.AreEqual("new(old b, helper*), changed, ", Texts(diagram.Nodes));
        Assert.AreEqual(("B", "A"), (diagram.Nodes[0].Children[0].ModelId, diagram.Nodes[1].ModelId));
        Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
        SmartArtDiagram reloaded = EditingDeck.Reload(diagram, out Presentation presentation);
        using (presentation)
        {
            Assert.AreEqual(Texts(diagram.Nodes), Texts(reloaded.Nodes));
        }
    }

    [TestMethod]
    public void AnEmptyList_RemovesEveryNode()
    {
        using var deck = new Deck("A{B} C");

        deck.Diagram.SetNodes([]);

        Assert.IsEmpty(deck.Diagram.GetAllNodes());
        Assert.AreEqual("0", string.Join(' ', deck.Data.Points.Select(static point => point.ModelId)));
        Assert.IsEmpty(deck.Data.Connections);
    }

    [TestMethod]
    public void BadSpecs_ChangeNothing()
    {
        using var deck = new Deck("A B");
        SmartArtDiagram diagram = deck.Diagram;
        SmartArtNode gone = diagram.AddNode();
        SmartArtNodeKey unknown = gone.Key;
        gone.Remove();
        string xml = EditingDeck.Xml(diagram);
        long version = deck.Presentation.Version;
        var endless = new List<SmartArtNodeSpec>();
        endless.Add(new SmartArtNodeSpec("x", endless));

        Assert.Contains("twice", Assert.ThrowsExactly<ArgumentException>(() => diagram.SetNodes([Key(diagram, "A", Key(diagram, "A"))])).Message);
        Assert.Contains("no node", Assert.ThrowsExactly<ArgumentException>(() => diagram.SetNodes([new SmartArtNodeSpec("x", Key: unknown)])).Message);
        _ = Assert.ThrowsExactly<ArgumentException>(() => diagram.SetNodes([Key(diagram, "A"), new SmartArtNodeSpec("a\u0001")]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => diagram.SetNodes([null!]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => diagram.SetNodes(endless));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => diagram.SetNodes(null!));

        Assert.AreEqual((xml, version), (EditingDeck.Xml(diagram), deck.Presentation.Version));
    }

    // A spec that keeps the text of a node.
    private static SmartArtNodeSpec Key(SmartArtDiagram diagram, string modelId, params SmartArtNodeSpec[] children)
    {
        return new SmartArtNodeSpec(null, children, Key: diagram.FindNodeByModelId(modelId)!.Key);
    }

    private static string Texts(IReadOnlyList<SmartArtNode> nodes)
    {
        return string.Join(", ", nodes.Select(static node => node.Text.GetPlainText() + (node.IsAssistant ? "*" : string.Empty) + (node.Children.Count > 0 ? "(" + Texts(node.Children) + ")" : string.Empty)));
    }
}
