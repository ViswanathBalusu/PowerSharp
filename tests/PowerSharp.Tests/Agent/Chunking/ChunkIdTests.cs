// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Chunking;

/// <summary>IDs that stay when something else changes (T38.09.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-080")]
public sealed class ChunkIdTests
{
    private const string Outline = """
        { "title": "Deck", "sections": [ { "name": "One", "slides": [ { "title": "a", "body": "x" }, { "title": "b", "body": "y" } ] }, { "name": "Two", "slides": [ { "title": "a", "body": "x" } ] } ] }
        """;

    [TestMethod]
    [DataRow(ChunkStrategy.Slide)]
    [DataRow(ChunkStrategy.Section)]
    [DataRow(ChunkStrategy.ShapeGroup)]
    public void Ids_AreDifferentAndSurviveSaving(ChunkStrategy strategy)
    {
        using Presentation deck = Build();
        string[] ids = Ids(deck, strategy);
        Assert.HasCount(ids.Length, ids.Distinct());
        Assert.IsTrue(ids.All(static id => id.Length == 32 && id.All(char.IsAsciiHexDigitLower)));

        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;
        using var again = Presentation.Load(stream);
        Assert.AreEqual(string.Join(' ', ids), string.Join(' ', Ids(again, strategy)));
    }

    [TestMethod]
    public void UnrelatedEdits_KeepTheId()
    {
        using Presentation deck = Build();
        string[] before = Ids(deck);
        deck.Properties.Core.Title = "Another title";
        deck.Sections[0].Name = "Renamed";
        ((AutoShape)deck.Slides[1].Shapes.Shapes[1]).TextBody!.SetText("changed");
        deck.Slides.Move(deck.Slides[2], 0);
        string[] after = Ids(deck);

        Assert.AreEqual(before[2], after[0]);
        Assert.AreEqual(before[0], after[1]);
        Assert.AreNotEqual(before[1], after[2]);
    }

    [TestMethod]
    public void TheIdentityOfTheDeck_IsPartOfTheId()
    {
        using Presentation deck = Build();
        var ids = new HashSet<string> { Ids(deck)[0] };
        deck.Properties.Core.Created = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.IsTrue(ids.Add(Ids(deck)[0]));
        deck.Properties.Core.Identifier = "doc-1";
        Assert.IsTrue(ids.Add(Ids(deck)[0]));
        string given = DeckChunker.Chunk(deck, new ChunkOptions { DeckId = "doc-1" })[0].Id;
        Assert.IsTrue(ids.Add(given));
        deck.Properties.Core.Identifier = "doc-2";
        Assert.AreEqual(given, DeckChunker.Chunk(deck, new ChunkOptions { DeckId = "doc-1" })[0].Id);
    }

    private static Presentation Build()
    {
        return DeckBuilder.Build(DeckOutline.FromJson(Outline)).Presentation!;
    }

    private static string[] Ids(Presentation deck, ChunkStrategy strategy = ChunkStrategy.Slide)
    {
        return [.. DeckChunker.Chunk(deck, new ChunkOptions { Strategy = strategy }).Select(static chunk => chunk.Id)];
    }
}
