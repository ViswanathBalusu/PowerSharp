// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Agent.Lint.Writing.Fixtures.TextLintFixtures;

namespace PowerSharp.Tests.Agent.Lint.Writing;

/// <summary>Every suggested fix of a text rule that FR-TXT-451 names clears its finding (T11.21.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextLintFixtureTests
{
    [TestMethod]
    [DataRow("PSL1102")]
    [DataRow("PSL1103")]
    [DataRow("PSL1104")]
    [DataRow("PSL1105")]
    [DataRow("PSL1106")]
    [DataRow("PSL1108")]
    [DataRow("PSL1109")]
    [Requirement("FR-TXT-451")]
    [Requirement("TR-TXT-015")]
    public void TheSuggestionClearsTheFinding(string rule)
    {
        using var deck = new ShapeLintDeck();
        switch (rule)
        {
            case "PSL1102":
                _ = Bulleted(deck, Words(25) + "; " + Words(25));
                break;
            case "PSL1103":
                Bulleted(deck, "Deep").Paragraphs[0].Level = 6;
                break;
            case "PSL1104":
                _ = Box(deck, "a) First", "b) Second");
                break;
            case "PSL1105":
                Runs(deck, 7);
                break;
            case "PSL1106":
                _ = Bulleted(deck, "One\u000bTwo\u000bThree");
                break;
            case "PSL1108":
                Language(deck, "\u0393\u03b5\u03b9\u03ac \u03c3\u03bf\u03c5", "de-DE");
                break;
            case "PSL1109":
                Titles(deck, both: false);
                break;
            default:
                throw new ArgumentException("No fixture for " + rule + ".", nameof(rule));
        }

        _ = deck.FixAndRecheck(rule);
    }
}
