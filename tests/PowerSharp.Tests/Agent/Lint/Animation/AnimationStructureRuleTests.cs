// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Lint.Animations;

[TestClass]
public sealed class AnimationStructureRuleTests
{
    [TestMethod]
    [DataRow("PSL2005")]
    [DataRow("PSL2008")]
    [DataRow("PSL2009")]
    [DataRow("PSL2010")]
    [DataRow("PSL2013")]
    public void ASoundDeck_HasNoFinding(string rule)
    {
        using var deck = new AnimationViewDeck();

        Assert.IsEmpty(AnimationLints.Run(deck.Presentation, rule));
    }

    [TestMethod]
    public void AHiddenShape_AndAHiddenTrigger_AreReported()
    {
        using var deck = new AnimationViewDeck();
        deck.Second.IsHidden = true;
        deck.Button.IsHidden = true;

        Assert.HasCount(2, AnimationLints.Run(deck.Presentation, "PSL2009"));
        Assert.HasCount(1, AnimationLints.Run(deck.Presentation, "PSL2010"));
    }

    [TestMethod]
    public void AnExitBeforeItsEntrance_AndASecondEntrance_AreReported()
    {
        using var deck = new AnimationViewDeck();
        MainSequence main = deck.Slide.Timing!.MainSequence;
        _ = main.AddEffect(deck.Button, AnimationViewDeck.Named("fade", EffectClass.Exit), EffectTrigger.OnClick);
        _ = main.AddEffect(deck.Button, AnimationViewDeck.Named("fade"), EffectTrigger.OnClick);
        Assert.HasCount(1, AnimationLints.Run(deck.Presentation, "PSL2008"));

        _ = main.AddEffect(deck.Button, AnimationViewDeck.Named("appear"), EffectTrigger.OnClick);

        Assert.HasCount(2, AnimationLints.Run(deck.Presentation, "PSL2008"));
    }
}
