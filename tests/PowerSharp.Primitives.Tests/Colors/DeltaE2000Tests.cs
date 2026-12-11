// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// CIELAB conversion and the CIEDE2000 color difference (T04.04.02, FR-CORE-212, TR-CORE-013). The 34 pairs of Sharma, Wu
/// and Dalal (2005), "The CIEDE2000 color-difference formula: implementation notes, supplementary test data, and
/// mathematical observations", Table 1, are typed in below; the published differences have four decimals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-212")]
public sealed class DeltaE2000Tests
{
    private const double PublishedTolerance = 1e-4;

    // L1, a1, b1, L2, a2, b2, published delta E 00.
    private static readonly double[][] s_sharma =
    [
        [50.0000, 2.6772, -79.7751, 50.0000, 0.0000, -82.7485, 2.0425],
        [50.0000, 3.1571, -77.2803, 50.0000, 0.0000, -82.7485, 2.8615],
        [50.0000, 2.8361, -74.0200, 50.0000, 0.0000, -82.7485, 3.4412],
        [50.0000, -1.3802, -84.2814, 50.0000, 0.0000, -82.7485, 1.0000],
        [50.0000, -1.1848, -84.8006, 50.0000, 0.0000, -82.7485, 1.0000],
        [50.0000, -0.9009, -85.5211, 50.0000, 0.0000, -82.7485, 1.0000],
        [50.0000, 0.0000, 0.0000, 50.0000, -1.0000, 2.0000, 2.3669],
        [50.0000, -1.0000, 2.0000, 50.0000, 0.0000, 0.0000, 2.3669],
        [50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0009, 7.1792],
        [50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0010, 7.1792],
        [50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0011, 7.2195],
        [50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0012, 7.2195],
        [50.0000, -0.0010, 2.4900, 50.0000, 0.0009, -2.4900, 4.8045],
        [50.0000, -0.0010, 2.4900, 50.0000, 0.0010, -2.4900, 4.8045],
        [50.0000, -0.0010, 2.4900, 50.0000, 0.0011, -2.4900, 4.7461],
        [50.0000, 2.5000, 0.0000, 50.0000, 0.0000, -2.5000, 4.3065],
        [50.0000, 2.5000, 0.0000, 73.0000, 25.0000, -18.0000, 27.1492],
        [50.0000, 2.5000, 0.0000, 61.0000, -5.0000, 29.0000, 22.8977],
        [50.0000, 2.5000, 0.0000, 56.0000, -27.0000, -3.0000, 31.9030],
        [50.0000, 2.5000, 0.0000, 58.0000, 24.0000, 15.0000, 19.4535],
        [50.0000, 2.5000, 0.0000, 50.0000, 3.1736, 0.5854, 1.0000],
        [50.0000, 2.5000, 0.0000, 50.0000, 3.2972, 0.0000, 1.0000],
        [50.0000, 2.5000, 0.0000, 50.0000, 1.8634, 0.5757, 1.0000],
        [50.0000, 2.5000, 0.0000, 50.0000, 3.2592, 0.3350, 1.0000],
        [60.2574, -34.0099, 36.2677, 60.4626, -34.1751, 39.4387, 1.2644],
        [63.0109, -31.0961, -5.8663, 62.8187, -29.7946, -4.0864, 1.2630],
        [61.2901, 3.7196, -5.3901, 61.4292, 2.2480, -4.9620, 1.8731],
        [35.0831, -44.1164, 3.7933, 35.0232, -40.0716, 1.5901, 1.8645],
        [22.7233, 20.0904, -46.6940, 23.0331, 14.9730, -42.5619, 2.0373],
        [36.4612, 47.8580, 18.3852, 36.2715, 50.5065, 21.2231, 1.4146],
        [90.8027, -2.0831, 1.4410, 91.1528, -1.6435, 0.0447, 1.4441],
        [90.9257, -0.5406, -0.9208, 88.6381, -0.8985, -0.7239, 1.5381],
        [6.7747, -0.2908, -2.4247, 5.8714, -0.0985, -2.2286, 0.6377],
        [2.0776, 0.0795, -1.1350, 0.9033, -0.0636, -0.5514, 0.9082],
    ];

    // ---- CIEDE2000 ------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("TR-CORE-013")]
    public void DeltaE2000_Has34SharmaPairs()
    {
        Assert.HasCount(34, s_sharma);
    }

    [TestMethod]
    [Requirement("TR-CORE-013")]
    public void DeltaE2000_SharmaPairs_MatchThePublishedValues()
    {
        for (int i = 0; i < s_sharma.Length; i++)
        {
            double[] row = s_sharma[i];
            double actual = ColorMetrics.DeltaE2000(new Cielab(row[0], row[1], row[2]), new Cielab(row[3], row[4], row[5]));
            Assert.AreEqual(row[6], actual, PublishedTolerance, $"pair {i + 1}");
        }
    }

    [TestMethod]
    [Requirement("TR-CORE-013")]
    public void DeltaE2000_SharmaPairsInReverseOrder_MatchThePublishedValues()
    {
        for (int i = 0; i < s_sharma.Length; i++)
        {
            double[] row = s_sharma[i];
            double actual = ColorMetrics.DeltaE2000(new Cielab(row[3], row[4], row[5]), new Cielab(row[0], row[1], row[2]));
            Assert.AreEqual(row[6], actual, PublishedTolerance, $"pair {i + 1} reversed");
        }
    }

    [TestMethod]
    public void DeltaE2000_SharmaPairs_AreSymmetricToRoundingError()
    {
        for (int i = 0; i < s_sharma.Length; i++)
        {
            double[] row = s_sharma[i];
            var first = new Cielab(row[0], row[1], row[2]);
            var second = new Cielab(row[3], row[4], row[5]);
            Assert.AreEqual(ColorMetrics.DeltaE2000(first, second), ColorMetrics.DeltaE2000(second, first), 1e-12, $"pair {i + 1}");
        }
    }

    [TestMethod]
    public void DeltaE2000_IdenticalColors_AreExactlyZero()
    {
        Cielab[] colors =
        [
            new(0, 0, 0),
            new(50, 0, 0),
            new(100, 0, 0),
            new(50, 2.5, 0),
            new(50, -0.001, 2.49),
            new(20, 30, -40),
            new(91.5, -128, 127),
            new(7.25, 0, -80),
        ];
        foreach (Cielab color in colors)
        {
            Assert.AreEqual(0.0, ColorMetrics.DeltaE2000(color, color), color.ToString());
        }
    }

    [TestMethod]
    public void DeltaE2000_IdenticalSrgbColors_AreExactlyZero()
    {
        for (int v = 0; v <= 255; v += 5)
        {
            var eightBit = new Rgb24((byte)v, (byte)(255 - v), (byte)((v * 7) & 0xFF));
            Assert.AreEqual(0.0, ColorMetrics.DeltaE2000(eightBit, eightBit), $"v = {v}");
            var unit = Quantization.ToColorF(eightBit);
            Assert.AreEqual(0.0, ColorMetrics.DeltaE2000(unit, unit), $"v = {v}");
        }
    }

    [TestMethod]
    public void DeltaE2000_PureLightnessDifferenceAtMeanFifty_IsTheLightnessDifference()
    {
        // Gray colors have zero chroma, so Sc = Sh drop out; the mean lightness 50 gives Sl = 1 and the result is exactly dL.
        Assert.AreEqual(20.0, ColorMetrics.DeltaE2000(new Cielab(40, 0, 0), new Cielab(60, 0, 0)), 1e-12);
        Assert.AreEqual(100.0, ColorMetrics.DeltaE2000(new Cielab(0, 0, 0), new Cielab(100, 0, 0)), 1e-12);
    }

    [TestMethod]
    public void DeltaE2000_SameHueAxis_IsTheChromaDifferenceOverSc()
    {
        // Both colors lie on the +a axis at L = 50: dL = dH = 0, so the result is |dC'| / Sc with the chroma rescaling G of
        // the notes, evaluated here with Math.Pow as an independent route.
        double a1 = 10.0;
        double a2 = 20.0;
        double meanChroma = (a1 + a2) / 2.0;
        double g = 0.5 * (1.0 - Math.Sqrt(Math.Pow(meanChroma, 7) / (Math.Pow(meanChroma, 7) + Math.Pow(25.0, 7))));
        double c1 = (1.0 + g) * a1;
        double c2 = (1.0 + g) * a2;
        double expected = (c2 - c1) / (1.0 + (0.045 * ((c1 + c2) / 2.0)));
        Assert.AreEqual(expected, ColorMetrics.DeltaE2000(new Cielab(50, a1, 0), new Cielab(50, a2, 0)), 1e-12);
    }

    [TestMethod]
    public void DeltaE2000_HueWrapAndZeroChromaCases_MatchAnIndependentImplementation()
    {
        // Expected values come from an independent double-precision implementation of the Sharma notes (Python, libm trig),
        // not from the code under test. Pairs 1 and 2 straddle the 0/360 degree hue wrap; 3 and 7 have a (near) zero-chroma
        // color; 4 to 6 are general large differences.
        AssertPair(new Cielab(50, 40, 1), new Cielab(50, 40, -1), 1.111393781858);
        AssertPair(new Cielab(50, -40, 1), new Cielab(50, -40, -1), 1.255969121448);
        AssertPair(new Cielab(50, 0, 0), new Cielab(50, 0, 0.0001), 0.000099999775);
        AssertPair(new Cielab(20, 30, -40), new Cielab(25, -30, 35), 47.951968071892);
        AssertPair(new Cielab(70, 0, -30), new Cielab(70, 0.001, 30), 37.638599661610);
        AssertPair(new Cielab(90, -1, 0), new Cielab(10, 1, 0), 80.054699407431);
        AssertPair(new Cielab(50, 10, 0), new Cielab(50, 10, -0.0001), 0.000077336735);
    }

    [TestMethod]
    public void DeltaE2000_Srgb_MatchesAnIndependentImplementation()
    {
        AssertSrgbPair(new Rgb24(255, 0, 0), new Rgb24(250, 5, 5), 1.053306554771);
        AssertSrgbPair(new Rgb24(255, 255, 255), new Rgb24(0, 0, 0), 100.0);
        AssertSrgbPair(new Rgb24(0, 0, 255), new Rgb24(0, 255, 0), 83.183720909182);
        AssertSrgbPair(new Rgb24(128, 128, 128), new Rgb24(130, 130, 130), 0.752977579202);
        AssertSrgbPair(new Rgb24(255, 0, 0), new Rgb24(0, 255, 0), 86.607814449080);
    }

    [TestMethod]
    public void DeltaE2000_ColorFOverload_AgreesWithTheRgb24Overload()
    {
        var first = new Rgb24(255, 128, 0);
        var second = new Rgb24(0, 128, 128);
        double expected = ColorMetrics.DeltaE2000(first, second);

        // The ColorF components are floats, so the agreement is to single precision.
        Assert.AreEqual(expected, ColorMetrics.DeltaE2000(Quantization.ToColorF(first), Quantization.ToColorF(second)), 1e-4);
    }

    [TestMethod]
    public void DeltaE2000_Alpha_IsIgnored()
    {
        var opaque = new ColorF(0.2f, 0.4f, 0.6f, 1f);
        var translucent = new ColorF(0.2f, 0.4f, 0.6f, 0.25f);
        var other = new ColorF(0.7f, 0.1f, 0.3f, 1f);
        Assert.AreEqual(ColorMetrics.DeltaE2000(opaque, other), ColorMetrics.DeltaE2000(translucent, other));
        Assert.AreEqual(0.0, ColorMetrics.DeltaE2000(opaque, translucent));
    }

    [TestMethod]
    public void DeltaE2000_NaNComponent_IsNaN()
    {
        Assert.IsTrue(double.IsNaN(ColorMetrics.DeltaE2000(new Cielab(50, double.NaN, 0), new Cielab(50, 0, 0))));
    }

    [TestMethod]
    public void DeltaE2000_IsDeterministic()
    {
        var first = new Cielab(61.2901, 3.7196, -5.3901);
        var second = new Cielab(61.4292, 2.2480, -4.9620);
        double once = ColorMetrics.DeltaE2000(first, second);
        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(once), BitConverter.DoubleToInt64Bits(ColorMetrics.DeltaE2000(first, second)));
        }
    }

    // ---- CIELAB conversion ------------------------------------------------------------------------------------

    [TestMethod]
    public void FromSrgb_PrimariesAndSecondaries_MatchAnIndependentImplementation()
    {
        // Expected values: independent Python implementation on the exact rational matrix and exact D65 white, 8-bit input.
        AssertLab(new Rgb24(255, 0, 0), 53.237115595429, 80.090113523104, 67.203263511722);
        AssertLab(new Rgb24(0, 255, 0), 87.735519109660, -86.181596890399, 83.186620273630);
        AssertLab(new Rgb24(0, 0, 255), 32.300872903980, 79.195270307404, -107.855465539743);
        AssertLab(new Rgb24(255, 255, 0), 97.138559341797, -21.559970814535, 94.483840015570);
        AssertLab(new Rgb24(255, 128, 0), 67.052528723006, 42.820435265922, 74.019795497860);
        AssertLab(new Rgb24(0, 128, 128), 48.255012766239, -28.841121510113, -8.475565772009);
        AssertLab(new Rgb24(34, 139, 34), 50.593541155519, -49.584851717712, 45.019467827543);
        AssertLab(new Rgb24(128, 128, 128), 53.585013452169, 0, 0);
        AssertLab(new Rgb24(118, 118, 118), 49.637014372751, 0, 0);
    }

    [TestMethod]
    public void FromSrgb_PrimariesAgreeWithTheWidelyPublishedD65Values()
    {
        // The usual published values (4 decimals) use matrices rounded to 4 to 7 digits, hence the 0.01 tolerance.
        AssertNear(Cielab.FromSrgb(1, 0, 0), 53.2408, 80.0925, 67.2032);
        AssertNear(Cielab.FromSrgb(0, 1, 0), 87.7347, -86.1827, 83.1793);
        AssertNear(Cielab.FromSrgb(0, 0, 1), 32.3026, 79.1967, -107.8637);
    }

    [TestMethod]
    public void FromSrgb_WhiteAndBlack_AreTheLightnessEnds()
    {
        AssertLab(new Rgb24(255, 255, 255), 100.0, 0.0, 0.0);
        AssertLab(new Rgb24(0, 0, 0), 0.0, 0.0, 0.0);
    }

    [TestMethod]
    public void FromSrgb_EveryGray_HasZeroChromaAndIncreasingLightness()
    {
        double previous = -1.0;
        for (int v = 0; v <= 255; v++)
        {
            var lab = Cielab.FromSrgb(new Rgb24((byte)v, (byte)v, (byte)v));
            Assert.AreEqual(0.0, lab.A, 1e-10, $"a* of gray {v}");
            Assert.AreEqual(0.0, lab.B, 1e-10, $"b* of gray {v}");
            Assert.IsGreaterThan(previous, lab.L, $"L* of gray {v}");
            previous = lab.L;
        }
    }

    [TestMethod]
    public void FromSrgb_NearBlack_UsesTheLinearSegment()
    {
        // Gray 1 of 255 decodes to 1/255/12.92 and stays below epsilon: L* = kappa Y exactly.
        double y = 1.0 / 255.0 / 12.92;
        Assert.AreEqual(24389.0 / 27.0 * y, Cielab.FromSrgb(new Rgb24(1, 1, 1)).L, 1e-12);
        AssertLab(new Rgb24(1, 1, 1), 0.274174800066, 0, 0);
    }

    [TestMethod]
    public void FromXyz_IsContinuousAtEpsilon()
    {
        double epsilon = 216.0 / 24389.0;
        var below = Cielab.FromXyz(0, epsilon * (1.0 - 1e-12), 0);
        var above = Cielab.FromXyz(0, epsilon * (1.0 + 1e-12), 0);
        Assert.AreEqual(below.L, above.L, 1e-9);

        // At epsilon the lightness is 116 * (6/29) - 16 = 8 exactly (the cube root of (6/29)^3 is 6/29).
        Assert.AreEqual(8.0, Cielab.FromXyz(0, epsilon, 0).L, 1e-12);
    }

    [TestMethod]
    public void FromXyz_PerfectCubes_HaveExactCubeRoots()
    {
        // Y = 0.125 and Y = 0.027 (both above epsilon) have the rational cube roots 1/2 and 3/10: L* = 116 f - 16.
        Assert.AreEqual((116.0 * 0.5) - 16.0, Cielab.FromXyz(0, 0.125, 0).L, 1e-13);
        Assert.AreEqual((116.0 * 0.3) - 16.0, Cielab.FromXyz(0, 0.027, 0).L, 1e-13);
        Assert.AreEqual(100.0, Cielab.FromXyz(3127.0 / 3290.0, 1.0, 3583.0 / 3290.0).L, 1e-13);
    }

    [TestMethod]
    public void FromSrgb_OutOfRangeAndNaN_AreClampedLikeTheTransferFunction()
    {
        Assert.AreEqual(Cielab.FromSrgb(0, 1, 0), Cielab.FromSrgb(-3.0, 2.0, double.NaN));
        Assert.AreEqual(Cielab.FromSrgb(0.5, 0.25, 0.75), Cielab.FromSrgb(new ColorF(0.5f, 0.25f, 0.75f, 0.1f)));
    }

    private static void AssertPair(Cielab first, Cielab second, double expected)
    {
        Assert.AreEqual(expected, ColorMetrics.DeltaE2000(first, second), 1e-9, $"{first} vs {second}");
        Assert.AreEqual(expected, ColorMetrics.DeltaE2000(second, first), 1e-9, $"{second} vs {first}");
    }

    private static void AssertSrgbPair(Rgb24 first, Rgb24 second, double expected)
    {
        Assert.AreEqual(expected, ColorMetrics.DeltaE2000(first, second), 1e-9, $"{first} vs {second}");
        Assert.AreEqual(expected, ColorMetrics.DeltaE2000(second, first), 1e-9, $"{second} vs {first}");
    }

    private static void AssertLab(Rgb24 color, double l, double a, double b)
    {
        var lab = Cielab.FromSrgb(color);
        Assert.AreEqual(l, lab.L, 1e-9, $"L* of {color}");
        Assert.AreEqual(a, lab.A, 1e-9, $"a* of {color}");
        Assert.AreEqual(b, lab.B, 1e-9, $"b* of {color}");
    }

    private static void AssertNear(Cielab lab, double l, double a, double b)
    {
        Assert.AreEqual(l, lab.L, 0.01);
        Assert.AreEqual(a, lab.A, 0.01);
        Assert.AreEqual(b, lab.B, 0.01);
    }
}
