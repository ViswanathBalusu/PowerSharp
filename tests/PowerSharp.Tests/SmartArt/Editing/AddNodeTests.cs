// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Editing;

/// <summary>Adding and inserting nodes (T18.09.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-040")]
[Requirement("FR-SMA-041")]
public sealed class AddNodeTests
{
    // Nodes A (with the child A1) and B with their transition points; the source orders of A and B have a gap.
    private const string Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"/><dgm:pt modelId=\"2\"/><dgm:pt modelId=\"3\"/>"
        + "<dgm:pt modelId=\"11\" type=\"parTrans\" cxnId=\"10\"/><dgm:pt modelId=\"12\" type=\"sibTrans\" cxnId=\"10\"/>"
        + "<dgm:pt modelId=\"21\" type=\"parTrans\" cxnId=\"20\"/><dgm:pt modelId=\"22\" type=\"sibTrans\" cxnId=\"20\"/>"
        + "<dgm:pt modelId=\"31\" type=\"parTrans\" cxnId=\"30\"/><dgm:pt modelId=\"32\" type=\"sibTrans\" cxnId=\"30\"/></dgm:ptLst><dgm:cxnLst>"
        + "<dgm:cxn modelId=\"10\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\" parTransId=\"11\" sibTransId=\"12\"/>"
        + "<dgm:cxn modelId=\"20\" srcId=\"0\" destId=\"2\" srcOrd=\"5\" destOrd=\"0\" parTransId=\"21\" sibTransId=\"22\"/>"
        + "<dgm:cxn modelId=\"30\" srcId=\"1\" destId=\"3\" srcOrd=\"0\" destOrd=\"0\" parTransId=\"31\" sibTransId=\"32\"/></dgm:cxnLst>";

    [TestMethod]
    [DataRow(0, "new 1 2")]
    [DataRow(1, "1 new 2")]
    [DataRow(2, "1 2 new")]
    public void InsertNode_PutsTheNodeAtThePosition_AndRenumbers(int position, string expected)
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            SmartArtNode created = diagram.InsertNode(position, "Text");

            Assert.AreEqual(expected, string.Join(' ', diagram.Nodes.Select(node => node == created ? "new" : node.ModelId)));
            Assert.AreEqual(position, created.Position);
            Assert.AreEqual("0 1 2", OrdersBelow(diagram, "0"));
            AssertComplete(diagram, created);
        }
    }

    [TestMethod]
    public void AddNode_AndAddChild_AppendTheNode()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            SmartArtNode top = diagram.AddNode("Top");
            SmartArtNode second = diagram.Nodes[0].AddChild("Second");
            SmartArtNode first = diagram.Nodes[0].InsertChild(0);
            SmartArtNode below = top.AddChild("Below");

            Assert.AreSame(top, diagram.Nodes[2]);
            CollectionAssert.AreEqual(new[] { first, diagram.FindNodeByModelId("3")!, second }, diagram.Nodes[0].Children.ToArray());
            Assert.AreSame(top, below.ParentNode);
            Assert.AreEqual(2, below.Level);
            Assert.AreEqual(string.Empty, first.Text.GetPlainText());
            Assert.AreEqual("0 1 2", OrdersBelow(diagram, "1"));
            foreach (SmartArtNode node in new[] { top, second, first, below })
            {
                AssertComplete(diagram, node);
            }
        }
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(3)]
    public void Position_OutsideTheRange_Throws_AndChangesNothing(int position)
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            string before = Xml(diagram);

            ArgumentOutOfRangeException top = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => diagram.InsertNode(position, "x"));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => diagram.Nodes[0].InsertChild(position, "x"));

            Assert.Contains("from 0 to 2", top.Message);
            Assert.AreEqual(before, Xml(diagram));
            Assert.AreEqual(SmartArtDrawingState.Absent, new SmartArtFrame().Diagram.DrawingState);
            Assert.AreNotEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
        }
    }

    [TestMethod]
    public void InvalidText_Throws_AndChangesNothing()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            string before = Xml(diagram);

            _ = Assert.ThrowsExactly<ArgumentException>(() => diagram.AddNode("\u0001"));

            Assert.AreEqual(before, Xml(diagram));
        }
    }

    [TestMethod]
    public void DiagramWithoutPresentation_Throws()
    {
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("0", PointType.Document));

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => diagram.AddNode("x"));
    }

    [TestMethod]
    [Requirement("FR-SMA-053")]
    public void AddNode_IsOneChange_ThatARollbackTakesBack()
    {
        SmartArtDiagram diagram = Load(out Presentation presentation);
        using (presentation)
        {
            string before = Xml(diagram);
            using (var transaction = PowerSharp.AgentInterface.DeckTransaction.Begin(presentation))
            {
                _ = diagram.InsertNode(0, "x");
                Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
                transaction.Rollback();
            }

            Assert.AreEqual(before, Xml(diagram));
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
            Assert.HasCount(2, diagram.Nodes);

            long version = presentation.Version;
            _ = diagram.InsertNode(0, "x");
            Assert.AreEqual(version + 1, presentation.Version);
        }
    }

    [TestMethod]
    public void NewItems_AreWrittenAsSpecified()
    {
        SmartArtDiagram diagram = new SmartArtDeck { Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/></dgm:ptLst><dgm:cxnLst/>" }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            SmartArtNode node = diagram.AddNode("One\nTwo");
            SmartArtConnection connection = diagram.Data.Connections[0];
            const string Transition = "<dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></dgm:t></dgm:pt>";

            // The names stand for the IDs, which the presentation makes.
            string xml = Xml(diagram).Replace(node.ModelId, "node", StringComparison.Ordinal).Replace(connection.ModelId, "connection", StringComparison.Ordinal)
                .Replace(connection.ParentTransitionId!, "parent", StringComparison.Ordinal).Replace(connection.SiblingTransitionId!, "sibling", StringComparison.Ordinal);
            string expected = DataModelWriterTests.Normalize(DataModelWriterTests.Parse("<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"node\"><dgm:prSet/><dgm:spPr/>"
                + "<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>One</a:t></a:r></a:p><a:p><a:r><a:t>Two</a:t></a:r></a:p></dgm:t></dgm:pt>"
                + "<dgm:pt modelId=\"parent\" type=\"parTrans\" cxnId=\"connection\">" + Transition + "<dgm:pt modelId=\"sibling\" type=\"sibTrans\" cxnId=\"connection\">" + Transition
                + "</dgm:ptLst><dgm:cxnLst><dgm:cxn modelId=\"connection\" srcId=\"0\" destId=\"node\" srcOrd=\"0\" destOrd=\"0\" parTransId=\"parent\" sibTransId=\"sibling\"/></dgm:cxnLst>"));
            Assert.AreEqual(expected, xml);
        }
    }

    private static void AssertComplete(SmartArtDiagram diagram, SmartArtNode node)
    {
        Assert.AreEqual(SmartArtNodeKind.Node, node.Kind);
        Assert.IsNotNull(node.ParentTransition);
        Assert.IsNotNull(node.SiblingTransition);
        Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
        Assert.IsEmpty(SmartArtInvariants.Check(diagram).Where(static violation => violation.Invariant != SmartArtInvariant.PresentationTree));
    }

    private static string OrdersBelow(SmartArtDiagram diagram, string id)
    {
        return string.Join(' ', diagram.Data.GetConnectionsFrom(id).Select(static connection => connection.SourceOrder).Order());
    }

    private static string Xml(SmartArtDiagram diagram)
    {
        return DataModelWriterTests.Normalize(DataModelWriterTests.Write(diagram.Data));
    }

    private static SmartArtDiagram Load(out Presentation presentation)
    {
        return new SmartArtDeck { Data = Data }.LoadDiagram(out presentation);
    }
}
