// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class SetAnimationOperationTests
{
    [TestMethod]
    public void AnEffect_IsAddedAsTheTypedCallAddsIt()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@3", "effect": "fly", "class": "entrance", "subtype": "left", "trigger": "afterPrevious", "delayMs": 250, "durationMs": 700, "repeat": 2, "autoReverse": true }""");

        Assert.AreEqual("slide:256/timing/main/effect:4", result.Operations[0].Created.Single().ToString());
        AnimationEffect effect = deck.Slide.Timing!.MainSequence.Effects[4];
        Assert.AreEqual(AnimationViewDeck.Named("fly").PresetId, effect.Preset.PresetId);
        Assert.AreEqual(EffectTrigger.AfterPrevious, effect.Trigger);
        Assert.AreEqual(250, effect.Timing.Delay.TotalMilliseconds);
        Assert.AreEqual(700, effect.Timing.Duration!.Value.TotalMilliseconds);
        Assert.AreEqual(EffectRepeat.Count(2), effect.Timing.Repeat);
        Assert.IsTrue(effect.Timing.AutoReverse);
        Assert.IsTrue(effect.MatchesTemplate);
    }

    [TestMethod]
    public void ABuildByLevel_MakesAnEffectForEachParagraph()
    {
        using var deck = new AnimationViewDeck();
        _ = deck.Button.TextBody!.AddParagraph("another");

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@3", "effect": "wipe", "class": "entrance", "textBuild": "byLevel" }""");

        // One for the shape itself, which has a fill, and one for each paragraph.
        Assert.HasCount(3, result.Operations[0].Created);
    }

    [TestMethod]
    public void APosition_APlaceBeforeOthers_AndReplace_Work()
    {
        using var deck = new AnimationViewDeck();

        _ = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "replace": true, "position": 0 }""");

        AnimationEffect[] effects = [.. deck.Slide.Timing!.MainSequence.Effects];
        Assert.AreEqual(AnimationViewDeck.Named("appear"), effects[0].Preset);
        Assert.AreEqual(1, effects.Count(one => one.Preset.Class == EffectClass.Entrance));
    }

    [TestMethod]
    public void AShapeTrigger_StartsAnInteractiveSequence()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Applied(deck, """{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "trigger": { "onShapeClick": "@2" } }""");

        Assert.AreEqual("slide:256/timing/interactive:1/effect:0", result.Operations[0].Created.Single().ToString());
    }

    [TestMethod]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "fade" }""", "PSA2001")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "fly", "class": "entrance", "subtype": "horizontal" }""", "PSA2002")]
    [DataRow("""{ "op": "setAnimation", "target": "@S", "effect": "appear", "class": "entrance" }""", "PSA2003")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "chartBuild": "bySeries" }""", "PSA2003")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "trigger": { "onShapeClick": "@S" } }""", "PSA2006")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "appear", "class": "entrance", "sound": { "builtInName": "Chime" } }""", "PSA2010")]
    public void AWrongRequest_HasItsCode(string batch, string code)
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, batch), code);

        Assert.HasCount(4, deck.Slide.Timing!.MainSequence.Effects);
    }

    [TestMethod]
    public void AnUnknownName_FailsTheSchema()
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "setAnimation", "target": "@1", "effect": "noSuchEffect" }"""), "PSA2001");
    }

    [TestMethod]
    public void ADryRunAndARefusedBatch_ChangeNothing()
    {
        using var deck = new AnimationViewDeck();
        string before = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();

        ApplyResult dry = AnimationOps.Run(deck, """{ "op": "setAnimation", "target": "@3", "effect": "appear", "class": "entrance" }""", dryRun: true);
        _ = AnimationOps.Refused(deck, """{ "op": "setAnimation", "target": "@3", "effect": "appear", "class": "entrance" }, { "op": "removeAnimation", "target": "@S/timing/main/effect:99" }""");

        Assert.HasCount(1, dry.Operations[0].Created);
        Assert.AreEqual(before, deck.Presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
    }
}
