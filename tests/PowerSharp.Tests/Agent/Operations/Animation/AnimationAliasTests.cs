// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

/// <summary>Batch aliases in the refs of animation operations (FR-AIX-035); <see cref="OperationAliasTests"/> runs every operation with them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-035")]
public sealed class AnimationAliasTests
{
    [TestMethod]
    [DataRow("""{ "op": "setAnimation", "target": "$x", "effect": "fade", "class": "entrance" }""", "/ops/0/target")]
    [DataRow("""{ "op": "setAnimation", "target": "@1", "effect": "fade", "class": "entrance", "trigger": { "onShapeClick": "$x" } }""", "/ops/0/trigger/onShapeClick")]
    [DataRow("""{ "op": "removeAnimation", "target": "$x/timing/main/effect:0" }""", "/ops/0/target")]
    [DataRow("""{ "op": "removeAnimation", "target": "@S/timing/main/effect:0", "expectTarget": "$x" }""", "/ops/0/expectTarget")]
    [DataRow("""{ "op": "moveAnimation", "effect": "$x/timing/main/effect:0", "toIndex": 0 }""", "/ops/0/effect")]
    [DataRow("""{ "op": "moveAnimation", "effect": "@S/timing/main/effect:0", "after": "$x/timing/main/effect:1" }""", "/ops/0/after")]
    [DataRow("""{ "op": "setAnimationTiming", "effect": "$x/timing/main/effect:0", "durationMs": 750 }""", "/ops/0/effect")]
    [DataRow("""{ "op": "setTextBuild", "effect": "$x/timing/main/effect:0", "build": "byLevel" }""", "/ops/0/effect")]
    [DataRow("""{ "op": "setMotionPath", "target": "$x", "path": { "preset": "line", "direction": "down" } }""", "/ops/0/target")]
    [DataRow("""{ "op": "setMotionPath", "effect": "$x/timing/main/effect:0", "path": { "preset": "line", "direction": "down" } }""", "/ops/0/effect")]
    public void UnknownAlias_IsNamedAtItsPlace(string batch, string place)
    {
        using var deck = new AnimationViewDeck();
        OpError error = AnimationOps.Run(deck, batch).Errors.Single();
        Assert.AreEqual((PsaCodes.InvalidAlias, place), (error.Code, error.JsonPointer));
    }

    // The case that showed the fault: a shape that the batch adds, then animates.
    [TestMethod]
    public void ShapeOfTheBatch_IsAnimated()
    {
        using var deck = new AnimationViewDeck();
        ApplyResult result = AnimationOps.Applied(
            deck,
            """
            { "op": "addShape", "parent": "@S", "kind": "autoShape", "preset": "rect", "bounds": { "x": 0, "y": 0, "width": 900000, "height": 500000 }, "as": "x" },
            { "op": "setAnimation", "target": "$x", "effect": "fade", "class": "entrance" }
            """);
        Assert.HasCount(1, result.Operations[1].Created);
    }
}
