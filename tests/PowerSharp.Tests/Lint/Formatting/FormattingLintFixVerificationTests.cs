// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Lint.Formatting.FormattingFixtures;

namespace PowerSharp.Tests.Lint.Formatting;

/// <summary>For every formatting rule that suggests a fix, applying it to a fixture that triggers the rule removes the finding (T10.20.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormattingLintFixVerificationTests
{
    // PSL1008 and PSL1009 need another picture, which no rule can make up.
    [TestMethod]
    [DataRow("PSL1001")]
    [DataRow("PSL1002")]
    [DataRow("PSL1003")]
    [DataRow("PSL1004")]
    [DataRow("PSL1005")]
    [DataRow("PSL1006")]
    [DataRow("PSL1007")]
    [DataRow("PSL1010")]
    public void TheSuggestionClearsTheFinding(string rule)
    {
        using var deck = new ShapeLintDeck();
        switch (rule)
        {
            case "PSL1001":
                _ = Gradient(deck, 30);
                break;
            case "PSL1002":
                _ = Bare(deck);
                break;
            case "PSL1003":
                Bare(deck).Format.Fill = Solid(0, 0, 0, 0.02);
                break;
            case "PSL1004":
                deck.Rectangle(100, 100).Format.Line = new LineProperties { Fill = Solid(0, 0, 0), Width = Length.FromPoints(0.1) };
                break;
            case "PSL1005":
                LineAndPictureRulesTests.Picture(deck, 200, 100);
                break;
            case "PSL1006":
                deck.Rectangle(100, 100).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(30)));
                break;
            case "PSL1007":
                deck.Rectangle(100, 100).Format.Line = new LineProperties { Fill = Solid(0, 0, 0), Width = Length.FromPoints(2), Sketch = new LineSketch(LineSketchType.Scribble) };
                break;
            case "PSL1010":
                deck.Rectangle(100, 100).Format.Effects = FillRulesTests.Four();
                break;
            default:
                throw new ArgumentException("No fixture for " + rule + ".", nameof(rule));
        }

        _ = deck.FixAndRecheck(rule);
    }
}
