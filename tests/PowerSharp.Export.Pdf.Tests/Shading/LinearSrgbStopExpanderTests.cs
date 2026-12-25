// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// Tests of the linear-light approximation (T27.06.07, spec 27 FR-PDF-116): the expanded stops, interpolated in gamma-encoded sRGB as a PDF
/// type 2 function interpolates them, stay within 1/255 per channel of the linear-light interpolation. The reference and the piecewise-linear
/// reading are computed here from the IEC 61966-2-1 transfer formulas with <see cref="Math.Pow(double, double)"/>, after rounding offsets and
/// components to 1/1,000,000 and padding the ends as the stop functions do; nothing is taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LinearSrgbStopExpanderTests
{
    private const int SampleCount = 1_000;
    private const double Bound = 1.0 / 255.0;

    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    private static GradientStops Stops(params (float Offset, ColorF Color)[] stops)
    {
        return GradientStops.Create([.. stops.Select(static s => new GradientStop(s.Offset, s.Color))]);
    }

    private static double Decode(double c)
    {
        c = Math.Clamp(c, 0.0, 1.0);
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double Encode(double l)
    {
        l = Math.Clamp(l, 0.0, 1.0);
        return l <= 0.0031308 ? 12.92 * l : (1.055 * Math.Pow(l, 1.0 / 2.4)) - 0.055;
    }

    private static double Round6(double value)
    {
        return Math.Round(Math.Clamp(value, 0.0, 1.0) * 1_000_000, MidpointRounding.AwayFromZero) / 1_000_000;
    }

    // The color that a reference evaluator gives at t: linear light between the two stops around t (the later stop wins at a hard edge).
    private static double[] Reference(GradientStops stops, double t, bool premultiplied)
    {
        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        if (t <= all[0].Offset)
        {
            return Components(all[0].Color);
        }

        int next = 1;
        while (next < all.Length && all[next].Offset <= t)
        {
            next++;
        }

        if (next == all.Length)
        {
            return Components(all[^1].Color);
        }

        GradientStop a = all[next - 1];
        GradientStop b = all[next];
        double f = (t - a.Offset) / (b.Offset - a.Offset);
        double wa = premultiplied ? (1 - f) * a.Color.A : 1 - f;
        double wb = premultiplied ? f * b.Color.A : f;
        double sum = premultiplied ? wa + wb : 1.0;
        return
        [
            Encode(((wa * Decode(a.Color.R)) + (wb * Decode(b.Color.R))) / sum),
            Encode(((wa * Decode(a.Color.G)) + (wb * Decode(b.Color.G))) / sum),
            Encode(((wa * Decode(a.Color.B)) + (wb * Decode(b.Color.B))) / sum),
        ];
    }

    private static double[] Components(ColorF color)
    {
        return [Math.Clamp(color.R, 0.0, 1.0), Math.Clamp(color.G, 0.0, 1.0), Math.Clamp(color.B, 0.0, 1.0)];
    }

    // What a PDF function made of the stops gives at t: offsets and components rounded to 1/1,000,000, the ends padded, and the encoded
    // components interpolated linearly between neighbors.
    private static double[] Piecewise(GradientStops stops, double t)
    {
        List<(double Offset, double[] Color)> points = [];
        foreach (GradientStop stop in stops.AsSpan())
        {
            points.Add((Round6(stop.Offset), [Round6(stop.Color.R), Round6(stop.Color.G), Round6(stop.Color.B)]));
        }

        if (t <= points[0].Offset)
        {
            return points[0].Color;
        }

        int next = 1;
        while (next < points.Count && points[next].Offset <= t)
        {
            next++;
        }

        if (next == points.Count)
        {
            return points[^1].Color;
        }

        (double o0, double[] c0) = points[next - 1];
        (double o1, double[] c1) = points[next];
        double f = (t - o0) / (o1 - o0);
        return [c0[0] + (f * (c1[0] - c0[0])), c0[1] + (f * (c1[1] - c0[1])), c0[2] + (f * (c1[2] - c0[2]))];
    }

    // The largest per-channel difference at 1,000 evenly spaced points of [0, 1].
    private static double LargestError(GradientStops original, GradientStops expanded, bool premultiplied)
    {
        double largest = 0;
        for (int i = 0; i < SampleCount; i++)
        {
            double t = i / (double)(SampleCount - 1);
            double[] reference = Reference(original, t, premultiplied);
            double[] actual = Piecewise(expanded, t);
            for (int c = 0; c < 3; c++)
            {
                largest = Math.Max(largest, Math.Abs(reference[c] - actual[c]));
            }
        }

        return largest;
    }

    private static void AssertContainsInOrder(GradientStops original, GradientStops expanded)
    {
        int found = 0;
        foreach (GradientStop stop in expanded.AsSpan())
        {
            if (found < original.Count && stop == original[found])
            {
                found++;
            }
        }

        Assert.AreEqual(original.Count, found, "Every given stop is kept, in order.");
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    [DataRow(AlphaInterpolation.Premultiplied)]
    [DataRow(AlphaInterpolation.Straight)]
    public void BlackToWhite_StaysWithinOne255th(AlphaInterpolation alpha)
    {
        GradientStops stops = Stops((0f, s_black), (1f, s_white));

        GradientStops expanded = LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, alpha);

        // Without inserted stops the error at the middle is encode(0.5) - 0.5 = 0.2354, far beyond the bound.
        Assert.IsGreaterThan(Bound * 50, LargestError(stops, stops, premultiplied: false));
        Assert.IsLessThanOrEqualTo(Bound, LargestError(stops, expanded, alpha == AlphaInterpolation.Premultiplied));
        Assert.IsGreaterThan(2, expanded.Count);
        Assert.IsLessThan(64, expanded.Count, "A full-range gradient needs a few dozen stops at most.");
        AssertContainsInOrder(stops, expanded);
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    [DataRow(AlphaInterpolation.Premultiplied)]
    [DataRow(AlphaInterpolation.Straight)]
    public void RedToBlue_StaysWithinOne255th(AlphaInterpolation alpha)
    {
        GradientStops stops = Stops((0f, s_red), (1f, s_blue));

        GradientStops expanded = LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, alpha);

        Assert.IsLessThanOrEqualTo(Bound, LargestError(stops, expanded, alpha == AlphaInterpolation.Premultiplied));
        Assert.IsLessThan(64, expanded.Count);
        AssertContainsInOrder(stops, expanded);
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void MidpointOfBlackToWhite_IsTheEncodedHalf()
    {
        // Linear light halfway between black and white is 0.5, which sRGB encodes as 1.055 * 0.5^(1/2.4) - 0.055 = 0.7354.
        GradientStops expanded = LinearSrgbStopExpander.Expand(Stops((0f, s_black), (1f, s_white)), GradientSpace.LinearSrgb, AlphaInterpolation.Straight);

        double[] middle = Piecewise(expanded, 0.5);

        Assert.AreEqual(0.735356, middle[0], Bound);
        Assert.AreEqual(middle[0], middle[1], 1e-9);
        Assert.AreEqual(middle[0], middle[2], 1e-9);
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void SeveralStopsAtUnevenOffsets_StayWithinOne255th()
    {
        GradientStops stops = Stops((0.1f, s_red), (0.3f, s_green), (0.35f, new ColorF(0.2f, 0.7f, 0.9f, 1f)), (0.9f, s_blue));

        GradientStops expanded = LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied);

        Assert.IsLessThanOrEqualTo(Bound, LargestError(stops, expanded, premultiplied: true));
        AssertContainsInOrder(stops, expanded);
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void PremultipliedPartialAlpha_FollowsThePremultipliedReference()
    {
        // Red at alpha 1 to blue at alpha 0.25: the premultiplied reference leans to red, and the inserted stops carry the straight alpha line.
        GradientStops stops = Stops((0f, s_red), (1f, new ColorF(0f, 0f, 1f, 0.25f)));

        GradientStops expanded = LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied);

        Assert.IsLessThanOrEqualTo(Bound, LargestError(stops, expanded, premultiplied: true));
        foreach (GradientStop stop in expanded.AsSpan())
        {
            Assert.AreEqual(1.0 - (0.75 * stop.Offset), stop.Color.A, 1e-6, "The alpha of every stop lies on the straight line between the ends.");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void SrgbSpace_ReturnsTheStopsUnchanged()
    {
        GradientStops stops = Stops((0f, s_black), (1f, s_white));

        Assert.AreSame(stops, LinearSrgbStopExpander.Expand(stops, GradientSpace.Srgb, AlphaInterpolation.Premultiplied));
    }

    // Yellow to a quarter of teal: premultiplied, the yellow holds far longer than the straight line between the colors, which misses it by more than 0.2.
    [TestMethod]
    [Requirement("FR-DLS-032")]
    public void SrgbSpace_WithPremultipliedAlpha_StaysWithinOne255th()
    {
        GradientStops stops = Stops((0f, new ColorF(1f, 0.85f, 0f, 1f)), (1f, new ColorF(0f, 0.8f, 0.8f, 0.25f)));

        GradientStops expanded = LinearSrgbStopExpander.Expand(stops, GradientSpace.Srgb, AlphaInterpolation.Premultiplied);

        AssertContainsInOrder(stops, expanded);
        for (int i = 0; i <= 100; i++)
        {
            double t = i / 100.0;
            double alpha = 1 - (0.75 * t);
            double[] actual = Piecewise(expanded, t);
            Assert.AreEqual((1 - t) / alpha, actual[0], Bound, $"Red at {t}.");
            Assert.AreEqual(((0.85 * (1 - t)) + (0.8 * 0.25 * t)) / alpha, actual[1], Bound, $"Green at {t}.");
            Assert.AreEqual(0.8 * 0.25 * t / alpha, actual[2], Bound, $"Blue at {t}.");
        }

        Assert.AreSame(stops, LinearSrgbStopExpander.Expand(stops, GradientSpace.Srgb, AlphaInterpolation.Straight));
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void SolidStopsAndHardEdges_NeedNoStops()
    {
        // One stop is a solid color; a hard edge between flat segments is exact in any space.
        var solid = GradientStops.Solid(s_red);
        GradientStops hard = Stops((0f, s_black), (0.5f, s_black), (0.5f, s_white), (1f, s_white));

        Assert.AreSame(solid, LinearSrgbStopExpander.Expand(solid, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied));
        Assert.AreSame(hard, LinearSrgbStopExpander.Expand(hard, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied));
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void PremultipliedFadeFromTransparent_NeedsNoStops()
    {
        // Premultiplied, the transparent end has no color: blue holds along the whole segment, which the stop functions write exactly.
        GradientStops stops = Stops((0f, new ColorF(1f, 0f, 0f, 0f)), (1f, s_blue));

        Assert.AreSame(stops, LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied));
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void StraightFadeFromTransparent_InsertsStopsWithTheAlphaLine()
    {
        GradientStops stops = Stops((0f, new ColorF(1f, 0f, 0f, 0f)), (1f, s_blue));

        GradientStops expanded = LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, AlphaInterpolation.Straight);

        Assert.IsGreaterThan(2, expanded.Count);
        Assert.IsLessThanOrEqualTo(Bound, LargestError(stops, expanded, premultiplied: false));
        foreach (GradientStop stop in expanded.AsSpan())
        {
            Assert.AreEqual(stop.Offset, stop.Color.A, 1e-6);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void InsertedOffsets_LieOnTheGridOfTheStopFunctions()
    {
        GradientStops expanded = LinearSrgbStopExpander.Expand(Stops((0f, s_black), (1f, s_white)), GradientSpace.LinearSrgb, AlphaInterpolation.Straight);

        foreach (GradientStop stop in expanded.AsSpan())
        {
            double units = stop.Offset * 1_000_000.0;
            Assert.AreEqual(Math.Round(units), units, 0.1, "Offset " + stop.Offset.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void Expansion_IsDeterministic()
    {
        GradientStops stops = Stops((0f, s_red), (0.4f, s_green), (1f, s_blue));

        GradientStops first = LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied);
        GradientStops second = LinearSrgbStopExpander.Expand(Stops((0f, s_red), (0.4f, s_green), (1f, s_blue)), GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied);

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void ManyStops_StayWithinTheLimitOfOneFunction()
    {
        // 3,000 alternating black and white stops would need far more than 4,094 stops in all; the result keeps every given stop and stops at the limit.
        var many = new GradientStop[3_000];
        for (int i = 0; i < many.Length; i++)
        {
            many[i] = new GradientStop(i / (float)(many.Length - 1), i % 2 == 0 ? s_black : s_white);
        }

        var stops = GradientStops.Create(many);

        GradientStops expanded = LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, AlphaInterpolation.Straight);

        Assert.IsLessThanOrEqualTo(LinearSrgbStopExpander.MaxStops, expanded.Count);
        Assert.IsGreaterThan(many.Length, expanded.Count);
        AssertContainsInOrder(stops, expanded);
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void Arguments_AreChecked()
    {
        GradientStops stops = Stops((0f, s_black), (1f, s_white));

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => LinearSrgbStopExpander.Expand(null!, GradientSpace.LinearSrgb, AlphaInterpolation.Straight));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LinearSrgbStopExpander.Expand(stops, (GradientSpace)9, AlphaInterpolation.Straight));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LinearSrgbStopExpander.Expand(stops, GradientSpace.LinearSrgb, (AlphaInterpolation)9));
    }
}
