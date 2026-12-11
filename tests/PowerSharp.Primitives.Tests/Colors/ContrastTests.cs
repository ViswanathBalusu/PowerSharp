// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>
/// WCAG 2.2 relative luminance and contrast ratio (T04.04.01, FR-CORE-210, FR-CORE-211, TR-CORE-012). The references are
/// closed forms in <see cref="decimal"/> arithmetic on the exact 8-bit components, through <see cref="DecimalSrgbReference"/>;
/// nothing here shares code with the implementation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ContrastTests
{
    private const double RatioTolerance = 0.01;

    // ---- independent references ------------------------------------------------------------------------------------

    private static ColorF Opaque(int r, int g, int b)
    {
        return Quantization.ToColorF(new Rgba32((byte)r, (byte)g, (byte)b, 255));
    }

    private static ColorF Hex(string digits)
    {
        Assert.IsTrue(Rgb24.TryParseHex(digits, out Rgb24 value));
        return Quantization.ToColorF(value);
    }

    // L = 0.2126 R + 0.7152 G + 0.0722 B on the decoded 8-bit components n / 255, with the WCAG 2.2 threshold 0.04045.
    private static double ReferenceLuminance(int r, int g, int b)
    {
        decimal l = (0.2126m * DecimalSrgbReference.Decode(r / 255m))
            + (0.7152m * DecimalSrgbReference.Decode(g / 255m))
            + (0.0722m * DecimalSrgbReference.Decode(b / 255m));
        return (double)l;
    }

    private static double ReferenceRatio(double l1, double l2)
    {
        double lighter = Math.Max(l1, l2);
        double darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    // ---- relative luminance (FR-CORE-210) --------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-210")]
    public void RelativeLuminance_BlackAndWhite_AreZeroAndOne()
    {
        Assert.AreEqual(0.0, ColorMetrics.RelativeLuminance(new ColorF(0f, 0f, 0f, 1f)));
        Assert.AreEqual(1.0, ColorMetrics.RelativeLuminance(new ColorF(1f, 1f, 1f, 1f)), 1e-15);
    }

    [TestMethod]
    [Requirement("FR-CORE-210")]
    public void RelativeLuminance_PrimaryColors_AreTheWcagCoefficients()
    {
        Assert.AreEqual(0.2126, ColorMetrics.RelativeLuminance(new ColorF(1f, 0f, 0f, 1f)), 1e-15);
        Assert.AreEqual(0.7152, ColorMetrics.RelativeLuminance(new ColorF(0f, 1f, 0f, 1f)), 1e-15);
        Assert.AreEqual(0.0722, ColorMetrics.RelativeLuminance(new ColorF(0f, 0f, 1f, 1f)), 1e-15);
    }

    [TestMethod]
    [Requirement("FR-CORE-210")]
    public void RelativeLuminance_AllGrays_MatchTheDecimalReference()
    {
        for (int v = 0; v <= 255; v++)
        {
            Assert.AreEqual(ReferenceLuminance(v, v, v), ColorMetrics.RelativeLuminance(Opaque(v, v, v)), 1e-7, $"gray {v}");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-210")]
    public void RelativeLuminance_ColorGrid_MatchesTheDecimalReference()
    {
        int[] levels = [0, 1, 9, 10, 11, 12, 13, 50, 99, 118, 127, 128, 200, 254, 255];
        foreach (int r in levels)
        {
            foreach (int g in levels)
            {
                foreach (int b in levels)
                {
                    Assert.AreEqual(ReferenceLuminance(r, g, b), ColorMetrics.RelativeLuminance(Opaque(r, g, b)), 1e-7, $"{r},{g},{b}");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-210")]
    public void RelativeLuminance_UsesThe004045Threshold()
    {
        // 0.04045 is the last encoded value on the linear branch (c / 12.92); just above it the power branch applies. The
        // two branches meet within 1e-6 there, so the references are exact closed forms on both sides.
        float below = 0.04f;
        float above = 0.05f;
        double belowReference = (double)below / 12.92;
        double aboveReference = (double)DecimalSrgbReference.Decode((decimal)above);
        Assert.AreEqual(belowReference, ColorMetrics.RelativeLuminance(new ColorF(below, below, below, 1f)), 1e-9);
        Assert.AreEqual(aboveReference, ColorMetrics.RelativeLuminance(new ColorF(above, above, above, 1f)), 1e-9);

        // The older WCAG 2.0 threshold 0.03928 differs only in the sixth decimal; pin the value at 0.04 exactly.
        Assert.AreEqual(0.04 / 12.92, ColorMetrics.RelativeLuminance(new ColorF(0.04f, 0.04f, 0.04f, 1f)), 1e-7);
    }

    [TestMethod]
    [Requirement("FR-CORE-210")]
    public void RelativeLuminance_IgnoresAlpha()
    {
        double opaque = ColorMetrics.RelativeLuminance(new ColorF(0.3f, 0.6f, 0.9f, 1f));
        Assert.AreEqual(opaque, ColorMetrics.RelativeLuminance(new ColorF(0.3f, 0.6f, 0.9f, 0.25f)));
        Assert.AreEqual(opaque, ColorMetrics.RelativeLuminance(new ColorF(0.3f, 0.6f, 0.9f, 0f)));
    }

    [TestMethod]
    [Requirement("FR-CORE-210")]
    public void RelativeLuminance_OutOfRangeAndNaN_AreClampedAndFinite()
    {
        Assert.AreEqual(1.0, ColorMetrics.RelativeLuminance(new ColorF(5f, 5f, 5f, 1f)), 1e-15);
        Assert.AreEqual(0.0, ColorMetrics.RelativeLuminance(new ColorF(-3f, -3f, -3f, 1f)));
        Assert.AreEqual(0.0, ColorMetrics.RelativeLuminance(new ColorF(float.NaN, float.NaN, float.NaN, 1f)));
        Assert.AreEqual(0.2126, ColorMetrics.RelativeLuminance(new ColorF(float.PositiveInfinity, float.NaN, float.NegativeInfinity, 1f)), 1e-15);
    }

    // ---- contrast ratio (FR-CORE-211, TR-CORE-012) -----------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-211")]
    [Requirement("TR-CORE-012")]
    public void ContrastRatio_BlackOnWhite_Is21To1()
    {
        ColorF black = new(0f, 0f, 0f, 1f);
        ColorF white = new(1f, 1f, 1f, 1f);
        Assert.AreEqual(21.0, ColorMetrics.ContrastRatio(black, white), 1e-12);
        Assert.AreEqual(21.0, ColorMetrics.ContrastRatio(white, black), 1e-12);
    }

    [TestMethod]
    [Requirement("FR-CORE-211")]
    [Requirement("TR-CORE-012")]
    public void ContrastRatio_767676OnWhite_Is454To1()
    {
        double ratio = ColorMetrics.ContrastRatio(Hex("767676"), Hex("FFFFFF"));

        Assert.AreEqual(4.54, ratio, RatioTolerance);
        Assert.AreEqual(ReferenceRatio(ReferenceLuminance(0x76, 0x76, 0x76), 1.0), ratio, 1e-6);
        Assert.IsTrue(ratio >= 4.5, "#767676 is the lightest gray that passes AA on white");
        Assert.IsTrue(ColorMetrics.ContrastRatio(Hex("777777"), Hex("FFFFFF")) < 4.5, "#777777 fails AA on white");
    }

    [TestMethod]
    [Requirement("FR-CORE-211")]
    [Requirement("TR-CORE-012")]
    public void ContrastRatio_EqualColors_IsExactlyOne()
    {
        Assert.AreEqual(1.0, ColorMetrics.ContrastRatio(Hex("4472C4"), Hex("4472C4")));
        Assert.AreEqual(1.0, ColorMetrics.ContrastRatio(new ColorF(0f, 0f, 0f, 1f), new ColorF(0f, 0f, 0f, 1f)));
        Assert.AreEqual(1.0, ColorMetrics.ContrastRatio(new ColorF(1f, 1f, 1f, 1f), new ColorF(1f, 1f, 1f, 1f)));
    }

    [TestMethod]
    [Requirement("FR-CORE-211")]
    [Requirement("TR-CORE-012")]
    public void ContrastRatio_HalfAlphaBlackOnWhite_CompositesInEncodedSpaceFirst()
    {
        // Source-over of 50% black on white is the encoded gray 0.5 (about #808080), not the linear-light mix.
        double gray = Math.Pow((0.5 + 0.055) / 1.055, 2.4);
        double expected = 1.05 / (gray + 0.05);

        double ratio = ColorMetrics.ContrastRatio(new ColorF(0f, 0f, 0f, 0.5f), new ColorF(1f, 1f, 1f, 1f));

        Assert.AreEqual(expected, ratio, 1e-9);
        Assert.AreEqual(3.98, ratio, RatioTolerance);
        Assert.AreEqual(ColorMetrics.ContrastRatio(new ColorF(0.5f, 0.5f, 0.5f, 1f), new ColorF(1f, 1f, 1f, 1f)), ratio, 1e-12);
    }

    [TestMethod]
    [Requirement("FR-CORE-211")]
    public void ContrastRatio_TranslucentColorOnColor_MatchesTheClosedForm()
    {
        // 40% red (#ff0000) over #3366cc: per component 0.4 f + 0.6 b in encoded space, then the decimal reference.
        decimal alpha = 0.4m;
        decimal[] foreground = [1m, 0m, 0m];
        decimal[] background = [0x33 / 255m, 0x66 / 255m, 0xcc / 255m];
        decimal[] mixed = new decimal[3];
        for (int i = 0; i < 3; i++)
        {
            mixed[i] = (alpha * foreground[i]) + ((1m - alpha) * background[i]);
        }

        double l1 = (double)((0.2126m * DecimalSrgbReference.Decode(mixed[0])) + (0.7152m * DecimalSrgbReference.Decode(mixed[1])) + (0.0722m * DecimalSrgbReference.Decode(mixed[2])));
        double l2 = ReferenceLuminance(0x33, 0x66, 0xcc);

        double ratio = ColorMetrics.ContrastRatio(new ColorF(1f, 0f, 0f, 0.4f), Hex("3366CC"));

        Assert.AreEqual(ReferenceRatio(l1, l2), ratio, 1e-6);
    }

    [TestMethod]
    [Requirement("FR-CORE-211")]
    public void ContrastRatio_FullyTransparentForeground_IsTheBackgroundAlone()
    {
        ColorF background = Hex("336699");
        Assert.AreEqual(1.0, ColorMetrics.ContrastRatio(new ColorF(1f, 0f, 0f, 0f), background));
        Assert.AreEqual(1.0, ColorMetrics.ContrastRatio(new ColorF(1f, 0f, 0f, float.NaN), background));
    }

    [TestMethod]
    [Requirement("FR-CORE-211")]
    public void ContrastRatio_BackgroundAlphaIsIgnored()
    {
        ColorF foreground = Hex("202020");
        double opaqueBackground = ColorMetrics.ContrastRatio(foreground, new ColorF(1f, 1f, 1f, 1f));
        Assert.AreEqual(opaqueBackground, ColorMetrics.ContrastRatio(foreground, new ColorF(1f, 1f, 1f, 0.1f)));
        Assert.AreEqual(opaqueBackground, ColorMetrics.ContrastRatio(foreground, new ColorF(1f, 1f, 1f, 0f)));
    }

    [TestMethod]
    [Requirement("FR-CORE-211")]
    public void ContrastRatio_PublishedColorPairs_MatchWithinTolerance()
    {
        // Widely published WCAG ratios (ratio, foreground on white): the values quoted by contrast checkers.
        Assert.AreEqual(4.0, ColorMetrics.ContrastRatio(Hex("FF0000"), Hex("FFFFFF")), RatioTolerance);
        Assert.AreEqual(8.59, ColorMetrics.ContrastRatio(Hex("0000FF"), Hex("FFFFFF")), RatioTolerance);
        Assert.AreEqual(1.37, ColorMetrics.ContrastRatio(Hex("00FF00"), Hex("FFFFFF")), RatioTolerance);
        Assert.AreEqual(4.48, ColorMetrics.ContrastRatio(Hex("777777"), Hex("FFFFFF")), RatioTolerance);
        Assert.AreEqual(7.0, ColorMetrics.ContrastRatio(Hex("595959"), Hex("FFFFFF")), RatioTolerance);
    }

    [TestMethod]
    [Requirement("FR-CORE-211")]
    public void ContrastRatio_OpaqueColors_AreSymmetricAndWithinOneAndTwentyOne()
    {
        int[] levels = [0, 17, 64, 118, 128, 200, 255];
        foreach (int r in levels)
        {
            foreach (int g in levels)
            {
                foreach (int b in levels)
                {
                    foreach (int k in levels)
                    {
                        ColorF a = Opaque(r, g, b);
                        ColorF c = Opaque(k, k, k);
                        double ratio = ColorMetrics.ContrastRatio(a, c);
                        Assert.AreEqual(ratio, ColorMetrics.ContrastRatio(c, a), 1e-12);
                        Assert.IsTrue(ratio >= 1.0 && ratio <= 21.0 + 1e-9, $"{r},{g},{b} on {k}: {ratio}");
                        Assert.AreEqual(ReferenceRatio(ReferenceLuminance(r, g, b), ReferenceLuminance(k, k, k)), ratio, 1e-5);
                    }
                }
            }
        }
    }
}
