// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent.Lint.Animations;

[TestClass]
public sealed class TransitionRuleTests
{
    [TestMethod]
    public void Consistency_ReportsASlideWithoutATransition()
    {
        using var deck = new AnimationViewDeck();
        Assert.IsEmpty(AnimationLints.Run(deck.Presentation, "PSL2003"));

        _ = deck.Presentation.Slides.Add(deck.Presentation.Masters[0].Layouts[6]);

        Assert.HasCount(1, AnimationLints.Run(deck.Presentation, "PSL2003"));
    }

    [TestMethod]
    [DataRow(9, 5, 0)]
    [DataRow(10, 5, 1)]
    public void ReadingTime_IsThreeWordsASecondAndTwoSeconds(int words, int seconds, int findings)
    {
        using var deck = new AnimationViewDeck();
        deck.First.TextBody!.Paragraphs[0].Text = string.Join(' ', Enumerable.Repeat("word", words - 2));
        deck.Slide.Transition!.AdvanceAfter = TimeSpan.FromSeconds(seconds);

        Assert.HasCount(findings, AnimationLints.Run(deck.Presentation, "PSL2004"));
    }
}
