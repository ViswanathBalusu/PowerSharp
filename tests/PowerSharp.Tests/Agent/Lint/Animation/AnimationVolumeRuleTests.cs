// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Lint.Animations;

[TestClass]
public sealed class AnimationVolumeRuleTests
{
    [TestMethod]
    public void EffectCount_IsReportedAboveTheThreshold()
    {
        using var deck = new AnimationViewDeck();
        Assert.IsEmpty(AnimationLints.Run(deck.Presentation, "PSL2001"));
        for (int i = 0; i < 11; i++)
        {
            _ = deck.Slide.Timing!.MainSequence.AddEffect(deck.Button, AnimationViewDeck.Named("appear"), EffectTrigger.OnClick);
        }

        LintFinding finding = AnimationLints.Run(deck.Presentation, "PSL2001").Single();

        Assert.AreEqual("slide:256", finding.Ref.ToString());
    }

    [TestMethod]
    public void Length_CountsTheDurationsAndTheClickSteps()
    {
        using var deck = new AnimationViewDeck();
        Assert.IsEmpty(AnimationLints.Run(deck.Presentation, "PSL2002"));

        deck.Slide.Timing!.MainSequence.Effects[0].Timing.Duration = TimeSpan.FromSeconds(30);

        Assert.HasCount(1, AnimationLints.Run(deck.Presentation, "PSL2002"));
    }

    [TestMethod]
    [DataRow(99, 1)]
    [DataRow(100, 0)]
    [DataRow(10000, 0)]
    [DataRow(10001, 1)]
    public void Durations_HaveALowerAndAnUpperBound(int milliseconds, int findings)
    {
        using var deck = new AnimationViewDeck();

        deck.Slide.Timing!.MainSequence.Effects[0].Timing.Duration = TimeSpan.FromMilliseconds(milliseconds);

        Assert.HasCount(findings, AnimationLints.Run(deck.Presentation, "PSL2012"));
    }
}
