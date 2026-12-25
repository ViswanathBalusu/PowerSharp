// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>The functions of one gradient: the color function, and the function of the stop alphas when any alpha is below 1.</summary>
/// <param name="Color">The object number of the DeviceRGB color function (three outputs).</param>
/// <param name="Alpha">The object number of the DeviceGray function of the stop alphas (one output), or 0 when every stop is opaque.</param>
internal readonly record struct StopFunctions(int Color, int Alpha)
{
    /// <summary>Gets a value that tells whether the gradient has stop alphas below 1, so that a soft mask is needed (FR-PDF-114).</summary>
    public bool HasAlpha => Alpha != 0;
}

/// <summary>
/// Turns the stops of a gradient into the PDF functions that a shading names in its <c>/Function</c> entry (spec 27 FR-PDF-112, FR-PDF-113,
/// FR-PDF-120; ISO 32000-2 sections 7.10.3 and 7.10.4): one exponential interpolation function (type 2) for a gradient that runs from
/// offset 0 to offset 1 in one segment, and otherwise a stitching function (type 3) of one type 2 function for each pair of neighboring
/// stops, with the offsets of the inner stops as <c>/Bounds</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Segments.</b> Neighboring stops of the normalized list (<see cref="GradientStops"/>) are the ends of one segment each, which is the
/// function <c>/C0</c> to <c>/C1</c> with <c>/N 1</c>, so n stops make n - 1 segments, <c>/Encode [0 1 0 1 …]</c> and the n - 2 inner offsets as
/// <c>/Bounds</c>. Stops with one offset make a segment of zero width: its bounds are equal, the sub-domain is empty (ISO 32000-2 section
/// 7.10.4), and a viewer picks the later segment at exactly that offset, which is the hard edge that the reference evaluator draws
/// (FR-PDF-112). A hard edge at offset 0 or at offset 1 is a bound equal to the end of the domain, which the same section allows.
/// </para>
/// <para>
/// <b>Padding.</b> When the first stop lies above 0, a stop with its color is put at offset 0, and when the last stop lies below 1, one is put
/// at offset 1 (FR-PDF-113), so the domain [0 1] is always covered and the end colors are held outside the stops, as the reference
/// evaluator holds them. A single stop is a solid color: one type 2 function with <c>/C0</c> equal to <c>/C1</c>, whatever its offset. The
/// count of segments is counted after the padding, so two stops at 0.2 and 0.8 make a stitching function of three segments.
/// </para>
/// <para>
/// <b>Colors.</b> The color function is DeviceRGB with three outputs (FR-PDF-110). Every component is clamped to [0, 1] (NaN is 0) and
/// rounded to 1/1,000,000, the precision of function data (<see cref="PdfRealPrecision.Fine"/>), and so is every offset; two offsets that round to
/// one value therefore make a hard edge. The stops are interpolated as they are: a <see cref="GradientSpace.LinearSrgb"/> gradient is
/// first given inserted stops by the expander of FR-PDF-116, so the builder knows no color space but sRGB. The alpha of the stops is not part of the color
/// function; <see cref="GetAlphaFunction"/> makes the DeviceGray function of the alphas, which has the same offsets, so a shading with the
/// color function and a shading with the alpha function over the same geometry agree at every point (FR-PDF-114, spec 27 section 6.5 step 2).
/// </para>
/// <para>
/// <b>Premultiplied alpha.</b> A PDF shading interpolates the colors straight and the alpha on its own, which is what
/// <see cref="AlphaInterpolation.Straight"/> asks for. With <see cref="AlphaInterpolation.Premultiplied"/> the result in the reference
/// evaluator is the interpolated premultiplied color divided by the interpolated alpha, which is not a linear function of the position when
/// the alphas differ and neither is 0; <see cref="LinearSrgbStopExpander"/> gives such a segment more stops before the builder sees it. When
/// one end of a segment is fully transparent, the color of the visible end is the color everywhere in the segment, and the builder writes that
/// color at both ends. This is the common fade from a transparent stop to an opaque or half-transparent one; without it the color
/// of the transparent stop, which means nothing, would tint the fade.
/// </para>
/// <para>
/// <b>Interning (FR-PDF-120).</b> A type 2 function is interned by its two end values and a stitching function by the structure of its
/// segments and bounds, so a function that is asked for again, by any gradient on any page, is the object that was written for the first
/// request, and segments that two stitching functions have in common are one object. Object numbers are given in order of first
/// reference (FR-PDF-022): the function that the shading names, then its new segments in order. Equal text means equal object, so the
/// numbers depend on the content only (FR-PDF-007).
/// </para>
/// <para>
/// <b>Writing.</b> Functions are written when they are first asked for, as top-level objects, so no other object may be open when a
/// method is called, which holds while content streams are built in memory. A gradient of more than <see cref="MaxSegments"/> segments is
/// refused, because the arrays of the stitching function would exceed the 8,191 elements that PDF 1.7 readers must accept. An instance is not
/// thread-safe.
/// </para>
/// </remarks>
internal sealed class StopFunctionBuilder
{
    /// <summary>The most segments that one stitching function has: half of the 8,191 array elements of PDF 1.7, because <c>/Encode</c> has two entries for each.</summary>
    public const int MaxSegments = 4_095;

    // Offsets and components are rounded to 1/1,000,000, the precision of function data.
    private const long One = 1_000_000;
    private const double Units = One;

    private readonly PdfObjectWriter _objects;
    private readonly Dictionary<Segment, int> _segments = [];
    private readonly Dictionary<Stitching, int> _stitched = [];

    /// <summary>Creates a builder.</summary>
    /// <param name="objects">The object layer that numbers and frames the function objects.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    public StopFunctionBuilder(PdfObjectWriter objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        _objects = objects;
    }

    /// <summary>Gets the number of function objects written so far: type 2 functions and stitching functions.</summary>
    public int FunctionCount => _segments.Count + _stitched.Count;

    /// <summary>Tells whether any stop has an alpha below 1 once it is rounded to 1/1,000,000, so that the gradient needs a soft mask (FR-PDF-114).</summary>
    /// <param name="stops">The stops.</param>
    /// <returns><see langword="true"/> when a stop is not fully opaque.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    public static bool HasAlpha(GradientStops stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        foreach (GradientStop stop in stops.AsSpan())
        {
            if (ToUnits(stop.Color.A, opaqueWhenNaN: true) < One)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the functions of a gradient: the color function and, when a stop is not opaque, the function of the alphas.</summary>
    /// <param name="stops">The stops.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated (see the remarks).</param>
    /// <returns>The object numbers; the color function is allocated before the alpha function.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alphaInterpolation"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">The gradient has more than <see cref="MaxSegments"/> segments.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public StopFunctions GetFunctions(GradientStops stops, AlphaInterpolation alphaInterpolation)
    {
        int color = GetColorFunction(stops, alphaInterpolation);
        int alpha = HasAlpha(stops) ? GetAlphaFunction(stops) : 0;
        return new StopFunctions(color, alpha);
    }

    /// <summary>Gets the DeviceRGB function of the stop colors, writing it and the segments that are new (FR-PDF-112, FR-PDF-113).</summary>
    /// <param name="stops">The stops.</param>
    /// <param name="alphaInterpolation">Whether the colors are premultiplied before they are interpolated (see the remarks).</param>
    /// <returns>The object number of the function with the domain [0 1] and three outputs; equal gradients get equal numbers.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alphaInterpolation"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">The gradient has more than <see cref="MaxSegments"/> segments.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public int GetColorFunction(GradientStops stops, AlphaInterpolation alphaInterpolation)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (!Enum.IsDefined(alphaInterpolation))
        {
            throw new ArgumentOutOfRangeException(nameof(alphaInterpolation), alphaInterpolation, "The alpha interpolation is not a defined value.");
        }

        List<Stop> points = Pad(stops);
        bool premultiplied = alphaInterpolation == AlphaInterpolation.Premultiplied;
        if (points.Count == 1)
        {
            Stop only = points[0];
            return GetFunction([ColorSegment(only, only, premultiplied)], []);
        }

        var segments = new Segment[points.Count - 1];
        for (int index = 0; index < segments.Length; index++)
        {
            segments[index] = ColorSegment(points[index], points[index + 1], premultiplied);
        }

        return GetFunction(segments, Bounds(points));
    }

    /// <summary>
    /// Gets the DeviceGray function of the stop alphas, writing it and the segments that are new: the function with the same offsets as the
    /// color function, whose values are the alphas (spec 27 FR-PDF-114).
    /// </summary>
    /// <param name="stops">The stops.</param>
    /// <returns>The object number of the function with the domain [0 1] and one output; equal alphas at equal offsets get equal numbers.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The gradient has more than <see cref="MaxSegments"/> segments.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public int GetAlphaFunction(GradientStops stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        List<Stop> points = Pad(stops);
        if (points.Count == 1)
        {
            Segment constant = AlphaSegment(points[0], points[0]);
            return GetFunction([constant], []);
        }

        var segments = new Segment[points.Count - 1];
        for (int index = 0; index < segments.Length; index++)
        {
            segments[index] = AlphaSegment(points[index], points[index + 1]);
        }

        return GetFunction(segments, Bounds(points));
    }

    // The stops with an end stop added at offset 0 and at offset 1 when the first or last is not there (FR-PDF-113); one stop stays alone.
    private static List<Stop> Pad(GradientStops stops)
    {
        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        if (all.Length - 1 > MaxSegments)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A gradient of {all.Length} stops has more segments than the {MaxSegments} that one PDF function can hold."),
                nameof(stops));
        }

        List<Stop> points = new(all.Length + 2);
        if (all.Length == 1)
        {
            points.Add(Convert(all[0]));
            return points;
        }

        Stop first = Convert(all[0]);
        if (first.Offset > 0)
        {
            points.Add(first with { Offset = 0 });
        }

        foreach (GradientStop stop in all)
        {
            points.Add(Convert(stop));
        }

        Stop last = points[^1];
        if (last.Offset < One)
        {
            points.Add(last with { Offset = One });
        }

        if (points.Count - 1 > MaxSegments)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A gradient of {all.Length} stops has more segments than the {MaxSegments} that one PDF function can hold."),
                nameof(stops));
        }

        return points;
    }

    private static Stop Convert(GradientStop stop)
    {
        double offset = stop.Offset;
        long offsetUnits = double.IsNaN(offset) ? 0 : (long)Math.Round(Math.Clamp(offset, 0.0, 1.0) * Units, MidpointRounding.AwayFromZero);
        ColorF color = stop.Color;
        return new Stop(offsetUnits, ToUnits(color.R, false), ToUnits(color.G, false), ToUnits(color.B, false), ToUnits(color.A, true));
    }

    // Clamps to [0, 1] and rounds to 1/1,000,000; NaN is 0 for a color and opaque for an alpha, so that a broken value never hides content.
    private static long ToUnits(float component, bool opaqueWhenNaN)
    {
        if (float.IsNaN(component))
        {
            return opaqueWhenNaN ? One : 0;
        }

        return (long)Math.Round(Math.Clamp((double)component, 0.0, 1.0) * Units, MidpointRounding.AwayFromZero);
    }

    // The offsets of the inner stops, which are the bounds of the stitching function.
    private static long[] Bounds(List<Stop> points)
    {
        long[] bounds = new long[points.Count - 2];
        for (int index = 0; index < bounds.Length; index++)
        {
            bounds[index] = points[index + 1].Offset;
        }

        return bounds;
    }

    private static Segment ColorSegment(Stop from, Stop to, bool premultiplied)
    {
        Stop start = from;
        Stop end = to;
        if (premultiplied && (from.A == 0) != (to.A == 0))
        {
            // The transparent end has no color of its own: premultiplied, the color of the visible end holds along the whole segment.
            if (from.A == 0)
            {
                start = to;
            }
            else
            {
                end = from;
            }
        }

        return new Segment(3, start.R, start.G, start.B, end.R, end.G, end.B);
    }

    private static Segment AlphaSegment(Stop from, Stop to)
    {
        return new Segment(1, from.A, 0, 0, to.A, 0, 0);
    }

    // One segment is the function itself; more are stitched. The caller has checked the count of segments.
    private int GetFunction(Segment[] segments, long[] bounds)
    {
        if (_objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"Object {_objects.OpenObjectNumber} is open; functions are written between objects."));
        }

        if (segments.Length == 1)
        {
            if (_segments.TryGetValue(segments[0], out int existing))
            {
                return existing;
            }

            int number = _objects.AllocateObjectNumber();
            _segments.Add(segments[0], number);
            _objects.WriteObject(number, segments[0], static (values, segment) => WriteExponential(values, segment));
            return number;
        }

        Stitching key = new(segments, bounds);
        if (_stitched.TryGetValue(key, out int stitched))
        {
            return stitched;
        }

        // FR-PDF-022: the function that the shading names is numbered first, then its segments that are new, in order.
        int top = _objects.AllocateObjectNumber();
        _stitched.Add(key, top);
        int[] numbers = new int[segments.Length];
        List<int> fresh = [];
        for (int index = 0; index < segments.Length; index++)
        {
            if (!_segments.TryGetValue(segments[index], out int segment))
            {
                segment = _objects.AllocateObjectNumber();
                _segments.Add(segments[index], segment);
                fresh.Add(index);
            }

            numbers[index] = segment;
        }

        _objects.WriteObject(top, (numbers, bounds), static (values, state) => WriteStitching(values, state.numbers, state.bounds));
        foreach (int index in fresh)
        {
            _objects.WriteObject(numbers[index], segments[index], static (values, segment) => WriteExponential(values, segment));
        }

        return top;
    }

    // ISO 32000-2 Table 38: << /FunctionType 2 /Domain [0 1] /C0 [...] /C1 [...] /N 1 >>
    private static void WriteExponential(PdfValueWriter values, Segment segment)
    {
        values.BeginDictionary();
        values.WriteName("FunctionType"u8);
        values.WriteInteger(2);
        values.WriteName("Domain"u8);
        WriteUnitDomain(values);
        values.WriteName("C0"u8);
        values.BeginArray();
        WriteReal(values, segment.A0);
        if (segment.Components == 3)
        {
            WriteReal(values, segment.B0);
            WriteReal(values, segment.C0);
        }

        values.EndArray();
        values.WriteName("C1"u8);
        values.BeginArray();
        WriteReal(values, segment.A1);
        if (segment.Components == 3)
        {
            WriteReal(values, segment.B1);
            WriteReal(values, segment.C1);
        }

        values.EndArray();
        values.WriteName("N"u8);
        values.WriteInteger(1);
        values.EndDictionary();
    }

    // ISO 32000-2 Table 40: << /FunctionType 3 /Domain [0 1] /Functions [...] /Bounds [...] /Encode [0 1 0 1 ...] >>
    private static void WriteStitching(PdfValueWriter values, int[] functions, long[] bounds)
    {
        values.BeginDictionary();
        values.WriteName("FunctionType"u8);
        values.WriteInteger(3);
        values.WriteName("Domain"u8);
        WriteUnitDomain(values);
        values.WriteName("Functions"u8);
        values.BeginArray();
        foreach (int function in functions)
        {
            values.WriteReference(function);
        }

        values.EndArray();
        values.WriteName("Bounds"u8);
        values.BeginArray();
        foreach (long bound in bounds)
        {
            WriteReal(values, bound);
        }

        values.EndArray();
        values.WriteName("Encode"u8);
        values.BeginArray();
        for (int index = 0; index < functions.Length; index++)
        {
            values.WriteInteger(0);
            values.WriteInteger(1);
        }

        values.EndArray();
        values.EndDictionary();
    }

    private static void WriteUnitDomain(PdfValueWriter values)
    {
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(1);
        values.EndArray();
    }

    private static void WriteReal(PdfValueWriter values, long units)
    {
        values.WriteReal(units / Units, PdfRealPrecision.Fine);
    }

    // A stop in units of 1/1,000,000: the offset, the color and the alpha.
    private readonly record struct Stop(long Offset, long R, long G, long B, long A);

    // A type 2 function by its values: the number of outputs (3 for a color, 1 for an alpha) and the start and end values in units; unused values are 0.
    private readonly record struct Segment(int Components, long A0, long B0, long C0, long A1, long B1, long C1);

    // The segments and the bounds of a stitching function, which is what equal functions have in common.
    private readonly struct Stitching(Segment[] segments, long[] bounds) : IEquatable<Stitching>
    {
        private readonly Segment[] _segments = segments;
        private readonly long[] _bounds = bounds;

        public bool Equals(Stitching other)
        {
            return _segments.AsSpan().SequenceEqual(other._segments) && _bounds.AsSpan().SequenceEqual(other._bounds);
        }

        public override bool Equals(object? obj)
        {
            return obj is Stitching other && Equals(other);
        }

        public override int GetHashCode()
        {
            HashCode hash = default;
            foreach (Segment segment in _segments)
            {
                hash.Add(segment);
            }

            foreach (long bound in _bounds)
            {
                hash.Add(bound);
            }

            return hash.ToHashCode();
        }
    }
}
