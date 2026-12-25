// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>
/// Approximates an interpolation that is no straight line in gamma-encoded sRGB, in which a PDF function interpolates, with more stops: the linear light of a
/// <see cref="GradientSpace.LinearSrgb"/> gradient (spec 27 FR-PDF-116), and premultiplied alpha between two visible stops of different alpha (FR-DLS-032). Stops are inserted between
/// the given ones until the per-channel error against the interpolation is at most 1/255.
/// </summary>
/// <remarks>
/// <para>
/// <b>The reference.</b> Between two stops with colors c0 and c1 and alphas a0 and a1, at the fraction f of the way from the first to the
/// second, the reference evaluator (spec 03 section 6.5) decodes the components to linear light, interpolates them and encodes the result:
/// <c>encode((1 - f) decode(c0) + f decode(c1))</c> with straight alpha, and with premultiplied alpha
/// <c>encode(((1 - f) a0 decode(c0) + f a1 decode(c1)) / ((1 - f) a0 + f a1))</c>. The transfer functions are those of
/// <see cref="SrgbTransfer"/>, which clamp to [0, 1]; for <see cref="GradientSpace.Srgb"/> they are the identity. The alpha is interpolated linearly in both modes, so the inserted stops carry the
/// alpha of the straight line between the two stops and the alpha function stays exact.
/// </para>
/// <para>
/// <b>The approximation.</b> A type 2 function with <c>/N 1</c> interpolates encoded components linearly, so between neighboring stops of
/// the result the PDF color is the chord between the reference colors at both ends. Each segment is bisected on the grid of 1/1,000,000 on
/// which the stop functions round their offsets (<see cref="StopFunctionBuilder"/>) until the chord of every part stays within
/// <see cref="TargetError"/> of the reference at <see cref="SamplesPerPart"/> evenly spaced points inside it; an inserted stop has the
/// reference color at its grid offset. The target is below <see cref="MaxError"/>, so that what lies between the samples and the rounding of
/// function data to 1/1,000,000 stay within the bound. A part one grid step wide is not divided further.
/// </para>
/// <para>
/// <b>Segments that need no stops.</b> A segment of zero width (a hard edge) and, with premultiplied alpha, a segment with a fully transparent
/// end are left alone: in the second the reference color is the color of the visible end everywhere, which is what the stop functions write
/// for such a segment, and with both ends transparent nothing is visible. Stops are rounded to 1/1,000,000 for this test as the stop functions
/// round them, so both agree on which ends are transparent. In gamma-encoded sRGB only premultiplied segments between two visible ends of different alpha need stops.
/// </para>
/// <para>
/// <b>Limit.</b> The result holds at most <see cref="MaxStops"/> stops, which leaves room for the two end stops that the stop functions may
/// add (FR-PDF-113) within <see cref="StopFunctionBuilder.MaxSegments"/>. When the given stops would need more, the segments are refined in
/// order until the limit is reached and the rest keep the chord of the given stops; a gradient needs about 30 stops per segment at most,
/// so only gradients of more than 100 stops can reach it. The result is deterministic: it depends on the stops alone, and the power function
/// of <see cref="SrgbTransfer"/> gives the same bits on every platform.
/// </para>
/// </remarks>
internal static class LinearSrgbStopExpander
{
    /// <summary>The largest per-channel difference from the linear-light interpolation that the result may have (FR-PDF-116).</summary>
    public const double MaxError = 1.0 / 255.0;

    /// <summary>The largest per-channel difference that the sampled check accepts; the margin up to <see cref="MaxError"/> covers what lies between the samples.</summary>
    public const double TargetError = 0.75 / 255.0;

    /// <summary>The number of evenly spaced points inside a part at which its chord is compared with the reference.</summary>
    public const int SamplesPerPart = 16;

    /// <summary>The most stops that a result holds: two fewer than the stops of the largest stop function, for the end stops that it may add.</summary>
    public const int MaxStops = StopFunctionBuilder.MaxSegments - 1;

    // Offsets are bisected on the grid of the stop functions.
    private const long One = 1_000_000;
    private const double Units = One;

    /// <summary>Gets the stops that approximate the interpolation of a gradient in its color space with interpolation in gamma-encoded sRGB.</summary>
    /// <param name="stops">The normalized stops.</param>
    /// <param name="space">The color space of the interpolation; for <see cref="GradientSpace.Srgb"/> with straight alpha the stops are returned as they are.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated.</param>
    /// <returns><paramref name="stops"/> itself when nothing is inserted; otherwise new stops that contain every given stop in order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> or <paramref name="alphaInterpolation"/> is not a defined value.</exception>
    public static GradientStops Expand(GradientStops stops, GradientSpace space, AlphaInterpolation alphaInterpolation)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (!Enum.IsDefined(space))
        {
            throw new ArgumentOutOfRangeException(nameof(space), space, "The gradient space is not a defined value.");
        }

        if (!Enum.IsDefined(alphaInterpolation))
        {
            throw new ArgumentOutOfRangeException(nameof(alphaInterpolation), alphaInterpolation, "The alpha interpolation is not a defined value.");
        }

        bool linear = space == GradientSpace.LinearSrgb;
        bool premultiplied = alphaInterpolation == AlphaInterpolation.Premultiplied;
        if ((!linear && !premultiplied) || stops.IsSolid)
        {
            return stops;
        }

        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        List<GradientStop> result = new(all.Length * 4);
        result.Add(all[0]);
        for (int index = 1; index < all.Length; index++)
        {
            // The stops that are still to come must fit after this segment.
            int budget = MaxStops - (all.Length - index);
            Segment segment = new(all[index - 1], all[index], linear, premultiplied);
            if (segment.NeedsStops && result.Count < budget)
            {
                Refine(segment, segment.Start, segment.End, segment.Color0, segment.Color1, result, budget);
            }

            result.Add(all[index]);
        }

        return result.Count == all.Length ? stops : GradientStops.Create(result.ToArray());
    }

    // Bisects [from, to] on the grid while its chord misses the reference, adding the inner stops in order.
    private static void Refine(in Segment segment, long from, long to, Rgb atFrom, Rgb atTo, List<GradientStop> result, int budget)
    {
        if (to - from < 2 || ChordError(segment, from, to, atFrom, atTo) <= TargetError)
        {
            return;
        }

        long middle = from + ((to - from) / 2);
        Rgb atMiddle = segment.Reference(middle);
        Refine(segment, from, middle, atFrom, atMiddle, result, budget);
        if (result.Count >= budget)
        {
            return;
        }

        result.Add(new GradientStop((float)(middle / Units), new ColorF((float)atMiddle.R, (float)atMiddle.G, (float)atMiddle.B, (float)segment.Alpha(middle))));
        Refine(segment, middle, to, atMiddle, atTo, result, budget);
    }

    // The largest difference of a channel between the chord from atFrom to atTo and the reference, at evenly spaced points inside the part.
    private static double ChordError(in Segment segment, long from, long to, Rgb atFrom, Rgb atTo)
    {
        double largest = 0;
        double width = to - from;
        for (int sample = 1; sample <= SamplesPerPart; sample++)
        {
            double share = (double)sample / (SamplesPerPart + 1);
            Rgb reference = segment.Reference(from + (share * width));
            largest = Math.Max(largest, Math.Abs(reference.R - (atFrom.R + (share * (atTo.R - atFrom.R)))));
            largest = Math.Max(largest, Math.Abs(reference.G - (atFrom.G + (share * (atTo.G - atFrom.G)))));
            largest = Math.Max(largest, Math.Abs(reference.B - (atFrom.B + (share * (atTo.B - atFrom.B)))));
        }

        return largest;
    }

    // Rounds an offset or a component as the stop functions do: clamped to [0, 1] and rounded to 1/1,000,000.
    private static long ToUnits(float value)
    {
        return (long)Math.Round(Math.Clamp((double)value, 0.0, 1.0) * Units, MidpointRounding.AwayFromZero);
    }

    private readonly record struct Rgb(double R, double G, double B);

    // One segment between two given stops: its ends on the grid, the encoded colors at its ends as the stop functions write them (clamped),
    // and the components in the space of the interpolation and the alphas from which the reference is computed.
    private readonly struct Segment
    {
        private readonly double _r0;
        private readonly double _g0;
        private readonly double _b0;
        private readonly double _r1;
        private readonly double _g1;
        private readonly double _b1;
        private readonly double _a0;
        private readonly double _a1;
        private readonly bool _linear;
        private readonly bool _premultiplied;

        public Segment(GradientStop from, GradientStop to, bool linear, bool premultiplied)
        {
            _linear = linear;
            Start = ToUnits(from.Offset);
            End = ToUnits(to.Offset);
            Color0 = new Rgb(Clamp01(from.Color.R), Clamp01(from.Color.G), Clamp01(from.Color.B));
            Color1 = new Rgb(Clamp01(to.Color.R), Clamp01(to.Color.G), Clamp01(to.Color.B));
            _r0 = Decode(from.Color.R);
            _g0 = Decode(from.Color.G);
            _b0 = Decode(from.Color.B);
            _r1 = Decode(to.Color.R);
            _g1 = Decode(to.Color.G);
            _b1 = Decode(to.Color.B);
            _a0 = Clamp01(from.Color.A);
            _a1 = Clamp01(to.Color.A);
            _premultiplied = premultiplied;

            // A transparent end, premultiplied, makes the color of the other end hold along the whole segment.
            bool transparentEnd = ToUnits(from.Color.A) == 0 || ToUnits(to.Color.A) == 0;
            NeedsStops = End - Start >= 2 && !(premultiplied && transparentEnd) && (linear || ToUnits(from.Color.A) != ToUnits(to.Color.A));
        }

        public long Start { get; }

        public long End { get; }

        public Rgb Color0 { get; }

        public Rgb Color1 { get; }

        public bool NeedsStops { get; }

        // The reference color at a grid position inside the segment.
        public Rgb Reference(double position)
        {
            double f = (position - Start) / (End - Start);
            double g = 1.0 - f;
            if (_premultiplied)
            {
                double w0 = g * _a0;
                double w1 = f * _a1;
                double alpha = w0 + w1;
                return new Rgb(
                    Encode(((w0 * _r0) + (w1 * _r1)) / alpha),
                    Encode(((w0 * _g0) + (w1 * _g1)) / alpha),
                    Encode(((w0 * _b0) + (w1 * _b1)) / alpha));
            }

            return new Rgb(
                Encode((g * _r0) + (f * _r1)),
                Encode((g * _g0) + (f * _g1)),
                Encode((g * _b0) + (f * _b1)));
        }

        private double Decode(float component)
        {
            return _linear ? SrgbTransfer.Decode(component) : Clamp01(component);
        }

        private double Encode(double component)
        {
            return _linear ? SrgbTransfer.Encode(component) : component;
        }

        // The alpha at a grid position: the straight line between the alphas of the ends.
        public double Alpha(long position)
        {
            double f = (double)(position - Start) / (End - Start);
            return ((1.0 - f) * _a0) + (f * _a1);
        }

        private static double Clamp01(float value)
        {
            return Math.Clamp((double)value, 0.0, 1.0);
        }
    }
}
