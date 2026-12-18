// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Blending;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Blending;

/// <summary>
/// The non-separable blend modes (T25.05.04, FR-RAS-203, RR-RAS-009). The expected values come from a float64 model written here from
/// W3C Compositing and Blending Level 1, section 10.2 (Lum, ClipColor, SetLum, Sat and SetSat, with SetSat on the sorted channels as the
/// standard writes it) and section 5.1 (the general formula c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s),
/// α_o = α_s + α_b (1 − α_s)), with C = c ÷ α and C = 0 when α = 0. One 8-bit step is the tolerance the task allows.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-203")]
[Requirement("RR-RAS-009")]
public sealed class NonSeparableBlendTests
{
    private const int PageSize = 64;

    // The SHA-256 of the 64 × 64 page of Layer_Luminosity_OverAGradientBackdrop_MatchesTheReferenceAndItsGolden. It was computed on x64
    // from this implementation after the page was checked against the float64 reference within one 8-bit step; it pins the bytes, so that
    // a change of the order of operations, of the rounding or of the SIMD path shows here.
    private const string LuminosityGoldenHash = "3812A2350C1A3F588021F9C852F141F022DB6F6B8EDCAE259C42C43E98035A77";

    private static readonly BlendMode[] s_nonSeparable = [BlendMode.Hue, BlendMode.Saturation, BlendMode.Color, BlendMode.Luminosity];

    // ------------------------------------------------------------------ the float64 reference

    private static double RefLum(double[] c)
    {
        return (0.3 * c[0]) + (0.59 * c[1]) + (0.11 * c[2]);
    }

    private static double RefSat(double[] c)
    {
        return Math.Max(c[0], Math.Max(c[1], c[2])) - Math.Min(c[0], Math.Min(c[1], c[2]));
    }

    private static double[] RefClipColor(double[] c)
    {
        double l = RefLum(c);
        double n = Math.Min(c[0], Math.Min(c[1], c[2]));
        double x = Math.Max(c[0], Math.Max(c[1], c[2]));
        double[] result = (double[])c.Clone();
        if (n < 0)
        {
            for (int i = 0; i < 3; i++)
            {
                result[i] = l + (((result[i] - l) * l) / (l - n));
            }
        }

        if (x > 1)
        {
            for (int i = 0; i < 3; i++)
            {
                result[i] = l + (((result[i] - l) * (1 - l)) / (x - l));
            }
        }

        return result;
    }

    private static double[] RefSetLum(double[] c, double l)
    {
        double d = l - RefLum(c);
        return RefClipColor([c[0] + d, c[1] + d, c[2] + d]);
    }

    // SetSat as the standard writes it: sort the channels into max, mid and min, then mid = ((mid − min) × s) ÷ (max − min), max = s
    // when max > min, otherwise mid = max = 0, and min = 0.
    private static double[] RefSetSat(double[] c, double s)
    {
        int[] order = [0, 1, 2];
        Array.Sort(order, (a, b) => c[b].CompareTo(c[a]));
        int max = order[0];
        int mid = order[1];
        int min = order[2];
        double[] result = new double[3];
        if (c[max] > c[min])
        {
            result[mid] = ((c[mid] - c[min]) * s) / (c[max] - c[min]);
            result[max] = s;
        }

        result[min] = 0;
        return result;
    }

    private static double[] ReferenceFunction(BlendMode mode, double[] cb, double[] cs)
    {
        return mode switch
        {
            BlendMode.Hue => RefSetLum(RefSetSat(cs, RefSat(cb)), RefLum(cb)),
            BlendMode.Saturation => RefSetLum(RefSetSat(cb, RefSat(cs)), RefLum(cb)),
            BlendMode.Color => RefSetLum(cs, RefLum(cb)),
            BlendMode.Luminosity => RefSetLum(cb, RefLum(cs)),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a non-separable mode."),
        };
    }

    // The three colour channels of the general formula, in 8-bit units (0 to 255), from premultiplied 8-bit inputs (R, G, B, A).
    private static double[] ReferencePixel(BlendMode mode, ReadOnlySpan<int> source, ReadOnlySpan<int> backdrop)
    {
        int sa = source[3];
        int ba = backdrop[3];
        double alphaS = sa / 255.0;
        double alphaB = ba / 255.0;
        double[] cs = new double[3];
        double[] cb = new double[3];
        for (int i = 0; i < 3; i++)
        {
            cs[i] = sa == 0 ? 0 : Math.Min(1, source[i] / (double)sa);
            cb[i] = ba == 0 ? 0 : Math.Min(1, backdrop[i] / (double)ba);
        }

        double[] blended = ReferenceFunction(mode, cb, cs);
        double[] result = new double[3];
        for (int i = 0; i < 3; i++)
        {
            result[i] = (((source[i] / 255.0) * (1 - alphaB)) + ((backdrop[i] / 255.0) * (1 - alphaS)) + (alphaS * alphaB * blended[i])) * 255;
        }

        return result;
    }

    private static double ReferenceAlpha(int sa, int ba)
    {
        return sa + (ba * (1 - (sa / 255.0)));
    }

    // The premultiplied 8-bit value of an unpremultiplied 8-bit value v at alpha a: round(v × a ÷ 255).
    private static int Premultiply(int v, int a)
    {
        return ((v * a) + 127) / 255;
    }

    private static double[] ToDouble(BlendColor color)
    {
        return [color.R, color.G, color.B];
    }

    // ------------------------------------------------------------------ classification

    [TestMethod]
    public void IsNonSeparable_IsTrueForTheFourNonSeparableModesOnly_AndEveryModeButNormalHasABlendFunction()
    {
        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
        {
            bool expected = Array.IndexOf(s_nonSeparable, mode) >= 0;
            Assert.AreEqual(expected, NonSeparableBlend.IsNonSeparable(mode), mode.ToString());
            Assert.AreEqual(mode != BlendMode.Normal, BlendCompositor.HasBlendFunction(mode), mode.ToString());
        }
    }

    [TestMethod]
    public void Evaluate_RejectsAModeThatIsNotNonSeparable()
    {
        var grey = new BlendColor(0.5f, 0.5f, 0.5f);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NonSeparableBlend.Evaluate(BlendMode.Normal, grey, grey));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NonSeparableBlend.Evaluate(BlendMode.Multiply, grey, grey));
    }

    // ------------------------------------------------------------------ the auxiliary functions

    [TestMethod]
    public void Lum_UsesTheW3CWeights()
    {
        Assert.AreEqual(0.3, NonSeparableBlend.Lum(new BlendColor(1f, 0f, 0f)), 1e-7);
        Assert.AreEqual(0.59, NonSeparableBlend.Lum(new BlendColor(0f, 1f, 0f)), 1e-7);
        Assert.AreEqual(0.11, NonSeparableBlend.Lum(new BlendColor(0f, 0f, 1f)), 1e-7);
        Assert.AreEqual(1f, NonSeparableBlend.Lum(new BlendColor(1f, 1f, 1f)), "White has luminosity 1 exactly in float32.");
        Assert.AreEqual(0f, NonSeparableBlend.Lum(default));
    }

    [TestMethod]
    public void Sat_IsTheRangeOfTheChannels()
    {
        Assert.AreEqual(0.75f, NonSeparableBlend.Sat(new BlendColor(0.25f, 1f, 0.5f)));
        Assert.AreEqual(0f, NonSeparableBlend.Sat(new BlendColor(0.4f, 0.4f, 0.4f)));
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(0.25f)]
    [DataRow(0.5f)]
    [DataRow(1f)]
    public void SetSat_OfAGreyColour_IsBlack(float grey)
    {
        foreach (float saturation in new[] { 0f, 0.3f, 1f })
        {
            Assert.AreEqual(default, NonSeparableBlend.SetSat(new BlendColor(grey, grey, grey), saturation), $"grey {grey}, s {saturation}");
        }
    }

    [TestMethod]
    public void SetSat_KeepsTheOrderOfTheChannels()
    {
        Assert.AreEqual(new BlendColor(0.25f, 0.5f, 0f), NonSeparableBlend.SetSat(new BlendColor(0.375f, 0.625f, 0.125f), 0.5f));

        // Two channels equal to the maximum both become s, two equal to the minimum both become 0.
        Assert.AreEqual(new BlendColor(0.8f, 0.8f, 0f), NonSeparableBlend.SetSat(new BlendColor(0.9f, 0.9f, 0.1f), 0.8f));
        Assert.AreEqual(new BlendColor(0f, 0.6f, 0f), NonSeparableBlend.SetSat(new BlendColor(0.3f, 0.7f, 0.3f), 0.6f));
    }

    [TestMethod]
    public void GreyInputs_GiveTheGreyOfTheWantedLuminosity()
    {
        // Hue with a grey source, and Hue and Saturation with a grey backdrop (Sat 0): SetSat gives black, SetLum then the grey of Lum(C_b).
        var colour = new BlendColor(0.9f, 0.2f, 0.4f);
        var grey = new BlendColor(0.6f, 0.6f, 0.6f);
        float colourLum = NonSeparableBlend.Lum(colour);
        float greyLum = NonSeparableBlend.Lum(grey);
        AssertGrey(NonSeparableBlend.Evaluate(BlendMode.Hue, colour, grey), colourLum, "Hue, grey source");
        AssertGrey(NonSeparableBlend.Evaluate(BlendMode.Hue, grey, colour), greyLum, "Hue, grey backdrop");
        AssertGrey(NonSeparableBlend.Evaluate(BlendMode.Saturation, colour, grey), colourLum, "Saturation, grey source");
        AssertGrey(NonSeparableBlend.Evaluate(BlendMode.Saturation, grey, colour), greyLum, "Saturation, grey backdrop");
        AssertGrey(NonSeparableBlend.Evaluate(BlendMode.Color, colour, grey), colourLum, "Color, grey source");
        AssertGrey(NonSeparableBlend.Evaluate(BlendMode.Luminosity, grey, colour), colourLum, "Luminosity, grey backdrop");

        // Black and white greys, where rounding of Lum could leave a channel a hair outside [0, 1].
        foreach (float g in new[] { 0f, 1f / 255f, 0.5f, 254f / 255f, 1f })
        {
            var gb = new BlendColor(g, g, g);
            foreach (BlendMode mode in s_nonSeparable)
            {
                foreach (BlendColor source in new[] { default, new BlendColor(1f, 1f, 1f), gb, colour })
                {
                    BlendColor result = NonSeparableBlend.Evaluate(mode, gb, source);
                    double[] expected = ReferenceFunction(mode, ToDouble(gb), ToDouble(source));
                    AssertInCube(result, $"{mode} grey {g} source {source}");
                    Assert.AreEqual(expected[0], result.R, 1e-5, $"{mode} grey {g} source {source}");
                    Assert.AreEqual(expected[1], result.G, 1e-5, $"{mode} grey {g} source {source}");
                    Assert.AreEqual(expected[2], result.B, 1e-5, $"{mode} grey {g} source {source}");
                }
            }
        }
    }

    private static void AssertGrey(BlendColor color, float luminosity, string message)
    {
        Assert.AreEqual(luminosity, color.R, 1e-6, message);
        Assert.AreEqual(luminosity, color.G, 1e-6, message);
        Assert.AreEqual(luminosity, color.B, 1e-6, message);
    }

    private static void AssertInCube(BlendColor color, string message)
    {
        Assert.IsTrue(color.R >= 0f && color.R <= 1f && color.G >= 0f && color.G <= 1f && color.B >= 0f && color.B <= 1f, $"{message}: {color}");
    }

    [TestMethod]
    public void ClipColor_BringsSaturatedResultsBackIntoTheCube()
    {
        // Color: pure blue at the luminosity of white is (0.89, 0.89, 1.89) before clipping; x − l = 0.89, 1 − l = 0, so white.
        AssertColor(new BlendColor(1f, 1f, 1f), NonSeparableBlend.Evaluate(BlendMode.Color, new BlendColor(1f, 1f, 1f), new BlendColor(0f, 0f, 1f)), 1e-6);

        // Luminosity: pure red at luminosity 0 is (0.7, −0.3, −0.3); l = 0, so black.
        AssertColor(default, NonSeparableBlend.Evaluate(BlendMode.Luminosity, new BlendColor(1f, 0f, 0f), default), 1e-6);

        // Color: pure red at luminosity 0.6 is (1.3, 0.3, 0.3); x = 1.3, l = 0.6, so R = 0.6 + 0.7 × 0.4 ÷ 0.7 = 1 and
        // G = B = 0.6 − 0.3 × 0.4 ÷ 0.7 = 3/7.
        var backdrop = new BlendColor(0.6f, 0.6f, 0.6f);
        AssertColor(new BlendColor(1f, 3f / 7f, 3f / 7f), NonSeparableBlend.Evaluate(BlendMode.Color, backdrop, new BlendColor(1f, 0f, 0f)), 1e-6);

        // Luminosity: pure green at luminosity 0.11 is (−0.48, 0.11 + 0.41, −0.48); n = −0.48, l = 0.11, so
        // G = 0.11 + 0.41 × 0.11 ÷ 0.59 and R = B = 0.11 − 0.59 × 0.11 ÷ 0.59 = 0.
        AssertColor(
            new BlendColor(0f, (float)(0.11 + (0.41 * 0.11 / 0.59)), 0f),
            NonSeparableBlend.Evaluate(BlendMode.Luminosity, new BlendColor(0f, 1f, 0f), new BlendColor(0f, 0f, 1f)),
            1e-6);

        // Direct calls: a colour below 0 and one above 1, each keeps its luminosity and lands in the cube.
        BlendColor low = NonSeparableBlend.ClipColor(new BlendColor(-0.2f, 0.3f, 0.5f));
        BlendColor high = NonSeparableBlend.ClipColor(new BlendColor(1.2f, 0.5f, 0.4f));
        AssertInCube(low, "low");
        AssertInCube(high, "high");
        Assert.AreEqual(NonSeparableBlend.Lum(new BlendColor(-0.2f, 0.3f, 0.5f)), NonSeparableBlend.Lum(low), 1e-6);
        Assert.AreEqual(NonSeparableBlend.Lum(new BlendColor(1.2f, 0.5f, 0.4f)), NonSeparableBlend.Lum(high), 1e-6);
        Assert.AreEqual(0f, Math.Min(low.R, Math.Min(low.G, low.B)), 1e-6, "The smallest channel moves to 0.");
        Assert.AreEqual(1f, Math.Max(high.R, Math.Max(high.G, high.B)), 1e-6, "The largest channel moves to 1.");

        // A colour inside the cube is unchanged.
        Assert.AreEqual(new BlendColor(0.2f, 0.4f, 0.6f), NonSeparableBlend.ClipColor(new BlendColor(0.2f, 0.4f, 0.6f)));
    }

    [TestMethod]
    public void SaturatedColours_StayInTheCubeAndKeepTheWantedLuminosity()
    {
        // Every pair of the 27 colours with channels 0, 0.5 and 1 (the corners of the cube, which drive ClipColor hardest, and the points between).
        float[] levels = [0f, 0.5f, 1f];
        var colours = new List<BlendColor>();
        foreach (float r in levels)
        {
            foreach (float g in levels)
            {
                foreach (float b in levels)
                {
                    colours.Add(new BlendColor(r, g, b));
                }
            }
        }

        foreach (BlendMode mode in s_nonSeparable)
        {
            foreach (BlendColor cb in colours)
            {
                foreach (BlendColor cs in colours)
                {
                    BlendColor result = NonSeparableBlend.Evaluate(mode, cb, cs);
                    AssertInCube(result, $"{mode} {cb} {cs}");
                    double[] expected = ReferenceFunction(mode, ToDouble(cb), ToDouble(cs));
                    AssertColor(new BlendColor((float)expected[0], (float)expected[1], (float)expected[2]), result, 1e-5);
                    float wanted = mode == BlendMode.Luminosity ? NonSeparableBlend.Lum(cs) : NonSeparableBlend.Lum(cb);
                    Assert.AreEqual(wanted, NonSeparableBlend.Lum(result), 1e-5, $"{mode} {cb} {cs} keeps the luminosity.");
                }
            }
        }
    }

    private static void AssertColor(BlendColor expected, BlendColor actual, double delta)
    {
        Assert.AreEqual(expected.R, actual.R, delta, $"R of {actual} against {expected}");
        Assert.AreEqual(expected.G, actual.G, delta, $"G of {actual} against {expected}");
        Assert.AreEqual(expected.B, actual.B, delta, $"B of {actual} against {expected}");
    }

    // ------------------------------------------------------------------ seeded colour pairs

    // An 8-bit channel value, 0 or 255 one time in four so that saturated colours are common.
    private static int Channel(Random random)
    {
        return random.Next(8) switch
        {
            0 => 0,
            1 => 255,
            _ => random.Next(256),
        };
    }

    [TestMethod]
    public void Evaluate_MatchesTheReferenceFunctionOnSeededPairs()
    {
        var random = new Random(250504);
        double worst = 0;
        foreach (BlendMode mode in s_nonSeparable)
        {
            for (int i = 0; i < 4096; i++)
            {
                var cb = new BlendColor(Channel(random) / 255f, Channel(random) / 255f, Channel(random) / 255f);
                var cs = new BlendColor(Channel(random) / 255f, Channel(random) / 255f, Channel(random) / 255f);
                BlendColor actual = NonSeparableBlend.Evaluate(mode, cb, cs);
                double[] expected = ReferenceFunction(mode, ToDouble(cb), ToDouble(cs));
                AssertInCube(actual, $"{mode} {cb} {cs}");
                worst = Math.Max(worst, Math.Abs(actual.R - expected[0]));
                worst = Math.Max(worst, Math.Abs(actual.G - expected[1]));
                worst = Math.Max(worst, Math.Abs(actual.B - expected[2]));
                AssertColor(new BlendColor((float)expected[0], (float)expected[1], (float)expected[2]), actual, 1e-5);
            }
        }

        Assert.IsTrue(worst < 1e-5, $"The largest float32 error is {worst:R}.");
    }

    [TestMethod]
    [DataRow(BlendMode.Hue)]
    [DataRow(BlendMode.Saturation)]
    [DataRow(BlendMode.Color)]
    [DataRow(BlendMode.Luminosity)]
    public void BlendPixel_MatchesTheFloat64ReferenceOnSeededPairs(BlendMode mode)
    {
        // 4,096 seeded pairs of premultiplied colours; the alphas are opaque for the first quarter, then 128 and 37, then random.
        var random = new Random(25_05_04 + (int)mode);
        Span<byte> pixel = stackalloc byte[4];
        Span<int> source = stackalloc int[4];
        Span<int> backdrop = stackalloc int[4];
        int beyondHalf = 0;
        int differsFromNormal = 0;
        for (int i = 0; i < 4096; i++)
        {
            (int sa, int ba) = (i / 1024) switch
            {
                0 => (255, 255),
                1 => (128, 255),
                2 => (255, 37),
                _ => (random.Next(1, 256), random.Next(256)),
            };
            for (int c = 0; c < 3; c++)
            {
                source[c] = Premultiply(Channel(random), sa);
                backdrop[c] = Premultiply(Channel(random), ba);
                pixel[c] = (byte)backdrop[c];
            }

            source[3] = sa;
            backdrop[3] = ba;
            pixel[3] = (byte)ba;
            BlendCompositor.BlendPixel(mode, pixel, (byte)ba, (byte)source[0], (byte)source[1], (byte)source[2], (byte)sa);

            double[] expected = ReferencePixel(mode, source, backdrop);
            for (int c = 0; c < 3; c++)
            {
                double error = Math.Abs(pixel[c] - expected[c]);
                Assert.IsTrue(error <= 1.0, $"{mode} pair {i} channel {c}: {pixel[c]} against {expected[c]:R}");
                if (error > 0.5 + 1e-9)
                {
                    beyondHalf++;
                }

                double normal = source[c] + (backdrop[c] * (1 - (sa / 255.0)));
                if (Math.Abs(pixel[c] - normal) > 1.5)
                {
                    differsFromNormal++;
                }

                Assert.IsTrue(pixel[c] <= pixel[3], "The result stays premultiplied.");
            }

            Assert.AreEqual(Math.Floor(ReferenceAlpha(sa, ba) + 0.5), pixel[3], $"{mode} alpha {sa} over {ba}");
        }

        Assert.IsTrue(beyondHalf * 1000 < 4096 * 3, $"{mode}: {beyondHalf} values are not the rounded reference.");
        Assert.IsTrue(differsFromNormal > 1000, $"{mode} composites with its blend function, not as Normal ({differsFromNormal}).");
    }

    [TestMethod]
    public void BlendPixel_OverATransparentBackdrop_GivesTheSource_AndATransparentSourceChangesNothing()
    {
        Span<byte> pixel = stackalloc byte[4];
        foreach (BlendMode mode in s_nonSeparable)
        {
            pixel.Clear();
            BlendCompositor.BlendPixel(mode, pixel, 0, 30, 90, 200, 200);
            CollectionAssert.AreEqual(new byte[] { 30, 90, 200, 200 }, pixel.ToArray(), mode.ToString());

            byte[] before = [10, 20, 30, 40];
            before.CopyTo(pixel);
            BlendCompositor.BlendPixel(mode, pixel, 40, 0, 0, 0, 0);
            CollectionAssert.AreEqual(before, pixel.ToArray(), mode.ToString());
        }
    }

    [TestMethod]
    public void BlendPixel_OpaqueExamples()
    {
        // Luminosity of white over red gives white; Color of red over a 60% grey gives (255, 109, 109) = (1, 3/7, 3/7) × 255 rounded.
        byte[] pixel = [255, 0, 0, 255];
        BlendCompositor.BlendPixel(BlendMode.Luminosity, pixel, 255, 255, 255, 255, 255);
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255 }, pixel);

        pixel = [153, 153, 153, 255];
        BlendCompositor.BlendPixel(BlendMode.Color, pixel, 255, 255, 0, 0, 255);
        CollectionAssert.AreEqual(new byte[] { 255, 109, 109, 255 }, pixel);
    }

    // ------------------------------------------------------------------ layers through the rasterizer

    private sealed class Harness : IDisposable
    {
        internal Harness(int? forcedWidth)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), System.Threading.CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(PageSize, PageSize);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, simd: RasterSimd.Select(forcedWidth));
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal byte[] Render(DisplayListBuilder builder)
        {
            new CommandExecutor().RenderToSurface(builder.Build(), Context);
            return Target.Bytes.ToArray();
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static void Fill(DisplayListBuilder builder, int left, int top, int right, int bottom, ColorF color)
    {
        builder.FillPath(builder.AddPath(Rectangle(left, top, right, bottom)), builder.AddPaint(new SolidPaint(color)));
    }

    // A gradient backdrop that varies by row through red, green and blue (translucent in the upper quarter, opaque below), and a source
    // that varies by column, so the page holds 64 × 64 pairs of backdrop and source colours.
    private static void DrawBackdrop(DisplayListBuilder builder)
    {
        for (int y = 0; y < PageSize; y++)
        {
            float t = y / (float)(PageSize - 1);
            float alpha = y < PageSize / 4 ? 0.4f + t : 1f;
            Fill(builder, 0, y, PageSize, y + 1, new ColorF(1f - t, (t * 2f) % 1f, t, alpha));
        }
    }

    private static void DrawSource(DisplayListBuilder builder)
    {
        for (int x = 0; x < PageSize; x++)
        {
            float t = x / (float)(PageSize - 1);
            Fill(builder, x, 0, x + 1, PageSize, new ColorF(t, 1f - t, (t * 3f) % 1f, x % 3 == 0 ? 0.6f : 1f));
        }
    }

    private static byte[] RenderPage(int? forcedWidth, bool backdrop, BlendMode? layerMode, bool isolated)
    {
        using var harness = new Harness(forcedWidth);
        var builder = new DisplayListBuilder(new SizeF(PageSize, PageSize));
        if (backdrop)
        {
            DrawBackdrop(builder);
        }

        if (layerMode is { } mode)
        {
            builder.PushLayer(new LayerParams(1f, mode, isolated));
            DrawSource(builder);
            builder.PopLayer();
        }
        else
        {
            DrawSource(builder);
        }

        return harness.Render(builder);
    }

    private static void CheckAgainstReference(BlendMode mode, byte[] page, byte[] backdrop, byte[] source)
    {
        Span<int> s = stackalloc int[4];
        Span<int> b = stackalloc int[4];
        for (int i = 0; i < page.Length; i += 4)
        {
            for (int c = 0; c < 4; c++)
            {
                s[c] = source[i + c];
                b[c] = backdrop[i + c];
            }

            double[] expected = ReferencePixel(mode, s, b);
            for (int c = 0; c < 3; c++)
            {
                Assert.IsTrue(
                    Math.Abs(page[i + c] - expected[c]) <= 1.0,
                    $"{mode} pixel {i / 4 % PageSize},{i / 4 / PageSize} channel {c}: {page[i + c]} against {expected[c]:R}");
            }

            Assert.AreEqual(Math.Floor(ReferenceAlpha(s[3], b[3]) + 0.5), page[i + 3], $"{mode} alpha at {i / 4}");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Layer_OfEveryNonSeparableMode_MatchesTheReferenceAndIsTheSameForEverySimdWidth(bool isolated)
    {
        byte[] backdrop = RenderBackdropOnly();
        byte[] source = RenderPage(0, backdrop: false, layerMode: null, isolated);
        foreach (BlendMode mode in s_nonSeparable)
        {
            byte[]? first = null;
            foreach (int? width in new int?[] { 0, 128, null })
            {
                byte[] pixels = RenderPage(width, backdrop: true, mode, isolated);
                first ??= pixels;
                CollectionAssert.AreEqual(first, pixels, $"{mode}, forced SIMD width {width}.");
            }

            CheckAgainstReference(mode, first!, backdrop, source);
        }
    }

    [TestMethod]
    public void Layer_Luminosity_OverAGradientBackdrop_MatchesTheReferenceAndItsGolden()
    {
        byte[] backdrop = RenderBackdropOnly();
        byte[] source = RenderPage(0, backdrop: false, layerMode: null, isolated: true);
        byte[] page = RenderPage(null, backdrop: true, BlendMode.Luminosity, isolated: true);
        CheckAgainstReference(BlendMode.Luminosity, page, backdrop, source);
        Assert.AreEqual(LuminosityGoldenHash, Convert.ToHexString(SHA256.HashData(page)));
    }

    private static byte[] RenderBackdropOnly()
    {
        using var harness = new Harness(0);
        var builder = new DisplayListBuilder(new SizeF(PageSize, PageSize));
        DrawBackdrop(builder);
        return harness.Render(builder);
    }
}
