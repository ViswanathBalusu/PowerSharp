// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary><see cref="SmartArtFrame.ConvertToShapes"/>: the group and its shapes (T18.22.05).</summary>
[TestClass]
[Requirement("FR-SMA-220")]
[Requirement("FR-SMA-221")]
[Requirement("FR-SMA-223")]
public sealed class ConvertToShapesTests
{
    [TestMethod]
    public void FreshDrawing_IsUsedWithoutAService()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        SmartArtDrawingShape[] drawn = [.. deck.Diagram.Drawing!.Shapes];
        int calls = deck.Service.Calls;

        GroupShape group = deck.Frame.ConvertToShapes(deck.Service);

        Assert.AreEqual(calls, deck.Service.Calls);
        AutoShape[] shapes = [.. group.Shapes.Cast<AutoShape>()];
        Assert.AreSequenceEqual(["Alpha", "", "Beta", "", "Gamma"], shapes.Select(static shape => shape.TextBody?.GetPlainText() ?? string.Empty).ToArray());
        for (int i = 0; i < drawn.Length; i++)
        {
            Assert.AreEqual(drawn[i].Transform, shapes[i].DeclaredTransform);
            Assert.AreEqual(drawn[i].Geometry, shapes[i].DeclaredGeometry);
            Assert.AreEqual((drawn[i].Properties.Fill, drawn[i].Properties.Line), (shapes[i].Format.Fill, shapes[i].Format.Line));
            Assert.AreEqual(drawn[i].Style!.Font, shapes[i].Style!.Font);
            Assert.IsTrue(drawn[i].Text is null || !ReferenceEquals(drawn[i].Text, shapes[i].TextBody));
        }
    }

    [TestMethod]
    public void Group_TakesThePlaceAndTheIdentityOfTheFrame()
    {
        using var deck = new SmartArtTestDeck();
        SmartArtFrame frame = deck.Frame;
        AutoShape front = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, FitTestDeckBounds());
        frame.Name = "Steps";
        frame.AltText = "Three steps";
        frame.AltTextTitle = "Title";
        frame.IsHidden = true;
        (uint id, Guid? creationId) = (frame.Id, frame.CreationId);
        ShapeFrame place = frame.GetEffectiveFrame().Value;

        GroupShape group = frame.ConvertToShapes(deck.Service);

        Assert.AreSequenceEqual([group, front], deck.Slide.Shapes.Shapes.ToArray());
        Assert.AreEqual((id, creationId, "Steps", "Three steps", "Title", true), (group.Id, group.CreationId, group.Name, group.AltText, group.AltTextTitle, group.IsHidden));
        Assert.AreEqual(place, group.GetEffectiveFrame().Value);
        Assert.AreEqual((default, new Size2D(place.Width, place.Height)), (group.Transform!.ChildOffset!.Value, group.Transform.ChildExtent!.Value));
        Assert.IsNull(frame.Parent);

        // Every shape has an ID and a name of its own.
        uint[] ids = [.. deck.Slide.Shapes.Descendants().Select(static shape => shape.Id)];
        Assert.HasCount(ids.Length, ids.Distinct());
        Assert.IsTrue(group.Shapes.All(static shape => shape.Name.Length > 0));
    }

    [TestMethod]
    public void DecorativeFrame_GivesADecorativeGroup()
    {
        using var deck = new SmartArtTestDeck();
        deck.Frame.DeclaredDecorative = true;

        Assert.IsTrue(deck.Frame.ConvertToShapes(deck.Service).DeclaredDecorative);
    }

    [TestMethod]
    public void StaleDrawing_NeedsTheService()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        _ = deck.Diagram.AddNode("Delta");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Frame.ConvertToShapes());
        Assert.AreSame(deck.Frame, deck.Slide.Shapes.Shapes.Single());

        Assert.HasCount(7, deck.Frame.ConvertToShapes(deck.Service).Shapes);
    }

    [TestMethod]
    public void DefinitionThatCannotBeEvaluated_IsRefused()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.Definitions = null;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Frame.ConvertToShapes(deck.Service));

        Assert.AreSame(deck.Frame, deck.Slide.Shapes.Shapes.Single());
    }

    [TestMethod]
    public void FrameOnNoPage_IsRefused()
    {
        using var deck = new SmartArtTestDeck();
        deck.Slide.Shapes.Shapes.Remove(deck.Frame);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Frame.ConvertToShapes(deck.Service));
    }

    [TestMethod]
    public void Undo_BringsTheFrameBack()
    {
        using var deck = new SmartArtTestDeck();
        uint id = deck.Frame.Id;
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            _ = deck.Frame.ConvertToShapes(deck.Service);
            transaction.Rollback();
        }

        Assert.AreSame(deck.Frame, deck.Slide.Shapes.Shapes.Single());
        Assert.AreEqual(id, deck.Frame.Id);
    }

    private static Rect2D FitTestDeckBounds()
    {
        return new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(10), Length.FromPoints(10));
    }
}
