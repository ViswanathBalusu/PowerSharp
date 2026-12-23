// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Agent.Lint.Writing.Fixtures.TextLintFixtures;

namespace PowerSharp.Tests.Agent.Lint.Writing;

/// <summary>PSL1105 and PSL1107.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextHygieneRuleTests
{
    [TestMethod]
    public void FourRunsOfOneLook_AreJoined()
    {
        using var deck = new ShapeLintDeck();
        Runs(deck, 4);

        _ = deck.FixAndRecheck("PSL1105");
    }

    [TestMethod]
    public void ThreeRunsOfOneLook_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        Runs(deck, 3);

        Assert.IsEmpty(deck.Findings("PSL1105"));
    }

    [TestMethod]
    public void AScaleBelowSeventyPercent_IsReported()
    {
        using var deck = new ShapeLintDeck();
        Shrunk(deck, 62.5);

        Assert.HasCount(1, deck.Findings("PSL1107"));
    }

    [TestMethod]
    public void AScaleOfSeventyPercent_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        Shrunk(deck, 70);

        Assert.IsEmpty(deck.Findings("PSL1107"));
    }
}
