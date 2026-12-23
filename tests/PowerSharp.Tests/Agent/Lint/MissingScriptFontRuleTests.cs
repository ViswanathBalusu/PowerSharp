// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Themes;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Lint.ThemeRuleDecks;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rule PSL0803: text in a script without a theme font (T08.09.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-202")]
public sealed class MissingScriptFontRuleTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void TextWhoseThemeFontIsEmpty_IsReportedAndTheFixAddsTheScript()
    {
        Verify("PSL0803", static () => Japanese(script: null), static () => Japanese(script: "Meiryo"), fixes: true);

        using Presentation deck = Japanese(script: null);
        LintFinding finding = Run(deck, "PSL0803").Single();
        var fix = (SetThemeFontsOperation)finding.SuggestedOps.Single();

        Assert.IsTrue(fix.Minor!.Scripts!.ContainsKey("Jpan"));
        Assert.Contains("Jpan", finding.Message);
    }

    private static Presentation Japanese(string? script)
    {
        return Deck(deck =>
        {
            PowerSharp.Themes.FontScheme fonts = deck.Masters[0].Theme.Fonts;
            if (script is not null)
            {
                fonts.Minor.SetScriptFont("Jpan", script);
            }
            else
            {
                _ = fonts.Minor.RemoveScriptFont("Jpan");
            }

            Run run = AddText(deck, "こんにちは", "ja-JP").Run;
            run.Properties.EastAsian = new TextFont("+mn-ea");
        });
    }
}
