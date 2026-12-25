// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

[TestClass]
public sealed class AnimationSchemaTests
{
    [TestMethod]
    [DataRow("""{ "op": "setAnimation", "target": "slide:256/shape:2", "effect": "fly", "subtype": "sideways" }""")]
    [DataRow("""{ "op": "setTransition", "slides": "all", "kind": "teleport" }""")]
    [DataRow("""{ "op": "setTransition", "slides": "all", "kind": "push", "options": { "color": "red" } }""")]
    [DataRow("""{ "op": "animateIntent", "intent": "dazzle", "target": "slide:256" }""")]
    public void UnknownNames_FailAtTheSchema(string operation)
    {
        using var deck = new AnimationViewDeck();

        CollectionAssert.Contains(AnimationOps.Refused(deck, operation), "PSA3805");
    }

    [TestMethod]
    [DataRow("""{ "op": "setAnimation", "target": "slide:256/shape:2", "effect": "floatUp" }""")]
    [DataRow("""{ "op": "setAnimation", "target": "slide:256/shape:2", "effect": { "class": "entrance", "presetId": 10 } }""")]
    [DataRow("""{ "op": "setTransition", "slides": [ "slide:256" ], "advanceAfterMs": null }""")]
    public void NamesAliasesAndNumbers_PassTheSchema(string operation)
    {
        RequestReadResult read = RequestReader.Read("{ \"ops\": [ " + operation + " ] }", OperationRegistry.Core, null);

        Assert.IsNotNull(read.Request, string.Join("; ", read.Errors));
    }

    [TestMethod]
    [DataRow("flyIn")]
    [DataRow("FLY")]
    [DataRow("fly")]
    public void ANameOrAlias_IsAcceptedWhateverItsCase(string name)
    {
        using var deck = new AnimationViewDeck();

        _ = AnimationOps.Applied(deck, "{ \"op\": \"setAnimation\", \"target\": \"@3\", \"class\": \"entrance\", \"effect\": \"" + name + "\" }");

        Assert.AreEqual(AnimationViewDeck.Named("fly").PresetId, deck.Slide.Timing!.MainSequence.Effects[^1].Preset.PresetId);
    }

    [TestMethod]
    [DataRow("fade", "entrance")]
    [DataRow("FADE", "exit")]
    [DataRow("noSuchEffect", null)]
    [DataRow("flz", "fly")]
    public void AnAmbiguousOrUnknownName_ListsCandidates(string name, string? expected)
    {
        using var deck = new AnimationViewDeck();

        ApplyResult result = AnimationOps.Run(deck, "{ \"op\": \"setAnimation\", \"target\": \"@3\", \"effect\": \"" + name + "\" }");

        Assert.AreEqual("PSA2001", result.Errors[0].Code);
        CollectionAssert.AllItemsAreNotNull((System.Collections.ICollection)result.Errors[0].Expected);
        if (expected is not null)
        {
            CollectionAssert.Contains((System.Collections.ICollection)result.Errors[0].Expected, expected);
        }
    }
}
