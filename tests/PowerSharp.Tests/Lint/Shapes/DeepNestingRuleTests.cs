// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0910: more than five groups in one another.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-450")]
public sealed class DeepNestingRuleTests
{
    [TestMethod]
    public void SixLevels_TheInnermostGroupIsUngrouped()
    {
        using var deck = new ShapeLintDeck();
        Nest(deck, 6);

        _ = deck.FixAndRecheck("PSL0910");
    }

    [TestMethod]
    public void FiveLevels_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        Nest(deck, 5);

        Assert.IsEmpty(deck.Findings("PSL0910"));
    }

    internal static void Nest(ShapeLintDeck deck, int levels)
    {
        Shape inner = deck.Rectangle(0, 0);
        for (int level = 1; level <= levels; level++)
        {
            inner = deck.Slide.Shapes.Group([inner, deck.Rectangle(level * 60, 0)]);
        }
    }
}
