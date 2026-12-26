// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>A slide whose diagrams have fresh drawings is drawn without the layout engine (T18.29.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SMA-004")]
public sealed class FreshDrawingNoLayoutTests
{
    public static IEnumerable<SmartArtLayout> Layouts => SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).Select(static info => info.Layout);

    [TestMethod]
    [DynamicData(nameof(Layouts))]
    public void FreshDrawing_IsDrawnWithoutALayout(SmartArtLayout layout)
    {
        using var deck = new SmartArtTestDeck(layout);
        deck.Diagram.RefreshDrawing(deck.Service);
        int calls = deck.Service.Calls;

        int commands = deck.Build().DisplayList.CommandCount;
        _ = deck.Build(new RenderOptions { SmartArtTagging = SmartArtTagging.StructuredList });

        Assert.IsGreaterThan(0, commands);
        Assert.AreEqual(calls, deck.Service.Calls);
    }

    [TestMethod]
    [DynamicData(nameof(Layouts))]
    public void DrawingOfAFile_IsDrawnWithoutALayout(SmartArtLayout layout)
    {
        using var deck = new SmartArtTestDeck(layout);
        using Presentation loaded = deck.Save().Load();
        int calls = deck.Service.Calls;

        int commands = deck.Build(presentation: loaded).DisplayList.CommandCount;

        Assert.IsGreaterThan(0, commands);
        Assert.AreEqual(calls, deck.Service.Calls);
    }

    // The counter counts: an edit makes the drawing old.
    [TestMethod]
    public void StaleDrawing_AsksTheEngineOnce()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        deck.Diagram.Nodes[0].SetText("Changed");
        int calls = deck.Service.Calls;

        _ = deck.Build();

        Assert.AreEqual(calls + 1, deck.Service.Calls);
    }

    // What the diagram adds to the commands of its shapes, whose number does not depend on the machine: one group.
    [TestMethod]
    [DynamicData(nameof(Layouts))]
    public void Drawing_HasTheCommandsOfItsShapes(SmartArtLayout layout)
    {
        using var deck = new SmartArtTestDeck(layout);
        deck.Diagram.RefreshDrawing(deck.Service);
        int diagram = deck.Build().DisplayList.CommandCount;

        GroupShape group = deck.Frame.ConvertToShapes();
        int shapes = deck.Build().DisplayList.CommandCount;

        Assert.IsGreaterThan(0, group.Shapes.Count);
        Assert.IsLessThanOrEqualTo(shapes * 1.1, diagram);
    }
}
