// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Formatting;

/// <summary><c>setImageEffects</c> (T10.18.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-415")]
[Requirement("TR-FMT-012")]
public sealed class SetImageEffectsOperationTests
{
    [TestMethod]
    public void APreset_ReplacesTheChain_AndAppendAddsToIt()
    {
        Presentation deck = FormatOps.Run("""{ "op": "setImageEffects", "targets": [ "@P" ], "preset": "blackAndWhite50" }""");
        CollectionAssert.AreEqual(new ImageEffect[] { new BiLevelEffect(Ratio.FromPercent(50)) }, Effects(deck));

        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setImageEffects", "targets": [ "@P" ], "effects": { "type": "grayscale" }, "append": true }"""));
        CollectionAssert.AreEqual(new ImageEffect[] { new BiLevelEffect(Ratio.FromPercent(50)), new GrayscaleEffect() }, Effects(deck));

        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setImageEffects", "targets": [ "@P" ], "effects": "none" }"""));
        Assert.IsEmpty(Effects(deck));
    }

    [TestMethod]
    public void AShapeWithAPictureFill_TakesImageEffects()
    {
        Presentation deck = FormatOps.Deck();
        var shape = (AutoShape)FormatOps.ShapeOf(deck, "S");
        shape.Format.Fill = ((PictureFrame)FormatOps.ShapeOf(deck, "P")).Fill;

        ApplyResult result = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setImageEffects", "targets": [ "@S" ], "preset": "grayscale" }"""));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual(new GrayscaleEffect(), ((PictureFill)shape.Format.Fill!).Blip.Effects.Single());
        Assert.IsEmpty(Effects(deck));
    }

    [TestMethod]
    [DataRow("""{ "op": "setImageEffects", "targets": [ "@S" ], "preset": "grayscale" }""", "PSA1008", "/targets/0")]
    [DataRow("""{ "op": "setImageEffects", "targets": [ "@P" ], "preset": "neon" }""", "PSA1014", "/preset")]
    [DataRow("""{ "op": "setImageEffects", "targets": [ "@P" ] }""", "PSA3805", "")]
    [DataRow("""{ "op": "setImageEffects", "targets": [ "@P" ], "preset": "sepia", "effects": "none" }""", "PSA3805", "/preset")]
    public void AWrongRequest_IsRefused_WithItsCode(string operation, string code, string at)
    {
        _ = FormatOps.Error(operation, code, at);
    }

    private static ImageEffect[] Effects(Presentation deck)
    {
        return [.. ((PictureFrame)FormatOps.ShapeOf(deck, "P")).Fill.Blip.Effects];
    }
}
