// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// The gradient lookup table and its cache (T25.03.02, FR-RAS-135, FR-RAS-136, FR-RAS-139): 1,024 premultiplied RGBA8 entries, entry k at
/// t = k ÷ 1023, rounded half up. The expected bytes are worked out by hand from the definitions (an integer formula for the black to white
/// ramp, the sRGB transfer function of IEC 61966-2-1 for the linear midpoint) and, for every entry of larger tables, from a straightforward
/// double-precision reference written with <see cref="Math"/> inside the test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-135")]
[Requirement("FR-RAS-136")]
[Requirement("FR-RAS-139")]
public sealed class GradientLutTests
{
    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    private static GradientStops Stops(params (float Offset, ColorF Color)[] stops)
    {
        var list = new GradientStop[stops.Length];
        for (int i = 0; i < stops.Length; i++)
        {
            list[i] = new GradientStop(stops[i].Offset, stops[i].Color);
        }

        return GradientStops.Create(list);
    }

    private static GradientLut Build(GradientStops stops, GradientSpace space = GradientSpace.Srgb, AlphaInterpolation alpha = AlphaInterpolation.Premultiplied)
    {
        return GradientLut.Create(stops, space, alpha);
    }

    private static void AssertEntry(GradientLut lut, int index, int r, int g, int b, int a)
    {
        Rgba32 entry = lut[index];
        Assert.AreEqual(new Rgba32((byte)r, (byte)g, (byte)b, (byte)a), entry, $"entry {index}");
    }

    [TestMethod]
    public void TheTableHas1024EntriesOfFourBytes()
    {
        GradientLut lut = Build(Stops((0f, s_black), (1f, s_white)));

        Assert.AreEqual(1024, GradientLut.Size);
        Assert.AreEqual(1023, GradientLut.LastIndex);
        Assert.AreEqual(4096, lut.Entries.Length);
        Assert.AreEqual(lut[512].G, lut.Entries[(4 * 512) + 1]);
    }

    [TestMethod]
    public void BlackToWhite_HasTheEndsAndTheRoundedMiddleEntries()
    {
        GradientLut lut = Build(Stops((0f, s_black), (1f, s_white)));

        // t = 511 / 1023 -> 127.375 -> 127; t = 512 / 1023 -> 127.625 -> 128.
        AssertEntry(lut, 0, 0, 0, 0, 255);
        AssertEntry(lut, 511, 127, 127, 127, 255);
        AssertEntry(lut, 512, 128, 128, 128, 255);
        AssertEntry(lut, 1023, 255, 255, 255, 255);
    }

    [TestMethod]
    public void BlackToWhite_EveryEntryIsTheIntegerRoundHalfUpOfK255Over1023()
    {
        GradientLut lut = Build(Stops((0f, s_black), (1f, s_white)));

        for (int k = 0; k < GradientLut.Size; k++)
        {
            // round half up of k × 255 ÷ 1023 in integers; 510 k never ends in a tie because 1,023 is odd.
            int expected = ((k * 510) + 1023) / 2046;
            AssertEntry(lut, k, expected, expected, expected, 255);
        }

        Assert.IsTrue(lut.IsOpaque);
    }

    [TestMethod]
    public void ThreeStops_InterpolateEachSegmentFromItsOwnEnds()
    {
        GradientLut lut = Build(Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)));

        // Entry 256: t = 0.25024, f = 0.50049 -> red 0.49951 × 255 = 127.4 -> 127, green 127.6 -> 128.
        // Entry 511 lies just below the middle stop (f = 0.99902): green 254.75 -> 255, red 0.25 -> 0.
        // Entry 767: f = 0.49951 in the second segment -> green 0.50049 × 255 = 127.6 -> 128, blue 127.4 -> 127.
        AssertEntry(lut, 0, 255, 0, 0, 255);
        AssertEntry(lut, 256, 127, 128, 0, 255);
        AssertEntry(lut, 511, 0, 255, 0, 255);
        AssertEntry(lut, 767, 0, 128, 127, 255);
        AssertEntry(lut, 1023, 0, 0, 255, 255);
    }

    [TestMethod]
    public void AHardStop_SwitchesBetweenEntries511And512()
    {
        GradientLut lut = Build(Stops((0f, s_red), (0.5f, s_red), (0.5f, s_blue), (1f, s_blue)));

        for (int k = 0; k < GradientLut.Size; k++)
        {
            if (k <= 511)
            {
                AssertEntry(lut, k, 255, 0, 0, 255);
            }
            else
            {
                AssertEntry(lut, k, 0, 0, 255, 255);
            }
        }
    }

    [TestMethod]
    public void AHardStop_KeepsTheOrderOfTheStopsThatShareAnOffset()
    {
        // Three stops at 0.5: the first ends the ramp from red, the last starts the ramp to white, the one between them is never seen.
        GradientLut lut = Build(Stops((0f, s_red), (0.5f, s_green), (0.5f, s_blue), (0.5f, s_black), (1f, s_white)));

        AssertEntry(lut, 511, 0, 255, 0, 255);
        AssertEntry(lut, 512, 0, 0, 0, 255);
        AssertEntry(lut, 1023, 255, 255, 255, 255);
    }

    [TestMethod]
    public void AHardStopAtTheEnds_PaintsTheLaterColourFromTheStart()
    {
        // A hard stop at 0: the later stop wins at 0 and above it. A hard stop at 1: the earlier one ends the ramp and the later one is reached only at t = 1.
        GradientLut start = Build(Stops((0f, s_red), (0f, s_blue), (1f, s_white)));
        GradientLut end = Build(Stops((0f, s_black), (1f, s_red), (1f, s_blue)));

        AssertEntry(start, 0, 0, 0, 255, 255);
        AssertEntry(end, 1023, 0, 0, 255, 255);
        AssertEntry(end, 1022, 255, 0, 0, 255);
    }

    [TestMethod]
    public void OffsetsInsideTheRange_HoldTheEndColoursBeforeTheFirstAndAfterTheLastStop()
    {
        GradientLut lut = Build(Stops((0.25f, s_red), (0.75f, s_blue)));

        // 0.25 × 1023 = 255.75: entries up to 255 are before the first stop; 0.75 × 1023 = 767.25: entries from 768 are after the last.
        AssertEntry(lut, 0, 255, 0, 0, 255);
        AssertEntry(lut, 255, 255, 0, 0, 255);
        AssertEntry(lut, 768, 0, 0, 255, 255);
        AssertEntry(lut, 1023, 0, 0, 255, 255);

        // Entry 511: f = (0.49951 − 0.25) ÷ 0.5 = 0.49902 -> red 0.50098 × 255 = 127.75 -> 128, blue 127.25 -> 127.
        AssertEntry(lut, 511, 128, 0, 127, 255);
    }

    [TestMethod]
    public void ASingleStop_GivesAConstantTable()
    {
        // 0.2 alpha is 51; red stays 1 -> 51, green 0.6 × 0.2 = 0.12 -> 30.6 -> 31, blue 0.3 × 0.2 = 0.06 -> 15.3 -> 15.
        GradientLut lut = Build(GradientStops.Solid(new ColorF(1f, 0.6f, 0.3f, 0.2f)));

        for (int k = 0; k < GradientLut.Size; k++)
        {
            AssertEntry(lut, k, 51, 31, 15, 51);
        }

        Assert.IsFalse(lut.IsOpaque);
    }

    [TestMethod]
    public void ASingleStop_IsConstantInLinearSpaceAndWithStraightAlphaToo()
    {
        var stops = GradientStops.Solid(new ColorF(0.5f, 0.5f, 0.5f, 1f));

        // 0.5 encoded is 127.5 -> 128 in sRGB space; in linear space the stop is decoded and encoded again, and the same value comes back.
        foreach (GradientSpace space in new[] { GradientSpace.Srgb, GradientSpace.LinearSrgb })
        {
            foreach (AlphaInterpolation alpha in new[] { AlphaInterpolation.Premultiplied, AlphaInterpolation.Straight })
            {
                GradientLut lut = Build(stops, space, alpha);
                for (int k = 0; k < GradientLut.Size; k += 97)
                {
                    AssertEntry(lut, k, 128, 128, 128, 255);
                }
            }
        }
    }

    [TestMethod]
    public void TheLinearSrgbMidpointOfBlackToWhite_Is188()
    {
        GradientLut lut = Build(Stops((0f, s_black), (1f, s_white)), GradientSpace.LinearSrgb);

        // Entry 512, t = 0.500489: linear light 0.500489 encodes to 1.055 × 0.500489^(1 ÷ 2.4) − 0.055 = 0.73568, × 255 = 187.6 -> 188.
        // Entry 511, t = 0.499511 encodes to 0.73504, × 255 = 187.4 -> 187.
        AssertEntry(lut, 0, 0, 0, 0, 255);
        AssertEntry(lut, 511, 187, 187, 187, 255);
        AssertEntry(lut, 512, 188, 188, 188, 255);
        AssertEntry(lut, 1023, 255, 255, 255, 255);
    }

    [TestMethod]
    public void TheLinearSrgbRamp_IsBrighterThanTheEncodedRampInTheMiddle()
    {
        GradientLut encoded = Build(Stops((0f, s_black), (1f, s_white)));
        GradientLut linear = Build(Stops((0f, s_black), (1f, s_white)), GradientSpace.LinearSrgb);

        for (int k = 1; k < GradientLut.LastIndex; k++)
        {
            Assert.IsTrue(linear[k].R >= encoded[k].R, $"entry {k}");
        }
    }

    [TestMethod]
    public void PremultipliedAlpha_KeepsTheColourOfAFadeAndStraightAlphaBlendsIt()
    {
        // Opaque red to fully transparent blue. Premultiplied: the colour channels fade with the alpha, so the hue stays red.
        // Straight: red and blue are interpolated too, so entry 512 (t = 0.500489) holds a purple.
        GradientStops stops = Stops((0f, s_red), (1f, new ColorF(0f, 0f, 1f, 0f)));

        GradientLut premultiplied = Build(stops, GradientSpace.Srgb, AlphaInterpolation.Premultiplied);
        GradientLut straight = Build(stops, GradientSpace.Srgb, AlphaInterpolation.Straight);

        // alpha = 0.499511 × 255 = 127.4 -> 127. Premultiplied red = 0.499511 -> 127. Straight: red = 0.499511 × 0.499511 = 0.2495 -> 63.6 -> 64,
        // blue = 0.500489 × 0.499511 = 0.25 -> 63.75 -> 64.
        AssertEntry(premultiplied, 0, 255, 0, 0, 255);
        AssertEntry(premultiplied, 512, 127, 0, 0, 127);
        AssertEntry(premultiplied, 1023, 0, 0, 0, 0);
        AssertEntry(straight, 0, 255, 0, 0, 255);
        AssertEntry(straight, 512, 64, 0, 64, 127);
        AssertEntry(straight, 1023, 0, 0, 0, 0);
        Assert.IsFalse(premultiplied.IsOpaque);
    }

    [TestMethod]
    public void AHalfTransparentWhite_RoundsTheTieUpInColourAndAlpha()
    {
        // 0.5 × 255 = 127.5 exactly; half up gives 128 for the alpha and for the premultiplied channels, so the channels equal the alpha.
        foreach (AlphaInterpolation alpha in new[] { AlphaInterpolation.Premultiplied, AlphaInterpolation.Straight })
        {
            GradientLut lut = Build(GradientStops.Solid(new ColorF(1f, 1f, 1f, 0.5f)), GradientSpace.Srgb, alpha);

            AssertEntry(lut, 0, 128, 128, 128, 128);
            AssertEntry(lut, 1023, 128, 128, 128, 128);
        }
    }

    [TestMethod]
    public void EveryEntryIsAValidPremultipliedPixel()
    {
        GradientStops stops = Stops(
            (0f, new ColorF(1f, 0.9f, 0.1f, 0.3f)),
            (0.4f, new ColorF(0.2f, 1f, 1f, 1f)),
            (0.7f, new ColorF(0f, 0.5f, 0.9f, 0f)),
            (1f, new ColorF(1f, 1f, 1f, 0.8f)));

        foreach (GradientSpace space in new[] { GradientSpace.Srgb, GradientSpace.LinearSrgb })
        {
            foreach (AlphaInterpolation alpha in new[] { AlphaInterpolation.Premultiplied, AlphaInterpolation.Straight })
            {
                GradientLut lut = Build(stops, space, alpha);
                for (int k = 0; k < GradientLut.Size; k++)
                {
                    Rgba32 entry = lut[k];
                    Assert.IsTrue(entry.R <= entry.A && entry.G <= entry.A && entry.B <= entry.A, $"{space} {alpha} entry {k}: {entry}");
                }
            }
        }
    }

    [TestMethod]
    public void EveryEntryIsWithinOneStepOfTheDoublePrecisionReference()
    {
        GradientStops[] cases =
        [
            Stops((0f, s_black), (1f, s_white)),
            Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)),
            Stops((0f, new ColorF(1f, 0.9f, 0.1f, 0.3f)), (0.4f, new ColorF(0.2f, 1f, 1f, 1f)), (0.7f, new ColorF(0f, 0.5f, 0.9f, 0f)), (1f, new ColorF(1f, 1f, 1f, 0.8f))),
            Stops((0.2f, s_red), (0.6f, s_red), (0.6f, new ColorF(0.1f, 0.3f, 0.8f, 0.6f)), (0.9f, s_white)),
        ];
        foreach (GradientStops stops in cases)
        {
            foreach (GradientSpace space in new[] { GradientSpace.Srgb, GradientSpace.LinearSrgb })
            {
                foreach (AlphaInterpolation alpha in new[] { AlphaInterpolation.Premultiplied, AlphaInterpolation.Straight })
                {
                    GradientLut lut = Build(stops, space, alpha);
                    for (int k = 0; k < GradientLut.Size; k++)
                    {
                        double[] expected = Reference(stops, space, alpha, k / 1023.0);
                        Rgba32 actual = lut[k];
                        string where = $"{space} {alpha} entry {k}";
                        Assert.IsTrue(Math.Abs(actual.R - expected[0]) <= 1.0, $"{where} red {actual.R} vs {expected[0]}");
                        Assert.IsTrue(Math.Abs(actual.G - expected[1]) <= 1.0, $"{where} green {actual.G} vs {expected[1]}");
                        Assert.IsTrue(Math.Abs(actual.B - expected[2]) <= 1.0, $"{where} blue {actual.B} vs {expected[2]}");
                        Assert.IsTrue(Math.Abs(actual.A - expected[3]) <= 1.0, $"{where} alpha {actual.A} vs {expected[3]}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void RepeatedBuilds_GiveIdenticalBytes()
    {
        GradientStops stops = Stops((0f, s_red), (0.3f, new ColorF(0.1f, 0.7f, 0.2f, 0.5f)), (1f, s_blue));

        GradientLut first = Build(stops, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied);
        GradientLut second = Build(Stops((0f, s_red), (0.3f, new ColorF(0.1f, 0.7f, 0.2f, 0.5f)), (1f, s_blue)), GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied);

        CollectionAssert.AreEqual(first.Entries.ToArray(), second.Entries.ToArray());
        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    public void TheIndexOfAParameter_IsRound1023TimesTWithTiesUpAndClamps()
    {
        Assert.AreEqual(0, GradientLut.IndexOf(0f));
        Assert.AreEqual(1023, GradientLut.IndexOf(1f));
        Assert.AreEqual(512, GradientLut.IndexOf(0.5f));
        Assert.AreEqual(256, GradientLut.IndexOf(0.25f));
        Assert.AreEqual(511, GradientLut.IndexOf(511f / 1023f));
        Assert.AreEqual(512, GradientLut.IndexOf(512f / 1023f));
        Assert.AreEqual(1022, GradientLut.IndexOf(1022f / 1023f));
        Assert.AreEqual(0, GradientLut.IndexOf(0.0004f));
        Assert.AreEqual(1, GradientLut.IndexOf(0.0005f));
        Assert.AreEqual(0, GradientLut.IndexOf(-3f));
        Assert.AreEqual(1023, GradientLut.IndexOf(7f));
        Assert.AreEqual(0, GradientLut.IndexOf(float.NaN));
        Assert.AreEqual(1023, GradientLut.IndexOf(float.PositiveInfinity));
        Assert.AreEqual(0, GradientLut.IndexOf(float.NegativeInfinity));
        Assert.AreEqual(1023, GradientLut.IndexOf(MathF.BitDecrement(1f)));
    }

    [TestMethod]
    public void TheIndexer_RejectsAnEntryOutsideTheTable()
    {
        GradientLut lut = Build(GradientStops.Solid(s_red));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => lut[-1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => lut[1024]);
    }

    [TestMethod]
    public void TheCache_BuildsOneTablePerPaintId()
    {
        var cache = new GradientLutCache();
        GradientStops stops = Stops((0f, s_black), (1f, s_white));

        GradientLut first = cache.GetOrCreate(new PaintId(3), stops, GradientSpace.Srgb, AlphaInterpolation.Premultiplied);
        GradientLut again = cache.GetOrCreate(new PaintId(3), stops, GradientSpace.Srgb, AlphaInterpolation.Premultiplied);
        GradientLut other = cache.GetOrCreate(new PaintId(4), stops, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied);

        Assert.AreSame(first, again);
        Assert.AreNotSame(first, other);
        Assert.AreEqual(2, cache.Count);
        AssertEntry(first, 512, 128, 128, 128, 255);
        AssertEntry(other, 512, 188, 188, 188, 255);
    }

    [TestMethod]
    public void TheCache_KeepsTheTableOfAnIdWhateverTheLaterArgumentsAre()
    {
        var cache = new GradientLutCache();
        GradientLut first = cache.GetOrCreate(new PaintId(0), Stops((0f, s_black), (1f, s_white)), GradientSpace.Srgb, AlphaInterpolation.Premultiplied);

        GradientLut second = cache.GetOrCreate(new PaintId(0), GradientStops.Solid(s_red), GradientSpace.LinearSrgb, AlphaInterpolation.Straight);

        Assert.AreSame(first, second);
    }

    [TestMethod]
    public void TheCache_BuildsTablesForEveryGradientPaintKindAndNotForTheOthers()
    {
        var cache = new GradientLutCache();
        GradientStops stops = Stops((0f, s_black), (1f, s_white));
        var rect = new RectangleF(0f, 0f, 10f, 10f);
        Paint[] gradients =
        [
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), stops),
            new RadialGradientPaint(new PointF(5f, 5f), 0f, new PointF(5f, 5f), 5f, stops),
            new RectGradientPaint(rect, rect, stops),
            new ShapeGradientPaint(new PathId(0), rect, stops),
            new SweepGradientPaint(new PointF(5f, 5f), 0f, 360f, stops),
        ];

        for (int i = 0; i < gradients.Length; i++)
        {
            Assert.IsTrue(cache.TryGetOrCreate(new PaintId(i), gradients[i], out GradientLut? table), gradients[i].Kind.ToString());
            Assert.IsNotNull(table);
            AssertEntry(table, 512, 128, 128, 128, 255);
        }

        Assert.AreEqual(gradients.Length, cache.Count);
        Assert.IsFalse(cache.TryGetOrCreate(new PaintId(9), new SolidPaint(s_red), out GradientLut? none));
        Assert.IsNull(none);
        Assert.AreEqual(gradients.Length, cache.Count);
    }

    [TestMethod]
    public void TheCache_ForgetsEverythingWhenCleared()
    {
        var cache = new GradientLutCache();
        GradientStops stops = Stops((0f, s_black), (1f, s_white));
        GradientLut first = cache.GetOrCreate(new PaintId(1), stops, GradientSpace.Srgb, AlphaInterpolation.Premultiplied);

        cache.Clear();
        GradientLut rebuilt = cache.GetOrCreate(new PaintId(1), stops, GradientSpace.Srgb, AlphaInterpolation.Premultiplied);

        Assert.AreEqual(1, cache.Count);
        Assert.AreNotSame(first, rebuilt);
        CollectionAssert.AreEqual(first.Entries.ToArray(), rebuilt.Entries.ToArray());
    }

    // The reference: the definition of the interpolation in double precision, with Math.Pow for the transfer functions.
    // Returns the premultiplied components in 0..255 before rounding.
    private static double[] Reference(GradientStops stops, GradientSpace space, AlphaInterpolation alpha, double t)
    {
        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        double[] c0;
        double[] c1;
        double f;
        int last = all.Length - 1;
        if (last == 0 || t < all[0].Offset)
        {
            c0 = c1 = Work(all[0].Color, space, alpha);
            f = 0;
        }
        else
        {
            int next = 1;
            while (next <= last && all[next].Offset <= t)
            {
                next++;
            }

            if (next > last)
            {
                c0 = c1 = Work(all[last].Color, space, alpha);
                f = 0;
            }
            else
            {
                c0 = Work(all[next - 1].Color, space, alpha);
                c1 = Work(all[next].Color, space, alpha);
                f = (t - all[next - 1].Offset) / (all[next].Offset - all[next - 1].Offset);
            }
        }

        double[] v = new double[4];
        for (int i = 0; i < 4; i++)
        {
            v[i] = ((1 - f) * c0[i]) + (f * c1[i]);
        }

        double a = Math.Clamp(v[3], 0, 1);
        if (v[3] <= 0)
        {
            return [0, 0, 0, 0];
        }

        double[] result = new double[4];
        for (int i = 0; i < 3; i++)
        {
            double c = alpha == AlphaInterpolation.Premultiplied ? v[i] / v[3] : v[i];
            if (space == GradientSpace.LinearSrgb)
            {
                c = Encode(c);
            }

            result[i] = Math.Clamp(c, 0, 1) * a * 255.0;
        }

        result[3] = a * 255.0;
        return result;
    }

    private static double[] Work(ColorF color, GradientSpace space, AlphaInterpolation alpha)
    {
        double r = color.R;
        double g = color.G;
        double b = color.B;
        double a = color.A;
        if (space == GradientSpace.LinearSrgb)
        {
            r = Decode(r);
            g = Decode(g);
            b = Decode(b);
        }

        if (alpha == AlphaInterpolation.Premultiplied)
        {
            r *= a;
            g *= a;
            b *= a;
        }

        return [r, g, b, a];
    }

    private static double Decode(double c)
    {
        c = Math.Clamp(c, 0, 1);
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double Encode(double l)
    {
        l = Math.Clamp(l, 0, 1);
        return l <= 0.0031308 ? l * 12.92 : (1.055 * Math.Pow(l, 1 / 2.4)) - 0.055;
    }
}
