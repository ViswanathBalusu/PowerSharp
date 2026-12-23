// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0902: a group with one shape.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-450")]
public sealed class SingleChildGroupRuleTests
{
    [TestMethod]
    public void AGroupOfOne_IsUngrouped()
    {
        using var deck = new ShapeLintDeck();
        AutoShape child = deck.Rectangle(10, 20);
        _ = deck.GroupOfOne(child);

        Assert.IsInstanceOfType<UngroupOperation>(deck.FixAndRecheck("PSL0902").SuggestedOps[0]);
        Assert.AreSame(child, deck.Shapes[0]);
        Assert.AreEqual(ShapeLintDeck.Box(10, 20), child.GetSlideBounds());
    }

    [TestMethod]
    public void AGroupOfTwo_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Slide.Shapes.Group([deck.Rectangle(0, 0), deck.Rectangle(100, 0)]);

        Assert.IsEmpty(deck.Findings("PSL0902"));
    }
}
