// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class CustomBehaviorOperationTests
{
    [TestMethod]
    public void BehaviorsOfEveryKind_AreSet()
    {
        using var deck = new AnimationViewDeck();

        _ = AnimationOps.Applied(deck, """{ "op": "setEffectBehaviors", "effect": "@S/timing/main/effect:0", "behaviors": [ { "kind": "set", "attributes": [ "style.visibility" ], "to": "visible", "durationMs": 1 }, { "kind": "animate", "attributes": [ "ppt_x" ], "keyframes": [ { "time": 0, "value": "0" }, { "time": 1, "formula": "#ppt_x" } ], "durationMs": 500 }, { "kind": "color", "attributes": [ "style.color" ] }, { "kind": "effect", "filter": "fade", "transition": "in" }, { "kind": "motion", "path": "M 0 0 L 1 1" }, { "kind": "rotation", "by": "21600000" }, { "kind": "scale" }, { "kind": "command", "commandType": "call", "command": "playFrom(0.0)" } ] }""");

        BehaviorNode[] behaviors = [.. deck.Slide.Timing!.MainSequence.Effects[0].Behaviors];
        Assert.HasCount(8, behaviors);
        Assert.HasCount(2, ((AnimateBehavior)behaviors[1]).Keyframes);
        Assert.IsFalse(deck.Slide.Timing!.MainSequence.Effects[0].MatchesTemplate);
    }

    [TestMethod]
    [DataRow("""{ "kind": "animate" }""")]
    [DataRow("""{ "kind": "animate", "attributes": [ "ppt_x" ], "keyframes": [ { "time": 1 }, { "time": 0 } ] }""")]
    [DataRow("""{ "kind": "effect", "filter": "((" }""")]
    public void AWrongBehavior_IsRefused(string behavior)
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "setEffectBehaviors", "effect": "@S/timing/main/effect:0", "behaviors": [ """ + behavior + " ] }"), "PSA2014");
    }

    [TestMethod]
    public void NormalizeTiming_SaysWhetherItSucceeded()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "normalizeTiming", "slide": "@S" }""");

        Assert.IsTrue(result.Operations[0].Data!.Value.GetProperty("normalized").GetBoolean());
    }
}
