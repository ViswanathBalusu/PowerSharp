// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The decks and calls that the tests of the theme rules share (S08.09).</summary>
internal static class ThemeRuleDecks
{
    internal static Presentation Deck(Action<Presentation>? change = null)
    {
        var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        change?.Invoke(deck);
        return deck;
    }

    internal static void SetSlot(Presentation deck, ThemeColorSlot slot, string hex)
    {
        deck.Masters[0].Theme.Colors[slot] = ColorSpec.FromHex(hex);
    }

    internal static TextRunHolder AddText(Presentation deck, string text, string? language = null)
    {
        Shape box = deck.Slides[0].Shapes.Shapes.AddTextBox(new PowerSharp.Primitives.Geometry.Rect2D(default, default, new(3_000_000), new(1_000_000)), text);
        var run = (PowerSharp.RichText.Run)((AutoShape)box).TextBody!.Paragraphs[0].Items[0];
        run.Properties.Language = language;
        return new TextRunHolder(run);
    }

    internal static LintFinding[] Run(Presentation deck, string rule)
    {
        LintOptions options = new LintOptions { OnlyEnabledRules = true }.WithRule(rule, new LintRuleSettings { Enabled = true });
        return [.. new DeckLinter().Lint(deck, options).Findings];
    }

    internal static void Verify(string rule, Func<Presentation> positive, Func<Presentation> negative, bool fixes)
    {
        var kit = new LintTestKit(new DeckLinter(), new OperationEngine(OperationRegistry.Core));
        kit.Verify(new LintFixture { RuleId = rule, Positive = positive, Negative = negative, SuggestsFix = fixes });
    }

    internal sealed record TextRunHolder(PowerSharp.RichText.Run Run);
}
