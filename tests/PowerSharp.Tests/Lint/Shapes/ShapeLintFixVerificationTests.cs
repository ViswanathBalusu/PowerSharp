// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Lint.Shapes.ShapeLintDeck;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>TR-SHP-014: for every shape rule, applying the suggested operations to a fixture that triggers it removes the finding.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SHP-014")]
public sealed class ShapeLintFixVerificationTests
{
    [TestMethod]
    [DataRow("PSL0901")]
    [DataRow("PSL0902")]
    [DataRow("PSL0903")]
    [DataRow("PSL0904")]
    [DataRow("PSL0905")]
    [DataRow("PSL0906")]
    [DataRow("PSL0907")]
    [DataRow("PSL0908")]
    [DataRow("PSL0909")]
    [DataRow("PSL0910")]
    public void TheSuggestionClearsTheFinding(string rule)
    {
        using var deck = new ShapeLintDeck();
        Trigger(deck, rule);

        _ = deck.FixAndRecheck(rule);
    }

    private static void Trigger(ShapeLintDeck deck, string rule)
    {
        switch (rule)
        {
            case "PSL0901":
                deck.Rectangle(0, 0).Name = "card";
                deck.Rectangle(100, 0).Name = "card";
                break;
            case "PSL0902":
                _ = deck.GroupOfOne(deck.Rectangle(0, 0));
                break;
            case "PSL0903":
                _ = deck.Rectangle(100, 100);
                _ = deck.Shapes.AddLine(At(153, 125), At(300, 125));
                break;
            case "PSL0904":
                _ = deck.Rectangle(100, 100);
                Connector connector = deck.Shapes.AddLine(At(150, 125), At(300, 125));
                connector.SetEndsAsRead(new ConnectionEnd(999, 0), null);
                break;
            case "PSL0905":
                Turn(deck.Rectangle(100, 100), 0.5);
                break;
            case "PSL0906":
                _ = deck.Rectangle(100, 100, height: 0);
                break;
            case "PSL0907":
                _ = deck.Rectangle(100, 100);
                _ = deck.Rectangle(100, 100);
                break;
            case "PSL0908":
                Turn(deck.Rectangle(100, 100, text: "Total"), 180);
                break;
            case "PSL0909":
                _ = deck.Rectangle(0, 100);
                _ = deck.Rectangle(100, 100);
                _ = deck.Rectangle(202, 100);
                break;
            case "PSL0910":
                DeepNestingRuleTests.Nest(deck, 6);
                break;
            default:
                throw new ArgumentException("No fixture for " + rule + ".", nameof(rule));
        }
    }
}
