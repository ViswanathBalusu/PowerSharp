// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Lint.Animations;

[TestClass]
public sealed class ReadingOrderRuleTests
{
    [TestMethod]
    public void EntrancesInTreeOrder_AreNotReported_AndOthersAre()
    {
        using var deck = new AnimationViewDeck();
        MainSequence main = deck.Slide.Timing!.MainSequence;
        _ = main.AddEffect(deck.Button, AnimationViewDeck.Named("appear"), EffectTrigger.OnClick);
        _ = main.AddEffect(deck.Second, AnimationViewDeck.Named("appear"), EffectTrigger.OnClick);

        LintFinding finding = AnimationLints.Run(deck.Presentation, "PSL2014").Single();

        Assert.HasCount(1, finding.SuggestedOps);
    }
}
