// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class AnimateIntentOperationTests
{
    [TestMethod]
    [DataRow("revealBulletsOneByOne", "@3", "fade")]
    [DataRow("focusThenDim", "@3", "fade")]
    [DataRow("emphasizeShape", "@3", "flashBulb")]
    [DataRow("fadeEverythingIn", "@S", "fade")]
    public void AnIntent_ExpandsIntoSetAnimationOperations(string intent, string target, string preset)
    {
        using var deck = new AnimationViewDeck();
        string batch = "{ \"op\": \"animateIntent\", \"intent\": \"" + intent + "\", \"target\": \"" + target + "\" }";

        ApplyResult dry = AnimationOps.Run(deck, batch, dryRun: true);
        ApplyResult real = AnimationOps.Applied(deck, batch);

        Assert.AreEqual(dry.Operations[0].Data!.Value.GetRawText(), real.Operations[0].Data!.Value.GetRawText());
        Assert.AreEqual(1, real.Operations[0].Data!.Value.GetProperty("intentTableVersion").GetInt32());
        Assert.AreEqual("setAnimation", real.Operations[0].Data!.Value.GetProperty("expansion")[0].GetProperty("op").GetString());
        Assert.IsNotEmpty(real.Operations[0].Created);
        Assert.AreEqual(EffectPresets.FindByName(preset)!.Key.PresetId, deck.Slide.Timing!.MainSequence.Effects[^1].Preset.PresetId);
    }

    [TestMethod]
    [DataRow("noSuchIntent", "@S", "PSA3805")]
    [DataRow("introduceTitle", "@S", "PSA2003")]
    [DataRow("buildChartBySeries", "@S", "PSA2003")]
    [DataRow("sequenceSmartArtNodes", "@S", "PSA2003")]
    public void AWrongIntent_HasItsCode(string intent, string target, string code)
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Run(deck, "{ \"op\": \"animateIntent\", \"intent\": \"" + intent + "\", \"target\": \"" + target + "\" }");

        Assert.AreNotEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual(code, result.Errors[0].Code, string.Join("; ", result.Errors.Select(static one => one.Message)));
    }
}
