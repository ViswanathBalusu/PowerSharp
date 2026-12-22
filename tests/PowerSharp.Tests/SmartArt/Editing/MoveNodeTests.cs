// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt.Editing;

/// <summary>Moving nodes (T18.09.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-044")]
[Requirement("FR-SMA-045")]
public sealed class MoveNodeTests
{
    [TestMethod]
    [DataRow("D", "B", 0, "A{B{D} C}")]
    [DataRow("B", null, 0, "B A{C} D")]
    [DataRow("B", null, 2, "A{C} D B")]
    [DataRow("A", "D", 0, "D{A{B C}}")]
    [DataRow("C", "A", 0, "A{C B} D")]
    public void MoveTo_MovesTheSubtree(string node, string? parent, int position, string expected)
    {
        SmartArtDiagram diagram = EditingDeck.Load("A{B C} D", out Presentation presentation);
        using (presentation)
        {
            SmartArtNode moved = diagram.FindNodeByModelId(node)!;
            SmartArtNodeKey[] keys = [.. diagram.GetAllNodes().Select(static each => each.Key).OrderBy(static key => key.Value)];

            moved.MoveTo(parent is null ? null : diagram.FindNodeByModelId(parent), position);

            Assert.AreEqual(expected, EditingDeck.Outline(diagram));
            Assert.AreEqual(position, moved.Position);
            CollectionAssert.AreEqual(keys, diagram.GetAllNodes().Select(static each => each.Key).OrderBy(static key => key.Value).ToArray());
            Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
            Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
        }
    }

    [TestMethod]
    public void MoveTo_UnderItself_OutOfRange_OrToAnotherDiagram_Throws_AndChangesNothing()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A{B{C}} D", out Presentation presentation);
        SmartArtDiagram other = EditingDeck.Load("X", out Presentation second);
        using (presentation)
        using (second)
        {
            SmartArtNode a = diagram.Nodes[0];
            string before = EditingDeck.Xml(diagram);

            Assert.ThrowsExactly<InvalidOperationException>(() => a.MoveTo(a, 0));
            Assert.ThrowsExactly<InvalidOperationException>(() => a.MoveTo(diagram.FindNodeByModelId("C"), 0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => a.MoveTo(null, 2));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => a.MoveTo(diagram.Nodes[1], -1));
            Assert.ThrowsExactly<ArgumentException>(() => a.MoveTo(other.Nodes[0], 0));
            Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Document.MoveTo(null, 0));
            Assert.AreEqual(before, EditingDeck.Xml(diagram));
        }
    }

    [TestMethod]
    public void MoveUpAndDown_SwapSiblings_AndReturnFalseAtTheEnds()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A B{C} D", out Presentation presentation);
        using (presentation)
        {
            SmartArtNode b = diagram.Nodes[1];
            long version = presentation.Version;

            Assert.IsFalse(diagram.Nodes[0].MoveUp());
            Assert.IsFalse(diagram.Nodes[2].MoveDown());
            Assert.IsFalse(b.Children[0].MoveUp());
            b.MoveTo(null, 1);
            Assert.AreEqual(version, presentation.Version);
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);

            Assert.IsTrue(b.MoveUp());
            Assert.AreEqual("B{C} A D", EditingDeck.Outline(diagram));
            Assert.AreEqual(version + 1, presentation.Version);
            Assert.IsTrue(b.MoveDown());
            Assert.IsTrue(b.MoveDown());
            Assert.AreEqual("A D B{C}", EditingDeck.Outline(diagram));
            Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram));
        }
    }

    [TestMethod]
    public void MoveTo_IsOneChange_ThatARollbackTakesBack()
    {
        SmartArtDiagram diagram = EditingDeck.Load("A{B C} D", out Presentation presentation);
        using (presentation)
        {
            string before = EditingDeck.Xml(diagram);
            using (var transaction = PowerSharp.AgentInterface.DeckTransaction.Begin(presentation))
            {
                diagram.Nodes[0].Children[0].MoveTo(diagram.Nodes[1], 0);
                transaction.Rollback();
            }

            Assert.AreEqual(before, EditingDeck.Xml(diagram));
            Assert.AreEqual("A{B C} D", EditingDeck.Outline(diagram));
        }
    }
}
