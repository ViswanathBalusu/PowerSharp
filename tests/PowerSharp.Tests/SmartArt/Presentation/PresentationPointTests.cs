// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.SmartArt.Editing;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The presentation points in the data model (T18.10.06): what a build writes, what it keeps, and the style labels with their numbers.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-139")]
[Requirement("FR-SMA-140")]
[Requirement("FR-SMA-141")]
public sealed class PresentationPointTests
{
    [TestMethod]
    public void Rebuild_WritesPointsAndConnections()
    {
        using var deck = new Deck("A{B} D", List());
        long version = deck.Presentation.Version;

        Assert.IsTrue(deck.Diagram.RebuildPresentation());

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual(
            "root@0 /0 in  shows 0:0:0; item@A node1 0/2 in root:0:0 shows A:0:0 B:0:1; gap@As sibTrans2D1 0/1 in root:1:0 shows As:0:0; item@D node1 1/2 in root:2:0 shows D:0:0",
            Points(deck.Data));
        Assert.IsTrue(deck.Data.Connections.Where(IsPresentation).All(static connection => connection.PresentationId == "urn:test:layout"));
        Assert.AreEqual(string.Empty, EditingDeck.Violations(deck.Diagram));
        SmartArtDiagram reloaded = EditingDeck.Reload(deck.Diagram, out Presentation presentation);
        using (presentation)
        {
            Assert.AreEqual(Points(deck.Data), Points(reloaded.Data));
        }
    }

    [TestMethod]
    public void SecondRebuild_ChangesNothing()
    {
        using var deck = new Deck("A{B} D", List());
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
        long version = deck.Presentation.Version;
        string xml = EditingDeck.Xml(deck.Diagram);

        Assert.IsTrue(deck.Diagram.RebuildPresentation());

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(xml, EditingDeck.Xml(deck.Diagram));
    }

    [TestMethod]
    public void MatchedPoints_KeepTheirIdAndOverrides()
    {
        using var deck = new Deck("A D", List());
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
        SmartArtPoint moved = Find(deck.Data, "item", "D");
        moved.PropertySet!.CustomPlacement = new PointCustomPlacement { Angle = 900_000 };
        string id = moved.ModelId;
        string gone = Find(deck.Data, "gap", "As").ModelId;

        // D is the only node then: first of its label, and no gap.
        deck.Diagram.FindNodeByModelId("A")!.Remove();
        Assert.IsTrue(deck.Diagram.IsPresentationStale);
        Assert.IsTrue(deck.Diagram.RebuildPresentation());

        Assert.AreSame(moved, Find(deck.Data, "item", "D"));
        Assert.AreEqual((id, 900_000, 0, 1), (moved.ModelId, moved.PropertySet.CustomPlacement.Angle, moved.PropertySet.StyleIndex, moved.PropertySet.StyleCount));
        Assert.IsNull(deck.Data.FindPoint(gone));
        Assert.AreEqual("root@0 /0 in  shows 0:0:0; item@D node1 0/1 in root:0:0 shows D:0:0", Points(deck.Data));
        Assert.AreEqual(string.Empty, EditingDeck.Violations(deck.Diagram));
    }

    [TestMethod]
    public void AnotherLayout_DropsTheOldPoints()
    {
        using var deck = new Deck("A", List());
        Assert.IsTrue(deck.Diagram.RebuildPresentation());

        deck.Use(Node("other", Each(On("ch", "node"), Leaf("item"))));
        Assert.IsTrue(deck.Diagram.RebuildPresentation());

        Assert.AreEqual("other@0 /0 in  shows 0:0:0; item@A node1 0/1 in other:0:0 shows A:0:0", Points(deck.Data));
    }

    [TestMethod]
    public void ASourceOfSeveralPoints_IsNumberedForEach()
    {
        using var deck = new Deck("A", Node("root", Each(On("ch", "node"), Leaf("one"), Leaf("two"), Leaf("three"))));
        Assert.IsTrue(deck.Diagram.RebuildPresentation());

        Assert.AreEqual("A:0:0 A:1:0 A:2:0", string.Join(' ', deck.Data.Connections.Where(static connection => connection is { Type: ConnectionType.PresentationOf, SourceId: "A" })
            .Select(static connection => string.Create(CultureInfo.InvariantCulture, $"{connection.SourceId}:{connection.SourceOrder}:{connection.DestinationOrder}"))));
    }

    [TestMethod]
    public void DefaultLabels_FollowTheFirstPoint()
    {
        // The level of a node, its transitions and an assistant, each at most 4.
        using var deck = new Deck("A{B{C{E{F}}}} D");
        deck.Data.FindPoint("B")!.TypeToken = "asst";
        LayoutNode root = Node("root", new ShapeElement { Type = "rect" }, Each(On("des", "all"), Leaf("x")));

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root));

        Assert.AreEqual(
            "0=node1 Ap=parChTrans2D1 A=node1 Bp=parChTrans2D2 B=asst1 Cp=parChTrans2D3 C=node3 Ep=parChTrans2D4 E=node4 Fp=parChTrans2D4 F=node4 As=sibTrans2D1 Dp=parChTrans2D1 D=node1",
            string.Join(' ', build.Instances.Select(static instance => instance.Context.ModelId + "=" + instance.StyleLabel)));
    }

    [TestMethod]
    public void HiddenGeometry_TakesNoNumber()
    {
        LayoutNode seen = Node("seen", new ShapeElement { Type = "rect" });
        LayoutNode hidden = Node("hidden", new ShapeElement { Type = "rect", HideGeometry = true });
        LayoutNode bare = Node("bare", new ShapeElement());
        using var deck = new Deck("A B C");

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(Node("root", hidden, Each(On("ch", "node"), seen, hidden, bare))));

        Assert.AreEqual(
            "root:null hidden:node1 0/3 seen:node1 0/3 hidden:node1 0/3 bare:null seen:node1 1/3 hidden:node1 1/3 bare:null seen:node1 2/3 hidden:node1 2/3 bare:null",
            string.Join(' ', build.Instances.Select(static instance => instance.LayoutNode.Name + ":"
                + (instance.StyleLabel is null ? "null" : string.Create(CultureInfo.InvariantCulture, $"{instance.StyleLabel} {instance.StyleIndex}/{instance.StyleCount}")))));
    }

    [TestMethod]
    public void WithoutADefinition_ThePointsStay()
    {
        using var deck = new Deck("A", List());
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
        string xml = EditingDeck.Xml(deck.Diagram);
        deck.Diagram.Definitions = null;

        Assert.IsFalse(deck.Diagram.RebuildPresentation());

        Assert.AreEqual(xml, EditingDeck.Xml(deck.Diagram));
    }

    // Items with the text of their descendants, and a shape for each transition between two of them.
    private static LayoutNode List()
    {
        return Node("root", Of(), Each(On("ch", "node"), Shown("item", On("desOrSelf", "node")), Each(On("followSib", "sibTrans", count: "1"), Leaf("gap"))));
    }

    private static SmartArtPoint Find(SmartArtDataModel data, string name, string context)
    {
        return data.Points.Single(point => point.PropertySet?.PresentationName == name && point.PropertySet.PresentationAssociationId == context);
    }

    private static bool IsPresentation(SmartArtConnection connection)
    {
        return connection.Type is ConnectionType.PresentationOf or ConnectionType.PresentationParentOf;
    }

    // name@context label index/count in parent:srcOrd:destOrd shows source:srcOrd:destOrd, in the order of the list.
    private static string Points(SmartArtDataModel data)
    {
        return string.Join("; ", data.Points.Where(static point => point.Type == PointType.Presentation).Select(point =>
        {
            PointPropertySet set = point.PropertySet!;
            IReadOnlyList<SmartArtConnection> to = data.GetConnectionsTo(point.ModelId);
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{set.PresentationName}@{set.PresentationAssociationId} {(set.StyleLabel is null ? string.Empty : set.StyleLabel + " ")}{set.StyleIndex}/{set.StyleCount} in {Ends(ConnectionType.PresentationParentOf)} shows {Ends(ConnectionType.PresentationOf)}");

            string Ends(ConnectionType type)
            {
                return string.Join(' ', to.Where(connection => connection.Type == type).Select(connection => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{(type == ConnectionType.PresentationOf ? connection.SourceId : connection.Source!.PropertySet!.PresentationName)}:{connection.SourceOrder}:{connection.DestinationOrder}")));
            }
        }));
    }
}
