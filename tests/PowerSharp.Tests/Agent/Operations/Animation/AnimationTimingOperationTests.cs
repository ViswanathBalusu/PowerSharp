// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class AnimationTimingOperationTests
{
    [TestMethod]
    public void SetAnimationTiming_SetsEveryParameter()
    {
        using var deck = new AnimationViewDeck();

        _ = AnimationOps.Applied(deck, """{ "op": "setAnimationTiming", "effect": "@S/timing/main/effect:0", "trigger": "withPrevious", "delayMs": 100, "durationMs": 900, "repeat": "untilNextClick", "autoReverse": true, "rewind": true, "restart": "never", "speedPercent": 200, "accelerate": 0.25, "decelerate": 0.5 }""");

        AnimationEffect effect = deck.Slide.Timing!.MainSequence.Effects[0];
        EffectTiming timing = effect.Timing;
        Assert.AreEqual(EffectTrigger.WithPrevious, effect.Trigger);
        Assert.AreEqual(100, timing.Delay.TotalMilliseconds);
        Assert.AreEqual(900, timing.Duration!.Value.TotalMilliseconds);
        Assert.AreEqual(EffectRepeat.UntilNextClick, timing.Repeat);
        Assert.IsTrue(timing.AutoReverse && timing.Rewind);
        Assert.AreEqual(TimeNodeRestart.Never, timing.Restart);
        Assert.AreEqual(Ratio.FromPercent(200), timing.Speed);
        Assert.AreEqual(Ratio.FromPercent(25), timing.Accelerate);
        Assert.AreEqual(Ratio.FromPercent(50), timing.Decelerate);
    }

    [TestMethod]
    public void AccelerateAndDecelerateAboveOne_AreRefused()
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "setAnimationTiming", "effect": "@S/timing/main/effect:0", "accelerate": 0.7, "decelerate": 0.7 }"""), "PSA2007");
    }

    [TestMethod]
    public void SetTextBuild_BuildsByParagraph()
    {
        using var deck = new AnimationViewDeck();
        _ = deck.Button.TextBody!.AddParagraph("another");
        _ = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@3", "effect": "wipe", "class": "entrance" }""");

        _ = AnimationOps.Applied(deck, """{ "op": "setTextBuild", "effect": "@S/timing/main/effect:4", "build": "byLevel", "level": 1, "reverse": true }""");

        Assert.HasCount(7, deck.Slide.Timing!.MainSequence.Effects);
        ShapeTextBuild build = deck.Slide.Timing!.MainSequence.Effects[4].TextBuild!;
        Assert.AreEqual(TextBuildKind.ByLevel, build.Kind);
        Assert.IsTrue(build.Reverse);
    }
}
