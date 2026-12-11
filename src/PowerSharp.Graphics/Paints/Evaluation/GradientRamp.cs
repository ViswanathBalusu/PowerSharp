// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The color of a gradient at a parameter t in [0, 1]: the reference interpolation of the normalized stops in the recorded
/// color space and alpha mode (spec 03 section 4.3 and section 6.5, FR-DLS-032, FR-DLS-033), plus the extend mapping that
/// turns any t into that range.
/// </summary>
/// <remarks>
/// <para>
/// Everything is computed in <see cref="double"/> in a fixed order and rounded to <see cref="float"/> once, at the end, so the
/// result is the same on every platform. The only transcendental function is the power function of
/// <see cref="SrgbTransfer"/>, which is <see cref="PowerSharp.Primitives.Geometry.DeterministicMath.Pow(double, double)"/>.
/// </para>
/// <para>
/// Where t lies: t below the offset of the first stop gives the first stop and t at or above the offset of the last stop
/// gives the last stop, so a ramp whose first offset is above 0 holds that color before it, whatever the extend mode. Between
/// two stops the colors are interpolated linearly per component: <c>(1 - f) × c0 + f × c1</c> with
/// <c>f = (t - o0) / (o1 - o0)</c>, which is exact at both stops. At a hard stop (two stops at one offset) the later stop wins
/// at exactly that offset, as in the stitching of ISO 32000-2 sub-domains, and the earlier one wins just below it; this holds
/// at offset 0 as well, so with a hard stop there <see cref="ExtendMode.Pad"/>, which clamps t to 0 first, shows the later color
/// before the start. A single stop is the solid color of that stop.
/// </para>
/// <para>
/// With <see cref="GradientSpace.LinearSrgb"/> the red, green and blue components are decoded to linear light before they are
/// interpolated and encoded again afterwards; <see cref="SrgbTransfer"/> clamps its argument to [0, 1], so components outside
/// that range are clamped in this space. Alpha is never gamma-encoded. With <see cref="AlphaInterpolation.Premultiplied"/> the
/// components (in the interpolation space) are multiplied by their alpha before they are interpolated and divided by the
/// interpolated alpha afterwards; the result for an interpolated alpha of 0 or less is transparent black, because the color is
/// lost. With <see cref="AlphaInterpolation.Straight"/> the four components are interpolated independently. In
/// <see cref="GradientSpace.Srgb"/> components are used as given, without clamping.
/// </para>
/// </remarks>
internal sealed class GradientRamp
{
    private const int Components = 4;

    private readonly double[] _offsets;

    // Four working-space values per stop: red, green, blue (linear light when the space says so, multiplied by the alpha
    // when the alpha mode says so) and alpha.
    private readonly double[] _values;
    private readonly bool _linear;
    private readonly bool _premultiplied;

    /// <summary>Prepares a ramp: converts every stop to the working space once.</summary>
    /// <param name="stops">The normalized stops.</param>
    /// <param name="space">The color space of the interpolation.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated.</param>
    internal GradientRamp(GradientStops stops, GradientSpace space, AlphaInterpolation alphaInterpolation)
    {
        ArgumentNullException.ThrowIfNull(stops);
        _linear = space == GradientSpace.LinearSrgb;
        _premultiplied = alphaInterpolation == AlphaInterpolation.Premultiplied;
        _offsets = new double[stops.Count];
        _values = new double[stops.Count * Components];
        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        for (int i = 0; i < all.Length; i++)
        {
            ColorF color = all[i].Color;
            double r = color.R;
            double g = color.G;
            double b = color.B;
            double a = color.A;
            if (_linear)
            {
                r = SrgbTransfer.Decode(r);
                g = SrgbTransfer.Decode(g);
                b = SrgbTransfer.Decode(b);
            }

            if (_premultiplied)
            {
                r *= a;
                g *= a;
                b *= a;
            }

            _offsets[i] = all[i].Offset;
            _values[i * Components] = r;
            _values[(i * Components) + 1] = g;
            _values[(i * Components) + 2] = b;
            _values[(i * Components) + 3] = a;
        }
    }

    /// <summary>Gets the color of the last stop, as it is painted for a gradient without a direction.</summary>
    internal ColorF LastStop => Blend(_offsets.Length - 1, _offsets.Length - 1, 0.0);

    /// <summary>Maps a gradient parameter to [0, 1] for an extend mode.</summary>
    /// <remarks>
    /// A t in [0, 1] is returned unchanged. <see cref="ExtendMode.Pad"/> clamps; <see cref="ExtendMode.Repeat"/> returns
    /// <c>t - floor(t)</c> (so a t just below 0 gives a value just below 1); <see cref="ExtendMode.Reflect"/> folds with period 2:
    /// <c>m = t - 2 floor(t / 2)</c> and then <c>m</c> when it is at most 1 and <c>2 - m</c> otherwise. An infinite t
    /// clamps in every mode, because repeating or reflecting an unbounded value has no meaning. NaN stays NaN.
    /// </remarks>
    /// <param name="t">The unbounded gradient parameter.</param>
    /// <param name="mode">The extend mode.</param>
    /// <returns>A value in [0, 1], or NaN when <paramref name="t"/> is NaN.</returns>
    internal static double MapExtend(double t, ExtendMode mode)
    {
        if (double.IsNaN(t))
        {
            return t;
        }

        if (t >= 0.0 && t <= 1.0)
        {
            return t;
        }

        if (mode == ExtendMode.Pad || double.IsInfinity(t))
        {
            return t < 0.0 ? 0.0 : 1.0;
        }

        if (mode == ExtendMode.Repeat)
        {
            return t - Math.Floor(t);
        }

        double m = t - (2.0 * Math.Floor(t / 2.0));
        return m <= 1.0 ? m : 2.0 - m;
    }

    /// <summary>Gets the color of the ramp at a parameter.</summary>
    /// <param name="t">The parameter; values outside [0, 1] behave like the nearest end (use <see cref="MapExtend"/> first for the other extend modes).</param>
    /// <returns>The color with straight alpha; transparent black when <paramref name="t"/> is NaN.</returns>
    internal ColorF Evaluate(double t)
    {
        if (double.IsNaN(t))
        {
            return default;
        }

        int last = _offsets.Length - 1;
        if (last == 0 || t < _offsets[0])
        {
            return Blend(0, 0, 0.0);
        }

        // The first stop whose offset is above t ends the segment; none means t is at or beyond the last stop. Stops that share
        // an offset with t are skipped, so the later of them is the start of the segment: the later stop wins at a hard stop.
        int next = 1;
        while (next <= last && _offsets[next] <= t)
        {
            next++;
        }

        if (next > last)
        {
            return Blend(last, last, 0.0);
        }

        double fraction = (t - _offsets[next - 1]) / (_offsets[next] - _offsets[next - 1]);
        return Blend(next - 1, next, fraction);
    }

    // Interpolates between two stops in the working space and converts the result back to a straight sRGB-encoded color.
    private ColorF Blend(int from, int to, double fraction)
    {
        double weightFrom = 1.0 - fraction;
        int i = from * Components;
        int j = to * Components;
        double r = (_values[i] * weightFrom) + (_values[j] * fraction);
        double g = (_values[i + 1] * weightFrom) + (_values[j + 1] * fraction);
        double b = (_values[i + 2] * weightFrom) + (_values[j + 2] * fraction);
        double a = (_values[i + 3] * weightFrom) + (_values[j + 3] * fraction);

        if (_premultiplied)
        {
            if (a <= 0.0)
            {
                return default;
            }

            r /= a;
            g /= a;
            b /= a;
        }

        if (_linear)
        {
            r = SrgbTransfer.Encode(r);
            g = SrgbTransfer.Encode(g);
            b = SrgbTransfer.Encode(b);
        }

        // Adding +0 turns a negative zero into a positive zero, so that equal colors have equal bit patterns.
        return new ColorF((float)(r + 0.0), (float)(g + 0.0), (float)(b + 0.0), (float)(a + 0.0));
    }
}
