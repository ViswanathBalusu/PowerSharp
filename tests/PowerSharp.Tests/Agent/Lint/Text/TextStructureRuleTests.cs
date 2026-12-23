// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Agent.Lint.Writing.Fixtures.TextLintFixtures;

namespace PowerSharp.Tests.Agent.Lint.Writing;

/// <summary>PSL1104 and PSL1106.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextStructureRuleTests
{
    [TestMethod]
    public void TypedNumbers_BecomeNumberedBullets()
    {
        using var deck = new ShapeLintDeck();
        TextBody body = Box(deck, "1. First", "2. Second", "3. Third");

        _ = deck.FixAndRecheck("PSL1104");

        Assert.AreEqual("Second", body.Paragraphs[1].Text);
        Assert.AreEqual(BulletKind.AutoNumber, body.Paragraphs[1].GetEffectiveBullet().Kind);
    }

    [TestMethod]
    public void TypedBullets_BecomeBullets()
    {
        using var deck = new ShapeLintDeck();
        TextBody body = Box(deck, "- First", "- Second");

        _ = deck.FixAndRecheck("PSL1104");

        Assert.AreEqual("First", body.Paragraphs[0].Text);
    }

    [TestMethod]
    public void OneNumberedLine_InitialsAndYears_AreNoList()
    {
        using var deck = new ShapeLintDeck();
        _ = Box(deck, "1. Alone");
        _ = Box(deck, "A. Smith wrote it", "J. Jones agreed");
        _ = Box(deck, "-5 degrees", "-7 degrees");

        Assert.IsEmpty(deck.Findings("PSL1104"));
    }

    [TestMethod]
    public void ABulletOfThreeLines_BecomesThreeBullets()
    {
        using var deck = new ShapeLintDeck();
        TextBody body = Bulleted(deck, "One\u000bTwo\u000bThree", "Four\u000bFive\u000bSix");

        Assert.HasCount(2, deck.Findings("PSL1106"));
        DeckOperation[] operations = deck.Findings("PSL1106").AsEnumerable().Reverse().SelectMany(static finding => finding.SuggestedOps).ToArray();
        ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(deck.Presentation, operations, new ApplyOptions { Lint = false });
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));

        Assert.AreEqual("One,Two,Three,Four,Five,Six", string.Join(',', body.Paragraphs.Select(static paragraph => paragraph.Text)));
    }

    [TestMethod]
    public void ABulletWithOneBreak_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = Bulleted(deck, "One\u000bTwo");

        Assert.IsEmpty(deck.Findings("PSL1106"));
    }
}
