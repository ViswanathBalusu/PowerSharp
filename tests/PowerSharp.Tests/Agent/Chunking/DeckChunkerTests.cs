// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Chunking;

/// <summary>What one chunk covers, and its metadata (T38.09.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-080")]
public sealed class DeckChunkerTests
{
    private const string Outline = """
        { "title": "Deck", "slides": [ { "title": "Deck" } ], "sections": [
          { "name": "One", "slides": [ { "title": "a", "body": "x" }, { "title": "b", "body": "y" } ] },
          { "name": "Two", "slides": [ { "title": "c", "body": "z" } ] } ] }
        """;

    [TestMethod]
    public void Slides_GiveAChunkEach()
    {
        using Presentation deck = Build();
        IReadOnlyList<DeckChunk> chunks = DeckChunker.Chunk(deck);
        Assert.AreEqual("Deck > Default Section|Deck > One > a\n\nx|Deck > One > b\n\ny|Deck > Two > c\n\nz", string.Join('|', chunks.Select(static chunk => chunk.Text)));

        ChunkMetadata metadata = chunks[2].Metadata;
        Assert.AreEqual(("Deck", "One", 2, deck.Slides[2].Id), (metadata.DeckTitle, metadata.Section, metadata.SlideIndex!.Value, metadata.SlideId!.Value));
        Assert.AreSame(deck.Slides[2].Shapes.Shapes[1], metadata.Refs.Single().Resolve(deck).Node);
        Assert.AreEqual(chunks[2].ToJson(), DeckChunk.FromJson(chunks[2].ToJson()).ToJson());
    }

    [TestMethod]
    public void Sections_GiveAChunkEach()
    {
        using Presentation deck = Build();
        string[] texts = [.. DeckChunker.Chunk(deck, new ChunkOptions { Strategy = ChunkStrategy.Section }).Select(static chunk => chunk.Text)];
        Assert.AreEqual("Deck > Default Section\n\nDeck|Deck > One\n\na\nx\n\nb\ny|Deck > Two\n\nc\nz", string.Join('|', texts));
    }

    [TestMethod]
    public void ADeckWithoutSections_IsOneChunk()
    {
        using Presentation deck = DeckBuilder.Build(DeckOutline.FromJson("""{ "slides": [ { "title": "a" }, { "title": "b" } ] }""")).Presentation!;
        Assert.AreEqual("a\n\nb", DeckChunker.Chunk(deck, new ChunkOptions { Strategy = ChunkStrategy.Section }).Single().Text);
    }

    [TestMethod]
    public void Groups_GiveAChunkEachAndTheRestOne()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts.Single(static layout => layout.Name == "Title Only"));
        ((AutoShape)slide.Shapes.Shapes[0]).EnsureTextBody().SetText("Title");
        ShapeCollection shapes = slide.Shapes.Shapes;
        GroupShape group = slide.Shapes.Group([Box(shapes, "in 1", 200), Box(shapes, "in 2", 280)]);
        group.AltText = "A pair";
        _ = Box(shapes, "outside", 400);

        IReadOnlyList<DeckChunk> chunks = DeckChunker.Chunk(deck, new ChunkOptions { Strategy = ChunkStrategy.ShapeGroup });
        Assert.AreEqual("Title\n\nDescription: A pair\nin 1\nin 2|Title\n\noutside", string.Join('|', chunks.Select(static chunk => chunk.Text)));
        Assert.HasCount(3, chunks[0].Metadata.Refs);
    }

    [TestMethod]
    public void HiddenAndEmptySlides_GiveNoChunk()
    {
        using Presentation deck = Build();
        deck.Slides[1].Hidden = true;
        _ = deck.Slides.Add(deck.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
        Assert.HasCount(3, DeckChunker.Chunk(deck));
        Assert.HasCount(4, DeckChunker.Chunk(deck, new ChunkOptions { IncludeHidden = true }));
    }

    [TestMethod]
    public void TheLanguage_IsThatOfMostOfTheText()
    {
        using Presentation deck = Build();
        TextRun(deck, 1).Properties.Language = "de-DE";
        IReadOnlyList<DeckChunk> chunks = DeckChunker.Chunk(deck);
        Assert.AreEqual("de-DE", chunks[1].Metadata.Language);
    }

    [TestMethod]
    public void AnUnknownStrategy_IsRefused()
    {
        using var deck = Presentation.Create();
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DeckChunker.Chunk(deck, new ChunkOptions { Strategy = (ChunkStrategy)9 }));
    }

    private static Presentation Build()
    {
        return DeckBuilder.Build(DeckOutline.FromJson(Outline)).Presentation!;
    }

    private static PowerSharp.RichText.Run TextRun(Presentation deck, int slide)
    {
        return ((AutoShape)deck.Slides[slide].Shapes.Shapes[1]).TextBody!.Paragraphs[0].Runs.First();
    }

    private static AutoShape Box(ShapeCollection shapes, string text, double top)
    {
        return shapes.AddTextBox(new Rect2D(Length.FromPoints(80), Length.FromPoints(top), Length.FromPoints(200), Length.FromPoints(50)), text);
    }
}
