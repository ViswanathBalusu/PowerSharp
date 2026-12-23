// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using static PowerSharp.Tests.RichText.EditFixture;

#pragma warning disable CA1861 // Expected values read best where they are asserted.

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[Requirement("FR-TXT-290")]
[Requirement("FR-TXT-302")]
[Requirement("FR-TXT-303")]
[Requirement("FR-TXT-304")]
[Requirement("TR-TXT-009")]
public sealed class TextSearchTests
{
    [TestMethod]
    public void RefsResolveToTheMatchedText()
    {
        using Presentation deck = LoadDeck(P(R("one two")) + P(R("tw"), R("o", "b=\"1\""), R(" three")));

        TextSearchResult matches = deck.FindText("two");

        Assert.HasCount(2, matches);
        CollectionAssert.AreEqual(new[] { "slide:256/shape:2/text@4..7", "slide:256/shape:2/text@8..11" }, matches.Select(static match => match.Range.ToString()).ToArray());
        Assert.AreEqual(("slide:256/shape:2/text", 1, 0, 3), (matches[1].Container.ToString(), matches[1].ParagraphIndex, matches[1].Start, matches[1].Length));
        foreach (TextMatch match in matches)
        {
            Assert.IsTrue(RefResolver.Default.TryResolve(deck, match.Range, out object? target, out _));
            Assert.AreEqual("two", AgentText.GetText(BodyOf(deck)).Substring(match.Range.Range!.Value.Start, match.Range.Range.Value.Length));
        }
    }

    [TestMethod]
    public void SnippetsHaveFortyUnitsOnEachSideAndKeepSurrogatePairsWhole()
    {
        // 39 units, then a pair that the 40th unit before the match would cut, and the same after it.
        string before = "\U0001F600" + new string('a', 39);
        string after = new string('b', 39) + "\U0001F600";
        using Presentation deck = LoadDeck(P(R("zz" + before + "X" + after + "zz")));

        TextMatch match = deck.FindText("X", new TextSearchOptions { MatchCase = true }).Single();

        Assert.AreEqual(new string('a', 39) + "X" + new string('b', 39), match.Context);
    }

    [TestMethod]
    public void TheLimitStopsTheSearchAndSeveralPatternsRunInOnePass()
    {
        using Presentation deck = LoadDeck(P(R("a b a b a")));

        TextSearchResult found = deck.FindText("a", new TextSearchOptions { MaxMatches = 2 });
        Assert.HasCount(2, found);
        SkippedMatch left = found.Skipped.Single();
        Assert.AreEqual((SkipReason.LimitReached, "slide:256/shape:2/text@8..9", "a"), (left.Reason, left.Match.Range.ToString(), left.Match.Value));

        // As many matches as the limit are all of them.
        Assert.IsEmpty(deck.FindText("a", new TextSearchOptions { MaxMatches = 3 }).Skipped);

        IReadOnlyList<TextSearchResult> both = deck.FindText(["a", "b", "c"], TextSearchOptions.Default);
        CollectionAssert.AreEqual(new[] { 3, 2, 0 }, both.Select(static one => one.Count).ToArray());
        Assert.IsTrue(both.All(static one => one.Skipped.Count == 0));

        // The limit counts the matches of all patterns, and no result passes for complete when it stopped the pass.
        IReadOnlyList<TextSearchResult> cut = deck.FindText(["a", "b"], new TextSearchOptions { MaxMatches = 4 });
        CollectionAssert.AreEqual(new[] { 3, 1 }, cut.Select(static one => one.Count).ToArray());
        Assert.IsTrue(cut.All(static one => one.Skipped.Single().Reason == SkipReason.LimitReached));

        TextReplaceResult result = deck.ReplaceText("a", "x", new TextSearchOptions { MaxMatches = 2 });
        Assert.AreEqual((0, SkipReason.LimitReached), (result.Replaced, result.Skipped.Single().Reason));
        Assert.AreEqual("a b a b a", BodyOf(deck).Paragraphs[0].Text);
    }

    [TestMethod]
    public void TheLimitIsReportedByShapesSlidesAndBodiesToo()
    {
        using Presentation deck = LoadDeck(P(R("one one")));
        var options = new TextSearchOptions { MaxMatches = 1 };

        TextSearchResult[] results = [deck.Slides[0].FindText("one", options), deck.Slides[0].Shapes.Shapes[0].FindText("one", options), BodyOf(deck).FindText("one", options)];

        foreach (TextSearchResult result in results)
        {
            Assert.AreEqual("slide:256/shape:2/text@0..3", result.Single().Range.ToString());
            Assert.AreEqual("slide:256/shape:2/text@4..7", result.Skipped.Single().Match.Range.ToString());
        }
    }

    [TestMethod]
    public void SlidesShapesAndBodiesSearchTheirOwnText()
    {
        using Presentation deck = LoadDeck(P(R("here")));
        Shape shape = deck.Slides[0].Shapes.Shapes[0];

        Assert.HasCount(1, deck.Slides[0].FindText("here"));
        Assert.HasCount(1, shape.FindText("HERE"));
        Assert.HasCount(1, BodyOf(deck).FindText("here"));
        Assert.IsEmpty(BodyOf(deck).FindText("there"));
    }
}
