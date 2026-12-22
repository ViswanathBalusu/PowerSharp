// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>
/// A color or gradient of a color glyph (FR-LYT-335). The color line of a <c>COLR</c> gradient may have stops outside 0 to 1, which the
/// paints of the display list do not have; the geometry is moved instead, so that the first stop is at 0 and the last at 1.
/// </summary>
internal sealed class ColrFill
{
    private readonly Func<Matrix3x2, Paint> _create;

    private ColrFill(Func<Matrix3x2, Paint> create)
    {
        _create = create;
    }

    /// <summary>Gets the alpha of a fill with one color, and <see langword="null"/> for a gradient.</summary>
    public float? SolidAlpha { get; private init; }

    /// <summary>Creates the paint of the display list.</summary>
    /// <param name="transform">The transform from the space of the fill to the space of the command.</param>
    /// <returns>The paint.</returns>
    public Paint ToPaint(Matrix3x2 transform)
    {
        return _create(transform);
    }

    /// <summary>Creates a fill with one color.</summary>
    public static ColrFill Solid(ColorF color)
    {
        var paint = new SolidPaint(color);
        return new ColrFill(_ => paint) { SolidAlpha = color.A };
    }

    /// <summary>Creates a linear gradient from <paramref name="p0"/> to <paramref name="p1"/> whose lines of one color are parallel to p0–p2.</summary>
    /// <returns>The fill, or <see langword="null"/> when the gradient draws nothing.</returns>
    public static ColrFill? Linear(Vector2 p0, Vector2 p1, Vector2 p2, List<GradientStop> stops, ExtendMode extend)
    {
        Vector2 along = p1 - p0;
        Vector2 rotated = p2 - p0;
        var normal = new Vector2(rotated.Y, -rotated.X);
        float length = normal.LengthSquared();
        float projection = Vector2.Dot(along, normal);
        if (length == 0f || along == Vector2.Zero || projection == 0f)
        {
            return null;
        }

        if (Normalize(stops, extend, out float low, out float high, out GradientStops? line) is { } single)
        {
            return single;
        }

        if (line is null)
        {
            return null;
        }

        Vector2 direction = normal * (projection / length);
        PointF start = ToPoint(p0 + (direction * low));
        PointF end = ToPoint(p0 + (direction * high));
        return new ColrFill(transform => new LinearGradientPaint(start, end, line, extend, transform: transform));
    }

    /// <summary>Creates a gradient between two circles.</summary>
    /// <returns>The fill, or <see langword="null"/> when the gradient draws nothing.</returns>
    public static ColrFill? Radial(Vector2 c0, float r0, Vector2 c1, float r1, List<GradientStop> stops, ExtendMode extend)
    {
        if ((c0 == c1 && r0 == r1) || (r0 == 0f && r1 == 0f))
        {
            return null;
        }

        if (Normalize(stops, extend, out float low, out float high, out GradientStops? line) is { } single)
        {
            return single;
        }

        if (line is null)
        {
            return null;
        }

        float radiusLow = r0 + ((r1 - r0) * low);
        float radiusHigh = r0 + ((r1 - r0) * high);
        if (radiusLow < 0f || radiusHigh < 0f)
        {
            float change = radiusHigh - radiusLow;
            if (change == 0f)
            {
                return null;
            }

            if (extend == ExtendMode.Pad)
            {
                // Nothing is drawn where the radius is negative, so that end of the line is cut where the radius is 0.
                float zero = -radiusLow / change;
                line = change > 0f ? CutStart(line, ref zero, out float end) : CutEnd(line, ref zero, out end);
                (float from, float to) = change > 0f ? (zero, end) : (end, zero);
                (low, high) = (low + ((high - low) * from), low + ((high - low) * to));
            }
            else
            {
                // The pattern repeats, so another period of it is used, in which no radius is negative.
                float period = extend == ExtendMode.Reflect ? 2f : 1f;
                float shift = MathF.Ceiling(-MathF.Min(radiusLow, radiusHigh) / (MathF.Abs(change) * period)) * period * MathF.Sign(change);
                float length = high - low;
                low += shift * length;
                high += shift * length;
            }

            radiusLow = MathF.Max(0f, r0 + ((r1 - r0) * low));
            radiusHigh = MathF.Max(0f, r0 + ((r1 - r0) * high));
        }

        PointF start = ToPoint(c0 + ((c1 - c0) * low));
        PointF finish = ToPoint(c0 + ((c1 - c0) * high));
        GradientStops final = line;
        return float.IsFinite(start.X + start.Y + finish.X + finish.Y + radiusLow + radiusHigh)
            ? new ColrFill(transform => new RadialGradientPaint(start, radiusLow, finish, radiusHigh, final, extend, transform: transform))
            : null;
    }

    /// <summary>Creates a sweep gradient. The angles are radians from the positive x axis toward the positive y axis.</summary>
    /// <returns>The fill, or <see langword="null"/> when the gradient draws nothing.</returns>
    public static ColrFill? Sweep(Vector2 center, float startAngle, float endAngle, List<GradientStop> stops, ExtendMode extend)
    {
        if (startAngle == endAngle && extend != ExtendMode.Pad)
        {
            return null;
        }

        if (Normalize(stops, extend, out float low, out float high, out GradientStops? line) is { } single)
        {
            return single;
        }

        if (line is null)
        {
            return null;
        }

        float start = startAngle + ((endAngle - startAngle) * low);
        float end = startAngle + ((endAngle - startAngle) * high);
        return new ColrFill(transform => new SweepGradientPaint(ToPoint(center), start, end, line, extend, transform: transform));
    }

    // Returns a solid fill for a line with one stop. Otherwise line has stops in [0, 1], where 0 is low and 1 is high of the original
    // line; it is null when nothing is drawn.
    private static ColrFill? Normalize(List<GradientStop> stops, ExtendMode extend, out float low, out float high, out GradientStops? line)
    {
        low = 0f;
        high = 1f;
        line = null;
        if (stops.Count == 0)
        {
            return null;
        }

        if (stops.Count == 1)
        {
            return Solid(stops[0].Color);
        }

        low = float.PositiveInfinity;
        high = float.NegativeInfinity;
        foreach (GradientStop stop in stops)
        {
            low = MathF.Min(low, stop.Offset);
            high = MathF.Max(high, stop.Offset);
        }

        if (low == high)
        {
            if (extend != ExtendMode.Pad)
            {
                return null;
            }

            // A hard edge: it stays inside the line.
            low -= 1f;
            high += 1f;
        }

        var normalized = new GradientStop[stops.Count];
        for (int i = 0; i < normalized.Length; i++)
        {
            normalized[i] = new GradientStop((stops[i].Offset - low) / (high - low), stops[i].Color);
        }

        line = GradientStops.Create(normalized);
        return null;
    }

    // Drops the line before zero; the result runs from zero to end.
    private static GradientStops CutStart(GradientStops line, ref float zero, out float end)
    {
        end = zero < 1f ? 1f : zero + 1f;
        List<GradientStop> kept = [new GradientStop(0f, ColorAt(line, zero))];
        foreach (GradientStop stop in line.AsSpan())
        {
            if (stop.Offset > zero)
            {
                kept.Add(new GradientStop((stop.Offset - zero) / (end - zero), stop.Color));
            }
        }

        return GradientStops.Create([.. kept]);
    }

    // Drops the line after zero; the result runs from end to zero.
    private static GradientStops CutEnd(GradientStops line, ref float zero, out float end)
    {
        end = zero > 0f ? 0f : zero - 1f;
        List<GradientStop> kept = [];
        foreach (GradientStop stop in line.AsSpan())
        {
            if (stop.Offset < zero)
            {
                kept.Add(new GradientStop((stop.Offset - end) / (zero - end), stop.Color));
            }
        }

        kept.Add(new GradientStop(1f, ColorAt(line, zero)));
        return GradientStops.Create([.. kept]);
    }

    // Interpolates premultiplied colors, as the paint does.
    private static ColorF ColorAt(GradientStops line, float offset)
    {
        ReadOnlySpan<GradientStop> stops = line.AsSpan();
        if (offset <= stops[0].Offset)
        {
            return stops[0].Color;
        }

        for (int i = 1; i < stops.Length; i++)
        {
            if (offset < stops[i].Offset)
            {
                ColorF a = stops[i - 1].Color;
                ColorF b = stops[i].Color;
                float t = (offset - stops[i - 1].Offset) / (stops[i].Offset - stops[i - 1].Offset);
                float alpha = Mix(a.A, b.A, t);
                return alpha <= 0f
                    ? default
                    : new ColorF(Mix(a.R * a.A, b.R * b.A, t) / alpha, Mix(a.G * a.A, b.G * b.A, t) / alpha, Mix(a.B * a.A, b.B * b.A, t) / alpha, alpha);
            }
        }

        return stops[^1].Color;
    }

    private static float Mix(float a, float b, float t)
    {
        return a + ((b - a) * t);
    }

    private static PointF ToPoint(Vector2 vector)
    {
        return new PointF(vector.X, vector.Y);
    }
}
