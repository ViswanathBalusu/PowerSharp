// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Tables;

/// <summary>Applying the suggestion of each layout rule clears its finding (TR-TBL-010); <c>CoreTableRulesTests</c> does the same for the core rules.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-010")]
public sealed class TableLintFixVerificationTests
{
    [TestMethod]
    [DataRow("PSL1303")]
    [DataRow("PSL1304")]
    [DataRow("PSL1307")]
    public void TheSuggestion_ClearsTheFinding(string rule)
    {
        using var deck = new TableTestDeck();
        Fixture(deck, rule);
        LintFinding finding = RenderingTableRulesTests.Findings(deck).Single();
        Assert.AreEqual(rule, finding.RuleId);

        RenderingTableRulesTests.Apply(deck, finding);

        Assert.IsEmpty(RenderingTableRulesTests.Findings(deck));
    }

    private static void Fixture(TableTestDeck deck, string rule)
    {
        switch (rule)
        {
            case "PSL1303":
                Table high = deck.Add([200], [40]);
                double lines = (deck.Presentation.SlideSize.Height.ToPoints() - 50) / 24;
                _ = TableTestDeck.Write(high[0, 0], string.Join('\n', Enumerable.Repeat("a", (int)(lines * 1.4))));
                break;
            case "PSL1304":
                Table clipped = deck.Add([26, 274], [40]);
                _ = TableTestDeck.Write(clipped[0, 0], "a", size: 40);
                _ = TableTestDeck.Write(clipped[0, 1], "aa");
                break;
            case "PSL1307":
                Table narrow = deck.Add([21, 279], [40]);
                _ = TableTestDeck.Write(narrow[0, 0], "a", size: 8);
                _ = TableTestDeck.Write(narrow[0, 1], "aa");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(rule));
        }
    }
}
