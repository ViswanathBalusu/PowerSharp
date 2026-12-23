// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>Every suggested fix of the font and layout rules clears its finding, and a sound deck has none (T12.20.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-456")]
public sealed class FontLintFixtureTests
{
    [TestMethod]
    [DataRow("PSL1201", DisplayName = "PSL1201 missing font")]
    [DataRow("PSL1205", DisplayName = "PSL1205 synthesized bold")]
    [DataRow("PSL1206", DisplayName = "PSL1206 text that is too large")]
    [DataRow("PSL1206 split", DisplayName = "PSL1206 too many paragraphs")]
    [DataRow("PSL1208", DisplayName = "PSL1208 word that fits when smaller")]
    [DataRow("PSL1208 wrap", DisplayName = "PSL1208 word that never fits")]
    public void TheSuggestionClearsTheFinding(string fixture)
    {
        using var deck = new FontLintDeck(EmbeddingTestFont.Create("Two Styles"), EmbeddingTestFont.Create("Two Styles", bold: true));
        switch (fixture)
        {
            case "PSL1201":
                _ = deck.Box("text", "Nowhere Sans");
                break;
            case "PSL1205":
                deck.Box("strong").Paragraphs[0].Runs.First().Properties.Bold = true;
                _ = deck.Box("other", "Two Styles");
                break;
            case "PSL1206":
                _ = deck.Box("aaaa", height: 14, size: 80, autofit: new Autofit.Normal());
                break;
            case "PSL1206 split":
                // 30 lines are 144 pt high at the smallest scale, 24 lines 115 pt.
                _ = deck.Box(string.Join('\n', Enumerable.Repeat("line", 30)), height: 140, autofit: new Autofit.Normal());
                break;
            case "PSL1208":
                _ = deck.Box(new string('w', 30));
                break;
            case "PSL1208 wrap":
                _ = deck.Box(new string('w', 60));
                break;
            default:
                Assert.Fail("No fixture " + fixture);
                break;
        }

        _ = deck.FixAndRecheck(fixture[..7]);
    }

    [TestMethod]
    public void SoundDeck_HasNoFinding()
    {
        using var deck = new FontLintDeck();
        _ = deck.Box("Plain text in a font that is there", autofit: new Autofit.Normal());

        foreach (string rule in (string[])["PSL1201", "PSL1202", "PSL1205", "PSL1206", "PSL1208"])
        {
            Assert.IsEmpty(deck.Findings(rule), rule);
        }
    }
}
