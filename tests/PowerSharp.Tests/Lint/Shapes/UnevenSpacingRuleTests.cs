// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0909: gaps of a row or column that almost match.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-450")]
public sealed class UnevenSpacingRuleTests
{
    [TestMethod]
    public void GapsThatDifferByTwoPoints_AreMadeEqual()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Rectangle(0, 100);
        _ = deck.Rectangle(100, 100);
        _ = deck.Rectangle(202, 100);

        Assert.IsInstanceOfType<DistributeShapesOperation>(deck.FixAndRecheck("PSL0909").SuggestedOps[0]);
    }

    [TestMethod]
    public void AColumn_IsCheckedToo()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Rectangle(100, 0);
        _ = deck.Rectangle(100, 100);
        _ = deck.Rectangle(100, 202);

        _ = deck.FixAndRecheck("PSL0909");
    }

    [TestMethod]
    public void EqualGaps_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Rectangle(0, 100);
        _ = deck.Rectangle(100, 100);
        _ = deck.Rectangle(200, 100);

        Assert.IsEmpty(deck.Findings("PSL0909"));
    }

    [TestMethod]
    public void GapsThatAreMeantToDiffer_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Rectangle(0, 100);
        _ = deck.Rectangle(100, 100);
        _ = deck.Rectangle(260, 100);

        Assert.IsEmpty(deck.Findings("PSL0909"));
    }
}
