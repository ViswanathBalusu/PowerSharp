// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>Marks on the nodes of a diagram (T18.23.04).</summary>
[TestClass]
[Requirement("RR-SMA-015")]
public sealed class SmartArtMarkTests
{
    [TestMethod]
    [Timeout(60_000)]
    public void NodeScope_ListsTheNodesWithTheirRefs()
    {
        using var deck = new SmartArtTestDeck();

        MarkMap map = deck.Render(new VisionRenderOptions { MarkScope = MarkScope.SmartArtNodes }).Marks;

        Assert.AreSequenceEqual(deck.Diagram.Nodes.Select(static node => ElementRef.Of(node.Point)).ToArray(), map.Entries.Select(static entry => entry.Ref).ToArray());
        Assert.IsTrue(map.Entries.All(static entry => entry.Kind == ShapeKind.SmartArt && entry.Ref.ToString().Contains("/node:", StringComparison.Ordinal)));
        Assert.IsLessThan(map.Entries[1].Bounds.X, map.Entries[0].Bounds.X);
        Assert.Contains("\"scope\":\"smartArtNodes\"", map.ToJson());
    }

    [TestMethod]
    public void OtherScopes_ListTheFrame()
    {
        using var deck = new SmartArtTestDeck();

        Assert.AreEqual(ElementRef.Of(deck.Frame), deck.Render(new VisionRenderOptions { MarkScope = MarkScope.PicturesAndFrames }).Marks.Entries.Single().Ref);
    }

    [TestMethod]
    public void NodeWithSeveralShapes_HasTheBoundsAroundThem()
    {
        using var deck = new SmartArtTestDeck();
        SmartArtDrawing drawing = deck.Draw();

        // The first and the third box show one node now.
        SmartArtDrawingShape first = drawing.Shapes[0];
        SmartArtDrawingShape last = drawing.Shapes[4];
        deck.Diagram.LoadLater(() => new SmartArtDrawing([
            new SmartArtDrawingShape(first.ModelId, string.Empty, first.Properties.Copy()),
            new SmartArtDrawingShape(first.ModelId, string.Empty, last.Properties.Copy()),
        ]));

        RectangleF bounds = deck.Build().Metrics.Find(ElementRef.Of(deck.Diagram.Nodes[0].Point))!.GeometryBounds;

        Assert.AreEqual(100 + (first.Transform!.Offset!.Value.X.Emu / 12700f), bounds.X, 0.01);
        Assert.AreEqual(100 + ((last.Transform!.Offset!.Value.X.Emu + last.Transform.Extent!.Value.Width.Emu) / 12700f), bounds.Right, 0.01);
    }
}
