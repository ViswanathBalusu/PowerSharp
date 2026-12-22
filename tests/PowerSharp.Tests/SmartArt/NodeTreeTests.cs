// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-021")]
[Requirement("FR-SMA-022")]
[Requirement("FR-SMA-023")]
[Requirement("FR-SMA-029")]
public sealed class NodeTreeTests
{
    [TestMethod]
    public void Nodes_FollowSrcOrd_ThenTheOrderOfCxnLst()
    {
        SmartArtDiagram diagram = Create("A B C x D", ("doc", "C", 1), ("doc", "B", 0), ("doc", "A", 1), ("A", "x", 0), ("x", "D", 7));

        Assert.AreEqual("B C A", Ids(diagram.Nodes));
        Assert.AreEqual("B C A x D", Ids(diagram.GetAllNodes()));
        SmartArtNode assistant = diagram.GetAllNodes()[3];
        Assert.AreEqual((SmartArtNodeKind.Assistant, true, 2, 0), (assistant.Kind, assistant.IsAssistant, assistant.Level, assistant.Position));
        Assert.AreSame(diagram.Nodes[2], assistant.ParentNode);
        Assert.AreEqual(2, diagram.Nodes[2].Position);
        Assert.AreEqual(3, assistant.Children[0].Level);
        Assert.AreSame(diagram, assistant.Diagram);
        SmartArtNode document = diagram.Document;
        Assert.AreEqual((SmartArtNodeKind.Document, 0, "doc"), (document.Kind, document.Level, document.ModelId));
        Assert.IsNull(document.ParentNode);
        Assert.DoesNotContain(document, diagram.GetAllNodes());
        Assert.AreSame(document, diagram.Nodes[0].ParentNode);
    }

    [TestMethod]
    public void Tree_FollowsChanges_AndKeepsTheNodeObjects()
    {
        SmartArtDiagram diagram = Create("A B", ("doc", "A", 0), ("doc", "B", 1));
        SmartArtNode b = diagram.Nodes[1];

        diagram.Data.Connections[1].SourceId = "A";
        Assert.AreEqual("A", Ids(diagram.Nodes));
        Assert.AreSame(b, diagram.Nodes[0].Children[0]);
        b.Point.TypeToken = "asst";
        Assert.IsTrue(b.IsAssistant);
        diagram.Data.Connections[1].SourceId = "doc";
        diagram.Data.Connections[0].SourceOrder = 5;
        Assert.AreEqual("B A", Ids(diagram.Nodes));

        Assert.IsTrue(diagram.Data.PointList.Items.DetachItem(b.Point));
        Assert.AreEqual("A", Ids(diagram.GetAllNodes()));
        Assert.IsNull(b.ParentNode);
        Assert.IsEmpty(b.Children);
        Assert.IsEmpty(b.GetDrawingShapes());
        Assert.ThrowsExactly<InvalidOperationException>(() => b.Diagram);
    }

    [TestMethod]
    public void Tree_IsRight_AfterARollback()
    {
        using var presentation = Presentation.Create();
        var frame = new SmartArtFrame { Name = "Diagram" };
        Fill(frame.Diagram, "A B", ("doc", "A", 0), ("doc", "B", 1));
        presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.Add(frame);
        SmartArtDiagram diagram = frame.Diagram;

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            diagram.Data.Connections[0].SourceOrder = 9;
            Assert.AreEqual("B A", Ids(diagram.Nodes));
            diagram.Data.Connections[1].TypeToken = "presOf";
            Assert.AreEqual("A", Ids(diagram.Nodes));
            transaction.Rollback();
        }

        Assert.AreEqual("A B", Ids(diagram.Nodes));
    }

    [TestMethod]
    public void DamagedModels_GiveATree()
    {
        // A has two parents, and C and D form a cycle that the document point does not reach.
        SmartArtDiagram diagram = Create("A B C D", ("doc", "B", 0), ("B", "A", 0), ("doc", "A", 1), ("C", "D", 0), ("D", "C", 0), ("B", "doc", 0), ("doc", "missing", 2));
        Assert.AreEqual("B A", Ids(diagram.GetAllNodes()));
        Assert.AreEqual(2, diagram.GetAllNodes()[1].Level);

        SmartArtDiagram empty = new SmartArtFrame().Diagram;
        Assert.IsEmpty(empty.Nodes);
        Assert.IsEmpty(empty.GetAllNodes());
        Assert.ThrowsExactly<InvalidOperationException>(() => empty.Document);
    }

    [TestMethod]
    public void DeepTrees_DoNotOverflowTheStack()
    {
        const int Depth = 20_000;
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("n0", "doc"));
        for (int i = 1; i <= Depth; i++)
        {
            diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("n" + i));
            diagram.Data.ConnectionList.Items.AttachLast(new SmartArtConnection("c" + i, ConnectionType.ParentOf, "n" + (i - 1), "n" + i));
        }

        Assert.AreEqual(Depth, diagram.GetAllNodes()[^1].Level);
    }

    [TestMethod]
    public void DrawingShapes_AndNodes_FindEachOther()
    {
        SmartArtDiagram diagram = Create("A B", ("doc", "A", 0), ("A", "B", 0));
        SmartArtDataModel data = diagram.Data;
        foreach (string id in (string[])["p1", "p2", "p3"])
        {
            data.PointList.Items.AttachLast(new SmartArtPoint(id, PointType.Presentation));
        }

        data.PointList.Items.AttachLast(new SmartArtPoint("t", PointType.SiblingTransition));

        // One shape shows A and, as its second paragraph, B.
        data.ConnectionList.Items.AttachLast(new SmartArtConnection("x1", ConnectionType.PresentationOf, "B", "p1", 0, 1));
        data.ConnectionList.Items.AttachLast(new SmartArtConnection("x2", ConnectionType.PresentationOf, "A", "p1", 0, 0));
        data.ConnectionList.Items.AttachLast(new SmartArtConnection("x3", ConnectionType.PresentationOf, "t", "p2"));
        diagram.LoadDrawing(new SmartArtDrawing([new SmartArtDrawingShape("p1", "text"), new SmartArtDrawingShape("p2", "arrow"), new SmartArtDrawingShape("p3", "line")]));

        SmartArtDrawingShape text = diagram.Drawing!.Shapes[0];
        SmartArtNode a = diagram.Nodes[0];
        Assert.AreSame(a, text.Node);
        Assert.AreSame(text, a.GetDrawingShapes().Single());
        Assert.AreSame(text, a.Children[0].GetDrawingShapes().Single());
        Assert.IsNull(diagram.Drawing.Shapes[1].Node, "The shape of a transition belongs to no node.");
        Assert.IsNull(diagram.Drawing.Shapes[2].Node);
        Assert.IsEmpty(diagram.Document.GetDrawingShapes());
    }

    private static string Ids(IEnumerable<SmartArtNode> nodes)
    {
        return string.Join(' ', nodes.Select(static node => node.ModelId));
    }

    private static SmartArtDiagram Create(string nodes, params (string Source, string Destination, uint Order)[] connections)
    {
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;
        Fill(diagram, nodes, connections);
        return diagram;
    }

    // A lower-case ID is an assistant.
    private static void Fill(SmartArtDiagram diagram, string nodes, params (string Source, string Destination, uint Order)[] connections)
    {
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("doc", PointType.Document));
        foreach (string id in nodes.Split(' '))
        {
            diagram.Data.PointList.Items.AttachLast(new SmartArtPoint(id, char.IsLower(id[0]) ? PointType.Assistant : PointType.Node));
        }

        int next = 0;
        foreach ((string source, string destination, uint order) in connections)
        {
            diagram.Data.ConnectionList.Items.AttachLast(new SmartArtConnection("c" + next++, ConnectionType.ParentOf, source, destination, order));
        }
    }
}
