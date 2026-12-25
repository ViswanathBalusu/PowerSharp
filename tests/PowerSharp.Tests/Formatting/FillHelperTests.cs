// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>The construction helpers and the theme gradients (T10.06.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-FMT-005")]
[Requirement("FR-FMT-028")]
public sealed class FillHelperTests
{
    [TestMethod]
    public void ThemeGradient_GoesFromALightTintToADarkShadeOfTheSlot()
    {
        GradientFill fill = Fill.ThemeGradient(SchemeColor.Accent2, Angle.Quarter);

        Assert.AreEqual("0 50000 100000", string.Join(' ', fill.Stops.Select(static stop => stop.Position.Units)));
        Assert.IsTrue(fill.Stops.All(static stop => stop.Color.Scheme == SchemeColor.Accent2));
        CollectionAssert.AreEqual(
            new[] { ColorTransform.LuminanceModulation(new Ratio(40_000)), ColorTransform.LuminanceOffset(new Ratio(60_000)) },
            fill.Stops[0].Color.Transforms.ToArray());
        Assert.IsEmpty(fill.Stops[1].Color.Transforms);
        CollectionAssert.AreEqual(new[] { ColorTransform.LuminanceModulation(new Ratio(75_000)) }, fill.Stops[2].Color.Transforms.ToArray());
        Assert.AreEqual(Angle.Quarter, ((LinearShading)fill.Shading!).Angle);
    }

    [TestMethod]
    public void DarkToLight_ReversesTheColorsButNotThePositions_AndAFocusGivesAPathGradient()
    {
        GradientFill fill = Fill.ThemeGradient(SchemeColor.Accent1, GradientFocus.Center, ThemeGradientVariation.DarkToLight);

        Assert.HasCount(1, fill.Stops[0].Color.Transforms);
        Assert.HasCount(2, fill.Stops[2].Color.Transforms);
        Assert.AreEqual(0, fill.Stops[0].Position.Units);
        Assert.AreEqual(PathShadeKind.Circle, ((PathShading)fill.Shading!).Kind);
    }

    [TestMethod]
    public void TheRecordHelpers_MakeTheRecords()
    {
        Assert.AreEqual(ColorSpec.FromSrgb(1, 2, 3), Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)).Color);
        Assert.AreEqual(PresetPattern.Cross, Fill.Pattern(PresetPattern.Cross, ColorSpec.FromSrgb(1, 2, 3), ColorSpec.FromSrgb(4, 5, 6)).Pattern);
        Assert.AreEqual(Length.FromPoints(2), LineProperties.Solid(ColorSpec.FromSrgb(1, 2, 3), Length.FromPoints(2)).Width);
    }
}
