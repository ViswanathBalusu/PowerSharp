// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of the filter graph (T14.19.03): the pixel operations of the nine supported primitives, the filter region and primitive
/// subregions, inputs and results, colour spaces, and the evaluation of a filtered element through an injected rasterizer in the render
/// tree (spec 14 section 6.9.10, FR-IMG-520). Expected values are worked out by hand from Filter Effects Module Level 1 and Compositing
/// and Blending Level 1 (box widths, kernels, formulas), not read back from the code; the browser goldens of the task text need a
/// browser and are not part of this unit suite.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-520")]
public sealed class SvgFilterTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private static readonly CancellationToken s_none = CancellationToken.None;

    private static readonly string[] s_ps1410 = ["PS1410"];

    // ---- helpers for the pixel operations ----

    private static FilterImage Image(int width, int height, params float[] premultipliedRgba)
    {
        var image = new FilterImage(width, height);
        Assert.HasCount(width * height * 4, premultipliedRgba);
        premultipliedRgba.CopyTo(image.Pixels, 0);
        return image;
    }

    private static FilterImage Solid(int width, int height, float r, float g, float b, float a)
    {
        return FilterPrimitives.Flood(width, height, r, g, b, a);
    }

    private static float[] Pixel(FilterImage image, int x, int y)
    {
        int at = ((y * image.Width) + x) * 4;
        return [image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2], image.Pixels[at + 3]];
    }

    private static void AssertPixel(FilterImage image, int x, int y, float r, float g, float b, float a, float delta = 1e-5f)
    {
        float[] actual = Pixel(image, x, y);
        string where = string.Create(CultureInfo.InvariantCulture, $"pixel ({x}, {y})");
        Assert.AreEqual(r, actual[0], delta, where + " red");
        Assert.AreEqual(g, actual[1], delta, where + " green");
        Assert.AreEqual(b, actual[2], delta, where + " blue");
        Assert.AreEqual(a, actual[3], delta, where + " alpha");
    }

    // The alpha of a one-row image with one opaque pixel in the middle, after a blur.
    private static double[] BlurImpulseRow(int length, int center, double sigma, FilterEdgeMode edge = FilterEdgeMode.None)
    {
        var source = new FilterImage(length, 1);
        source.Pixels[(center * 4) + 3] = 1f;
        FilterImage blurred = FilterPrimitives.GaussianBlur(source, new PixelRect(0, 0, length, 1), sigma, 0.0, edge, s_none);
        double[] row = new double[length];
        for (int x = 0; x < length; x++)
        {
            row[x] = blurred.Pixels[(x * 4) + 3];
        }

        return row;
    }

    // The impulse response of boxes: box k averages the inputs from i - before to i + after (a window of before + after + 1 samples).
    private static double[] ConvolveBoxes(int length, int center, params (int Before, int After)[] boxes)
    {
        double[] current = new double[length];
        current[center] = 1.0;
        foreach ((int before, int after) in boxes)
        {
            double[] next = new double[length];
            for (int i = 0; i < length; i++)
            {
                double sum = 0.0;
                for (int j = i - before; j <= i + after; j++)
                {
                    if (j >= 0 && j < length)
                    {
                        sum += current[j];
                    }
                }

                next[i] = sum / (before + after + 1);
            }

            current = next;
        }

        return current;
    }

    private static void AssertRow(double[] expected, double[] actual, double delta = 1e-6)
    {
        Assert.HasCount(expected.Length, actual);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], delta, string.Create(CultureInfo.InvariantCulture, $"sample {i}"));
        }
    }

    // ---- sRGB transfer functions ----

    [TestMethod]
    public void ConvertSpace_MidGrayToLinear_IsThePublishedValue()
    {
        // IEC 61966-2-1: sRGB 0.5 is 0.21404114 in linear light. The colour is premultiplied by an alpha of 0.5 on the way in and out.
        FilterImage source = Image(1, 1, 0.25f, 0.25f, 0.25f, 0.5f);
        FilterImage linear = FilterPrimitives.ConvertSpace(source, FilterColorSpace.Srgb, FilterColorSpace.LinearRgb, s_none);
        AssertPixel(linear, 0, 0, 0.5f * 0.21404114f, 0.5f * 0.21404114f, 0.5f * 0.21404114f, 0.5f, 2e-5f);
    }

    [TestMethod]
    public void ConvertSpace_RoundTrip_ReturnsTheOriginalAndKeepsEndpoints()
    {
        float[] values = [0f, 0.001f, 0.01f, 0.2f, 0.5f, 0.75f, 0.999f, 1f];
        foreach (float v in values)
        {
            FilterImage source = Image(1, 1, v, v, v, 1f);
            FilterImage back = FilterPrimitives.ConvertSpace(
                FilterPrimitives.ConvertSpace(source, FilterColorSpace.Srgb, FilterColorSpace.LinearRgb, s_none),
                FilterColorSpace.LinearRgb,
                FilterColorSpace.Srgb,
                s_none);
            AssertPixel(back, 0, 0, v, v, v, 1f, 2e-4f);
        }

        FilterImage ends = FilterPrimitives.ConvertSpace(Image(1, 1, 0f, 1f, 0f, 1f), FilterColorSpace.Srgb, FilterColorSpace.LinearRgb, s_none);
        AssertPixel(ends, 0, 0, 0f, 1f, 0f, 1f, 0f);
    }

    [TestMethod]
    public void ConvertSpace_SameSpace_ReturnsTheSameImage()
    {
        FilterImage source = Image(1, 1, 0.1f, 0.2f, 0.3f, 0.5f);
        Assert.AreSame(source, FilterPrimitives.ConvertSpace(source, FilterColorSpace.Srgb, FilterColorSpace.Srgb, s_none));
    }

    // ---- feGaussianBlur ----

    [TestMethod]
    public void Blur_SigmaThree_IsTwoBoxesOfSixAndOneOfSevenWithTheOffsetsOfTheSpec()
    {
        // d = floor(3 × 3 × sqrt(2π) / 4 + 0.5) = floor(5.64 + 0.5) = 6, even: [i - 3, i + 2], [i - 2, i + 3] and a box of 7 on i.
        int length = 41;
        double[] expected = ConvolveBoxes(length, 20, (3, 2), (2, 3), (3, 3));
        AssertRow(expected, BlurImpulseRow(length, 20, 3.0));
        Assert.AreEqual(1.0, expected.Sum(), 1e-12);
    }

    [TestMethod]
    public void Blur_SigmaTwoAndAHalf_IsThreeBoxesOfFive()
    {
        // d = floor(2.5 × 1.8799712 + 0.5) = floor(5.2) = 5, odd: three boxes of 5 centred on the pixel.
        int length = 31;
        AssertRow(ConvolveBoxes(length, 15, (2, 2), (2, 2), (2, 2)), BlurImpulseRow(length, 15, 2.5));
    }

    [TestMethod]
    public void Blur_SigmaTwo_UsesTheBoxBlur_AndJustBelowItTheGaussian()
    {
        // σ = 2: d = floor(3.76 + 0.5) = 4, even: boxes [i - 2, i + 1], [i - 1, i + 2] and 5 on i.
        int length = 31;
        AssertRow(ConvolveBoxes(length, 15, (2, 1), (1, 2), (2, 2)), BlurImpulseRow(length, 15, 2.0));

        // σ = 1.9 is a sampled Gaussian over three standard deviations (radius 6), normalized.
        double[] weights = new double[13];
        for (int k = -6; k <= 6; k++)
        {
            weights[k + 6] = Math.Exp(-(k * k) / (2.0 * 1.9 * 1.9));
        }

        double sum = weights.Sum();
        double[] row = BlurImpulseRow(length, 15, 1.9);
        for (int k = -6; k <= 6; k++)
        {
            Assert.AreEqual(weights[k + 6] / sum, row[15 + k], 1e-6);
        }
    }

    [TestMethod]
    public void Blur_SmallSigma_IsTheSampledGaussianNormalizedToOne()
    {
        // σ = 1: radius 3, weights exp(-k² / 2).
        double[] weights = new double[7];
        for (int k = -3; k <= 3; k++)
        {
            weights[k + 3] = Math.Exp(-(k * k) / 2.0);
        }

        double sum = weights.Sum();
        double[] row = BlurImpulseRow(21, 10, 1.0);
        for (int k = -3; k <= 3; k++)
        {
            Assert.AreEqual(weights[k + 3] / sum, row[10 + k], 1e-6);
        }

        Assert.AreEqual(0.0, row[6], 0.0);
        Assert.AreEqual(0.0, row[14], 0.0);
    }

    [TestMethod]
    public void Blur_ZeroInOneDirection_BlursTheOtherDirectionOnly()
    {
        var source = new FilterImage(5, 5);
        source.Pixels[(((2 * 5) + 2) * 4) + 3] = 1f;
        FilterImage blurred = FilterPrimitives.GaussianBlur(source, source.Bounds, 0.0, 1.0, FilterEdgeMode.None, s_none);

        // Nothing leaves the column; the column is the vertical Gaussian of σ = 1 (radius 3, truncated at the image edge).
        double[] weights = new double[7];
        for (int k = -3; k <= 3; k++)
        {
            weights[k + 3] = Math.Exp(-(k * k) / 2.0);
        }

        double sum = weights.Sum();
        for (int y = 0; y < 5; y++)
        {
            Assert.AreEqual(weights[y - 2 + 3] / sum, blurred.Pixels[(((y * 5) + 2) * 4) + 3], 1e-6, string.Create(CultureInfo.InvariantCulture, $"row {y}"));
            Assert.AreEqual(0f, blurred.Pixels[(((y * 5) + 1) * 4) + 3]);
            Assert.AreEqual(0f, blurred.Pixels[(((y * 5) + 3) * 4) + 3]);
        }
    }

    [TestMethod]
    public void Blur_TwoDimensions_IsTheOuterProductOfTheTwoAxes()
    {
        var source = new FilterImage(15, 15);
        source.Pixels[(((7 * 15) + 7) * 4) + 3] = 1f;
        FilterImage blurred = FilterPrimitives.GaussianBlur(source, source.Bounds, 2.5, 3.0, FilterEdgeMode.None, s_none);
        double[] horizontal = ConvolveBoxes(15, 7, (2, 2), (2, 2), (2, 2));
        double[] vertical = ConvolveBoxes(15, 7, (3, 2), (2, 3), (3, 3));
        for (int y = 0; y < 15; y++)
        {
            for (int x = 0; x < 15; x++)
            {
                Assert.AreEqual(horizontal[x] * vertical[y], blurred.Pixels[(((y * 15) + x) * 4) + 3], 1e-6, string.Create(CultureInfo.InvariantCulture, $"({x}, {y})"));
            }
        }
    }

    [TestMethod]
    public void Blur_ColoursBlurAsPremultipliedSamples()
    {
        // Two opaque pixels, red and blue, side by side, σ = 1: each output is the weighted mean of the premultiplied samples.
        var source = new FilterImage(2, 1);
        source.Pixels[0] = 1f;
        source.Pixels[3] = 1f;
        source.Pixels[6] = 1f;
        source.Pixels[7] = 1f;
        FilterImage blurred = FilterPrimitives.GaussianBlur(source, source.Bounds, 1.0, 0.0, FilterEdgeMode.Duplicate, s_none);

        // Duplicate edges keep the image opaque: red keeps weight w0 + w1 + w2 + w3 of its own side... computed with the kernel directly.
        double[] w = new double[7];
        for (int k = -3; k <= 3; k++)
        {
            w[k + 3] = Math.Exp(-(k * k) / 2.0);
        }

        double sum = w.Sum();
        double redAtZero = 0.0;
        for (int k = -3; k <= 3; k++)
        {
            int index = Math.Clamp(k, 0, 1);
            redAtZero += w[k + 3] * (index == 0 ? 1.0 : 0.0);
        }

        AssertPixel(blurred, 0, 0, (float)(redAtZero / sum), 0f, (float)(1.0 - (redAtZero / sum)), 1f, 1e-5f);
    }

    [TestMethod]
    public void Blur_EdgeModes_ExtendTheAreaAsTheSpecSays()
    {
        // A four-pixel row with alpha 0, 0, 0, 1 and σ = 1 (radius 3, weights w[-3..3]).
        double[] w = new double[7];
        for (int k = -3; k <= 3; k++)
        {
            w[k + 3] = Math.Exp(-(k * k) / 2.0);
        }

        double sum = w.Sum();
        double[] values = [0.0, 0.0, 0.0, 1.0];

        double Expected(int x, Func<int, int> map)
        {
            double total = 0.0;
            for (int k = -3; k <= 3; k++)
            {
                int j = map(x + k);
                total += j < 0 ? 0.0 : w[k + 3] * values[j];
            }

            return total / sum;
        }

        foreach ((FilterEdgeMode mode, Func<int, int> map) in new (FilterEdgeMode, Func<int, int>)[]
        {
            (FilterEdgeMode.None, static j => j is >= 0 and < 4 ? j : -1),
            (FilterEdgeMode.Duplicate, static j => Math.Clamp(j, 0, 3)),
            (FilterEdgeMode.Wrap, static j => ((j % 4) + 4) % 4),
        })
        {
            var source = new FilterImage(4, 1);
            source.Pixels[15] = 1f;
            FilterImage blurred = FilterPrimitives.GaussianBlur(source, source.Bounds, 1.0, 0.0, mode, s_none);
            for (int x = 0; x < 4; x++)
            {
                Assert.AreEqual(Expected(x, map), blurred.Pixels[(x * 4) + 3], 1e-6, string.Create(CultureInfo.InvariantCulture, $"{mode} x {x}"));
            }
        }
    }

    [TestMethod]
    public void Blur_OnlyReadsAndWritesTheSubregion()
    {
        // Opaque pixels at x = 0 and x = 9 of a 10 pixel row; the area is 3..6, so neither is read and nothing outside is written.
        var source = new FilterImage(10, 1);
        source.Pixels[3] = 1f;
        source.Pixels[(9 * 4) + 3] = 1f;
        source.Pixels[(4 * 4) + 3] = 1f;
        FilterImage blurred = FilterPrimitives.GaussianBlur(source, new PixelRect(3, 0, 4, 1), 1.0, 0.0, FilterEdgeMode.None, s_none);
        for (int x = 0; x < 10; x++)
        {
            if (x is < 3 or > 6)
            {
                Assert.AreEqual(0f, blurred.Pixels[(x * 4) + 3], $"outside at {x.ToString(CultureInfo.InvariantCulture)}");
            }
        }

        double[] w = new double[7];
        for (int k = -3; k <= 3; k++)
        {
            w[k + 3] = Math.Exp(-(k * k) / 2.0);
        }

        double sum = w.Sum();

        // The impulse is at x = 4, which is index 1 of the area of four pixels.
        for (int x = 3; x <= 6; x++)
        {
            Assert.AreEqual(w[x - 4 + 3] / sum, blurred.Pixels[(x * 4) + 3], 1e-6);
        }
    }

    [TestMethod]
    public void Blur_HugeSigma_IsBoundedAndFlat()
    {
        FilterImage source = Solid(4, 4, 0f, 0f, 0f, 1f);
        FilterImage blurred = FilterPrimitives.GaussianBlur(source, source.Bounds, 1e12, 1e12, FilterEdgeMode.None, s_none);
        float a = blurred.Pixels[3];
        Assert.IsTrue(a is > 0f and < 0.1f);
        Assert.AreEqual(a, blurred.Pixels[(15 * 4) + 3], 1e-6f);
    }

    // ---- feOffset, feFlood, feMerge ----

    [TestMethod]
    public void Offset_ShiftsWholePixelsAndClips()
    {
        FilterImage source = Image(3, 2, 1f, 0f, 0f, 1f, 0f, 1f, 0f, 1f, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0.5f, 0f, 0f, 0f, 0f, 0.25f, 0.25f, 0.25f, 0.25f);
        FilterImage moved = FilterPrimitives.Offset(source, 1, 1);
        AssertPixel(moved, 0, 0, 0f, 0f, 0f, 0f);
        AssertPixel(moved, 0, 1, 0f, 0f, 0f, 0f);
        AssertPixel(moved, 1, 1, 1f, 0f, 0f, 1f);
        AssertPixel(moved, 2, 1, 0f, 1f, 0f, 1f);
        FilterImage back = FilterPrimitives.Offset(source, -2, -1);

        // Result (0, 0) reads the source pixel at (2, 1), the last one; the rest of the result reads outside the source.
        AssertPixel(back, 0, 0, 0.25f, 0.25f, 0.25f, 0.25f);
        AssertPixel(back, 1, 0, 0f, 0f, 0f, 0f);
        AssertPixel(back, 0, 1, 0f, 0f, 0f, 0f);
        AssertPixel(FilterPrimitives.Offset(source, 5, 0), 2, 1, 0f, 0f, 0f, 0f);
    }

    [TestMethod]
    public void Offset_TwoPixelsLeft_PicksTheRightColumn()
    {
        FilterImage source = Image(3, 1, 1f, 0f, 0f, 1f, 0f, 1f, 0f, 1f, 0f, 0f, 1f, 1f);
        FilterImage moved = FilterPrimitives.Offset(source, -2, 0);
        AssertPixel(moved, 0, 0, 0f, 0f, 1f, 1f);
        AssertPixel(moved, 1, 0, 0f, 0f, 0f, 0f);
    }

    [TestMethod]
    public void Flood_MultipliesTheColourByItsAlpha()
    {
        FilterImage flood = FilterPrimitives.Flood(2, 2, 0.8f, 0.4f, 0.2f, 0.5f);
        AssertPixel(flood, 1, 1, 0.4f, 0.2f, 0.1f, 0.5f);
        AssertPixel(FilterPrimitives.Flood(1, 1, 1f, 1f, 1f, 0f), 0, 0, 0f, 0f, 0f, 0f);
    }

    [TestMethod]
    public void Merge_PutsTheFirstInputAtTheBottom()
    {
        FilterImage bottom = Solid(1, 1, 1f, 0f, 0f, 1f);
        FilterImage top = Solid(1, 1, 0f, 0f, 1f, 0.5f);
        FilterImage merged = FilterPrimitives.Merge([bottom, top], 1, 1, s_none);

        // over: top + bottom × (1 − 0.5), premultiplied.
        AssertPixel(merged, 0, 0, 0.5f, 0f, 0.5f, 1f);
        Assert.AreSame(bottom, FilterPrimitives.Merge([bottom], 1, 1, s_none));
        AssertPixel(FilterPrimitives.Merge([], 1, 1, s_none), 0, 0, 0f, 0f, 0f, 0f);
    }

    // ---- feColorMatrix ----

    [TestMethod]
    public void ColorMatrix_IdentityKeepsPremultipliedColour()
    {
        double[] identity = [1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0];
        FilterImage source = Image(1, 1, 0.1f, 0.2f, 0.3f, 0.5f);
        AssertPixel(FilterPrimitives.ColorMatrix(source, identity, s_none), 0, 0, 0.1f, 0.2f, 0.3f, 0.5f);
    }

    [TestMethod]
    public void ColorMatrix_Matrix_AppliesToUnpremultipliedValuesAndClamps()
    {
        // Straight colour (0.4, 0.2, 0.6) at alpha 0.5. R' = G, G' = 2 B (clamped to 1), B' = 0.1 + R, A' = A.
        double[] matrix = [0, 1, 0, 0, 0, 0, 0, 2, 0, 0, 1, 0, 0, 0, 0.1, 0, 0, 0, 1, 0];
        matrix[10] = 1;
        matrix[11] = 0;
        matrix[12] = 0;
        matrix[14] = 0.1;
        FilterImage source = Image(1, 1, 0.2f, 0.1f, 0.3f, 0.5f);
        FilterImage result = FilterPrimitives.ColorMatrix(source, matrix, s_none);
        AssertPixel(result, 0, 0, 0.2f * 0.5f, 1f * 0.5f, 0.5f * 0.5f, 0.5f);
    }

    [TestMethod]
    public void ColorMatrix_SaturateZero_GivesTheLuminanceOfTheSpecCoefficients()
    {
        // Red at saturate(0): every channel 0.213.
        FilterImage result = FilterPrimitives.ColorMatrix(Image(1, 1, 1f, 0f, 0f, 1f), SaturateMatrix(0.0), s_none);
        AssertPixel(result, 0, 0, 0.213f, 0.213f, 0.213f, 1f);
    }

    private static double[] SaturateMatrix(double s)
    {
        return
        [
            0.213 + (0.787 * s), 0.715 - (0.715 * s), 0.072 - (0.072 * s), 0, 0,
            0.213 - (0.213 * s), 0.715 + (0.285 * s), 0.072 - (0.072 * s), 0, 0,
            0.213 - (0.213 * s), 0.715 - (0.715 * s), 0.072 + (0.928 * s), 0, 0,
            0, 0, 0, 1, 0,
        ];
    }

    [TestMethod]
    public void ColorMatrix_LuminanceToAlpha_MovesTheLuminanceIntoTheAlpha()
    {
        double[] matrix = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0.2125, 0.7154, 0.0721, 0, 0];
        FilterImage result = FilterPrimitives.ColorMatrix(Image(1, 1, 1f, 1f, 0f, 1f), matrix, s_none);

        // Luminance of yellow: 0.2125 + 0.7154 = 0.9279, with black colour.
        AssertPixel(result, 0, 0, 0f, 0f, 0f, 0.9279f);
    }

    // ---- feComposite ----

    // Straight colours A = (0.8, 0.4, 0.2) at alpha 0.5 and B = (0.2, 0.6, 1.0) at alpha 0.25, premultiplied.
    private static FilterImage CompositeA()
    {
        return Image(1, 1, 0.4f, 0.2f, 0.1f, 0.5f);
    }

    private static FilterImage CompositeB()
    {
        return Image(1, 1, 0.05f, 0.15f, 0.25f, 0.25f);
    }

    [TestMethod]
    public void Composite_PorterDuffOperators_FollowTheirFactors()
    {
        // A = (0.4, 0.2, 0.1, 0.5), B = (0.05, 0.15, 0.25, 0.25), premultiplied; out = A × Fa + B × Fb.
        AssertCompositeOperator(FilterCompositeOperator.Over, 1f, 0.5f);
        AssertCompositeOperator(FilterCompositeOperator.In, 0.25f, 0f);
        AssertCompositeOperator(FilterCompositeOperator.Out, 0.75f, 0f);
        AssertCompositeOperator(FilterCompositeOperator.Atop, 0.25f, 0.5f);
        AssertCompositeOperator(FilterCompositeOperator.Xor, 0.75f, 0.5f);
    }

    private static void AssertCompositeOperator(FilterCompositeOperator op, float fa, float fb)
    {
        FilterImage result = FilterPrimitives.Composite(CompositeA(), CompositeB(), op, 0, 0, 0, 0, s_none);
        AssertPixel(result, 0, 0, (0.4f * fa) + (0.05f * fb), (0.2f * fa) + (0.15f * fb), (0.1f * fa) + (0.25f * fb), (0.5f * fa) + (0.25f * fb));
    }

    [TestMethod]
    public void Composite_Arithmetic_UsesPremultipliedComponentsAndClamps()
    {
        // k1 = 0.5, k2 = 1, k3 = -0.5, k4 = 0.1 on the premultiplied samples of A and B.
        FilterImage result = FilterPrimitives.Composite(CompositeA(), CompositeB(), FilterCompositeOperator.Arithmetic, 0.5, 1.0, -0.5, 0.1, s_none);
        float alpha = (0.5f * 0.5f * 0.25f) + 0.5f - 0.125f + 0.1f;
        float red = (0.5f * 0.4f * 0.05f) + 0.4f - 0.025f + 0.1f;
        float green = (0.5f * 0.2f * 0.15f) + 0.2f - 0.075f + 0.1f;
        float blue = (0.5f * 0.1f * 0.25f) + 0.1f - 0.125f + 0.1f;
        AssertPixel(result, 0, 0, red, green, blue, alpha);

        // The sum above 1 clamps; a colour above the alpha is cut to the alpha.
        FilterImage big = FilterPrimitives.Composite(CompositeA(), CompositeB(), FilterCompositeOperator.Arithmetic, 0, 4, 4, 0, s_none);
        AssertPixel(big, 0, 0, 1f, 1f, 1f, 1f);
        FilterImage cut = FilterPrimitives.Composite(Image(1, 1, 0.9f, 0f, 0f, 0.5f), Image(1, 1, 0f, 0f, 0f, 0f), FilterCompositeOperator.Arithmetic, 0, 1, 0, 0, s_none);
        AssertPixel(cut, 0, 0, 0.5f, 0f, 0f, 0.5f);
    }

    // ---- feBlend ----

    private static FilterImage BlendOpaque(BlendMode mode, float[] backdrop, float[] source)
    {
        return FilterPrimitives.Blend(
            Image(1, 1, source[0], source[1], source[2], 1f),
            Image(1, 1, backdrop[0], backdrop[1], backdrop[2], 1f),
            mode,
            s_none);
    }

    [TestMethod]
    public void Blend_SeparableModes_FollowTheFormulasOfCompositingAndBlending()
    {
        float[] cb = [0.8f, 0.4f, 0.2f];
        float[] cs = [0.5f, 0.25f, 0.9f];

        void Check(BlendMode mode, Func<float, float, float> f)
        {
            FilterImage result = BlendOpaque(mode, cb, cs);
            AssertPixel(result, 0, 0, f(cb[0], cs[0]), f(cb[1], cs[1]), f(cb[2], cs[2]), 1f, 2e-6f);
        }

        Check(BlendMode.Normal, static (b, s) => s);
        Check(BlendMode.Multiply, static (b, s) => b * s);
        Check(BlendMode.Screen, static (b, s) => b + s - (b * s));
        Check(BlendMode.Darken, static (b, s) => Math.Min(b, s));
        Check(BlendMode.Lighten, static (b, s) => Math.Max(b, s));
        Check(BlendMode.Difference, static (b, s) => Math.Abs(b - s));
        Check(BlendMode.Exclusion, static (b, s) => b + s - (2f * b * s));
        Check(BlendMode.HardLight, static (b, s) => s <= 0.5f ? b * 2f * s : b + ((2f * s) - 1f) - (b * ((2f * s) - 1f)));
        Check(BlendMode.Overlay, static (b, s) => b <= 0.5f ? s * 2f * b : s + ((2f * b) - 1f) - (s * ((2f * b) - 1f)));
        Check(BlendMode.ColorDodge, static (b, s) => b == 0f ? 0f : (s >= 1f ? 1f : Math.Min(1f, b / (1f - s))));
        Check(BlendMode.ColorBurn, static (b, s) => b >= 1f ? 1f : (s <= 0f ? 0f : 1f - Math.Min(1f, (1f - b) / s)));
        Check(
            BlendMode.SoftLight,
            static (b, s) =>
            {
                if (s <= 0.5f)
                {
                    return b - ((1f - (2f * s)) * b * (1f - b));
                }

                float d = b <= 0.25f ? ((((16f * b) - 12f) * b) + 4f) * b : MathF.Sqrt(b);
                return b + (((2f * s) - 1f) * (d - b));
            });
    }

    [TestMethod]
    public void Blend_Luminosity_TakesTheLuminosityOfTheSourceAndClipsTheColour()
    {
        // Cb = red, Cs = mid gray: SetLum(red, 0.5): d = 0.5 - 0.3 = 0.2, (1.2, 0.2, 0.2), luminosity 0.5 → clipped to (1, 2/7, 2/7).
        FilterImage result = BlendOpaque(BlendMode.Luminosity, [1f, 0f, 0f], [0.5f, 0.5f, 0.5f]);
        AssertPixel(result, 0, 0, 1f, 2f / 7f, 2f / 7f, 1f, 1e-6f);
    }

    [TestMethod]
    public void Blend_WithAlpha_UsesTheGeneralCompositingFormula()
    {
        // Source: black at alpha 0.5; backdrop: opaque white; multiply. co = cb × (1 − αs) + αs × αb × (1 × 0) = 0.5, αo = 1.
        FilterImage result = FilterPrimitives.Blend(Image(1, 1, 0f, 0f, 0f, 0.5f), Solid(1, 1, 1f, 1f, 1f, 1f), BlendMode.Multiply, s_none);
        AssertPixel(result, 0, 0, 0.5f, 0.5f, 0.5f, 1f);

        // Source over a transparent backdrop is the source; both transparent stay transparent.
        AssertPixel(FilterPrimitives.Blend(Image(1, 1, 0.2f, 0.1f, 0f, 0.5f), Image(1, 1, 0f, 0f, 0f, 0f), BlendMode.Screen, s_none), 0, 0, 0.2f, 0.1f, 0f, 0.5f);
        AssertPixel(FilterPrimitives.Blend(Image(1, 1, 0f, 0f, 0f, 0f), Image(1, 1, 0f, 0f, 0f, 0f), BlendMode.Screen, s_none), 0, 0, 0f, 0f, 0f, 0f);
    }

    // ---- feComponentTransfer ----

    private static FilterTransfer Table(FilterTransferKind kind, params double[] values)
    {
        return FilterTransfer.Identity with { Kind = kind, Table = values };
    }

    [TestMethod]
    public void ComponentTransfer_TableInterpolatesLinearly()
    {
        // Three values: C in [0, 0.5) → v0 + (C × 2) × (v1 - v0); [0.5, 1) → v1 + ((C - 0.5) × 2) × (v2 - v1).
        FilterTransfer table = Table(FilterTransferKind.Table, 0.0, 1.0, 0.5);
        FilterImage source = Image(3, 1, 0.25f, 0.25f, 0.25f, 1f, 0.75f, 0.75f, 0.75f, 1f, 1f, 0f, 0.5f, 1f);
        FilterImage result = FilterPrimitives.ComponentTransfer(source, table, table, table, FilterTransfer.Identity, s_none);
        AssertPixel(result, 0, 0, 0.5f, 0.5f, 0.5f, 1f);
        AssertPixel(result, 1, 0, 0.75f, 0.75f, 0.75f, 1f);
        AssertPixel(result, 2, 0, 0.5f, 0f, 1f, 1f);
    }

    [TestMethod]
    public void ComponentTransfer_DiscreteIsAStepFunction()
    {
        // Four values: [0, 0.25) → 0.1, [0.25, 0.5) → 0.4, [0.5, 0.75) → 0.7, [0.75, 1] → 1.
        FilterTransfer discrete = Table(FilterTransferKind.Discrete, 0.1, 0.4, 0.7, 1.0);
        FilterImage source = Image(4, 1, 0.1f, 0.1f, 0.1f, 1f, 0.25f, 0.25f, 0.25f, 1f, 0.6f, 0.6f, 0.6f, 1f, 1f, 1f, 1f, 1f);
        FilterImage result = FilterPrimitives.ComponentTransfer(source, discrete, discrete, discrete, FilterTransfer.Identity, s_none);
        AssertPixel(result, 0, 0, 0.1f, 0.1f, 0.1f, 1f);
        AssertPixel(result, 1, 0, 0.4f, 0.4f, 0.4f, 1f);
        AssertPixel(result, 2, 0, 0.7f, 0.7f, 0.7f, 1f);
        AssertPixel(result, 3, 0, 1f, 1f, 1f, 1f);
    }

    [TestMethod]
    public void ComponentTransfer_LinearAndGamma_ApplyToStraightValuesAndPremultiplyAfter()
    {
        FilterTransfer linear = FilterTransfer.Identity with { Kind = FilterTransferKind.Linear, Slope = 0.5, Intercept = 0.25 };
        FilterTransfer gamma = FilterTransfer.Identity with { Kind = FilterTransferKind.Gamma, Amplitude = 2.0, Exponent = 2.0, Offset = -0.1 };
        FilterTransfer alpha = FilterTransfer.Identity with { Kind = FilterTransferKind.Linear, Slope = 0.5, Intercept = 0.0 };

        // Straight colour (0.5, 0.5, 0.8) at alpha 1: red 0.5 × 0.5 + 0.25 = 0.5; green 2 × 0.25 - 0.1 = 0.4; alpha 0.5.
        FilterImage result = FilterPrimitives.ComponentTransfer(Image(1, 1, 0.5f, 0.5f, 0.8f, 1f), linear, gamma, FilterTransfer.Identity, alpha, s_none);
        AssertPixel(result, 0, 0, 0.5f * 0.5f, 0.4f * 0.5f, 0.8f * 0.5f, 0.5f);

        // Results are clamped to [0, 1].
        FilterTransfer steep = FilterTransfer.Identity with { Kind = FilterTransferKind.Linear, Slope = 10.0, Intercept = -1.0 };
        FilterImage clamped = FilterPrimitives.ComponentTransfer(Image(1, 1, 0.05f, 0.5f, 0.2f, 1f), steep, steep, steep, FilterTransfer.Identity, s_none);
        AssertPixel(clamped, 0, 0, 0f, 1f, 1f, 1f);
    }

    // ---- the graph ----

    private static SvgDocument Load(string body, string rootAttributes = "width=\"100\" height=\"100\" overflow=\"visible\"")
    {
        string xml = $"<svg xmlns=\"{Ns}\" {rootAttributes}>{body}</svg>";
        return SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
    }

    private static SvgFilterGraph CreateGraph(string filterXml, out SvgDocument document, out Cascade cascade)
    {
        document = Load("<defs>" + filterXml + "</defs>");
        cascade = Cascade.Create(document, new DiagnosticsReporter(new CollectingDiagnosticsSink()), new CancellationCheckpoint(s_none));
        return SvgFilterGraph.Create(document.GetElementById("f")!, cascade);
    }

    // The frame of a region at (0, 0) with the given user size on a grid of the given pixel size.
    private static FilterFrame Frame(double regionWidth, double regionHeight, int pixelWidth, int pixelHeight, RectangleF? box = null, bool boxUnits = false)
    {
        return new FilterFrame(0.0, 0.0, regionWidth, regionHeight, pixelWidth, pixelHeight, box, boxUnits, 100.0, 100.0);
    }

    private static FilterImage Run(string filterXml, FilterImage source, FilterFrame frame)
    {
        SvgFilterGraph graph = CreateGraph(filterXml, out _, out _);
        return graph.Evaluate(source, frame, s_none);
    }

    [TestMethod]
    public void Graph_UnsupportedPrimitive_IsNamedAndCannotBeEvaluated()
    {
        SvgFilterGraph graph = CreateGraph("<filter id=\"f\"><feGaussianBlur stdDeviation=\"1\"/><feTurbulence baseFrequency=\"1\"/><feTile/></filter>", out _, out _);
        Assert.AreEqual("feTurbulence", graph.UnsupportedPrimitive);
        Assert.ThrowsExactly<InvalidOperationException>(() => graph.Evaluate(new FilterImage(2, 2), Frame(2, 2, 2, 2), s_none));
        foreach (string name in new[] { "feConvolveMatrix", "feDiffuseLighting", "feDisplacementMap", "feImage", "feMorphology", "feSpecularLighting", "feTile" })
        {
            Assert.AreEqual(name, CreateGraph($"<filter id=\"f\"><{name}/></filter>", out _, out _).UnsupportedPrimitive);
        }
    }

    [TestMethod]
    public void Graph_ReadsTheNineSupportedPrimitivesAndSkipsOtherChildren()
    {
        SvgFilterGraph graph = CreateGraph(
            "<filter id=\"f\"><desc>d</desc><feGaussianBlur/><feOffset/><feFlood/><feMerge><feMergeNode/></feMerge><feColorMatrix/><feComposite/><feBlend/>"
            + "<feDropShadow/><feComponentTransfer><feFuncR type=\"linear\"/></feComponentTransfer><feFuncA/></filter>",
            out _,
            out _);
        Assert.IsNull(graph.UnsupportedPrimitive);
        CollectionAssert.AreEqual(
            new[]
            {
                FilterPrimitiveKind.GaussianBlur, FilterPrimitiveKind.Offset, FilterPrimitiveKind.Flood, FilterPrimitiveKind.Merge,
                FilterPrimitiveKind.ColorMatrix, FilterPrimitiveKind.Composite, FilterPrimitiveKind.Blend, FilterPrimitiveKind.DropShadow,
                FilterPrimitiveKind.ComponentTransfer,
            },
            graph.Nodes.Select(static node => node.Kind).ToArray());
    }

    [TestMethod]
    public void Graph_MorePrimitivesThanTheLimit_AreDropped()
    {
        string body = string.Concat(Enumerable.Repeat("<feOffset/>", SvgFilterGraph.MaxPrimitives + 5));
        SvgFilterGraph graph = CreateGraph($"<filter id=\"f\">{body}</filter>", out _, out _);
        Assert.HasCount(SvgFilterGraph.MaxPrimitives, graph.Nodes);
        Assert.IsTrue(graph.IsTruncated);
    }

    [TestMethod]
    public void Graph_FloodWithSubregion_IsClippedToTheRoundedPixelRectangle()
    {
        // Region 10 × 10 user units on a 20 × 20 grid (2 pixels per unit); the subregion x = 2.25, y = 3, width = 4.1, height = 2.
        // Pixels: x 4.5 → 5 (rounded half up), right edge 6.35 × 2 = 12.7 → 13; y 6 to 10.
        FilterImage result = Run(
            "<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"10\" height=\"10\">"
            + "<feFlood flood-color=\"#ff0000\" x=\"2.25\" y=\"3\" width=\"4.1\" height=\"2\" color-interpolation-filters=\"sRGB\"/></filter>",
            new FilterImage(20, 20),
            Frame(10, 10, 20, 20));
        for (int y = 0; y < 20; y++)
        {
            for (int x = 0; x < 20; x++)
            {
                bool inside = x is >= 5 and < 13 && y is >= 6 and < 10;
                AssertPixel(result, x, y, inside ? 1f : 0f, 0f, 0f, inside ? 1f : 0f, 1e-6f);
            }
        }
    }

    [TestMethod]
    public void Graph_SubregionWithoutArea_GivesTransparentBlack()
    {
        FilterImage result = Run("<filter id=\"f\"><feFlood flood-color=\"red\" width=\"0\"/></filter>", new FilterImage(4, 4), Frame(4, 4, 4, 4));
        Assert.IsTrue(result.Pixels.All(static v => v == 0f));
    }

    [TestMethod]
    public void Graph_DefaultSubregion_IsTheUnionOfTheInputSubregions()
    {
        // The flood fills 1 to 3 along x and y; the offset has no subregion of its own, so it takes that of its input, and the shifted
        // flood is clipped to it: the pixel at 3 (shifted from 2) stays, the one at 4 (shifted from 3) is cut.
        FilterImage result = Run(
            "<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"6\" height=\"6\">"
            + "<feFlood flood-color=\"#00ff00\" x=\"1\" y=\"1\" width=\"2\" height=\"2\" color-interpolation-filters=\"sRGB\" result=\"a\"/>"
            + "<feOffset in=\"a\" dx=\"1\" dy=\"0\"/></filter>",
            new FilterImage(6, 6),
            Frame(6, 6, 6, 6));
        AssertPixel(result, 1, 1, 0f, 0f, 0f, 0f);
        AssertPixel(result, 2, 1, 0f, 1f, 0f, 1f);
        AssertPixel(result, 2, 2, 0f, 1f, 0f, 1f);
        AssertPixel(result, 3, 1, 0f, 0f, 0f, 0f);
        AssertPixel(result, 3, 2, 0f, 0f, 0f, 0f);
    }

    [TestMethod]
    public void Graph_StandardInputsGiveTheFilterRegionAsDefaultSubregion()
    {
        // The offset reads SourceGraphic, so its subregion is the whole region; the offset content is not clipped.
        FilterImage source = Image(4, 1, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
        FilterImage result = Run(
            "<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"4\" height=\"1\" color-interpolation-filters=\"sRGB\"><feOffset in=\"SourceGraphic\" dx=\"2\"/></filter>",
            source,
            Frame(4, 1, 4, 1));
        AssertPixel(result, 3, 0, 1f, 0f, 0f, 1f);
        AssertPixel(result, 1, 0, 0f, 0f, 0f, 0f);
    }

    [TestMethod]
    public void Graph_ColorSpace_DefaultIsLinearRgbAndSrgbCanBeChosen()
    {
        // Half of white plus half of black (arithmetic k2 = k3 = 0.5) is mid gray in the working space of the composite.
        // In linear light 0.5 is encoded to sRGB: 1.055 × 0.5^(1/2.4) - 0.055 = 0.73536. In sRGB it stays 0.5.
        string primitives = "<feFlood flood-color=\"#ffffff\" result=\"a\"/><feFlood flood-color=\"#000000\" result=\"b\"/>"
            + "<feComposite in=\"a\" in2=\"b\" operator=\"arithmetic\" k2=\"0.5\" k3=\"0.5\"/>";
        FilterImage linear = Run("<filter id=\"f\">" + primitives + "</filter>", new FilterImage(2, 2), Frame(2, 2, 2, 2));
        AssertPixel(linear, 0, 0, 0.73536f, 0.73536f, 0.73536f, 1f, 3e-4f);

        FilterImage srgb = Run("<filter id=\"f\" color-interpolation-filters=\"sRGB\">" + primitives + "</filter>", new FilterImage(2, 2), Frame(2, 2, 2, 2));
        AssertPixel(srgb, 0, 0, 0.5f, 0.5f, 0.5f, 1f, 1e-6f);

        // The attribute on a primitive wins over the one of the filter, and a flood of mid gray keeps its colour in both spaces.
        FilterImage flood = Run("<filter id=\"f\"><feFlood flood-color=\"#808080\" color-interpolation-filters=\"sRGB\"/></filter>", new FilterImage(2, 2), Frame(2, 2, 2, 2));
        AssertPixel(flood, 1, 1, 128f / 255f, 128f / 255f, 128f / 255f, 1f, 1e-6f);
        FilterImage floodLinear = Run("<filter id=\"f\"><feFlood flood-color=\"#808080\"/></filter>", new FilterImage(2, 2), Frame(2, 2, 2, 2));
        AssertPixel(floodLinear, 1, 1, 128f / 255f, 128f / 255f, 128f / 255f, 1f, 3e-4f);
    }

    [TestMethod]
    public void Graph_ColorSpace_IsPerPrimitiveAndConvertsBetweenPrimitives()
    {
        // A linearRGB flood followed by an sRGB offset: the flood is converted to sRGB for the offset, and the result stays the original sRGB colour.
        FilterImage result = Run(
            "<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"2\" height=\"2\"><feFlood flood-color=\"#336699\"/>"
            + "<feOffset dx=\"0\" color-interpolation-filters=\"sRGB\"/></filter>",
            new FilterImage(2, 2),
            Frame(2, 2, 2, 2));
        AssertPixel(result, 1, 1, 0.2f, 0.4f, 0.6f, 1f, 3e-4f);
    }

    [TestMethod]
    public void Graph_ResultNames_ConnectPrimitivesAndAMissingNameMeansThePreviousResult()
    {
        // 'second' reads 'first' by name; 'third' names a result that does not exist, so it reads the previous result (the second).
        FilterImage result = Run(
            "<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"3\" height=\"1\" color-interpolation-filters=\"sRGB\">"
            + "<feFlood flood-color=\"#ff0000\" x=\"0\" width=\"1\" result=\"first\"/>"
            + "<feFlood flood-color=\"#0000ff\" x=\"2\" width=\"1\" result=\"other\"/>"
            + "<feOffset in=\"first\" dx=\"1\" x=\"0\" width=\"3\" result=\"moved\"/>"
            + "<feMerge><feMergeNode in=\"nothing\"/><feMergeNode in=\"other\"/></feMerge></filter>",
            new FilterImage(3, 1),
            Frame(3, 1, 3, 1));

        // The first merge node falls back to 'moved' (red at x = 1), the second is 'other' (blue at x = 2); the merge covers the union
        // of the subregions of its inputs only when they are all results, so it is the whole region here.
        AssertPixel(result, 0, 0, 0f, 0f, 0f, 0f);
        AssertPixel(result, 1, 0, 1f, 0f, 0f, 1f);
        AssertPixel(result, 2, 0, 0f, 0f, 1f, 1f);
    }

    [TestMethod]
    public void Graph_SourceAlphaInput_IsBlackWithTheAlphaOfTheSource()
    {
        FilterImage source = Image(1, 1, 0.2f, 0.4f, 0.1f, 0.5f);
        FilterImage result = Run("<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feOffset in=\"SourceAlpha\"/></filter>", source, Frame(1, 1, 1, 1));
        AssertPixel(result, 0, 0, 0f, 0f, 0f, 0.5f);
    }

    [TestMethod]
    public void Graph_BackgroundInputs_AreTransparentBlack()
    {
        FilterImage source = Solid(2, 2, 1f, 1f, 1f, 1f);
        FilterImage result = Run("<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feOffset in=\"BackgroundImage\"/></filter>", source, Frame(2, 2, 2, 2));
        Assert.IsTrue(result.Pixels.All(static v => v == 0f));
        Assert.IsTrue(CreateGraph("<filter id=\"f\"><feOffset in=\"FillPaint\"/></filter>", out _, out _).UsesEmptyInput);
    }

    [TestMethod]
    public void Graph_EmptyFilter_EvaluatesToTransparentBlack()
    {
        FilterImage result = Run("<filter id=\"f\"/>", Solid(2, 2, 1f, 1f, 1f, 1f), Frame(2, 2, 2, 2));
        Assert.IsTrue(result.Pixels.All(static v => v == 0f));
    }

    [TestMethod]
    public void Graph_BlurWithZeroOrNegativeDeviation_PassesTheInputThrough()
    {
        FilterImage source = Image(3, 1, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f);
        foreach (string deviation in new[] { "0", "-2", "0 0", "5 -1" })
        {
            FilterImage result = Run($"<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feGaussianBlur stdDeviation=\"{deviation}\"/></filter>", source, Frame(3, 1, 3, 1));
            AssertPixel(result, 1, 0, 1f, 0f, 0f, 1f, 1e-6f);
            AssertPixel(result, 0, 0, 0f, 0f, 0f, 0f, 1e-6f);
        }
    }

    [TestMethod]
    public void Graph_BlurDeviationIsInUserUnitsAndScaledToThePixelGrid()
    {
        // stdDeviation 1.25 user units at 2 pixels per unit is σ = 2.5 pixels: three boxes of 5.
        int length = 31;
        var source = new FilterImage(length, 1);
        source.Pixels[(15 * 4) + 3] = 1f;
        FilterImage result = Run(
            $"<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"15.5\" height=\"0.5\" color-interpolation-filters=\"sRGB\"><feGaussianBlur stdDeviation=\"1.25 0\"/></filter>",
            source,
            Frame(15.5, 0.5, length, 1));
        double[] expected = ConvolveBoxes(length, 15, (2, 2), (2, 2), (2, 2));
        double[] actual = Enumerable.Range(0, length).Select(x => (double)result.Pixels[(x * 4) + 3]).ToArray();
        AssertRow(expected, actual);
    }

    [TestMethod]
    public void Graph_PrimitiveUnitsObjectBoundingBox_ScalesDeviationOffsetAndSubregion()
    {
        // The box is 8 × 4 at (0, 0) on a 16 × 8 grid covering 8 × 4 user units (2 pixels per unit). Offsets of 0.25 × 0.5 box units are
        // 2 × 2 user units, 4 × 4 pixels. The flood subregion x = 0.25, width = 0.5 is user 2..6, pixels 4..12.
        var box = new RectangleF(0f, 0f, 8f, 4f);
        FilterImage result = Run(
            "<filter id=\"f\" primitiveUnits=\"objectBoundingBox\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"8\" height=\"4\" color-interpolation-filters=\"sRGB\">"
            + "<feFlood flood-color=\"#ff0000\" x=\"0.25\" width=\"0.5\" y=\"0\" height=\"0.25\" result=\"a\"/>"
            + "<feOffset in=\"a\" dx=\"0.25\" dy=\"0.5\" x=\"0\" y=\"0\" width=\"1\" height=\"1\"/></filter>",
            new FilterImage(16, 8),
            Frame(8, 4, 16, 8, box, boxUnits: true));

        // The flood fills pixels x 4..11, y 0..1 (height 0.25 × 4 = 1 unit = 2 pixels); shifted by (4, 4) pixels: x 8..15, y 4..5.
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                bool inside = x is >= 8 and <= 15 && y is >= 4 and <= 5;
                AssertPixel(result, x, y, inside ? 1f : 0f, 0f, 0f, inside ? 1f : 0f, 1e-6f);
            }
        }
    }

    [TestMethod]
    public void Graph_DropShadow_EqualsTheBlurOffsetFloodMergeChain()
    {
        // The Filter Effects definition of feDropShadow, written out with the other primitives.
        var source = new FilterImage(24, 24);
        for (int y = 8; y < 14; y++)
        {
            for (int x = 6; x < 12; x++)
            {
                int at = ((y * 24) + x) * 4;
                source.Pixels[at] = 0.8f;
                source.Pixels[at + 1] = 0.1f;
                source.Pixels[at + 2] = 0.2f;
                source.Pixels[at + 3] = 1f;
            }
        }

        string head = "<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"12\" height=\"12\"";
        FilterImage shadow = Run(
            head + "><feDropShadow stdDeviation=\"1\" dx=\"1\" dy=\"1.5\" flood-color=\"#204080\" flood-opacity=\"0.5\"/></filter>",
            source,
            Frame(12, 12, 24, 24));
        FilterImage chain = Run(
            head + "><feGaussianBlur in=\"SourceAlpha\" stdDeviation=\"1\" result=\"b\"/><feOffset in=\"b\" dx=\"1\" dy=\"1.5\" result=\"o\"/>"
            + "<feFlood flood-color=\"#204080\" flood-opacity=\"0.5\" result=\"c\"/><feComposite in=\"c\" in2=\"o\" operator=\"in\" result=\"s\"/>"
            + "<feMerge><feMergeNode in=\"s\"/><feMergeNode in=\"SourceGraphic\"/></feMerge></filter>",
            source,
            Frame(12, 12, 24, 24));
        for (int i = 0; i < shadow.Pixels.Length; i++)
        {
            Assert.AreEqual(chain.Pixels[i], shadow.Pixels[i], 2e-6f, string.Create(CultureInfo.InvariantCulture, $"sample {i}"));
        }

        // The source is on top, opaque, where it lies; the shadow shows below and to the right of it.
        AssertPixel(shadow, 8, 10, 0.8f, 0.1f, 0.2f, 1f, 2e-6f);
        Assert.IsTrue(shadow.Pixels[((10 * 24) + 13) * 4 + 3] > 0.1f);
    }

    [TestMethod]
    public void Graph_FeColorMatrixAndTransferParse_TypeValuesAndDefaults()
    {
        // saturate with the default value (1) and an invalid matrix list are the identity; hueRotate by 180 degrees is the matrix of the spec.
        FilterImage source = Image(1, 1, 0.5f, 0.25f, 0f, 1f);
        FilterImage defaults = Run("<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feColorMatrix type=\"saturate\"/></filter>", source, Frame(1, 1, 1, 1));
        AssertPixel(defaults, 0, 0, 0.5f, 0.25f, 0f, 1f, 1e-6f);
        FilterImage invalid = Run("<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feColorMatrix values=\"1 2 3\"/></filter>", source, Frame(1, 1, 1, 1));
        AssertPixel(invalid, 0, 0, 0.5f, 0.25f, 0f, 1f, 1e-6f);

        // cos 180 = -1, sin 180 = 0: row 1 is (0.213 - 0.787 × ... ) written out from the spec's matrix.
        FilterImage rotated = Run("<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feColorMatrix type=\"hueRotate\" values=\"180\"/></filter>", source, Frame(1, 1, 1, 1));
        float r = (0.5f * (0.213f - 0.787f)) + (0.25f * (0.715f + 0.715f)) + (0f * (0.072f + 0.072f));
        float g = (0.5f * (0.213f + 0.213f)) + (0.25f * (0.715f - 0.285f)) + (0f * (0.072f + 0.072f));
        float b = (0.5f * (0.213f + 0.213f)) + (0.25f * (0.715f + 0.715f)) + (0f * (0.072f - 0.928f));
        AssertPixel(rotated, 0, 0, r, g, b, 1f, 1e-5f);
    }

    [TestMethod]
    public void Graph_ComponentTransfer_LastFunctionOfAComponentWins()
    {
        FilterImage source = Image(1, 1, 0.5f, 0.5f, 0.5f, 1f);
        FilterImage result = Run(
            "<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feComponentTransfer><feFuncR type=\"linear\" slope=\"0\" intercept=\"1\"/>"
            + "<feFuncR type=\"table\" tableValues=\"0 0.5\"/><feFuncG type=\"discrete\" tableValues=\"0.2 0.9\"/><feFuncB type=\"bogus\"/></feComponentTransfer></filter>",
            source,
            Frame(1, 1, 1, 1));

        // Red: the table 0..0.5 at 0.5 gives 0.25. Green: discrete with two values, 0.5 falls in the second step: 0.9. Blue: unknown type is the identity.
        AssertPixel(result, 0, 0, 0.25f, 0.9f, 0.5f, 1f, 1e-6f);
    }

    // ---- the filter region ----

    private static FilterRegionStatus Resolve(string attributes, RectangleF? box, out FilterRegion region, double viewport = 200.0)
    {
        SvgDocument document = Load($"<defs><filter id=\"f\" {attributes}/></defs>");
        SvgElement filter = document.GetElementById("f")!;
        var cascade = Cascade.Create(document, new DiagnosticsReporter(new CollectingDiagnosticsSink()), new CancellationCheckpoint(s_none));
        return SvgFilterGraph.TryResolveRegion(filter, cascade.GetStyle(filter), () => box, viewport, viewport / 2.0, out region);
    }

    [TestMethod]
    public void Region_Defaults_AreMinusTenPercentAndOneHundredTwentyPercentOfTheBox()
    {
        var box = new RectangleF(10f, 20f, 50f, 30f);
        Assert.AreEqual(FilterRegionStatus.Ok, Resolve(string.Empty, box, out FilterRegion region));

        // x = 10 + (-0.1 × 50) = 5, y = 20 - 3 = 17, width = 1.2 × 50 = 60, height = 1.2 × 30 = 36.
        Assert.AreEqual(5.0, region.X, 1e-9);
        Assert.AreEqual(17.0, region.Y, 1e-9);
        Assert.AreEqual(60.0, region.Width, 1e-9);
        Assert.AreEqual(36.0, region.Height, 1e-9);
        Assert.IsFalse(region.PrimitiveUnitsBoundingBox);
    }

    [TestMethod]
    public void Region_BoundingBoxUnits_TakeFractionsAndPercentages()
    {
        var box = new RectangleF(0f, 0f, 100f, 50f);
        Assert.AreEqual(FilterRegionStatus.Ok, Resolve("x=\"0\" y=\"-0.5\" width=\"50%\" height=\"2\"", box, out FilterRegion region));
        Assert.AreEqual(0.0, region.X, 1e-9);
        Assert.AreEqual(-25.0, region.Y, 1e-9);
        Assert.AreEqual(50.0, region.Width, 1e-9);
        Assert.AreEqual(100.0, region.Height, 1e-9);
    }

    [TestMethod]
    public void Region_UserSpaceOnUse_TakesLengthsAndPercentagesOfTheViewport()
    {
        // The viewport is 200 × 100; the defaults are percentages of it: -10% → -20 and -10, 120% → 240 and 120. A box is not needed.
        Assert.AreEqual(FilterRegionStatus.Ok, Resolve("filterUnits=\"userSpaceOnUse\"", null, out FilterRegion region));
        Assert.AreEqual(-20.0, region.X, 1e-9);
        Assert.AreEqual(-10.0, region.Y, 1e-9);
        Assert.AreEqual(240.0, region.Width, 1e-9);
        Assert.AreEqual(120.0, region.Height, 1e-9);
        Assert.AreEqual(FilterRegionStatus.Ok, Resolve("filterUnits=\"userSpaceOnUse\" x=\"5\" y=\"6mm\" width=\"10%\" height=\"7\"", null, out region));
        Assert.AreEqual(5.0, region.X, 1e-9);
        Assert.AreEqual(6.0 * 96.0 / 25.4, region.Y, 1e-9);
        Assert.AreEqual(20.0, region.Width, 1e-9);
        Assert.AreEqual(7.0, region.Height, 1e-9);
    }

    [TestMethod]
    public void Region_WithoutAreaOrBox_HidesTheElement()
    {
        Assert.AreEqual(FilterRegionStatus.NotRendered, Resolve(string.Empty, null, out _));
        Assert.AreEqual(FilterRegionStatus.NotRendered, Resolve(string.Empty, new RectangleF(0f, 0f, 0f, 10f), out _));
        Assert.AreEqual(FilterRegionStatus.NotRendered, Resolve("width=\"0\"", new RectangleF(0f, 0f, 10f, 10f), out _));
        Assert.AreEqual(FilterRegionStatus.NotRendered, Resolve("filterUnits=\"userSpaceOnUse\" height=\"-5\"", null, out _));

        // primitiveUnits objectBoundingBox needs the box too, whatever the units of the region.
        Assert.AreEqual(FilterRegionStatus.NotRendered, Resolve("filterUnits=\"userSpaceOnUse\" primitiveUnits=\"objectBoundingBox\" x=\"0\" y=\"0\" width=\"5\" height=\"5\"", null, out _));
        Assert.AreEqual(FilterRegionStatus.Ok, Resolve("filterUnits=\"userSpaceOnUse\" primitiveUnits=\"objectBoundingBox\" x=\"0\" y=\"0\" width=\"5\" height=\"5\"", new RectangleF(1f, 1f, 2f, 2f), out FilterRegion region));
        Assert.IsTrue(region.PrimitiveUnitsBoundingBox);
        Assert.AreEqual(new RectangleF(1f, 1f, 2f, 2f), region.BoundingBox);
    }

    // ---- filters in the render tree ----

    private sealed class RecordingRasterizer : IDisplayListRasterizer
    {
        private readonly Func<PixelSize, RasterImage>? _make;

        internal RecordingRasterizer(Func<PixelSize, RasterImage>? make = null)
        {
            _make = make;
        }

        internal List<PixelSize> Sizes { get; } = [];

        internal List<string> Lists { get; } = [];

        public RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct)
        {
            Sizes.Add(size);
            Lists.Add(DisplayListTextWriter.ToText(list));
            return _make is not null ? _make(size) : RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied);
        }
    }

    private sealed class RecordingSink : ISvgFilterImageSink
    {
        internal List<(int Width, int Height, byte[] Pixels)> Images { get; } = [];

        public ImageId AddImage(DisplayListBuilder builder, RasterImage image, CancellationToken ct)
        {
            byte[] pixels = new byte[image.Width * image.Height * 4];
            for (int y = 0; y < image.Height; y++)
            {
                image.GetRowSpan(y).CopyTo(pixels.AsSpan(y * image.Width * 4));
            }

            Images.Add((image.Width, image.Height, pixels));
            return builder.AddImage(ImageResource.CreateRaster(BlobId.Compute(pixels), PowerSharp.Graphics.Images.ImageFormat.Png, new Size2I(image.Width, image.Height)));
        }
    }

    // A premultiplied image with a rectangle of the given pixels (and transparent elsewhere), as a rasterizer that drew a square would return it.
    private static RasterImage Painted(PixelSize size, PixelRect area, byte r, byte g, byte b, byte a)
    {
        var image = RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied);
        for (int y = area.Y; y < area.Y + area.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = area.X; x < area.X + area.Width; x++)
            {
                row[x * 4] = r;
                row[(x * 4) + 1] = g;
                row[(x * 4) + 2] = b;
                row[(x * 4) + 3] = a;
            }
        }

        return image;
    }

    private static string Render(string body, SvgRenderOptions? options = null, CollectingDiagnosticsSink? sink = null)
    {
        SvgDocument document = Load(body);
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        var tree = new SvgRenderTree(document, options ?? new SvgRenderOptions(), new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
        tree.Render(builder);
        string text = DisplayListTextWriter.ToText(builder.Build());
        string[] lines = text.Split('\n');
        Assert.StartsWith("psdl-text 1", lines[0]);
        return string.Join('\n', lines[4..]);
    }

    private static SvgRenderOptions Options(RecordingRasterizer? rasterizer, RecordingSink? sink, double resolution = 2.0, ImageLimits? limits = null)
    {
        return new SvgRenderOptions
        {
            Filters = new SvgFilterSettings { Rasterizer = rasterizer, Images = sink, Resolution = resolution },
            Limits = limits ?? ImageLimits.Default,
        };
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    // A 40 × 20 rectangle at (10, 10): the default filter region is x 6, y 8, 48 × 24 user units, 96 × 48 pixels at two pixels per unit.
    private const string Square = "<rect x=\"10\" y=\"10\" width=\"40\" height=\"20\"";

    [TestMethod]
    public void Tree_WithoutARasterizer_DrawsTheElementUnfilteredAndReportsPs1410()
    {
        string filter = "<filter id=\"f\"><feOffset dx=\"5\"/></filter>";
        var sink = new CollectingDiagnosticsSink();
        string filtered = Render(filter + Square + " filter=\"url(#f)\"/>", null, sink);
        string plain = Render(filter + Square + "/>");
        Assert.AreEqual(plain, filtered);
        CollectionAssert.AreEqual(s_ps1410, Codes(sink));

        // A settings object without an image sink is as good as none.
        var second = new CollectingDiagnosticsSink();
        Assert.AreEqual(plain, Render(filter + Square + " filter=\"url(#f)\"/>", Options(new RecordingRasterizer(), null), second));
        CollectionAssert.AreEqual(s_ps1410, Codes(second));
    }

    [TestMethod]
    public void Tree_FilteredRectangle_IsRasterizedOnTheGridOfTheRegionAndDrawnAsAnImage()
    {
        var rasterizer = new RecordingRasterizer(size => Painted(size, new PixelRect(8, 8, 80, 32), 255, 0, 0, 255));
        var images = new RecordingSink();
        var diagnostics = new CollectingDiagnosticsSink();
        string text = Render("<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feOffset dx=\"0\"/></filter>" + Square + " filter=\"url(#f)\"/>", Options(rasterizer, images), diagnostics);

        // Region: x = 10 - 0.1 × 40 = 6, y = 10 - 0.1 × 20 = 8, width 48, height 24; two pixels per unit: 96 × 48 pixels.
        Assert.HasCount(1, rasterizer.Sizes);
        Assert.AreEqual(new PixelSize(96, 48), rasterizer.Sizes[0]);

        // The content is recorded under the map from user space to the grid: scale 2, translation (-12, -16) puts the rectangle at pixel (8, 4).
        Assert.Contains("[2 0 0 2 -12 -16]", rasterizer.Lists[0]);
        Assert.Contains("M 10 10 L 50 10 L 50 30 L 10 30 Z", rasterizer.Lists[0]);

        // The result is one image drawn over the region, in user space.
        Assert.Contains("DrawImage img1 [48 0 0 24 6 8]", text);
        Assert.DoesNotContain("FillPath", text);
        Assert.HasCount(1, images.Images);
        Assert.AreEqual(96, images.Images[0].Width);
        Assert.AreEqual(48, images.Images[0].Height);
        Assert.IsEmpty(diagnostics.Diagnostics);

        // The offset of 0 passes the rasterized red rectangle through: opaque red where it was drawn, transparent elsewhere.
        byte[] pixels = images.Images[0].Pixels;
        Assert.AreEqual((byte)255, pixels[(((8 * 96) + 8) * 4)]);
        Assert.AreEqual((byte)255, pixels[(((8 * 96) + 8) * 4) + 3]);
        Assert.AreEqual((byte)0, pixels[(((7 * 96) + 8) * 4) + 3]);
        Assert.AreEqual((byte)0, pixels[(((8 * 96) + 7) * 4) + 3]);
    }

    [TestMethod]
    public void Tree_FilterOutputIsEvaluatedPerPrimitive_FloodAndComposite()
    {
        // Flood #00ff00 in the subregion x 8 to 12 user units, y 10 to 14 composited "in" the source: only where the red rectangle is.
        var rasterizer = new RecordingRasterizer(size => Painted(size, new PixelRect(8, 8, 80, 32), 255, 0, 0, 255));
        var images = new RecordingSink();
        Render(
            "<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feFlood flood-color=\"#00ff00\" x=\"8\" y=\"10\" width=\"4\" height=\"4\" result=\"c\"/>"
            + "<feComposite in=\"c\" in2=\"SourceGraphic\" operator=\"in\" x=\"6\" y=\"8\" width=\"48\" height=\"24\"/></filter>"
            + Square + " filter=\"url(#f)\"/>",
            Options(rasterizer, images));

        // Flood pixels: x (8 - 6) × 2 = 4 to 12, y (10 - 8) × 2 = 4 to 12; the source rectangle covers x 8 to 87, y 8 to 39, so the overlap is x 8..11, y 8..11.
        byte[] pixels = images.Images[0].Pixels;
        for (int y = 0; y < 48; y++)
        {
            for (int x = 0; x < 96; x++)
            {
                bool inside = x is >= 8 and < 12 && y is >= 8 and < 12;
                int at = ((y * 96) + x) * 4;
                Assert.AreEqual(inside ? (byte)255 : (byte)0, pixels[at + 3], string.Create(CultureInfo.InvariantCulture, $"alpha at ({x}, {y})"));
                if (inside)
                {
                    Assert.AreEqual((byte)0, pixels[at]);
                    Assert.AreEqual((byte)255, pixels[at + 1]);
                }
            }
        }
    }

    [TestMethod]
    public void Tree_FilterThenOpacity_OpacityActsOnTheFilteredImage()
    {
        var rasterizer = new RecordingRasterizer();
        string text = Render(
            "<filter id=\"f\"><feOffset/></filter>" + Square + " filter=\"url(#f)\" opacity=\"0.5\"/>",
            Options(rasterizer, new RecordingSink()));
        int layer = text.IndexOf("PushLayer", StringComparison.Ordinal);
        int image = text.IndexOf("DrawImage", StringComparison.Ordinal);
        int pop = text.IndexOf("PopLayer", StringComparison.Ordinal);
        Assert.IsTrue(layer >= 0 && layer < image && image < pop, text);

        // The rectangle itself is drawn in full opacity into the content that the rasterizer receives, with no layer.
        Assert.DoesNotContain("PushLayer", rasterizer.Lists[0]);
        Assert.Contains("opacity", text);
    }

    [TestMethod]
    public void Tree_FilterThenClipPath_ClipActsOnTheFilteredImage()
    {
        var rasterizer = new RecordingRasterizer();
        string text = Render(
            "<filter id=\"f\"><feOffset/></filter><clipPath id=\"c\"><rect x=\"0\" y=\"0\" width=\"20\" height=\"20\"/></clipPath>"
            + Square + " filter=\"url(#f)\" clip-path=\"url(#c)\"/>",
            Options(rasterizer, new RecordingSink()));
        int clip = text.IndexOf("PushClip", StringComparison.Ordinal);
        int image = text.IndexOf("DrawImage", StringComparison.Ordinal);
        Assert.IsTrue(clip >= 0 && clip < image, text);
        Assert.DoesNotContain("PushClip", rasterizer.Lists[0]);
    }

    [TestMethod]
    public void Tree_FilteredGroup_RecordsAllItsChildrenIntoOneRaster()
    {
        var rasterizer = new RecordingRasterizer();
        var images = new RecordingSink();
        string text = Render(
            "<filter id=\"f\"><feOffset/></filter><g filter=\"url(#f)\"><rect x=\"0\" y=\"0\" width=\"10\" height=\"10\"/>"
            + "<rect x=\"30\" y=\"40\" width=\"10\" height=\"10\" fill=\"red\"/></g>",
            Options(rasterizer, images));

        // The box of the group is 0..40 by 0..50: region x -4, y -5, 48 × 60; 96 × 120 pixels; one image for both rectangles.
        Assert.HasCount(1, rasterizer.Sizes);
        Assert.AreEqual(new PixelSize(96, 120), rasterizer.Sizes[0]);
        Assert.Contains("M 0 0 L 10 0 L 10 10 L 0 10 Z", rasterizer.Lists[0]);
        Assert.Contains("M 30 40 L 40 40 L 40 50 L 30 50 Z", rasterizer.Lists[0]);
        Assert.Contains("DrawImage img1 [48 0 0 60 -4 -5]", text);
        Assert.DoesNotContain("FillPath", text);
    }

    [TestMethod]
    public void Tree_TransformsScaleTheGrid_AndTheImageIsDrawnInUserSpace()
    {
        // The element's transform scale(2) doubles the pixels per user unit of the viewport: 4 pixels per unit, so 12 × 12 units give 48 × 48.
        var rasterizer = new RecordingRasterizer();
        string text = Render(
            "<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"12\" height=\"12\"><feOffset/></filter>"
            + "<rect width=\"10\" height=\"10\" transform=\"translate(5 5) scale(2)\" filter=\"url(#f)\"/>",
            Options(rasterizer, new RecordingSink()));
        Assert.AreEqual(new PixelSize(48, 48), rasterizer.Sizes[0]);
        Assert.Contains("[4 0 0 4 0 0]", rasterizer.Lists[0]);

        // The image is drawn after the element's transform: translate(5 5) scale(2).
        Assert.Contains("PushTransform [2 0 0 2 5 5]", text);
        Assert.Contains("DrawImage img1 [12 0 0 12 0 0]", text);
    }

    [TestMethod]
    public void Tree_FilterResolutionOption_ChangesThePixelsPerUnit()
    {
        var rasterizer = new RecordingRasterizer();
        Render("<filter id=\"f\"><feOffset/></filter>" + Square + " filter=\"url(#f)\"/>", Options(rasterizer, new RecordingSink(), resolution: 0.5));
        Assert.AreEqual(new PixelSize(24, 12), rasterizer.Sizes[0]);
    }

    [TestMethod]
    public void Tree_TooLargeGrid_IsMadeSmallerWithPs1416()
    {
        var rasterizer = new RecordingRasterizer();
        var diagnostics = new CollectingDiagnosticsSink();
        Render(
            "<filter id=\"f\"><feOffset/></filter>" + Square + " filter=\"url(#f)\"/>",
            Options(rasterizer, new RecordingSink(), limits: ImageLimits.Default with { MaxPixels = 1000 }),
            diagnostics);
        PixelSize size = rasterizer.Sizes[0];
        Assert.IsTrue((long)size.Width * size.Height <= 1000, $"{size}");
        Assert.IsTrue(size.Width > 1 && size.Height > 1);

        // The aspect ratio of the region (2:1) is kept to a pixel.
        Assert.AreEqual(2.0, (double)size.Width / size.Height, 0.2);
        CollectionAssert.Contains(Codes(diagnostics), "PS1416");
    }

    [TestMethod]
    public void Tree_FiltersTogetherAreBoundedByTheBudgetOfPixels()
    {
        // Each grid is 96 × 48 = 4608 pixels; the budget is 10,000, so the third filtered element is drawn unfiltered.
        var rasterizer = new RecordingRasterizer();
        var diagnostics = new CollectingDiagnosticsSink();
        string text = Render(
            "<filter id=\"f\"><feOffset/></filter>" + Square + " filter=\"url(#f)\"/>" + Square + " filter=\"url(#f)\"/>" + Square + " filter=\"url(#f)\"/>",
            Options(rasterizer, new RecordingSink(), limits: ImageLimits.Default with { MaxPixels = 10_000 }),
            diagnostics);
        Assert.HasCount(2, rasterizer.Sizes);
        Assert.AreEqual(1, text.Split("FillPath").Length - 1);
        CollectionAssert.Contains(Codes(diagnostics), "PS1416");
    }

    [TestMethod]
    public void Tree_UnsupportedPrimitive_DropsTheWholeFilterWithPs1410()
    {
        var rasterizer = new RecordingRasterizer();
        var diagnostics = new CollectingDiagnosticsSink();
        string filter = "<filter id=\"f\"><feOffset dx=\"4\"/><feTurbulence baseFrequency=\"0.1\"/></filter>";
        string text = Render(filter + Square + " filter=\"url(#f)\"/>", Options(rasterizer, new RecordingSink()), diagnostics);
        Assert.AreEqual(Render(filter + Square + "/>"), text);
        Assert.IsEmpty(rasterizer.Sizes);
        CollectionAssert.AreEqual(s_ps1410, Codes(diagnostics));
    }

    [TestMethod]
    public void Tree_IgnoredReferences_LeaveTheElementUnfiltered()
    {
        var rasterizer = new RecordingRasterizer();
        string plain = Render(Square + "/>");
        var diagnostics = new CollectingDiagnosticsSink();

        // A reference to nothing, to an element that is not a filter, and a filter function (not supported: PS1410).
        Assert.AreEqual(plain, Render(Square + " filter=\"url(#missing)\"/>", Options(rasterizer, new RecordingSink()), diagnostics));
        Assert.AreEqual(plain, Render("<g id=\"g\"/>" + Square + " filter=\"url(#g)\"/>", Options(rasterizer, new RecordingSink()), diagnostics));
        Assert.IsEmpty(diagnostics.Diagnostics);
        Assert.AreEqual(plain, Render(Square + " filter=\"blur(3px)\"/>", Options(rasterizer, new RecordingSink()), diagnostics));
        CollectionAssert.AreEqual(s_ps1410, Codes(diagnostics));
        Assert.IsEmpty(rasterizer.Sizes);
    }

    [TestMethod]
    public void Tree_NoneAndNoFilter_NeverCallTheRasterizer()
    {
        var rasterizer = new RecordingRasterizer();
        Render("<filter id=\"f\"><feOffset/></filter>" + Square + " filter=\"none\"/>" + Square + "/>", Options(rasterizer, new RecordingSink()));
        Assert.IsEmpty(rasterizer.Sizes);
    }

    [TestMethod]
    public void Tree_EmptyFilterAndEmptyRegion_HideTheElement()
    {
        var rasterizer = new RecordingRasterizer();
        string empty = Render("<filter id=\"f\"/>" + Square + " filter=\"url(#f)\"/>", Options(rasterizer, new RecordingSink()));
        Assert.AreEqual(string.Empty, empty);
        string noArea = Render("<filter id=\"f\" width=\"0\"><feOffset/></filter>" + Square + " filter=\"url(#f)\"/>", Options(rasterizer, new RecordingSink()));
        Assert.AreEqual(string.Empty, noArea);

        // A box-unit filter on an element without a box (an empty group) hides it too.
        string noBox = Render("<filter id=\"f\"><feOffset/></filter><g filter=\"url(#f)\"><rect width=\"0\" height=\"0\"/></g>", Options(rasterizer, new RecordingSink()));
        Assert.AreEqual(string.Empty, noBox);
        Assert.IsEmpty(rasterizer.Sizes);
    }

    [TestMethod]
    public void Tree_RasterizerResultOfAnotherSize_FallsBackToTheUnfilteredContentWithPs1410()
    {
        var rasterizer = new RecordingRasterizer(size => RasterImage.Create(3, 3, PixelFormat.Rgba32Premultiplied));
        var images = new RecordingSink();
        var diagnostics = new CollectingDiagnosticsSink();
        string text = Render("<filter id=\"f\"><feOffset/></filter>" + Square + " filter=\"url(#f)\"/>", Options(rasterizer, images), diagnostics);
        Assert.IsEmpty(images.Images);
        CollectionAssert.AreEqual(s_ps1410, Codes(diagnostics));

        // The content comes back in the space of the element, as a sub-list under the inverse of the map to the grid.
        Assert.Contains("DrawList", text);
        Assert.DoesNotContain("DrawImage", text);
    }

    [TestMethod]
    public void Tree_RasterizerFormats_BgraAndStraightAreConverted()
    {
        // Opaque blue as the rasterizer might return it: BGRA premultiplied, and RGBA with straight alpha at half coverage.
        foreach ((PixelFormat format, byte[] pixel, byte expectedBlue, byte expectedAlpha) in new (PixelFormat, byte[], byte, byte)[]
        {
            (PixelFormat.Bgra32Premultiplied, [255, 0, 0, 255], 255, 255),
            (PixelFormat.Rgba32, [0, 0, 255, 128], 128, 128),
        })
        {
            var rasterizer = new RecordingRasterizer(size =>
            {
                var image = RasterImage.Create(size.Width, size.Height, format);
                for (int y = 0; y < size.Height; y++)
                {
                    Span<byte> row = image.GetRowSpan(y);
                    for (int x = 0; x < size.Width; x++)
                    {
                        pixel.CopyTo(row[(x * 4)..]);
                    }
                }

                return image;
            });
            var images = new RecordingSink();
            Render("<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feOffset/></filter>" + Square + " filter=\"url(#f)\"/>", Options(rasterizer, images));

            // The result is straight alpha: blue at alpha 1, or blue at half alpha, in both cases the colour (0, 0, 255).
            byte[] pixels = images.Images[0].Pixels;
            Assert.AreEqual((byte)0, pixels[0], format.ToString());
            Assert.AreEqual((byte)255, pixels[2], format.ToString());
            Assert.AreEqual(expectedAlpha, pixels[3], format.ToString());
            Assert.IsTrue(expectedBlue > 0);
        }
    }

    [TestMethod]
    public void Tree_FilteredUse_FiltersTheInstance()
    {
        var rasterizer = new RecordingRasterizer();
        string text = Render(
            "<filter id=\"f\"><feOffset/></filter><defs><rect id=\"r\" width=\"10\" height=\"10\"/></defs><use href=\"#r\" x=\"20\" y=\"30\" filter=\"url(#f)\"/>",
            Options(rasterizer, new RecordingSink()));

        // The box of the instance is 20..30 by 30..40; the region x 19, y 29, 12 × 12 units: 24 × 24 pixels.
        Assert.AreEqual(new PixelSize(24, 24), rasterizer.Sizes[0]);
        Assert.Contains("DrawImage img1 [12 0 0 12 19 29]", text);
    }

    [TestMethod]
    public void Tree_NestedFilters_EvaluateTheInnerOneFirst()
    {
        var rasterizer = new RecordingRasterizer();
        var images = new RecordingSink();
        Render(
            "<filter id=\"f\"><feOffset/></filter><g filter=\"url(#f)\"><rect width=\"10\" height=\"10\" filter=\"url(#f)\"/></g>",
            Options(rasterizer, images));

        // The inner rectangle (region 12 × 12 units, 24 × 24 pixels) is rasterized first; the outer group sees its image in its content.
        Assert.HasCount(2, rasterizer.Sizes);
        Assert.AreEqual(new PixelSize(24, 24), rasterizer.Sizes[0]);
        Assert.AreEqual(new PixelSize(24, 24), rasterizer.Sizes[1]);
        Assert.Contains("DrawImage", rasterizer.Lists[1]);
        Assert.DoesNotContain("FillPath", rasterizer.Lists[1]);
    }

    [TestMethod]
    public void Tree_SinkSeesSrgbStraightRgbaOfTheGridSize()
    {
        // 50 % flood of #804020 in the sRGB space gives the straight colour (128, 64, 32) at alpha 128 (rounded to the nearest).
        var rasterizer = new RecordingRasterizer();
        var images = new RecordingSink();
        Render(
            "<filter id=\"f\" color-interpolation-filters=\"sRGB\"><feFlood flood-color=\"#804020\" flood-opacity=\"0.5\"/></filter>" + Square + " filter=\"url(#f)\"/>",
            Options(rasterizer, images));
        byte[] pixels = images.Images[0].Pixels;
        Assert.AreEqual(96 * 48 * 4, pixels.Length);
        Assert.AreEqual((byte)128, pixels[0]);
        Assert.AreEqual((byte)64, pixels[1]);
        Assert.AreEqual((byte)32, pixels[2]);
        Assert.AreEqual((byte)128, pixels[3]);
    }

    [TestMethod]
    public void BlobStoreSink_StoresAPngAndDrawsItsResource()
    {
        using var store = new BlobStore();
        var sink = new BlobStoreFilterImageSink(store);
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        using var image = RasterImage.Create(3, 2, PixelFormat.Rgba32);
        image.GetRowSpan(0)[0] = 200;
        image.GetRowSpan(0)[3] = 255;
        ImageId id = sink.AddImage(builder, image, s_none);
        builder.DrawImage(id, System.Numerics.Matrix3x2.Identity, new RectangleF(0f, 0f, 1f, 1f));
        string text = DisplayListTextWriter.ToText(builder.Build());
        Assert.Contains("DrawImage img1", text);
        Assert.AreEqual(1, store.Count);
        BlobId blob = store.GetIds()[0];
        using Stream stream = store.Get(blob).OpenRead();
        byte[] head = new byte[8];
        stream.ReadExactly(head);
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, head);
    }

    [TestMethod]
    public void Rasterizer_PixelSizeIsAValue()
    {
        Assert.AreEqual(new PixelSize(3, 4), new PixelSize(3, 4));
        Assert.AreNotEqual(new PixelSize(3, 4), new PixelSize(4, 3));
    }
}
