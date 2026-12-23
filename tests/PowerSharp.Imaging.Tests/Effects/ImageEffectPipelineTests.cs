// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Tests.Materialization;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Effects;

/// <summary>The pipeline of image effects (T10.11.01): the order, the rounding between two effects and cancellation.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-168")]
[Requirement("FR-FMT-172")]
public sealed class ImageEffectPipelineTests
{
    [TestMethod]
    public void Effects_ApplyInTheirOrder()
    {
        var replace = new ColorReplaceEffect(new ColorF(1, 0, 0, 1));
        var gray = new GrayscaleEffect();

        // Luma of red: 0.299 x 255 = 76.2.
        CollectionAssert.AreEqual(new byte[] { 76, 76, 76, 255 }, ApplyToPixel([replace, gray]));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, ApplyToPixel([gray, replace]));
    }

    [TestMethod]
    public void EveryEffect_WorksOnTheRoundedPixelsOfTheOneBefore()
    {
        const int Size = 32;
        const double Amount = 0.7;
        using RasterImage noise = MaterializerPipelineTests.Noise(Size, Size);
        byte[] expected = ImageEffectGoldenTests.Copy(noise);
        for (int i = 0; i < expected.Length; i += 4)
        {
            // Grayscale, then opacity twice, in decimal arithmetic and rounded half to even after each step.
            decimal luma = ((0.299m * expected[i]) + (0.587m * expected[i + 1]) + (0.114m * expected[i + 2]));
            byte value = (byte)Math.Round(luma, MidpointRounding.ToEven);
            (expected[i], expected[i + 1], expected[i + 2]) = (value, value, value);
            double once = Math.Round(expected[i + 3] * (double)(float)Amount, MidpointRounding.ToEven);
            expected[i + 3] = (byte)Math.Round(once * (float)Amount, MidpointRounding.ToEven);
        }

        var opacity = new AlphaModulateFixedEffect((float)Amount);
        EffectContext context = EffectContext.None with { FollowPowerPoint = false };
        using RasterImage result = ImageEffectKernels.Apply([new GrayscaleEffect(), opacity, opacity], ImageEffectGoldenTests.Clone(noise), context, CancellationToken.None);

        CollectionAssert.AreEqual(expected, ImageEffectGoldenTests.Copy(result));
    }

    [TestMethod]
    [Requirement("FR-FMT-304")]
    public void Cancellation_StopsBetweenTwoEffects()
    {
        using var source = new CancellationTokenSource();
        int asked = 0;
        EffectContext context = EffectContext.None with
        {
            OverlayPaint = (_, _) =>
            {
                asked++;
                source.Cancel();
                return null;
            },
        };
        var overlay = new FillOverlayImageEffect(new PaintId(0), BlendMode.Multiply);

        _ = Assert.ThrowsExactly<OperationCanceledException>(
            () => ImageEffectKernels.Apply([overlay, new GrayscaleEffect(), overlay], RasterImage.Create(4, 4, PixelFormat.Rgba32), context, source.Token));

        Assert.AreEqual(1, asked);
    }

    private static byte[] ApplyToPixel(ImageEffect[] effects)
    {
        var image = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        ((Span<byte>)[200, 100, 50, 255]).CopyTo(image.GetRowSpan(0));
        using RasterImage result = ImageEffectKernels.Apply(effects, image, EffectContext.None with { FollowPowerPoint = false }, CancellationToken.None);
        return result.GetRowSpan(0)[..4].ToArray();
    }
}
