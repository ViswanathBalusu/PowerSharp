// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Agent.Lint.Writing.Fixtures.TextLintFixtures;

namespace PowerSharp.Tests.Agent.Lint.Writing;

/// <summary>PSL1101 to PSL1103.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextDensityRuleTests
{
    [TestMethod]
    public void ABodyOfSixtyOneWords_IsReported()
    {
        using var deck = new ShapeLintDeck();
        _ = Box(deck, Words(61));

        Assert.HasCount(1, deck.Findings("PSL1101"));
    }

    [TestMethod]
    public void NineFirstLevelParagraphs_AreReported_AndEightWithSixtyWordsAreNot()
    {
        using var deck = new ShapeLintDeck();
        _ = Box(deck, "a", "b", "c", "d", "e", "f", "g", "h", "i");
        _ = Box(deck, Words(53), "b", "c", "d", "e", "f", "g", "h");

        Assert.HasCount(1, deck.Findings("PSL1101"));
    }

    [TestMethod]
    public void ALongBullet_IsSplitAtASentenceEnd()
    {
        using var deck = new ShapeLintDeck();
        TextBody body = Bulleted(deck, Words(20) + ". " + Words(20));

        _ = deck.FixAndRecheck("PSL1102");

        Assert.HasCount(2, body.Paragraphs);
        Assert.AreEqual(1, body.Paragraphs[1].Level);
    }

    [TestMethod]
    public void ABulletOfThirtyWords_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = Bulleted(deck, Words(30));

        Assert.IsEmpty(deck.Findings("PSL1102"));
    }

    [TestMethod]
    public void ADeepBullet_IsRaised()
    {
        using var deck = new ShapeLintDeck();
        TextBody body = Bulleted(deck, "Deep");
        body.Paragraphs[0].Level = 4;

        _ = deck.FixAndRecheck("PSL1103");

        Assert.AreEqual(3, body.Paragraphs[0].Level);
    }

    [TestMethod]
    public void ABulletAtTheThirdLevel_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        Bulleted(deck, "Fine").Paragraphs[0].Level = 3;

        Assert.IsEmpty(deck.Findings("PSL1103"));
    }
}
