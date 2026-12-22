// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>How the colors between two gradient stops run.</summary>
internal enum GradientRamp
{
    /// <summary>As PowerPoint draws them, measured from exported slides (see <see cref="GradientRamps"/>).</summary>
    PowerPoint,

    /// <summary>On a straight line in sRGB between the declared stops.</summary>
    Srgb,
}

/// <summary>
/// Turns declared stops into stops that give PowerPoint's ramp when they are interpolated on a straight line in sRGB (FR-SCN-094).
/// </summary>
/// <remarks>
/// <para>The rules were measured on slides exported by PowerPoint; linear and path gradients behave alike:</para>
/// <list type="bullet">
/// <item>Opaque stops {0 % A, 100 % B} or {0 % A, p B, 100 % A}: each segment mixes the colors in light of gamma 2.2, and the share of the
/// second color is the normal distribution over ±2 standard deviations, h(t) = (Φ(4t − 2) − Φ(−2)) / (1 − 2Φ(−2)), sampled at 128 steps.</item>
/// <item>Any other list of opaque stops, also one with a repeated stop or an end that is not at 0 % or 100 %: a straight line in sRGB.</item>
/// <item>A segment whose ends differ in color and in opacity: two stops at its thirds with unpremultiplied colors, and premultiplied
/// interpolation, which is the default of the display list, between them.</item>
/// </list>
/// </remarks>
internal static class GradientRamps
{
    /// <summary>The one switch between PowerPoint's ramp and plain sRGB.</summary>
    internal const GradientRamp Default = GradientRamp.PowerPoint;

    /// <summary>The steps at which the curve is sampled.</summary>
    private const int Steps = 128;

    /// <summary>The largest distance from the curve that a chord may have, in sRGB units.</summary>
    private const double Tolerance = 1 / 255d;

    private const double Gamma = 2.2;

    private static readonly double[] s_shares = CreateShares();

    /// <summary>Expands sorted stops into the ramp.</summary>
    internal static GradientStops Expand(GradientStops stops, GradientRamp ramp)
    {
        if (ramp == GradientRamp.Srgb || stops.Count < 2)
        {
            return stops;
        }

        bool curved = IsCurved(stops);
        var expanded = new List<GradientStop>(stops.Count) { stops[0] };
        for (int i = 1; i < stops.Count; i++)
        {
            GradientStop from = stops[i - 1];
            GradientStop to = stops[i];
            if (curved)
            {
                AddCurve(expanded, from, to);
            }
            else if (from.Color.A != to.Color.A && !HaveSameRgb(from.Color, to.Color) && to.Offset > from.Offset)
            {
                expanded.Add(Mix(from, to, 1 / 3f));
                expanded.Add(Mix(from, to, 2 / 3f));
            }

            expanded.Add(to);
        }

        return expanded.Count == stops.Count ? stops : GradientStops.Create([.. expanded]);
    }

    private static bool IsCurved(GradientStops stops)
    {
        int last = stops.Count - 1;
        if (last > 2 || stops[0].Offset != 0 || stops[last].Offset != 1)
        {
            return false;
        }

        foreach (GradientStop stop in stops.AsSpan())
        {
            if (stop.Color.A < 1)
            {
                return false;
            }
        }

        return last == 1 || (stops[1].Offset is > 0 and < 1 && HaveSameRgb(stops[0].Color, stops[2].Color));
    }

    /// <summary>Adds the points of the curve between two stops: each chord reaches as far as it stays within the tolerance.</summary>
    private static void AddCurve(List<GradientStop> expanded, GradientStop from, GradientStop to)
    {
        if (HaveSameRgb(from.Color, to.Color))
        {
            return;
        }

        Span<double> curve = stackalloc double[3 * (Steps + 1)];
        Sample(from.Color.R, to.Color.R, curve[..(Steps + 1)]);
        Sample(from.Color.G, to.Color.G, curve.Slice(Steps + 1, Steps + 1));
        Sample(from.Color.B, to.Color.B, curve[(2 * (Steps + 1))..]);
        int start = 0;
        while (true)
        {
            int end = start + 1;
            while (end < Steps && IsStraight(curve, start, end + 1))
            {
                end++;
            }

            if (end == Steps)
            {
                return;
            }

            float offset = from.Offset + ((to.Offset - from.Offset) * end / Steps);
            var color = new ColorF((float)curve[end], (float)curve[Steps + 1 + end], (float)curve[(2 * (Steps + 1)) + end], 1);
            expanded.Add(new GradientStop(offset, color));
            start = end;
        }
    }

    private static bool IsStraight(ReadOnlySpan<double> curve, int start, int end)
    {
        for (int channel = 0; channel < curve.Length; channel += Steps + 1)
        {
            double first = curve[channel + start];
            double slope = (curve[channel + end] - first) / (end - start);
            for (int i = start + 1; i < end; i++)
            {
                if (Math.Abs(first + (slope * (i - start)) - curve[channel + i]) > Tolerance)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void Sample(float from, float to, Span<double> curve)
    {
        double first = DeterministicMath.Pow(from, Gamma);
        double last = DeterministicMath.Pow(to, Gamma);
        for (int i = 0; i < curve.Length; i++)
        {
            curve[i] = from == to ? from : Math.Clamp(DeterministicMath.Pow(first + ((last - first) * s_shares[i]), 1 / Gamma), 0, 1);
        }

        curve[0] = from;
        curve[^1] = to;
    }

    /// <summary>Integrates the normal density from −2 to 2 with Simpson's rule in every step.</summary>
    private static double[] CreateShares()
    {
        const double Width = 4d / Steps;
        double[] shares = new double[Steps + 1];
        for (int i = 0; i < Steps; i++)
        {
            double left = (i * Width) - 2;
            shares[i + 1] = shares[i] + Density(left) + (4 * Density(left + (Width / 2))) + Density(left + Width);
        }

        for (int i = 0; i < Steps; i++)
        {
            shares[i] /= shares[Steps];
        }

        shares[Steps] = 1;
        return shares;

        static double Density(double x)
        {
            return DeterministicMath.Exp(-x * x / 2);
        }
    }

    private static GradientStop Mix(GradientStop from, GradientStop to, float share)
    {
        ColorF a = from.Color;
        ColorF b = to.Color;
        return new GradientStop(
            from.Offset + ((to.Offset - from.Offset) * share),
            new ColorF(a.R + ((b.R - a.R) * share), a.G + ((b.G - a.G) * share), a.B + ((b.B - a.B) * share), a.A + ((b.A - a.A) * share)));
    }

    private static bool HaveSameRgb(ColorF a, ColorF b)
    {
        return a.R == b.R && a.G == b.G && a.B == b.B;
    }
}
