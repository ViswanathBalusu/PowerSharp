// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>The read-only calls about text layout and fonts (T12.19.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-451")]
public sealed class TextLayoutReadTests
{
    [TestMethod]
    public void Calls_AnswerWithJsonAndKeepTheVersion()
    {
        using var deck = new FontLintDeck();
        TextBody body = deck.Box("a \u4E2D", "Nowhere Sans");
        string target = ElementRef.Of(body).ToString();
        string slide = ElementRef.Of(deck.Slide).ToString();
        long version = deck.Presentation.Version;

        string[] answers =
        [
            TextLayoutReads.ExplainTextLayout(deck.Presentation, target, deck.Fonts),
            TextLayoutReads.MeasureText(deck.Presentation, target, deck.Fonts),
            TextLayoutReads.GetSubstitutions(deck.Presentation, [slide], deck.Fonts),
            TextLayoutReads.AnalyzeGlyphCoverage(deck.Presentation, [slide], deck.Fonts),
        ];

        foreach (string answer in answers)
        {
            Assert.AreEqual(JsonValueKind.Object, JsonElement.Parse(answer).ValueKind);
        }

        Assert.AreEqual(version, deck.Presentation.Version);
        string run = ElementRef.Of(body.Paragraphs[0].Items[0]).ToString();
        JsonElement substitution = JsonElement.Parse(answers[2]).GetProperty("substitutions").EnumerateArray().First(static use => use.GetProperty("font").GetString() == "Nowhere Sans");
        Assert.AreEqual("missing", substitution.GetProperty("reason").GetString());
        Assert.AreEqual(run, substitution.GetProperty("refs")[0].GetString());
        JsonElement missing = JsonElement.Parse(answers[3]).GetProperty("missing").EnumerateArray().Single();
        Assert.AreEqual("U+4E2D", missing.GetProperty("character").GetString());
        Assert.AreEqual(run, missing.GetProperty("refs")[0].GetString());
    }

    // The box is at (100, 100) and 200 pt wide; a line of 20 pt is 24 pt high.
    [TestMethod]
    public void Measurement_IsInPointsOnTheSlide()
    {
        using var deck = new FontLintDeck();
        TextBody body = deck.Box("aaaaaaaaaaaaaaa bbbbbbbbbbbbbbb", height: 24);
        body.Paragraphs[0].Properties.Alignment = TextAlignment.Left;

        var measured = JsonElement.Parse(TextLayoutReads.MeasureText(deck.Presentation, ElementRef.Of(body.Owner!).ToString(), deck.Fonts));

        Assert.IsFalse(measured.GetProperty("fits").GetBoolean());
        Assert.AreEqual(24, measured.GetProperty("overflowPt").GetDouble(), 0.01);
        JsonElement paragraph = measured.GetProperty("paragraphs")[0];
        Assert.AreEqual(2, paragraph.GetProperty("lines").GetInt32());
        JsonElement second = paragraph.GetProperty("runs")[1];
        Assert.AreEqual("[16,31]", second.GetProperty("range").GetRawText());
        Assert.AreEqual("[100,124,150,24]", second.GetProperty("bounds").GetRawText());
    }

    [TestMethod]
    [DataRow("no ref")]
    [DataRow("slide:999999")]
    public void TargetsThatLeadNowhere_AreRefused(string target)
    {
        using var deck = new FontLintDeck();

        _ = Assert.ThrowsExactly<ArgumentException>(() => TextLayoutReads.MeasureText(deck.Presentation, target, deck.Fonts));
        _ = Assert.ThrowsExactly<ArgumentException>(() => TextLayoutReads.GetSubstitutions(deck.Presentation, [target], deck.Fonts));
    }

    [TestMethod]
    public void TargetOfAnotherKind_IsRefused()
    {
        using var deck = new FontLintDeck();
        string slide = ElementRef.Of(deck.Slide).ToString();
        string shape = ElementRef.Of(deck.Box("text").Owner!).ToString();

        _ = Assert.ThrowsExactly<ArgumentException>(() => TextLayoutReads.ExplainTextLayout(deck.Presentation, slide, deck.Fonts));
        _ = Assert.ThrowsExactly<ArgumentException>(() => TextLayoutReads.AnalyzeGlyphCoverage(deck.Presentation, [shape], deck.Fonts));
    }
}
