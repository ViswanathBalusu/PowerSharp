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

        IReadOnlyList<TextMatch> matches = deck.FindText("two");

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

        Assert.HasCount(2, deck.FindText("a", new TextSearchOptions { MaxMatches = 2 }));
        IReadOnlyList<IReadOnlyList<TextMatch>> both = deck.FindText(["a", "b", "c"], TextSearchOptions.Default);
        CollectionAssert.AreEqual(new[] { 3, 2, 0 }, both.Select(static found => found.Count).ToArray());

        TextReplaceResult result = deck.ReplaceText("a", "x", new TextSearchOptions { MaxMatches = 2 });
        Assert.AreEqual((0, SkipReason.LimitReached), (result.Replaced, result.Skipped.Single().Reason));
        Assert.AreEqual("a b a b a", BodyOf(deck).Paragraphs[0].Text);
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
