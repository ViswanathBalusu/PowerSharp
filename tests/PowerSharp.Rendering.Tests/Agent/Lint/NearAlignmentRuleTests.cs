// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>PSL3825, which looks for its lines in the index of the smart guides (FR-SHP-238, T09.20.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-238")]
public sealed class NearAlignmentRuleTests
{
    [TestMethod]
    public void TheNearestEdgeOfTheSameKind_IsTheOneSuggested()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa", x: 100, y: 100);
        _ = deck.Box("bbbb", x: 103, y: 200, width: 150);
        AutoShape third = deck.Box("cccc", x: 102, y: 300, width: 250);

        LintFinding finding = deck.Findings("PSL3825").Single(found => found.Ref == ElementRef.Of(third));

        // 103 is 1 point away, 100 is 2.
        Assert.AreEqual(Length.FromPoints(103).Emu, ((SetBoundsOperation)finding.SuggestedOps.Single()).X!.Resolve(default).Emu);
    }

    [TestMethod]
    public void AnEdgeThatLinesUpWithAnyShape_IsNoFinding()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa", x: 100, y: 100);
        _ = deck.Box("bbbb", x: 101, y: 200, width: 150);
        AutoShape third = deck.Box("cccc", x: 100, y: 300, width: 250);

        Assert.IsFalse(deck.Findings("PSL3825").Any(found => found.Ref == ElementRef.Of(third)));
    }
}
