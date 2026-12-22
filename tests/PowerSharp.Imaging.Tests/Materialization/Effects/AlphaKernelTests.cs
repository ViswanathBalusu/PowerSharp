// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization.Effects;

/// <summary>T14.15.03: the alpha and bi-level kernels (spec 10 section 6.14); every expected byte is worked out by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-633")]
public sealed class AlphaKernelTests
{
    // Alpha 0, 1, 127, 128, 254 and 255 of the colour (200, 100, 50), whose luma is 124.2.
    private static readonly byte[] s_alphas = [0, 1, 127, 128, 254, 255];

    [TestMethod]
    public void AlphaBiLevel_KeepsAllOrNothingAtTheThreshold()
    {
        CheckAlpha(new AlphaBiLevelEffect(0.5f), 0, 0, 0, 255, 255, 255);
    }

    [TestMethod]
    public void AlphaCeiling_AndFloor_Saturate()
    {
        CheckAlpha(new AlphaCeilingEffect(), 0, 255, 255, 255, 255, 255);
        CheckAlpha(new AlphaFloorEffect(), 0, 0, 0, 0, 0, 255);
    }

    [TestMethod]
    public void AlphaInverse_ReversesAlphaAndTakesItsColor()
    {
        CheckAlpha(new AlphaInverseEffect(), 255, 254, 128, 127, 1, 0);
        byte[] pixel = Apply(new AlphaInverseEffect(new ColorF(0, 1, 0, 1)), 200, 100, 50, 255);
        CollectionAssert.AreEqual(new byte[] { 0, 255, 0, 0 }, pixel);
    }

    [TestMethod]
    public void AlphaModulateFixed_MultipliesAndClamps_AndReplaceSets()
    {
        // 0.5 x 1, 127, 128, 254, 255 = 0.5, 63.5, 64, 127, 127.5, rounded half to even.
        CheckAlpha(new AlphaModulateFixedEffect(0.5f), 0, 0, 64, 64, 127, 128);
        CheckAlpha(new AlphaModulateFixedEffect(4f), 0, 4, 255, 255, 255, 255);
        CheckAlpha(new AlphaReplaceEffect(0.2f), 51, 51, 51, 51, 51, 51);
    }

    [TestMethod]
    public void AlphaModulate_MultipliesByTheAlphaOfItsContainer()
    {
        // The container halves the alpha; the result is the alpha times itself halved: 255 x 128 / 255 = 128 for the last.
        CheckAlpha(new AlphaModulateEffect(ImageEffectChain.Create(new AlphaModulateFixedEffect(0.5f))), 0, 0, 32, 32, 127, 128);
    }

    [TestMethod]
    public void BiLevel_IsWhiteFromTheThresholdAndKeepsAlpha()
    {
        // The luma 124.2 / 255 = 0.487.
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 40 }, Apply(new BiLevelEffect(0.48f), 200, 100, 50, 40));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 40 }, Apply(new BiLevelEffect(0.49f), 200, 100, 50, 40));
    }

    private static void CheckAlpha(ImageEffect effect, params int[] expected)
    {
        for (int i = 0; i < s_alphas.Length; i++)
        {
            byte[] pixel = Apply(effect, 200, 100, 50, s_alphas[i]);
            Assert.AreEqual(expected[i], pixel[3], $"alpha {s_alphas[i]}");
        }
    }

    private static byte[] Apply(ImageEffect effect, byte r, byte g, byte b, byte a)
    {
        var image = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        Span<byte> row = image.GetRowSpan(0);
        (row[0], row[1], row[2], row[3]) = (r, g, b, a);
        using RasterImage result = ImageEffectKernels.Apply([effect], image, EffectContext.None with { FollowPowerPoint = false }, CancellationToken.None);
        return result.GetRowSpan(0)[..4].ToArray();
    }
}
