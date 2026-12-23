// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class AnimationEditOperationTests
{
    [TestMethod]
    public void RemoveAnimation_TakesOneEffectOrAllOfAShape()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult one = AnimationOps.Applied(deck, """{ "op": "removeAnimation", "target": "@S/timing/main/effect:2" }""");
        ApplyResult all = AnimationOps.Applied(deck, """{ "op": "removeAnimation", "target": "@1" }""");

        Assert.HasCount(1, one.Operations[0].Deleted);
        Assert.HasCount(3, all.Operations[0].Deleted);
        Assert.HasCount(0, deck.Slide.Timing!.MainSequence.Effects);
    }

    [TestMethod]
    public void RemoveAnimation_ChecksItsGuards()
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "removeAnimation", "target": "@S/timing/main/effect:0", "expectPreset": "fade" }"""), "PSA3802");
        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "removeAnimation", "target": "@3" }"""), "PSA2005");
    }

    [TestMethod]
    public void MoveAnimation_MovesToAnIndexAndAcrossSequences()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "moveAnimation", "effect": "@S/timing/main/effect:2", "before": "@S/timing/main/effect:0" }""");
        _ = AnimationOps.Applied(deck, """{ "op": "moveAnimation", "effect": "@S/timing/main/effect:0", "toSequence": "interactive:0", "toIndex": 0 }""");

        Assert.AreEqual("slide:256/timing/main/effect:0", result.Operations[0].Created.Single().ToString());
        Assert.HasCount(3, deck.Slide.Timing!.MainSequence.Effects);
        Assert.HasCount(2, deck.Slide.Timing!.InteractiveSequences[0].Effects);
        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "moveAnimation", "effect": "@S/timing/main/effect:0", "toIndex": 9 }"""), "PSA2015");
    }

    [TestMethod]
    public void ClearAnimations_TakesAScope()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "clearAnimations", "slide": "@S", "scope": "main" }""");

        Assert.HasCount(4, result.Operations[0].Deleted);
        Assert.HasCount(1, deck.Slide.Timing!.InteractiveSequences[0].Effects);
    }
}
