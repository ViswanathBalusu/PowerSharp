// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent.Lint.Animations;

[TestClass]
public sealed class MorphRuleTests
{
    [TestMethod]
    public void MorphOnTheFirstSlide_IsReported()
    {
        using var deck = new AnimationViewDeck();
        deck.Slide.Transition!.Set(TransitionKind.Morph);

        Assert.HasCount(1, AnimationLints.Run(deck.Presentation, "PSL2007"));
    }

    [TestMethod]
    public void MorphFromASlideWithTheSameShapes_IsNotReported()
    {
        using var deck = new AnimationViewDeck();
        Slide second = deck.Presentation.Slides.AddClone(deck.Slide);
        second.GetOrCreateTransition().Set(TransitionKind.Morph);

        Assert.IsEmpty(AnimationLints.Run(deck.Presentation, "PSL2007"));
    }
}
