// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Formatting;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary><c>ImageEffectSpec</c> of spec 10 section 12.3: the sixteen editable image effects (T10.18.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-415")]
public sealed class ImageEffectSpecJsonTests
{
    private const string Chain = """
        [ { "type": "alphaBiLevel", "threshold": 0.5 }, { "type": "alphaCeiling" }, { "type": "alphaFloor" }, { "type": "alphaInverse" },
          { "type": "alphaModulateFixed", "amount": 0.4 }, { "type": "alphaReplace", "alpha": 0.25 }, { "type": "biLevel", "threshold": 0.75 },
          { "type": "blur", "radius": "3pt", "grow": false }, { "type": "colorChange", "from": "#FF0000", "to": "#00FF00", "useAlpha": false },
          { "type": "colorReplace", "color": "accent2" }, { "type": "duotone", "color1": "#000000", "color2": "accent1" },
          { "type": "fillOverlay", "fill": "#112233", "blend": "screen" }, { "type": "grayscale" },
          { "type": "hsl", "hue": 90, "saturation": -0.5, "luminance": 0.1 }, { "type": "luminance", "brightness": 0.2, "contrast": -0.3 },
          { "type": "tint", "hue": -90, "amount": 0.6 } ]
        """;

    [TestMethod]
    public void EveryType_BecomesItsRecord_InChainOrder()
    {
        Presentation deck = FormatOps.Deck();
        ApplyResult result = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setImageEffects", "targets": [ "@P" ], "effects": """ + Chain + " }"));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));

        ImageEffect[] effects = [.. ((PictureFrame)FormatOps.ShapeOf(deck, "P")).Fill.Blip.Effects];

        Assert.AreEqual(16, effects.Length);
        Assert.AreEqual(new AlphaBiLevelEffect(Ratio.FromPercent(50)), effects[0]);
        Assert.AreEqual(new AlphaModulateFixedEffect(Ratio.FromPercent(40)), effects[4]);
        Assert.AreEqual(new AlphaReplaceEffect(Ratio.FromPercent(25)), effects[5]);
        Assert.AreEqual(new BiLevelEffect(Ratio.FromPercent(75)), effects[6]);
        Assert.AreEqual(new BlurImageEffect(Length.FromPoints(3), false), effects[7]);
        Assert.AreEqual(new ColorChangeEffect(ColorSpec.FromSrgb(255, 0, 0), ColorSpec.FromSrgb(0, 255, 0), false), effects[8]);
        Assert.AreEqual(new ColorReplaceEffect(ColorSpec.FromScheme(SchemeColor.Accent2)), effects[9]);
        Assert.AreEqual(new DuotoneEffect(ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromScheme(SchemeColor.Accent1)), effects[10]);
        Assert.AreEqual(new FillOverlayImageEffect(new SolidFill(ColorSpec.FromSrgb(0x11, 0x22, 0x33)), BlendMode.Screen), effects[11]);
        Assert.AreEqual(new HslEffect(Angle.FromDegrees(90), Ratio.FromPercent(-50), Ratio.FromPercent(10)), effects[13]);
        Assert.AreEqual(new LuminanceEffect(Ratio.FromPercent(20), Ratio.FromPercent(-30)), effects[14]);
        Assert.AreEqual(new TintEffect(Angle.FromDegrees(270), Ratio.FromPercent(60)), effects[15]);
    }

    [TestMethod]
    [DataRow("""{ "type": "alphaModulate" }""", "PSA1009", "/effects/type")]
    [DataRow("""{ "type": "artisticBlur" }""", "PSA1009", "/effects/type")]
    [DataRow("""{ "type": "brightnessContrast" }""", "PSA1009", "/effects/type")]
    [DataRow("""{ "type": "sparkle" }""", "PSA1014", "/effects/type")]
    [DataRow("""{ "type": "grayscale", "amount": 1 }""", "PSA1014", "/effects/type")]
    [DataRow("""{ "type": "biLevel", "threshold": 2 }""", "PSA1007", "/effects/threshold")]
    [DataRow("""{ "type": "duotone", "color1": "#000000" }""", "PSA3805", "/effects")]
    [DataRow("""[ { "type": "grayscale" }, { "type": "biLevel" } ]""", "PSA3805", "/effects/1")]
    [DataRow("""[]""", "PSA3806", "/effects")]
    public void AWrongEffect_IsRefused_WithItsCode(string effects, string code, string at)
    {
        _ = FormatOps.Error("""{ "op": "setImageEffects", "targets": [ "@P" ], "effects": """ + effects + " }", code, at);
    }
}
