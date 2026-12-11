// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Converts elliptical arcs to cubic Bézier segments (FR-DLS-023); <see cref="PathBuilder.ArcTo(Vector2, Vector2, float, float, float)"/>
/// and <see cref="PathBuilder.ArcTo(Vector2, float, bool, bool, Vector2)"/> are built on it.
/// </summary>
/// <remarks>
/// <para>
/// An arc is described by an <see cref="ArcEllipse"/>: center, semi-axes, rotation of the x axis, and the parametric start angle
/// and sweep (the angle <c>t</c> of the point <c>(rx·cos t, ry·sin t)</c> before rotation). The sweep is clamped to ±360°, then
/// split into the fewest equal segments of at most 90° each. A segment of angle θ gets control points at distance
/// <c>k = 4/3·tan(θ/4)</c> along the tangents of its end points, which keeps the radial error of a 90° segment at 0.027% of
/// the radius (spec 03 section 4.2).
/// </para>
/// <para>
/// Everything is evaluated in <see cref="double"/> with <see cref="DeterministicMath"/> (FR-DLS-103) and rounded to
/// <see cref="float"/> once per point, so the output is the same on every platform. Segment boundaries are computed from the
/// same angle on both sides, so neighboring segments share their end point exactly.
/// </para>
/// </remarks>
internal static class ArcConverter
{
    /// <summary>The largest sweep of one segment, in radians (90°).</summary>
    internal const double MaxSegmentRadians = Math.PI / 2.0;

    /// <summary>The largest sweep of one arc, in radians (360°); larger sweeps are clamped to it.</summary>
    internal const double MaxSweepRadians = 2.0 * Math.PI;

    /// <summary>The most segments an arc can need: a full turn in quarter turns.</summary>
    internal const int MaxSegments = 4;

    // A sweep that exceeds a multiple of 90 degrees by less than this (in segments) gets no extra segment, so a sweep of
    // 90 degrees given as float radians stays one segment. The segment is then longer than 90 degrees by at most 6e-5 degrees,
    // which changes the radial error by far less than a float ulp.
    private const double SegmentSlack = 1e-6;

    /// <summary>Gets the number of segments an arc of the given sweep needs: the least count with at most 90° each.</summary>
    /// <param name="sweepRadians">The sweep in radians; its sign is ignored and it is clamped to 360° first.</param>
    /// <returns>0 for a zero sweep, otherwise 1 to <see cref="MaxSegments"/>.</returns>
    internal static int SegmentCount(double sweepRadians)
    {
        double magnitude = Math.Min(Math.Abs(sweepRadians), MaxSweepRadians);
        if (magnitude == 0.0)
        {
            return 0;
        }

        int count = (int)Math.Ceiling((magnitude / MaxSegmentRadians) - SegmentSlack);
        return Math.Clamp(count, 1, MaxSegments);
    }

    /// <summary>Gets the point of the arc's ellipse at a parametric angle, rounded to <see cref="float"/> once.</summary>
    /// <param name="ellipse">The ellipse of the arc.</param>
    /// <param name="parametricRadians">The parametric angle in radians.</param>
    /// <returns>The point in the coordinate system of the path.</returns>
    internal static Vector2 PointAt(in ArcEllipse ellipse, double parametricRadians)
    {
        (double sin, double cos) = DeterministicMath.SinCos(parametricRadians);
        return ellipse.ToPoint(ellipse.RadiusX * cos, ellipse.RadiusY * sin);
    }

    /// <summary>
    /// Writes the cubic segments of an arc as control point triples (first control point, second control point, end point);
    /// the start point of the first segment is the arc's start point and is not written.
    /// </summary>
    /// <param name="ellipse">The ellipse of the arc.</param>
    /// <param name="startRadians">The parametric start angle in radians.</param>
    /// <param name="sweepRadians">The sweep in radians; positive turns clockwise in y-down space. Clamped to ±360°.</param>
    /// <param name="points">Receives <c>3 × count</c> points; at least <c>3 × <see cref="MaxSegments"/></c> long.</param>
    /// <returns>The number of segments written, which is <see cref="SegmentCount(double)"/> of the sweep.</returns>
    internal static int WriteCubics(in ArcEllipse ellipse, double startRadians, double sweepRadians, Span<Vector2> points)
    {
        double sweep = Math.Clamp(sweepRadians, -MaxSweepRadians, MaxSweepRadians);
        int count = SegmentCount(sweep);
        if (count == 0)
        {
            return 0;
        }

        double step = sweep / count;
        double k = 4.0 / 3.0 * DeterministicMath.Tan(step / 4.0);
        for (int i = 0; i < count; i++)
        {
            double a = startRadians + (sweep * i / count);
            double b = startRadians + (sweep * (i + 1) / count);
            (double sinA, double cosA) = DeterministicMath.SinCos(a);
            (double sinB, double cosB) = DeterministicMath.SinCos(b);

            // Points and tangents on the unit circle scaled to the ellipse, before rotation: P(t) = (rx cos t, ry sin t),
            // P'(t) = (-rx sin t, ry cos t). The first control point is P(a) + k P'(a), the second P(b) - k P'(b).
            double rx = ellipse.RadiusX;
            double ry = ellipse.RadiusY;
            double c1x = (rx * cosA) - (k * rx * sinA);
            double c1y = (ry * sinA) + (k * ry * cosA);
            double c2x = (rx * cosB) + (k * rx * sinB);
            double c2y = (ry * sinB) - (k * ry * cosB);
            double ex = rx * cosB;
            double ey = ry * sinB;

            points[3 * i] = ellipse.ToPoint(c1x, c1y);
            points[(3 * i) + 1] = ellipse.ToPoint(c2x, c2y);
            points[(3 * i) + 2] = ellipse.ToPoint(ex, ey);
        }

        return count;
    }

    /// <summary>
    /// Converts the endpoint parameterization of an SVG elliptical arc to the center parameterization (SVG 1.1 Appendix F.6.5 and
    /// F.6.6): finds the ellipse through both end points, scaling up radii that are too small.
    /// </summary>
    /// <param name="from">The start point (the current point).</param>
    /// <param name="to">The end point; must differ from <paramref name="from"/>.</param>
    /// <param name="radiusX">The x radius; must be greater than zero.</param>
    /// <param name="radiusY">The y radius; must be greater than zero.</param>
    /// <param name="rotationRadians">The rotation of the ellipse's x axis in radians.</param>
    /// <param name="largeArc">Whether to choose the arc that sweeps more than 180°.</param>
    /// <param name="clockwise">Whether the arc runs in the direction of increasing angle (the SVG sweep flag).</param>
    /// <param name="ellipse">Receives the ellipse, with the radii after scaling.</param>
    /// <param name="startRadians">Receives the parametric start angle.</param>
    /// <param name="sweepRadians">Receives the signed sweep, positive when <paramref name="clockwise"/> is <see langword="true"/>.</param>
    internal static void EndpointToCenter(
        Vector2 from,
        Vector2 to,
        double radiusX,
        double radiusY,
        double rotationRadians,
        bool largeArc,
        bool clockwise,
        out ArcEllipse ellipse,
        out double startRadians,
        out double sweepRadians)
    {
        (double sinPhi, double cosPhi) = DeterministicMath.SinCos(rotationRadians);
        double x1 = from.X;
        double y1 = from.Y;
        double dx = (x1 - to.X) / 2.0;
        double dy = (y1 - to.Y) / 2.0;

        // F.6.5 step 1: the start point in the frame of the ellipse, centered on the chord's midpoint.
        double x1p = (cosPhi * dx) + (sinPhi * dy);
        double y1p = (-sinPhi * dx) + (cosPhi * dy);

        // F.6.6: radii too small to reach both points are scaled up uniformly until the chord is a diameter.
        double rx = radiusX;
        double ry = radiusY;
        double lambda = (x1p * x1p / (rx * rx)) + (y1p * y1p / (ry * ry));
        if (lambda > 1.0)
        {
            double scale = Math.Sqrt(lambda);
            rx *= scale;
            ry *= scale;
        }

        // F.6.5 step 2: the center in the frame of the ellipse.
        double rx2 = rx * rx;
        double ry2 = ry * ry;
        double numerator = (rx2 * ry2) - (rx2 * y1p * y1p) - (ry2 * x1p * x1p);
        double denominator = (rx2 * y1p * y1p) + (ry2 * x1p * x1p);
        double coefficient = denominator == 0.0 ? 0.0 : Math.Sqrt(Math.Max(0.0, numerator / denominator));
        if (largeArc == clockwise)
        {
            coefficient = -coefficient;
        }

        double cxp = coefficient * rx * y1p / ry;
        double cyp = -coefficient * ry * x1p / rx;

        // F.6.5 step 3: the center in the coordinate system of the path.
        double cx = (cosPhi * cxp) - (sinPhi * cyp) + ((x1 + to.X) / 2.0);
        double cy = (sinPhi * cxp) + (cosPhi * cyp) + ((y1 + to.Y) / 2.0);

        // F.6.5 step 4: start angle and sweep from the unit-circle images of both end points.
        double ux = (x1p - cxp) / rx;
        double uy = (y1p - cyp) / ry;
        double vx = (-x1p - cxp) / rx;
        double vy = (-y1p - cyp) / ry;
        double start = DeterministicMath.Atan2(uy, ux);
        double sweep = DeterministicMath.Atan2(vy, vx) - start;
        if (clockwise && sweep < 0.0)
        {
            sweep += MaxSweepRadians;
        }
        else if (!clockwise && sweep > 0.0)
        {
            sweep -= MaxSweepRadians;
        }

        ellipse = new ArcEllipse(cx, cy, rx, ry, sinPhi, cosPhi);
        startRadians = start;
        sweepRadians = sweep;
    }
}

/// <summary>
/// An ellipse for <see cref="ArcConverter"/>: center, semi-axes, and the sine and cosine of the rotation of its x axis, all in
/// <see cref="double"/>.
/// </summary>
internal readonly struct ArcEllipse
{
    internal ArcEllipse(double centerX, double centerY, double radiusX, double radiusY, double sinRotation, double cosRotation)
    {
        CenterX = centerX;
        CenterY = centerY;
        RadiusX = radiusX;
        RadiusY = radiusY;
        SinRotation = sinRotation;
        CosRotation = cosRotation;
    }

    internal double CenterX { get; }

    internal double CenterY { get; }

    internal double RadiusX { get; }

    internal double RadiusY { get; }

    internal double SinRotation { get; }

    internal double CosRotation { get; }

    /// <summary>Rotates an offset given in the frame of the ellipse (x along its first axis) and adds the center, rounding to <see cref="float"/> once.</summary>
    /// <param name="x">The offset along the rotated x axis.</param>
    /// <param name="y">The offset along the rotated y axis.</param>
    /// <returns>The point in the coordinate system of the path.</returns>
    internal Vector2 ToPoint(double x, double y)
    {
        double px = CenterX + (CosRotation * x) - (SinRotation * y);
        double py = CenterY + (SinRotation * x) + (CosRotation * y);
        return new Vector2((float)px, (float)py);
    }
}
