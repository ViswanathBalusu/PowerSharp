// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Tests.Agent.Views;

[TestClass]
public sealed class AnimationPromptTextTests
{
    [TestMethod]
    public void EveryEffectAndTheTransitionHaveALine()
    {
        using var deck = new AnimationViewDeck();

        string text = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToPromptText();

        string slide = ElementRef.Of(deck.Slide).ToString();
        string first = ElementRef.Of(deck.First).ToString();
        Assert.Contains("[" + slide + "/timing/main/effect:0] Fly In (bottom) on [" + first + "] on click, 500 ms\n", text);
        Assert.Contains("[" + slide + "/timing/main/effect:1] Grow Shrink", text);
        Assert.Contains(" after previous", text);
        Assert.Contains("[" + slide + "/transition] push transition (direction left), advance after 5000 ms\n", text);
        Assert.Contains(" when [" + ElementRef.Of(deck.Button) + "] is clicked:\n", text);
        Assert.DoesNotContain("animation={", text);
    }

    [TestMethod]
    public void Outline_KeepsTheShortForm()
    {
        using var deck = new AnimationViewDeck();

        string text = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Outline)).ToPromptText();

        Assert.Contains("transition=push", text);
        Assert.Contains("effectCount=5", text);
    }
}
