// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Chunking;

/// <summary>Chunks that are longer than the limit (T38.09.04). A token is a word here, so that the expected parts can be counted by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-191")]
public sealed class ChunkSplitterTests
{
    [TestMethod]
    public void Paragraphs_StayWhole_AndEveryPartRepeatsTheTitles()
    {
        // The heading "Deck > Plan" has 3 words, so 7 are left for the text.
        string[] texts = Texts(["a1 a2 a3", "b1 b2 b3", "c1 c2", "d1 d2 d3 d4 d5"], max: 10, overlap: 0);
        AssertTexts(texts, "Deck > Plan\n\na1 a2 a3\nb1 b2 b3", "Deck > Plan\n\nc1 c2\nd1 d2 d3 d4 d5");
    }

    [TestMethod]
    public void Overlap_RepeatsTheLastParagraphsThatFit()
    {
        AssertTexts(
            Texts(["a1 a2", "b1 b2", "c1 c2", "d1 d2", "e1 e2"], max: 9, overlap: 4),
            "Deck > Plan\n\na1 a2\nb1 b2\nc1 c2", "Deck > Plan\n\nb1 b2\nc1 c2\nd1 d2", "Deck > Plan\n\nc1 c2\nd1 d2\ne1 e2");
    }

    [TestMethod]
    public void Overlap_IsTheLastWords_WhenNoParagraphFits_AndGivesWayToTheNextParagraph()
    {
        AssertTexts(Texts(["a1 a2 a3 a4", "b1 b2 b3 b4"], max: 9, overlap: 2), "Deck > Plan\n\na1 a2 a3 a4", "Deck > Plan\n\na3 a4\nb1 b2 b3 b4");
        AssertTexts(Texts(["a1 a2 a3 a4", "b1 b2 b3 b4"], max: 8, overlap: 2), "Deck > Plan\n\na1 a2 a3 a4", "Deck > Plan\n\nb1 b2 b3 b4");
    }

    [TestMethod]
    public void AParagraphThatIsTooLongAlone_IsCutBetweenWords_AndLosesNone()
    {
        string paragraph = string.Join(' ', Enumerable.Range(1, 40).Select(static i => "w" + i.ToString(CultureInfo.InvariantCulture)));
        using Presentation deck = Build(["short", paragraph, "end"]);
        IReadOnlyList<DeckChunk> chunks = DeckChunker.Chunk(deck, Options(12, 0));
        Assert.IsGreaterThan(4, chunks.Count);
        Assert.AreEqual("short " + paragraph + " end", string.Join(' ', chunks.Select(static chunk => BodyOf(chunk).Replace('\n', ' '))));
        Assert.IsTrue(chunks.All(static chunk => Words.Instance.Count(chunk.Text) <= 12));
    }

    [TestMethod]
    [DataRow("en", 40, 0)]
    [DataRow("en", 40, 12)]
    [DataRow("ja", 40, 12)]
    [DataRow("emoji", 40, 12)]
    [DataRow("en", 200, 60)]
    public void WithTheUsualEstimator_NoPartIsLongerThanTheLimit(string script, int max, int overlap)
    {
        string text = script switch
        {
            "ja" => string.Concat(Enumerable.Repeat("四半期の売上は前年を上回りました。", 30)),
            "emoji" => string.Concat(Enumerable.Repeat("\U0001F469\u200D\U0001F4BB", 90)),
            _ => string.Concat(Enumerable.Repeat("Sales grew in every region, by 12 percent. ", 30)).Trim(),
        };
        using Presentation deck = Build(["Intro", text, "Outro"]);
        foreach (ChunkStrategy strategy in Enum.GetValues<ChunkStrategy>())
        {
            IReadOnlyList<DeckChunk> chunks = DeckChunker.Chunk(deck, new ChunkOptions { Strategy = strategy, MaxTokens = max, OverlapTokens = overlap });
            Assert.IsGreaterThan(2, chunks.Count);
            foreach (DeckChunk chunk in chunks)
            {
                Assert.IsLessThanOrEqualTo(max, HeuristicTokenEstimator.Default.Count(chunk.Text), chunk.Text);

                // No character is cut: half of a surrogate pair would be written as a replacement, and half of a cluster would start with a joiner.
                Assert.DoesNotContain('\uFFFD', new System.Text.UTF8Encoding().GetString(System.Text.Encoding.UTF8.GetBytes(chunk.Text)));
                Assert.IsFalse(BodyOf(chunk).Split('\n').Any(static line => line.StartsWith('\u200D')));
            }

            if (overlap == 0)
            {
                string all = string.Concat(chunks.SelectMany(static chunk => BodyOf(chunk)).Where(static c => !char.IsWhiteSpace(c)));
                Assert.Contains(string.Concat(text.Where(static c => !char.IsWhiteSpace(c))), all);
            }
        }
    }

    [TestMethod]
    public void IdsAndRefs_AreThoseOfTheParts()
    {
        using Presentation deck = Build(["same", "same", "same"]);
        IReadOnlyList<DeckChunk> chunks = DeckChunker.Chunk(deck, Options(4, 0));
        AssertTexts([.. chunks.Select(static chunk => chunk.Text)], "Plan\n\nsame\nsame\nsame");
        chunks = DeckChunker.Chunk(deck, Options(3, 0));
        AssertTexts([.. chunks.Select(static chunk => chunk.Text)], "Plan\n\nsame\nsame", "Plan\n\nsame");
        chunks = DeckChunker.Chunk(deck, Options(2, 0));
        Assert.HasCount(3, chunks);
        Assert.HasCount(3, chunks.Select(static chunk => chunk.Id).ToHashSet());
        CollectionAssert.AreEqual(chunks.Select(static chunk => chunk.ToJson()).ToArray(), DeckChunker.Chunk(deck, Options(2, 0)).Select(static chunk => chunk.ToJson()).ToArray());
        Assert.IsTrue(chunks.All(chunk => ReferenceEquals(deck.Slides[0].Shapes.Shapes[1], chunk.Metadata.Refs.Single().Resolve(deck).Node)));

        // A limit that a chunk keeps changes nothing about it.
        Assert.AreEqual(DeckChunker.Chunk(deck).Single().ToJson(), DeckChunker.Chunk(deck, Options(100, 10)).Single().ToJson());
    }

    [TestMethod]
    public void PartsOfASection_NameTheSlideThatTheyStartIn()
    {
        const string Outline = """
            { "sections": [ { "name": "Part", "slides": [ { "title": "One", "bullets": [ { "text": "a1 a2" }, { "text": "b1 b2" } ] }, { "title": "Two", "bullets": [ { "text": "c1 c2" }, { "text": "d1 d2" }, { "text": "e1 e2" } ] } ] } ] }
            """;
        using Presentation deck = DeckBuilder.Build(DeckOutline.FromJson(Outline)).Presentation!;
        IReadOnlyList<DeckChunk> chunks = DeckChunker.Chunk(deck, Options(8, 0) with { Strategy = ChunkStrategy.Section });
        AssertTexts([.. chunks.Select(static chunk => chunk.Text)], "Part\n\nOne\na1 a2\nb1 b2\n\nTwo", "Part > Two\n\nc1 c2\nd1 d2", "Part > Two\n\ne1 e2");
        CollectionAssert.AreEqual(new uint?[] { deck.Slides[0].Id, deck.Slides[1].Id, deck.Slides[1].Id }, chunks.Select(static chunk => chunk.Metadata.SlideId).ToArray());
    }

    [TestMethod]
    public void AHeadingThatIsTooLong_GivesUpTheDeckFirst_AndKeepsTheWholeTitleInTheText()
    {
        const string Title = "t1 t2 t3 t4 t5 t6 t7 t8";
        using Presentation deck = Build(["a1 a2", "b1 b2"], Title);
        deck.Properties.Core.Title = "A long name of a deck";
        AssertTexts([.. DeckChunker.Chunk(deck, Options(17, 0)).Select(static chunk => chunk.Text)], Title + "\n\na1 a2\nb1 b2");
        string[] texts = [.. DeckChunker.Chunk(deck, Options(10, 0)).Select(static chunk => chunk.Text)];
        Assert.IsTrue(texts.All(static text => text.StartsWith("t1 t2 t3 t4 t5\n\n", StringComparison.Ordinal) && Words.Instance.Count(text) <= 10), string.Join('|', texts));
        Assert.AreEqual(Title + " a1 a2 b1 b2", string.Join(' ', texts.Select(static text => text[(text.IndexOf("\n\n", StringComparison.Ordinal) + 2)..].Replace('\n', ' '))));
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(-1, 0)]
    [DataRow(10, 10)]
    [DataRow(10, -1)]
    public void LimitsThatMakeNoSense_AreRefused(int max, int overlap)
    {
        using var deck = Presentation.Create();
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DeckChunker.Chunk(deck, Options(max, overlap)));
    }

    private static string[] Texts(string[] paragraphs, int max, int overlap)
    {
        using Presentation deck = Build(paragraphs);
        deck.Properties.Core.Title = "Deck";
        return [.. DeckChunker.Chunk(deck, Options(max, overlap)).Select(static chunk => chunk.Text)];
    }

    private static void AssertTexts(string[] actual, params string[] expected)
    {
        Assert.AreEqual(string.Join("\n----\n", expected), string.Join("\n----\n", actual));
    }

    private static ChunkOptions Options(int max, int overlap)
    {
        return new ChunkOptions { MaxTokens = max, OverlapTokens = overlap, Tokens = Words.Instance };
    }

    private static string BodyOf(DeckChunk chunk)
    {
        return chunk.Text[(chunk.Text.IndexOf("\n\n", StringComparison.Ordinal) + 2)..];
    }

    private static Presentation Build(string[] paragraphs, string title = "Plan")
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Title and Content"));
        ((PowerSharp.Shapes.AutoShape)slide.Shapes.Shapes[0]).EnsureTextBody().SetText(title);
        ((PowerSharp.Shapes.AutoShape)slide.Shapes.Shapes[1]).EnsureTextBody().SetText(string.Join('\n', paragraphs));
        return presentation;
    }

    // Counts words; the '>' of a heading is one.
    private sealed class Words : ITokenEstimator
    {
        internal static Words Instance { get; } = new();

        public int Count(ReadOnlySpan<char> text)
        {
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                count += !char.IsWhiteSpace(text[i]) && (i == 0 || char.IsWhiteSpace(text[i - 1])) ? 1 : 0;
            }

            return count;
        }
    }
}
