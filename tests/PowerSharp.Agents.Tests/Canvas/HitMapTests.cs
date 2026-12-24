// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Canvas;

/// <summary>What is where on the image of a slide.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-161")]
[Requirement("RR-AGT-004")]
public sealed class HitMapTests
{
    private static readonly SlideImageOptions s_box = new(960, 540);

    [TestMethod]
    [DataRow(MarkScope.TopLevelShapes, "AutoShape,Group,AutoShape")]
    [DataRow(MarkScope.AllShapes, "AutoShape,Group,AutoShape,AutoShape,AutoShape")]
    public async Task Map_IsTheMarkMapOfTheImage(MarkScope scope, string kinds)
    {
        byte[] deck = CanvasDeck.Create();
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(deck);
        HitMap map = await host.Canvas.GetHitMapAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box, scope);
        SlideImage image = await host.Canvas.GetSlideImageAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        Assert.AreEqual((image.Width, image.Height, image.Scale, image.Rev, image.DeckVersion), (map.Width, map.Height, map.Scale, map.Rev, map.DeckVersion));
        Assert.AreEqual(kinds, string.Join(',', map.Entries.Select(entry => entry.Kind)));

        using var presentation = Presentation.Load(deck);
        MarkMap marks = presentation.Slides[0].RenderForVision(new VisionRenderOptions { MaxLongEdge = 960, MarkScope = scope, Marks = false }).Marks;
        CollectionAssert.AreEqual(marks.Entries.Select(entry => entry.Ref).ToArray(), map.Entries.Select(entry => entry.Ref).ToArray(), "Back to front.");
        CollectionAssert.AreEqual(marks.Entries.Select(entry => entry.Bounds).ToArray(), map.Entries.Select(entry => entry.Bounds).ToArray());

        // The box of 200 by 80 points is turned by 30 degrees around its middle: the rectangle around it is larger.
        PixelBounds turned = map.Entries[0].Bounds;
        Assert.IsTrue(turned is { Width: >= 213 and <= 217, Height: >= 169 and <= 173 }, turned.ToString());
    }

    [TestMethod]
    public async Task OverlappingShapes_TheTopmostIsTheLastThatContainsThePoint()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        HitMap map = await host.Canvas.GetHitMapAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box);
        HitMapEntry[] hits = [.. map.Entries.Where(entry => entry.Bounds is var box && box.X <= 480 && 480 < box.X + box.Width && box.Y <= 180 && 180 < box.Y + box.Height)];
        Assert.AreEqual("Group,AutoShape", string.Join(',', hits.Select(hit => hit.Kind)));
    }

    [TestMethod]
    public async Task Json_HasNoTextOfTheDeck()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        HitMap map = await host.Canvas.GetHitMapAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box, MarkScope.AllShapes);
        string json = map.ToJson();
        Assert.DoesNotContain(CanvasDeck.Canary, json);
        Assert.StartsWith(
            $$"""{"slide":"slide:256","rev":{{map.Rev}},"deckVersion":{{map.DeckVersion}},"width":960,"height":540,"scale":1,"scope":"allShapes","entries":[{"ref":"{{map.Entries[0].Ref}}","kind":"autoShape","bounds":{"x":""", json);
        Assert.AreEqual(json, (await host.Canvas.GetHitMapAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box, MarkScope.AllShapes)).ToJson());
    }

    [TestMethod]
    public async Task OtherScopes_AreRefused()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateWorkspaceAsync(CanvasDeck.Create());
        AgentHostException exception = await TestHost.FailsAsync(
            "PSA4110", async () => await host.Canvas.GetHitMapAsync(TestHost.Ann, id, CanvasDeck.Slide(), s_box, MarkScope.ChartElements));
        Assert.AreEqual("/scope", exception.RequestPointer);
    }
}
