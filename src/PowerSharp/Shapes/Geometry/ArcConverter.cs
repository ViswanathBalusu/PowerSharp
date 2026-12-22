// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Converts the <c>arcTo</c> path command (ECMA-376 Part 1 section 20.1.9.3) into cubic Béziers by the rule of spec 09 section 6.7
/// (FR-SHP-132, FR-SHP-133).
/// </summary>
/// <remarks>
/// <para>
/// <b>Angles.</b> The start angle <c>stAng</c> and the swing <c>swAng</c> are geometric angles in 60,000ths of a degree, clockwise
/// in the y-down shape space: the arc starts at the point of the ellipse that lies in the direction <c>stAng</c> from its centre,
/// which is what the presets assume when they compute arc start points with <c>cat2</c> and <c>sat2</c> on the same angles. The
/// parametric start angle is <c>t1 = atan2(wR·sin θ1, hR·cos θ1)</c>, the centre is the current point minus the ellipse point at
/// <c>t1</c>, and the parametric sweep is <c>Δt = Δ + wrap(t2′ − θ2) − wrap(t1 − θ1)</c> with wrap into (−π, π], which keeps the
/// sign and the turn count of the swing. The arc is emitted as <c>n = ceil(|Δt| / 90°)</c> cubic pieces of equal sweep φ, each
/// with the control distance <c>(4/3)·tan(φ/4)</c> along the tangents at its ends.
/// </para>
/// <para>
/// <b>Exact points.</b> The ellipse point in a geometric direction θ is computed without the parametric angle, as
/// <c>(wR·hR·cos θ, wR·hR·sin θ) / √((hR·cos θ)² + (wR·sin θ)²)</c>, with the sine and cosine of whole quarter turns exact (as the
/// formula operators compute them). So the centre and the end point are exact where the angles are quarter turns, a full turn ends
/// exactly where it started, and the first piece starts exactly at the current point. Parametric angles within 1e-12 radians of
/// a quarter turn also take the exact sine and cosine.
/// </para>
/// <para>
/// <b>Degenerate arcs.</b> With both radii 0 nothing is emitted (step 1 of section 6.7). With one radius 0 the arc is a line to the
/// computed end point, which on a degenerate ellipse is the start point (step 5). A swing that gives a parametric sweep of less
/// than 1e-9 of a quarter turn emits nothing. An operand that is not finite emits a line to a point that is not finite, so that
/// the path evaluator drops the path (FR-SHP-139).
/// </para>
/// <para>
/// <b>Bounds.</b> A swing of a full turn (21,600,000) or more draws the full turns plus the remainder (FR-SHP-133). Every full turn
/// after the first <see cref="MaxFullTurns"/> traces the same ellipse again, so turns beyond that are dropped two at a time: the
/// outline is the same and the parity of the turn count, which the even-odd fill of a renderer sees, is kept. An arc therefore
/// emits at most <see cref="MaxPieces"/> segments. The arithmetic is IEEE double with <see cref="DeterministicMath"/> for every
/// transcendental function, so the result is the same on every platform.
/// </para>
/// </remarks>
internal static class ArcConverter
{
    /// <summary>The most full turns an arc draws; more are reduced by an even number of turns.</summary>
    internal const int MaxFullTurns = 4;

    /// <summary>The most segments one arc emits: four per turn, for the full turns, the remainder and the angle corrections.</summary>
    internal const int MaxPieces = 4 * (MaxFullTurns + 2);

    private const double FullTurnUnits = 21_600_000.0;
    private const double HalfTurnUnits = 10_800_000.0;
    private const double QuarterTurn = Math.PI / 2.0;
    private const double TwoPi = 2.0 * Math.PI;

    /// <summary>
    /// Appends the segments of an <c>arcTo</c> that starts at the current point, and returns the point where the arc ends.
    /// </summary>
    /// <param name="segments">The segments of the path, to append to.</param>
    /// <param name="x0">The x of the current point.</param>
    /// <param name="y0">The y of the current point.</param>
    /// <param name="widthRadius">The horizontal radius <c>wR</c>, in the coordinates of the path.</param>
    /// <param name="heightRadius">The vertical radius <c>hR</c>, in the coordinates of the path.</param>
    /// <param name="startAngle">The start angle <c>stAng</c> in 60,000ths of a degree.</param>
    /// <param name="swingAngle">The swing angle <c>swAng</c> in 60,000ths of a degree; positive is clockwise.</param>
    /// <returns>The end point of the arc, which becomes the current point; the start point when nothing was emitted.</returns>
    internal static (double X, double Y) Append(
        List<EvaluatedSegment> segments,
        double x0,
        double y0,
        double widthRadius,
        double heightRadius,
        double startAngle,
        double swingAngle)
    {
        ArgumentNullException.ThrowIfNull(segments);
        if (!double.IsFinite(x0) || !double.IsFinite(y0) || !double.IsFinite(widthRadius) || !double.IsFinite(heightRadius)
            || !double.IsFinite(startAngle) || !double.IsFinite(swingAngle))
        {
            segments.Add(new EvaluatedSegment(SegmentKind.LineTo, double.NaN, double.NaN, 0, 0, 0, 0));
            return (double.NaN, double.NaN);
        }

        double wR = widthRadius + 0.0;
        double hR = heightRadius + 0.0;
        if (wR == 0.0 && hR == 0.0)
        {
            return (x0, y0);
        }

        // Angles in units, reduced: the start into [0, 21,600,000), the swing to at most MaxFullTurns full turns (same parity).
        double swing = ReduceTurns(swingAngle);
        double start = Normalize(startAngle);
        double end = Normalize(start + swing);

        (double sx, double sy) = EllipsePoint(wR, hR, start);
        double cx = x0 - sx;
        double cy = y0 - sy;
        (double ex, double ey) = EllipsePoint(wR, hR, end);
        ex += cx;
        ey += cy;

        if (wR == 0.0 || hR == 0.0)
        {
            segments.Add(new EvaluatedSegment(SegmentKind.LineTo, ex, ey, 0, 0, 0, 0));
            return (ex, ey);
        }

        double theta1 = ToRadians(start);
        double theta2 = ToRadians(end);
        double t1 = DeterministicMath.Atan2((wR * FormulaOperators.Sine(1.0, start)) + 0.0, (hR * FormulaOperators.Cosine(1.0, start)) + 0.0);
        double t2 = DeterministicMath.Atan2((wR * FormulaOperators.Sine(1.0, end)) + 0.0, (hR * FormulaOperators.Cosine(1.0, end)) + 0.0);
        double sweep = ToRadians(swing) + Wrap(t2 - theta2) - Wrap(t1 - theta1);

        double quarters = Math.Abs(sweep) / QuarterTurn;
        int pieces = (int)Math.Min(Math.Ceiling(quarters - 1e-9), MaxPieces);
        if (pieces <= 0)
        {
            return (x0, y0);
        }

        double phi = sweep / pieces;
        double k = 4.0 / 3.0 * DeterministicMath.Tan(phi / 4.0);
        double ax = x0;
        double ay = y0;
        (double cosA, double sinA) = CosSin(t1);
        for (int i = 1; i <= pieces; i++)
        {
            (double cosB, double sinB) = CosSin(t1 + (i * phi));
            double bx;
            double by;
            if (i == pieces)
            {
                bx = ex;
                by = ey;
            }
            else
            {
                bx = cx + (wR * cosB);
                by = cy + (hR * sinB);
            }

            // The tangent of (wR·cos t, hR·sin t) is (−wR·sin t, hR·cos t).
            double c1x = ax - (k * wR * sinA);
            double c1y = ay + (k * hR * cosA);
            double c2x = bx + (k * wR * sinB);
            double c2y = by - (k * hR * cosB);
            segments.Add(new EvaluatedSegment(SegmentKind.CubicTo, c1x, c1y, c2x, c2y, bx, by));
            ax = bx;
            ay = by;
            cosA = cosB;
            sinA = sinB;
        }

        return (ex, ey);
    }

    /// <summary>
    /// Gets the point of the ellipse with radii <paramref name="wR"/> and <paramref name="hR"/>, centred at the origin, in the
    /// geometric direction <paramref name="units"/> (60,000ths of a degree); the origin when the ellipse is degenerate in that direction.
    /// </summary>
    internal static (double X, double Y) EllipsePoint(double wR, double hR, double units)
    {
        double cos = FormulaOperators.Cosine(1.0, units);
        double sin = FormulaOperators.Sine(1.0, units);
        double a = hR * cos;
        double b = wR * sin;
        double r = Math.Sqrt((a * a) + (b * b));
        if (r == 0.0)
        {
            return (0.0, 0.0);
        }

        double product = wR * hR;
        return ((product * cos / r) + 0.0, (product * sin / r) + 0.0);
    }

    // Drops full turns beyond MaxFullTurns two at a time, so the parity of the turn count is kept.
    private static double ReduceTurns(double swing)
    {
        double turns = Math.Floor(Math.Abs(swing) / FullTurnUnits);
        if (turns <= MaxFullTurns)
        {
            return swing;
        }

        double keep = MaxFullTurns - ((turns - MaxFullTurns) % 2.0);
        return swing - Math.CopySign((turns - keep) * FullTurnUnits, swing);
    }

    // An angle in units reduced into [0, 21,600,000); the remainder of a double division is exact.
    private static double Normalize(double units)
    {
        double value = units % FullTurnUnits;
        if (value < 0.0)
        {
            value += FullTurnUnits;
        }

        return value >= FullTurnUnits ? 0.0 : value + 0.0;
    }

    // Units times pi, divided by 10,800,000, the order of FormulaOperators and Angle.Radians.
    private static double ToRadians(double units)
    {
        return units * Math.PI / HalfTurnUnits;
    }

    // Maps an angle in radians into (−π, π].
    private static double Wrap(double radians)
    {
        return radians - (TwoPi * Math.Ceiling((radians - Math.PI) / TwoPi));
    }

    // The cosine and sine of a parametric angle, exact within 1e-12 radians of a quarter turn.
    private static (double Cos, double Sin) CosSin(double radians)
    {
        double quarters = Math.Round(radians / QuarterTurn);
        if (Math.Abs(radians - (quarters * QuarterTurn)) <= 1e-12)
        {
            int quarter = (int)(((quarters % 4.0) + 4.0) % 4.0);
            return quarter switch
            {
                0 => (1.0, 0.0),
                1 => (0.0, 1.0),
                2 => (-1.0, 0.0),
                _ => (0.0, -1.0),
            };
        }

        return (DeterministicMath.Cos(radians), DeterministicMath.Sin(radians));
    }
}
