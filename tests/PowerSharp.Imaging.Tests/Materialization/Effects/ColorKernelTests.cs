// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization.Effects;

/// <summary>T14.15.04: the colour kernels (spec 10 section 6.14) with PowerPoint's choices switched off;
/// every expected byte is worked out by hand. <see cref="PowerPointSwatchTests"/> checks what applies by default.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-633")]
public sealed class ColorKernelTests
{
    [TestMethod]
    [DataRow(0, 200, 100, 50, true)]
    [DataRow(0, 201, 100, 50, false)]
    [DataRow(2, 202, 98, 52, true)]
    [DataRow(2, 203, 100, 50, false)]
    public void ColorChange_MatchesWithinTheTolerancePerChannel(int tolerance, int r, int g, int b, bool changed)
    {
        var effect = new ColorChangeEffect(new ColorF(200 / 255f, 100 / 255f, 50 / 255f, 1), new ColorF(0, 1, 0, 0));
        byte[] pixel = Apply(effect, (byte)r, (byte)g, (byte)b, 200, tolerance);
        CollectionAssert.AreEqual(changed ? new byte[] { 0, 255, 0, 0 } : [(byte)r, (byte)g, (byte)b, 200], pixel);
    }

    [TestMethod]
    public void ColorChange_WithoutUseAlpha_KeepsTheAlpha()
    {
        var effect = new ColorChangeEffect(new ColorF(1, 0, 0, 1), new ColorF(0, 0, 1, 0), useAlpha: false);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 77 }, Apply(effect, 255, 0, 0, 77));
    }

    [TestMethod]
    public void ColorReplaceDuotoneAndGray_FollowTheirFormulas()
    {
        // Luma of (200, 100, 50): 124.2.
        CollectionAssert.AreEqual(new byte[] { 10, 20, 30, 64 }, Apply(new ColorReplaceEffect(new ColorF(10 / 255f, 20 / 255f, 30 / 255f, 0.25f)), 200, 100, 50, 255));
        CollectionAssert.AreEqual(new byte[] { 124, 124, 124, 9 }, Apply(new GrayscaleEffect(), 200, 100, 50, 9));
        CollectionAssert.AreEqual(new byte[] { 131, 0, 124, 9 }, Apply(new DuotoneEffect(new ColorF(1, 0, 0, 1), new ColorF(0, 0, 1, 1)), 200, 100, 50, 9));
    }

    [TestMethod]
    public void Luminance_ScalesAroundTheMiddle()
    {
        // contrast 0.5: k = 2, so 2 x (200 - 127.5) + 127.5 + 25.5 = 298, 98 and -2. contrast -0.5: k = 0.5.
        CollectionAssert.AreEqual(new byte[] { 255, 98, 0, 255 }, Apply(new LuminanceEffect(0.1f, 0.5f), 200, 100, 50, 255));
        CollectionAssert.AreEqual(new byte[] { 164, 114, 89, 255 }, Apply(new LuminanceEffect(0f, -0.5f), 200, 100, 50, 255));
    }

    [TestMethod]
    public void Hsl_TurnsTheHueAndMovesSaturationAndLightnessTowardTheirEnds()
    {
        CollectionAssert.AreEqual(new byte[] { 50, 200, 100, 255 }, Apply(new HslEffect(Angle.FromDegrees(120)), 200, 100, 50, 255));
        CollectionAssert.AreEqual(new byte[] { 125, 125, 125, 255 }, Apply(new HslEffect(default, -1f), 200, 100, 50, 255));

        // Lightness of gray 100 is 100/255; half of the way to white: 100 + 0.5 x 155 = 177.5.
        CollectionAssert.AreEqual(new byte[] { 178, 178, 178, 255 }, Apply(new HslEffect(default, 0f, 0.5f), 100, 100, 100, 255));
    }

    [TestMethod]
    public void Tint_MovesTowardTheHueByTheAmountAndTheOppositeHueWhenNegative()
    {
        CollectionAssert.AreEqual(new byte[] { 250, 0, 0, 255 }, Apply(new TintEffect(default, 1f), 200, 100, 50, 255));

        // The opposite of red is cyan, with the lightness 125: (0, 250, 250).
        CollectionAssert.AreEqual(new byte[] { 0, 250, 250, 255 }, Apply(new TintEffect(default, -1f), 200, 100, 50, 255));
    }

    private static byte[] Apply(ImageEffect effect, byte r, byte g, byte b, byte a, int tolerance = 0)
    {
        var image = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        Span<byte> row = image.GetRowSpan(0);
        (row[0], row[1], row[2], row[3]) = (r, g, b, a);
        using RasterImage result = ImageEffectKernels.Apply([effect], image, EffectContext.None with { ColorChangeTolerance = tolerance, FollowPowerPoint = false }, CancellationToken.None);
        return result.GetRowSpan(0)[..4].ToArray();
    }
}
