// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>Shadows (T22.09.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShadowMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-143")]
    public void OffsetShadow_IsAnOuterShadow()
    {
        // Offsets of 3 and 4 points: a distance of 5 points at atan(4 / 3) = 53.130102 degrees.
        OuterShadow shadow = Map((0x0205, 38100), (0x0206, 50800), (0x0201, 0xFF), (0x0204, 0x8000), (0x021C, 12700))!;

        Assert.AreEqual(ColorSpec.FromSrgb(255, 0, 0).AddTransform(ColorTransform.Alpha(new Ratio(50000))), shadow.Color);
        Assert.AreEqual(63500, shadow.Distance.Emu);
        Assert.AreEqual(3187806, shadow.Direction.Units);
        Assert.AreEqual(12700, shadow.BlurRadius.Emu);
        Assert.AreEqual(Ratio.One, shadow.ScaleX);
        Assert.AreEqual(RectAlignment.Center, shadow.Alignment);
        Assert.AreEqual(false, shadow.RotateWithShape);
    }

    [TestMethod]
    [Requirement("FR-PPT-143")]
    public void Defaults_AreTwoPointsOfGray()
    {
        OuterShadow shadow = Map()!;

        Assert.AreEqual(ColorSpec.FromSrgb(0x80, 0x80, 0x80), shadow.Color);
        Assert.AreEqual(35921, shadow.Distance.Emu);
        Assert.AreEqual(2700000, shadow.Direction.Units);
    }

    [TestMethod]
    [Requirement("FR-PPT-143")]
    [DataRow(0, null, false)]
    [DataRow(1, "shadow.legacyType", false)]
    [DataRow(2, "shadow.legacyType", false)]
    [DataRow(3, "shadow.legacyType", true)]
    [DataRow(4, "shadow.legacyType", false)]
    [DataRow(5, "shadow.legacyType", false)]
    public void EachType_IsAnOuterShadow_ReportedWhenApproximated(int type, string? feature, bool rotates)
    {
        var fixture = F.Load(F.Shape(1, (0x0200, type), (0x023F, 0x00020002)));

        Assert.AreEqual(rotates, ((EffectList)((AutoShape)fixture.Shapes[0]).Format.Effects!).OuterShadow!.RotateWithShape);
        Assert.AreEqual(feature, fixture.Report.Losses.SingleOrDefault()?.Feature);
    }

    [TestMethod]
    [Requirement("FR-PPT-143")]
    public void UnknownType_IsNoShadow()
    {
        Assert.IsNull(ShadowMapper.Map(F.Format(1, false, (0x0200, 6), (0x023F, 0x00020002)), out _));
        Assert.IsNull(ShadowMapper.Map(F.Format(1, false, (0x0200, 0)), out _));
    }

    [TestMethod]
    [Requirement("FR-PPT-143")]
    public void PerspectiveMatrix_IsScaleSkewAndOrigin()
    {
        // Half as high, and leaning by the ratio of the skew 0.5 to the horizontal scale 1: atan 0.5 = 26.565051 degrees.
        OuterShadow shadow = Map((0x0200, 3), (0x0209, 0x10000), (0x020A, 0x8000), (0x020C, 0x8000), (0x0210, 0x8000), (0x0211, 0x8000))!;

        Assert.AreEqual(50000, shadow.ScaleY.Units);
        Assert.AreEqual(1593903, shadow.SkewX.Units);
        Assert.AreEqual(0, shadow.SkewY.Units);
        Assert.AreEqual(RectAlignment.BottomRight, shadow.Alignment);
    }

    [TestMethod]
    [Requirement("FR-PPT-140")]
    public void Placeholder_CanTurnTheShadowOff()
    {
        Assert.IsNull(ShadowMapper.Map(F.Format(1, true), out _));
        Assert.AreEqual(EffectList.Empty, ShadowMapper.Map(F.Format(1, true, (0x023F, 0x00020000)), out _));
    }

    private static OuterShadow? Map(params (ushort Id, object Value)[] properties)
    {
        return ShadowMapper.Map(F.Format(1, false, [.. properties, (0x023F, 0x00020002)]), out _)?.OuterShadow;
    }
}
