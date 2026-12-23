// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Agent.Lint.Writing.Fixtures.TextLintFixtures;

namespace PowerSharp.Tests.Agent.Lint.Writing;

/// <summary>PSL1108 and PSL1109.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextConsistencyRuleTests
{
    [TestMethod]
    public void CyrillicTextMarkedEnglish_GetsItsLanguage()
    {
        using var deck = new ShapeLintDeck();
        Language(deck, "\u041f\u0440\u0438\u0432\u0435\u0442", "en-US");

        _ = deck.FixAndRecheck("PSL1108");
    }

    [TestMethod]
    public void AFittingLanguage_AndAFewGreekSymbols_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        Language(deck, "\u041f\u0440\u0438\u0432\u0435\u0442", "ru-RU");
        Language(deck, "\u0394\u03a3", "en-US");

        Assert.IsEmpty(deck.Findings("PSL1108"));
    }

    [TestMethod]
    public void ATitleOfItsOwnSize_LosesIt()
    {
        using var deck = new ShapeLintDeck();
        Titles(deck, both: false);

        _ = deck.FixAndRecheck("PSL1109");
    }

    [TestMethod]
    public void TitlesThatAllSetASize_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        Titles(deck, both: true);

        Assert.IsEmpty(deck.Findings("PSL1109"));
    }
}
