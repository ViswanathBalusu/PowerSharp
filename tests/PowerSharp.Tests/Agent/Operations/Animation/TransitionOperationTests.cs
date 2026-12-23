// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class TransitionOperationTests
{
    [TestMethod]
    public void SetTransition_SetsKindOptionsAndAdvance_AndKeepsWhatIsNotGiven()
    {
        using var deck = new AnimationViewDeck();

        _ = AnimationOps.Applied(deck, """{ "op": "setTransition", "slides": "all", "kind": "split", "options": { "orientation": "vertical" }, "durationMs": 700, "advanceOnClick": false }""");

        SlideTransition transition = deck.Slide.Transition!;
        Assert.AreEqual(TransitionKind.Split, transition.Kind);
        Assert.AreEqual(TransitionOrientation.Vertical, ((SplitOptions)transition.Options).Orientation);
        Assert.AreEqual(TimeSpan.FromMilliseconds(700), transition.Duration);
        Assert.AreEqual(TimeSpan.FromSeconds(5), transition.AdvanceAfter);

        _ = AnimationOps.Applied(deck, """{ "op": "setTransition", "slides": [ "@S" ], "advanceAfterMs": null }""");

        Assert.IsNull(deck.Slide.Transition!.AdvanceAfter);
        Assert.AreEqual(TransitionKind.Split, deck.Slide.Transition!.Kind);
    }

    [TestMethod]
    public void EveryKind_CanBeSet()
    {
        using var deck = new AnimationViewDeck();

        foreach (TransitionKind kind in Enum.GetValues<TransitionKind>())
        {
            if (kind != TransitionKind.Unknown)
            {
                string name = char.ToLowerInvariant(kind.ToString()[0]) + kind.ToString()[1..];
                _ = AnimationOps.Applied(deck, "{ \"op\": \"setTransition\", \"slides\": \"all\", \"kind\": \"" + name + "\" }");
                Assert.AreEqual(kind, deck.Slide.Transition!.Kind);
            }
        }
    }

    [TestMethod]
    public void AnOptionOfAnotherFamily_ListsTheValidOnes()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Run(deck, """{ "op": "setTransition", "slides": "all", "kind": "push", "options": { "direction": "diagonal" } }""");

        Assert.AreEqual("PSA2009", result.Errors[0].Code);
        CollectionAssert.Contains((System.Collections.ICollection)result.Errors[0].Expected, "left");
    }

    [TestMethod]
    public void RemoveAndApplyToAll_Work()
    {
        using var deck = new AnimationViewDeck();
        Slide second = deck.Presentation.Slides.Add(deck.Presentation.Masters[0].Layouts[6]);

        _ = AnimationOps.Applied(deck, """{ "op": "applyTransitionToAll", "from": "@S" }""");
        Assert.AreEqual(TransitionKind.Push, second.Transition!.Kind);

        _ = AnimationOps.Applied(deck, """{ "op": "removeTransition", "slides": "all" }""");
        Assert.IsNull(second.Transition);
        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "applyTransitionToAll", "from": "@S" }"""), "PSA2016");
    }
}
