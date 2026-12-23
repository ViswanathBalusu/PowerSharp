// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class SetMotionPathOperationTests
{
    [TestMethod]
    public void ACustomPath_AddsAnEffectAndAPresetPathReplacesIt()
    {
        using var deck = new AnimationViewDeck();

        ApplyResult added = AnimationOps.Applied(deck, """{ "op": "setMotionPath", "target": "@3", "path": { "segments": [ { "cmd": "M", "points": [ { "x": 0, "y": 0 } ] }, { "cmd": "L", "points": [ { "x": 0.5, "y": 0.25 } ] } ] } }""");
        AnimationEffect effect = deck.Slide.Timing!.MainSequence.Effects[4];
        string custom = effect.Behaviors.OfType<AnimateMotionBehavior>().Single().Path!.ToCanonicalString();
        _ = AnimationOps.Applied(deck, """{ "op": "setMotionPath", "effect": "@S/timing/main/effect:4", "path": { "preset": "line", "direction": "down" }, "editMode": "fixed" }""");

        Assert.HasCount(1, added.Operations[0].Created);
        Assert.Contains("0.5 0.25", custom);
        AnimateMotionBehavior motion = deck.Slide.Timing!.MainSequence.Effects[4].Behaviors.OfType<AnimateMotionBehavior>().Single();
        Assert.AreNotEqual(custom, motion.Path!.ToCanonicalString());
        Assert.AreEqual(MotionPathEditMode.Fixed, motion.PathEditMode);
    }

    [TestMethod]
    [DataRow("""{ "segments": [ { "cmd": "L", "points": [ { "x": 0, "y": 0 } ] } ] }""")]
    [DataRow("""{ "segments": [ { "cmd": "M", "points": [ { "x": 11, "y": 0 } ] } ] }""")]
    [DataRow("""{ "preset": "nothing" }""")]
    public void AWrongPath_IsRefused(string path)
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, """{ "op": "setMotionPath", "target": "@3", "path": """ + path + " }"), "PSA2011");
    }
}
