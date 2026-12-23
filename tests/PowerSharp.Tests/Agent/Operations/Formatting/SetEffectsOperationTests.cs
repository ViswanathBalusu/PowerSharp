// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Formatting;

/// <summary><c>setEffects</c> (T10.16.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-412")]
public sealed class SetEffectsOperationTests
{
    [TestMethod]
    public void APresetAndParameters_AreMergedIntoTheDeclaredEffects()
    {
        Presentation deck = FormatOps.Deck();
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setEffects", "targets": [ "@S", "@G" ], "effects": { "outerShadow": "mediumShadow", "softEdge": { "radius": "3pt" } } }"""));
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setEffects", "targets": [ "@S" ], "effects": { "outerShadow": { "distance": "7pt" }, "softEdge": null } }"""));

        var effects = (EffectList)((AutoShape)FormatOps.ShapeOf(deck, "S")).Format.Effects!;
        _ = QuickEffectPresets.TryGet("mediumShadow", out EffectList? medium);
        Assert.AreEqual(medium!.OuterShadow!.Color, effects.OuterShadow!.Color);
        Assert.AreEqual(Length.FromPoints(7), effects.OuterShadow.Distance);
        Assert.IsNull(effects.SoftEdge);
        Assert.IsNotNull(((EffectList)((GroupShape)FormatOps.ShapeOf(deck, "G")).Format.Effects!).SoftEdge);
    }

    [TestMethod]
    public void MergeFalseNoneAndInherit_ReplaceTheList()
    {
        Presentation deck = FormatOps.Run("""{ "op": "setEffects", "targets": [ "@S" ], "effects": { "glow": { "radius": "5pt", "color": "accent4" } }, "merge": false }""");
        var effects = (EffectList)((AutoShape)FormatOps.ShapeOf(deck, "S")).Format.Effects!;
        Assert.AreEqual(Length.FromPoints(5), effects.Glow!.Radius);
        Assert.IsNull(effects.OuterShadow);

        Assert.AreEqual(EffectList.Empty, ((AutoShape)FormatOps.ShapeOf(FormatOps.Run("""{ "op": "setEffects", "targets": [ "@S" ], "effects": "none" }"""), "S")).Format.Effects);
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setEffects", "targets": [ "@S" ], "effects": "inherit" }"""));
        Assert.IsNull(((AutoShape)FormatOps.ShapeOf(deck, "S")).Format.Effects);
    }

    [TestMethod]
    [DataRow("""{ "op": "setEffects", "targets": [ "@T" ], "effects": "none" }""", "PSA1008", "/targets/0")]
    [DataRow("""{ "op": "setEffects", "targets": [ "@S" ], "effects": { "glow": { "radius": "-1pt" } } }""", "PSA1007", "/effects/glow/radius")]
    [DataRow("""{ "op": "setEffects", "targets": [ "@S" ], "effects": { "reflection": { "startOpacity": 2 } } }""", "PSA1007", "/effects/reflection/startOpacity")]
    [DataRow("""{ "op": "setEffects", "targets": [ "@S" ], "effects": "bigShadow" }""", "PSA3805", "/effects")]
    public void AWrongRequest_IsRefused_WithItsCode(string operation, string code, string at)
    {
        _ = FormatOps.Error(operation, code, at);
    }
}
