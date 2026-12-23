// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

#pragma warning disable CA1861 // Expected values read best where they are asserted.

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[Requirement("FR-TXT-297")]
[Requirement("FR-TXT-299")]
public sealed class TextReplacerTests
{
    [TestMethod]
    public void AMatchInsideARunKeepsItsFormatting()
    {
        using Presentation deck = LoadDeck(P(R("say hello now", "b=\"1\"")));
        long version = deck.Version;

        TextReplaceResult result = deck.ReplaceText("hello", "good day");

        Assert.AreEqual(P(R("say good day now", "b=\"1\"")), Write(BodyOf(deck)));
        Assert.AreEqual(1, result.Replaced);
        Assert.AreEqual(("hello", "slide:256/shape:2/text@4..12"), (result.Matches[0].Value, result.Matches[0].Range.ToString()));
        Assert.AreEqual(version + 1, deck.Version);
    }

    [TestMethod]
    public void AMatchAcrossThreeRunsTakesTheFormattingOfTheRunWhereItStarts()
    {
        using Presentation deck = LoadDeck(P(R("xab", "b=\"1\""), R("cd", "i=\"1\""), R("efy", "sz=\"2000\"")));

        _ = deck.ReplaceText("bcde", "Q");

        Assert.AreEqual(P(R("xaQ", "b=\"1\""), R("fy", "sz=\"2000\"")), Write(BodyOf(deck)));
    }

    [TestMethod]
    public void NewLinesStartParagraphsAndVerticalTabsBreakLinesAndRefsFollow()
    {
        using Presentation deck = LoadDeck(P(R("a-b-c", "b=\"1\"")));

        TextReplaceResult result = deck.ReplaceText("-", "\n");

        Assert.AreEqual(P(R("a", "b=\"1\"")) + P(R("b", "b=\"1\"")) + P(R("c", "b=\"1\"")), Write(BodyOf(deck)));
        CollectionAssert.AreEqual(new[] { "slide:256/shape:2/text@1..2", "slide:256/shape:2/text@3..4" }, result.Matches.Select(static match => match.Range.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1 }, result.Matches.Select(static match => match.ParagraphIndex).ToArray());

        _ = deck.ReplaceText("b", "1\v2");

        Assert.AreEqual("1\n2", AgentText.GetText(BodyOf(deck).Paragraphs[1]));
        Assert.Contains("<a:br><a:rPr b=\"1\"/></a:br>", Write(BodyOf(deck)));
    }

    [TestMethod]
    public void AnEmptyReplacementDeletesAndAShorterOneShiftsTheRefs()
    {
        using Presentation deck = LoadDeck(P(R("one, one, one")));

        TextReplaceResult result = deck.ReplaceText("one", "1");

        Assert.AreEqual("1, 1, 1", BodyOf(deck).Paragraphs[0].Text);
        CollectionAssert.AreEqual(new[] { 0, 3, 6 }, result.Matches.Select(static match => match.Start).ToArray());
        Assert.AreEqual(2, deck.ReplaceText(", ", string.Empty).Replaced);
        Assert.AreEqual("111", BodyOf(deck).Paragraphs[0].Text);
    }
}
