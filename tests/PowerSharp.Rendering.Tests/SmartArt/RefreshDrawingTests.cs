// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary><see cref="SmartArtDiagram.RefreshDrawing"/> (T18.22.04).</summary>
[TestClass]
[Requirement("FR-SMA-209")]
public sealed class RefreshDrawingTests
{
    [TestMethod]
    public void NewDiagram_GetsADrawing()
    {
        using var deck = new SmartArtTestDeck();
        Assert.AreEqual((SmartArtDrawingState.Absent, null), (deck.Diagram.DrawingState, deck.Diagram.Drawing));

        deck.Diagram.RefreshDrawing(deck.Service);

        Assert.AreEqual(SmartArtDrawingState.Fresh, deck.Diagram.DrawingState);
        Assert.HasCount(5, deck.Diagram.Drawing!.Shapes);
        Assert.AreEqual("Alpha", deck.Diagram.Drawing.Shapes[0].Node!.Text.GetPlainText());
    }

    [TestMethod]
    public void EditedDiagram_GetsTheDrawingOfTheEdit()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        _ = deck.Diagram.AddNode("Delta");
        Assert.AreEqual(SmartArtDrawingState.Stale, deck.Diagram.DrawingState);

        deck.Diagram.RefreshDrawing(deck.Service);

        Assert.AreEqual(SmartArtDrawingState.Fresh, deck.Diagram.DrawingState);
        Assert.HasCount(7, deck.Diagram.Drawing!.Shapes);
        Assert.IsTrue(deck.Diagram.Drawing.Shapes.All(shape => deck.Diagram.Data.FindPoint(shape.ModelId) is not null));
    }

    [TestMethod]
    public void Undo_BringsTheOldDrawingBack()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        SmartArtDrawing before = deck.Diagram.Drawing!;
        deck.Frame.Transform = new DeclaredTransform(default(Point2D), new Size2D(Length.FromPoints(200), Length.FromPoints(100)), null, null, null);
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            deck.Diagram.RefreshDrawing(deck.Service);
            Assert.AreNotSame(before, deck.Diagram.Drawing);
            transaction.Rollback();
        }

        Assert.AreEqual(SmartArtDrawingState.Stale, deck.Diagram.DrawingState);
        Assert.AreSame(before, deck.Diagram.Drawing);
    }

    [TestMethod]
    public void DefinitionThatCannotBeEvaluated_KeepsTheDrawing()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        SmartArtDrawing before = deck.Diagram.Drawing!;
        deck.Diagram.Definitions = null;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Diagram.RefreshDrawing(deck.Service));

        Assert.AreSame(before, deck.Diagram.Drawing);
    }

    [TestMethod]
    public void FrameOutsideAPresentation_IsRefused()
    {
        using var deck = new SmartArtTestDeck();
        deck.Slide.Shapes.Shapes.Remove(deck.Frame);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Diagram.RefreshDrawing(deck.Service));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => deck.Diagram.RefreshDrawing(null!));
    }
}
