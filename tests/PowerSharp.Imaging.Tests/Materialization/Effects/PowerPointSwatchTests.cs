// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization.Effects;

/// <summary>
/// T14.15.04, TR-IMG-019: the kernels against swatches that PowerPoint 16.0 build 20625 exported. The numbers are PowerPoint's: a picture of colour
/// swatches with the effect in its blip, exported as PNG over white and over black. None of these swatches and, where there is one, none of
/// these parameters took part in deriving the formulas.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-633")]
public sealed class PowerPointSwatchTests
{
    // Pairs of the colour of the picture and the colour PowerPoint drew.
    private static IEnumerable<object[]> Opaque()
    {
        yield return ["grayscl", new GrayscaleEffect(), new int[] { 0xC27003, 0x797979, 0xD19B45, 0xA0A0A0, 0x6D419E, 0x515151, 0xD0CD62, 0xC5C5C5, 0xD67D80, 0x909090, 0x244C65, 0x454545 }];
        yield return ["duotone", new DuotoneEffect(Color(0x400080), Color(0xC0FFC0)), new int[] { 0xC27003, 0x7D799E, 0xD19B45, 0x90A0A8, 0x6D419E, 0x695194, 0xD0CD62, 0xA3C5B1, 0xD67D80, 0x8890A4, 0x244C65, 0x634591 }];
        yield return ["biLevel 50%", new BiLevelEffect(0.5f), new int[] { 0xC27003, 0x000000, 0xD19B45, 0xFFFFFF, 0x6D419E, 0x000000, 0xD0CD62, 0xFFFFFF, 0xD67D80, 0xFFFFFF, 0x244C65, 0x000000 }];
        yield return ["lum +15% +55%", new LuminanceEffect(0.15f, 0.55f), new int[] { 0xC27003, 0xFF9A00, 0xD19B45, 0xFFFA3B, 0x6D419E, 0x9432FF, 0xD0CD62, 0xFFFF7B, 0xD67D80, 0xFFB7BE, 0x244C65, 0x004A82 }];
        yield return ["lum -33% -66%", new LuminanceEffect(-0.33f, -0.66f), new int[] { 0xC27003, 0x5D411C, 0xD19B45, 0x625033, 0x6D419E, 0x403151, 0xD0CD62, 0x62613D, 0xD67D80, 0x644647, 0x244C65, 0x28353E }];
        yield return ["lum +25% +75%", new LuminanceEffect(0.25f, 0.75f), new int[] { 0xC27003, 0xFFE000, 0xD19B45, 0xFFFF34, 0x6D419E, 0xD424FF, 0xD0CD62, 0xFFFFA8, 0xD67D80, 0xFFFFFF, 0x244C65, 0x0050B4 }];
        yield return ["tint 45 degrees 60%", new TintEffect(Angle.FromDegrees(45), 0.6f), new int[] { 0xC27003, 0xC28503, 0xD19B45, 0xD1A745, 0x6D419E, 0x9E4151, 0xD0CD62, 0xD0BD62, 0xD67D80, 0xD7A47D, 0x244C65, 0x336424 }];
        yield return ["tint 45 degrees -33%", new TintEffect(Angle.FromDegrees(45), -0.33f), new int[] { 0xC27003, 0xC26303, 0xD19B45, 0xD19645, 0x6D419E, 0x415C9E, 0xD0CD62, 0xCDD062, 0xD67D80, 0xD77D98, 0x244C65, 0x332464 }];
        yield return ["hsl 90 40% 20%", new HslEffect(Angle.FromDegrees(90), 0.4f, 0.2f), new int[] { 0xC27003, 0x202F21, 0xD19B45, 0x313E33, 0x6D419E, 0x312828, 0xD0CD62, 0x36433D, 0xD67D80, 0x444B3D, 0x244C65, 0x1D181D }];
        yield return ["hsl 150 30% 70%", new HslEffect(Angle.FromDegrees(150), 0.3f, 0.7f), new int[] { 0xC27003, 0x0A2D30, 0xD19B45, 0x18363A, 0x6D419E, 0x2B2B17, 0xD0CD62, 0x1D2F3F, 0xD67D80, 0x214532, 0x244C65, 0x1B0E10 }];
        yield return ["hsl 0 0% 0%", new HslEffect(), new int[] { 0xC27003, 0x000000, 0xD19B45, 0x000000, 0x6D419E, 0x000000, 0xD0CD62, 0x000000, 0xD67D80, 0x000000, 0x244C65, 0x000000 }];
    }

    // Triples of the colour of the picture with its alpha, the colour drawn over white and the colour drawn over black.
    private static IEnumerable<object[]> Translucent()
    {
        yield return ["alphainv", new AlphaInverseEffect(), new long[] { 0xFF000001, 0x010101, 0x000000, 0x285AC8E6, 0xE6E6E6, 0x000000, 0x32D036B4, 0xB4B4B4, 0x000000, 0xFD3D56DD, 0xDDDDDD, 0x000000 }];
        yield return ["alphainvc", new AlphaInverseEffect(Color(0x3CB371)), new long[] { 0xFF000001, 0x3DB372, 0x3CB271, 0x285AC8E6, 0xECF8F1, 0x06120B, 0x32D036B4, 0xC6E9D5, 0x123521, 0xFD3D56DD, 0xE5F5EC, 0x08180F }];
        yield return ["aceil", new AlphaCeilingEffect(), new long[] { 0x285AC801, 0x0000FF, 0x0000FF, 0x285AC810, 0x2F5FCF, 0x2F5FCF, 0x9B9AF0E7, 0x9A9AEF, 0x9A9AEF, 0xDFE69B3D, 0xDDE59A, 0xDDE59A }];
        yield return ["clrrepl50", new ColorReplaceEffect(Color(0xFF8000, 0.5f)), new long[] { 0xFFFFFF01, 0xFFFFFE, 0x010100, 0x285AC8E6, 0xFF8C19, 0xE67300, 0x32D036B4, 0xFFA54B, 0xB45A00, 0xFD3D56DD, 0xFF9122, 0xDD6F00 }];
        yield return ["amod150", new AlphaModulateFixedEffect(1.5f), new long[] { 0xFFFFFF01, 0xFFFFFF, 0x010101, 0x285AC8E6, 0x3D6ACD, 0x2451B4, 0x32D036B4, 0x6EDE71, 0x239326, 0xFD3D56DD, 0xFD576D, 0xDB354B }];
        yield return ["arepl40", new AlphaReplaceEffect(0.4f), new long[] { 0xFF000000, 0x999999, 0x000000, 0x285AC8C8, 0xA9BDE9, 0x102450, 0x32D036B4, 0xADECAE, 0x145315, 0xFD3D56DD, 0xFEB1BB, 0x651822 }];
        yield return ["bilevel-a", new BiLevelEffect(0.5f), new long[] { 0x80808010, 0xEFEFEF, 0x000000, 0x808080C0, 0x3F3F3F, 0x000000, 0xD98789B5, 0xFFFFFF, 0xB5B5B5, 0xDFD60D85, 0xFFFFFF, 0x858585 }];
        yield return ["cc6", new ColorChangeEffect(Color(0x6496C8), Color(0xFF0000, 0.5f)), new long[] { 0x6496C8FF, 0xFF7F7F, 0x800000, 0x6596C8FF, 0xFF7F7F, 0x800000, 0x6696C8FF, 0x6696C8, 0x6696C8, 0x6496C8FE, 0xFF7F7F, 0x800000, 0x6596C8FE, 0xFF7F7F, 0x800000, 0x6496C880, 0xB1CAE3, 0x324B64 }];
        yield return ["cc8", new ColorChangeEffect(Color(0x0AC81E), Color(0xFFFF00), useAlpha: false), new long[] { 0x0AC81EFF, 0xFFFF00, 0xFFFF00, 0x0BC81EFF, 0x0BC81E, 0x0BC81E, 0x0CC81EFF, 0x0CC81E, 0x0CC81E, 0x0AC81EFE, 0x0BC71F, 0x0AC61E, 0x0BC81EFE, 0x0CC71F, 0x0BC61E, 0x0AC81E80, 0x84E38E, 0x05640F }];
    }

    [TestMethod]
    [DynamicData(nameof(Opaque))]
    public void OpaqueSwatches_AreDrawnAsPowerPointDrawsThem(string name, ImageEffect effect, int[] pairs)
    {
        for (int i = 0; i < pairs.Length; i += 2)
        {
            byte[] pixel = Apply(effect, (byte)(pairs[i] >> 16), (byte)(pairs[i] >> 8), (byte)pairs[i], 255);
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual((byte)(pairs[i + 1] >> (16 - (8 * c))), pixel[c], 1, $"{name}: swatch {pairs[i]:X6}, channel {c}");
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Translucent))]
    public void TranslucentSwatches_CompositeAsPowerPointDrawsThem(string name, ImageEffect effect, long[] triples)
    {
        for (int i = 0; i < triples.Length; i += 3)
        {
            long source = triples[i];
            byte[] pixel = Apply(effect, (byte)(source >> 24), (byte)(source >> 16), (byte)(source >> 8), (byte)source);
            CheckComposite(pixel, triples[i + 1], triples[i + 2], $"{name}: swatch {source:X8}");
        }
    }

    [TestMethod]
    [DataRow(0xC27003, 0x2E3D03, 0xD19B45, 0x31553C, 0x6D419E, 0x1A2488, BlendMode.Multiply)]
    [DataRow(0xC27003, 0xA17B05, 0xD19B45, 0xB8A477, 0x6D419E, 0x3347E4, BlendMode.Overlay)]
    public void FillOverlay_BlendsAnOpaquePaint(int first, int firstDrawn, int second, int secondDrawn, int third, int thirdDrawn, BlendMode mode)
    {
        foreach ((int source, int drawn) in new[] { (first, firstDrawn), (second, secondDrawn), (third, thirdDrawn) })
        {
            byte[] pixel = Overlay(source << 8 | 255, mode, 0x3C, 0x8C, 0xDC, 255);
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual((byte)(drawn >> (16 - (8 * c))), pixel[c], 1, $"{source:X6}, channel {c}");
            }
        }
    }

    // A paint of #C8641E at 70% (alpha 179) over swatches that are almost transparent: PowerPoint shows the paint there.
    [TestMethod]
    [DataRow(BlendMode.Multiply, 0xFF000002L, 0xD78F5FL, 0x8C4414L, 0x06F6235BL, 0x8B8F42L, 0x5A5E11L)]
    [DataRow(BlendMode.Screen, 0xFF000002L, 0xD78F5FL, 0x8C4414L, 0x06F6235BL, 0xBCB54FL, 0x8B841EL)]
    [DataRow(BlendMode.Darken, 0xFF000002L, 0xD78F5FL, 0x8C4414L, 0x06F6235BL, 0x8B9048L, 0x5A5F17L)]
    [DataRow(BlendMode.Lighten, 0xFF000002L, 0xD78F5FL, 0x8C4414L, 0x06F6235BL, 0xBCB448L, 0x8B8317L)]
    public void FillOverlay_PaintsOverTranslucentPixels(BlendMode mode, long first, long firstWhite, long firstBlack, long second, long secondWhite, long secondBlack)
    {
        CheckComposite(Overlay((int)first, mode, 200, 100, 30, 179), firstWhite, firstBlack, "first");
        CheckComposite(Overlay((int)second, mode, 200, 100, 30, 179), secondWhite, secondBlack, "second");
    }

    [TestMethod]
    public void SwitchedOff_TheFormulasOfTheSpecificationApply()
    {
        var image = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        Span<byte> row = image.GetRowSpan(0);
        (row[0], row[1], row[2], row[3]) = (200, 100, 50, 255);
        using RasterImage result = ImageEffectKernels.Apply([new GrayscaleEffect()], image, EffectContext.None with { FollowPowerPoint = false }, CancellationToken.None);

        // 0.299 x 200 + 0.587 x 100 + 0.114 x 50 = 124.2.
        CollectionAssert.AreEqual(new byte[] { 124, 124, 124, 255 }, result.GetRowSpan(0)[..4].ToArray());
    }

    private static void CheckComposite(byte[] pixel, long white, long black, string message)
    {
        for (int c = 0; c < 3; c++)
        {
            int shift = 16 - (8 * c);
            int alpha = pixel[3];
            // PowerPoint composites premultiplied 8-bit values, which costs up to 4 levels against the exact formula.
            Assert.AreEqual((byte)(white >> shift), (byte)(((pixel[c] * alpha) + (255 * (255 - alpha)) + 127) / 255), 4, $"{message} over white, channel {c}");
            Assert.AreEqual((byte)(black >> shift), (byte)(((pixel[c] * alpha) + 127) / 255), 4, $"{message} over black, channel {c}");
        }
    }

    private static byte[] Overlay(int rgba, BlendMode mode, byte r, byte g, byte b, byte a)
    {
        using var image = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        using var paint = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        Span<byte> row = image.GetRowSpan(0);
        (row[0], row[1], row[2], row[3]) = ((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
        Span<byte> over = paint.GetRowSpan(0);
        (over[0], over[1], over[2], over[3]) = (r, g, b, a);
        FillOverlayKernel.Apply(image, paint, mode, overPicture: true, CancellationToken.None);
        return row[..4].ToArray();
    }

    private static ColorF Color(int rgb, float alpha = 1)
    {
        return new ColorF(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);
    }

    private static byte[] Apply(ImageEffect effect, byte r, byte g, byte b, byte a)
    {
        var image = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        Span<byte> row = image.GetRowSpan(0);
        (row[0], row[1], row[2], row[3]) = (r, g, b, a);
        using RasterImage result = ImageEffectKernels.Apply([effect], image, EffectContext.None, CancellationToken.None);
        return result.GetRowSpan(0)[..4].ToArray();
    }
}
