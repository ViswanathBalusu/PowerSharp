// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt.Editing;

/// <summary>Removing nodes (T18.09.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-042")]
[Requirement("FR-SMA-043")]
[Requirement("FR-SMA-051")]
[Requirement("FR-SMA-053")]
public sealed class RemoveNodeTests
{
    // Presentation points: dd for the document, da for A with db (B, below da) and dx for no node below it, dc for C, ds for the sibling transition of A.
    private const string Pres = "<dgm:pt modelId=\"dd\" type=\"pres\"><dgm:prSet presAssocID=\"0\"/></dgm:pt><dgm:pt modelId=\"da\" type=\"pres\"><dgm:prSet presAssocID=\"A\"/></dgm:pt>"
        + "<dgm:pt modelId=\"db\" type=\"pres\"><dgm:prSet presAssocID=\"B\"/></dgm:pt><dgm:pt modelId=\"dx\" type=\"pres\"/><dgm:pt modelId=\"dc\" type=\"pres\"><dgm:prSet presAssocID=\"C\"/></dgm:pt>"
        + "<dgm:pt modelId=\"ds\" type=\"pres\"><dgm:prSet presAssocID=\"As\"/></dgm:pt>";

    private const string PresCxn = "<dgm:cxn modelId=\"q1\" type=\"presOf\" srcId=\"0\" destId=\"dd\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"q2\" type=\"presParOf\" srcId=\"dd\" destId=\"da\" srcOrd=\"0\" destOrd=\"0\"/>"
        + "<dgm:cxn modelId=\"q3\" type=\"presParOf\" srcId=\"da\" destId=\"db\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"q4\" type=\"presParOf\" srcId=\"da\" destId=\"dx\" srcOrd=\"1\" destOrd=\"0\"/>"
        + "<dgm:cxn modelId=\"q5\" type=\"presParOf\" srcId=\"dd\" destId=\"dc\" srcOrd=\"1\" destOrd=\"0\"/><dgm:cxn modelId=\"q6\" type=\"presParOf\" srcId=\"dd\" destId=\"ds\" srcOrd=\"2\" destOrd=\"0\"/>"
        + "<dgm:cxn modelId=\"q7\" type=\"presOf\" srcId=\"A\" destId=\"da\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"q8\" type=\"presOf\" srcId=\"B\" destId=\"db\" srcOrd=\"0\" destOrd=\"0\"/>";

    [TestMethod]
    public void DeleteSubtree_RemovesExactlyTheItemsOfTheSubtree()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A{B} C", out Presentation presentation, Pres, PresCxn);
        using (presentation)
        {
            SmartArtNode a = diagram.Nodes[0];
            SmartArtNode b = a.Children[0];
            SmartArtNodeKey c = diagram.Nodes[1].Key;

            a.Remove();

            Assert.AreEqual("0 C Cp Cs dd dc", string.Join(' ', diagram.Data.Points.Select(static point => point.ModelId)));
            Assert.AreEqual("Cc q1 q5", string.Join(' ', diagram.Data.Connections.Select(static connection => connection.ModelId)));
            Assert.AreEqual("C", EditingDeck.Outline(diagram));
            Assert.AreEqual(0u, diagram.Data.Connections[0].SourceOrder);
            Assert.AreEqual(c, diagram.Nodes[0].Key);
            Assert.IsNull(a.ParentNode);
            Assert.IsNull(b.ParentNode);
            Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
            Assert.ThrowsExactly<InvalidOperationException>(() => b.Remove());
            Assert.ThrowsExactly<InvalidOperationException>(() => diagram.RemoveNode(a));
        }
    }

    [TestMethod]
    public void PromoteChildren_PutsTheChildrenInTheSlot_AndKeepsTheirPresentationPoints()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A{B E} C", out Presentation presentation, Pres, PresCxn);
        using (presentation)
        {
            diagram.RemoveNode(diagram.Nodes[0], NodeRemoval.PromoteChildren);

            Assert.AreEqual("B E C", EditingDeck.Outline(diagram));
            Assert.AreEqual("0 B Bp Bs E Ep Es C Cp Cs dd db dc", string.Join(' ', diagram.Data.Points.Select(static point => point.ModelId)));
            Assert.AreEqual("dd", diagram.Data.FindConnection("q3")!.SourceId);
            Assert.AreEqual("0 0 0", string.Join(' ', ((string[])["Bc", "q1", "q8"]).Select(id => diagram.Data.FindConnection(id)!.DestinationOrder)));
            Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
        }
    }

    [TestMethod]
    public void RemovingEveryNode_LeavesTheDocument_ThatReloads()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A{B} C", out Presentation presentation, Pres, PresCxn);
        using (presentation)
        {
            while (diagram.Nodes.Count > 0)
            {
                diagram.Nodes[0].Remove();
            }

            Assert.AreEqual("0 dd", string.Join(' ', diagram.Data.Points.Select(static point => point.ModelId)));
            Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
            SmartArtDiagram reloaded = EditingDeck.Reload(diagram, out Presentation other);
            using (other)
            {
                Assert.IsEmpty(reloaded.GetAllNodes());
                Assert.AreEqual(EditingDeck.Xml(diagram), EditingDeck.Xml(reloaded));
            }
        }
    }

    [TestMethod]
    public void Remove_IsOneChange_ThatARollbackTakesBack()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A{B} C", out Presentation presentation, Pres, PresCxn);
        using (presentation)
        {
            string before = EditingDeck.Xml(diagram);
            using (var transaction = PowerSharp.AgentInterface.DeckTransaction.Begin(presentation))
            {
                diagram.Nodes[0].Remove();
                Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
                transaction.Rollback();
            }

            Assert.AreEqual(before, EditingDeck.Xml(diagram));
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
            long version = presentation.Version;
            diagram.Nodes[0].Remove(NodeRemoval.PromoteChildren);
            Assert.AreEqual(version + 1, presentation.Version);
        }
    }

    [TestMethod]
    public void DocumentNode_AndUnknownRemoval_Throw()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A", out Presentation presentation);
        using (presentation)
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Document.Remove());
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => diagram.Nodes[0].Remove((NodeRemoval)7));
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
        }
    }
}
