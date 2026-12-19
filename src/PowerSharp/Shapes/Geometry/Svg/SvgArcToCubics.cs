// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Geometry;

/// <summary>One cubic Bézier piece of a converted SVG arc: two control points and the end point, in user coordinates.</summary>
/// <param name="X1">The x of the first control point.</param>
/// <param name="Y1">The y of the first control point.</param>
/// <param name="X2">The x of the second control point.</param>
/// <param name="Y2">The y of the second control point.</param>
/// <param name="X">The x of the end point.</param>
/// <param name="Y">The y of the end point.</param>
internal readonly record struct SvgCubic(double X1, double Y1, double X2, double Y2, double X, double Y);

/// <summary>What <see cref="SvgArcToCubics.Convert"/> made of an arc.</summary>
internal enum SvgArcOutcome : byte
{
    /// <summary>The end point is the start point, so the arc is left out (SVG 1.1 Appendix F.6.2).</summary>
    Omitted,

    /// <summary>The arc is a straight line to the end point: a radius is zero (F.6.2), or the chord is negligible against the radii.</summary>
    Line,

    /// <summary>The arc is the cubic pieces returned.</summary>
    Curves,
}

/// <summary>
/// Converts the elliptical arc of an SVG path (<c>A</c> and <c>a</c>, endpoint form) into cubic Béziers (T09.22.02, FR-SHP-165), by the
/// implementation notes of SVG 1.1 Appendix F.6: F.6.2 for the arcs that are left out or become lines, F.6.6 for radii that are negative
/// or too small, F.6.5 for the centre and the angles.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rule.</b> Identical end points omit the arc; a zero radius gives a line; a radius is taken as its absolute value; when the radii
/// cannot span the chord, both are scaled up by √Λ (Λ = x1′²/rx² + y1′²/ry²) so that the centre lies on the chord; the
/// <c>large-arc-flag</c> and <c>sweep-flag</c> choose among the two centres and the two directions by the sign rule of F.6.5; the
/// rotation is in degrees. The sweep is positive in the direction of increasing angle, which is clockwise on screen in the y-down space
/// of SVG and of shapes.
/// </para>
/// <para>
/// <b>Pieces.</b> The arc is cut into the fewest equal pieces of at most 45° of the parametric angle (so at most
/// <see cref="MaxPieces"/>), each a cubic with the control distance <c>(4/3)·tan(φ/4)</c> along the tangents at its ends. The radial error
/// of a piece is below 0.0005% of the radius (a 90° piece has 0.027%), which keeps a 1,000 pt radius within 0.005 pt of the true ellipse.
/// The last piece ends exactly at the end point as written, and the first starts exactly at the start point.
/// </para>
/// <para>
/// <b>Numerics.</b> Everything runs in IEEE double with <see cref="DeterministicMath"/> for the transcendental functions, so the result is
/// the same on every platform. The arithmetic is done relative to the start point and scaled by a power of two so that the largest of
/// the half chord and the radii is between 1 and 2: huge and tiny coordinates neither overflow nor underflow, and the result does
/// not depend on the size of the numbers. The points of a piece come from the half-angle form of the differences of the parametric
/// points (cos t − cos t₁ = −2·sin((t + t₁)/2)·sin((t − t₁)/2)), so an arc with a huge radius and a short chord, whose centre is far away, loses
/// no accuracy to cancellation. A radius of less than 1e-100 of the largest is raised to that, and a chord of less than 1e-100 of it makes a small arc a line (the deviation is below 1e-100 of the scale)
/// and a large arc the arc of a chord of 1e-100: both keep every square in range.
/// </para>
/// </remarks>
internal static class SvgArcToCubics
{
    /// <summary>The most cubic pieces one arc gives: 360° in pieces of at most 45°.</summary>
    internal const int MaxPieces = 8;

    // The most parametric angle one piece spans.
    private const double MaxPieceSweep = Math.PI / 4.0;

    // The smallest radius, and the smallest chord, as a fraction of the largest of the half chord and the radii.
    private const double SmallestRelative = 1e-100;

    private const double RadiansPerDegree = Math.PI / 180.0;

    /// <summary>Converts an arc that starts at a point and ends at a point.</summary>
    /// <param name="x0">The x of the start point (the current point).</param>
    /// <param name="y0">The y of the start point.</param>
    /// <param name="radiusX">The radius <c>rx</c> as written; the sign is ignored (F.6.6).</param>
    /// <param name="radiusY">The radius <c>ry</c> as written; the sign is ignored.</param>
    /// <param name="rotationDegrees">The <c>x-axis-rotation</c> in degrees, as written.</param>
    /// <param name="largeArc">The <c>large-arc-flag</c>.</param>
    /// <param name="sweep">The <c>sweep-flag</c>.</param>
    /// <param name="x">The x of the end point.</param>
    /// <param name="y">The y of the end point.</param>
    /// <param name="pieces">Receives the cubic pieces; at least <see cref="MaxPieces"/> long.</param>
    /// <param name="count">The number of pieces written; 0 unless the outcome is <see cref="SvgArcOutcome.Curves"/>.</param>
    /// <returns>What the arc became. A value that is not finite gives <see cref="SvgArcOutcome.Line"/>, so that the caller sees the end point.</returns>
    /// <exception cref="ArgumentException"><paramref name="pieces"/> is shorter than <see cref="MaxPieces"/>.</exception>
    internal static SvgArcOutcome Convert(
        double x0,
        double y0,
        double radiusX,
        double radiusY,
        double rotationDegrees,
        bool largeArc,
        bool sweep,
        double x,
        double y,
        Span<SvgCubic> pieces,
        out int count)
    {
        if (pieces.Length < MaxPieces)
        {
            throw new ArgumentException("The span must hold at least MaxPieces pieces.", nameof(pieces));
        }

        count = 0;
        if (!double.IsFinite(x0) || !double.IsFinite(y0) || !double.IsFinite(x) || !double.IsFinite(y)
            || !double.IsFinite(radiusX) || !double.IsFinite(radiusY) || !double.IsFinite(rotationDegrees))
        {
            return SvgArcOutcome.Line;
        }

        // F.6.2: the same end point leaves the arc out; a radius of zero makes a line. The radii are taken as absolute values (F.6.6).
        if (x0 == x && y0 == y)
        {
            return SvgArcOutcome.Omitted;
        }

        double rx = Math.Abs(radiusX);
        double ry = Math.Abs(radiusY);
        if (rx == 0.0 || ry == 0.0)
        {
            return SvgArcOutcome.Line;
        }

        // Half the vector from the end point to the start point, halved before it is subtracted so that it cannot overflow.
        double hx = (0.5 * x0) - (0.5 * x);
        double hy = (0.5 * y0) - (0.5 * y);
        double largest = Math.Max(Math.Max(Math.Abs(hx), Math.Abs(hy)), Math.Max(rx, ry));
        int exponent = Math.ILogB(largest);
        hx = Math.ScaleB(hx, -exponent);
        hy = Math.ScaleB(hy, -exponent);
        rx = Math.Max(Math.ScaleB(rx, -exponent), SmallestRelative);
        ry = Math.Max(Math.ScaleB(ry, -exponent), SmallestRelative);
        double chord = Math.Max(Math.Abs(hx), Math.Abs(hy));
        if (chord < SmallestRelative)
        {
            // A small arc over a negligible chord is a line. A large arc is almost the whole ellipse, whatever the chord: the chord is taken as the
            // smallest one that keeps the arithmetic in range (its direction kept), and the arc still ends exactly at the end point. A chord that
            // vanished in the subtraction has no direction, which leaves the line.
            if (!largeArc || chord == 0.0)
            {
                return SvgArcOutcome.Line;
            }

            double stretch = SmallestRelative / chord;
            hx *= stretch;
            hy *= stretch;
        }

        (double cosPhi, double sinPhi) = RotationOf(rotationDegrees);

        // F.6.5 step 1, in the frame of the unit circle: the start point relative to the middle of the chord, divided by the radii.
        double x1p = (cosPhi * hx) + (sinPhi * hy);
        double y1p = (-sinPhi * hx) + (cosPhi * hy);
        double u = x1p / rx;
        double v = y1p / ry;

        // F.6.6: radii that cannot span the chord are scaled up so that the centre is the middle of the chord.
        double lambda = (u * u) + (v * v);
        double coefficient;
        if (lambda > 1.0)
        {
            double root = Math.Sqrt(lambda);
            u /= root;
            v /= root;
            rx *= root;
            ry *= root;
            coefficient = 0.0;
        }
        else
        {
            // F.6.5 step 2: +sqrt((1 - Λ)/Λ) when the flags differ, - when they are equal.
            coefficient = Math.Sqrt((1.0 - lambda) / lambda);
            if (largeArc == sweep)
            {
                coefficient = -coefficient;
            }
        }

        // F.6.5 steps 3 and 4: the start point relative to the centre on the unit circle (cos θ1, sin θ1), and the signed angle from it to the end point
        // relative to the centre, which is the start point plus (-2u, -2v): atan2(cross, dot) of the two unit vectors.
        double ax = u - (coefficient * v);
        double ay = v + (coefficient * u);
        double length = Math.Sqrt((ax * ax) + (ay * ay));
        ax /= length;
        ay /= length;
        double dx = -2.0 * u;
        double dy = -2.0 * v;
        double delta = DeterministicMath.Atan2((ax * dy) - (ay * dx), 1.0 + (ax * dx) + (ay * dy));
        if (!sweep && delta > 0.0)
        {
            delta -= 2.0 * Math.PI;
        }
        else if (sweep && delta < 0.0)
        {
            delta += 2.0 * Math.PI;
        }

        double theta1 = DeterministicMath.Atan2(ay, ax);
        int n = (int)Math.Ceiling((Math.Abs(delta) / MaxPieceSweep) - 1e-9);
        n = Math.Clamp(n, 1, MaxPieces);
        double step = delta / n;
        double k = 4.0 / 3.0 * DeterministicMath.Tan(step / 4.0);

        // The pieces, as offsets from the start point in the rotated frame, built from the differences of the parametric points.
        double previousX = 0.0;
        double previousY = 0.0;
        (double previousTangentX, double previousTangentY) = Rotate(-rx * ay, ry * ax, cosPhi, sinPhi);
        for (int j = 1; j <= n; j++)
        {
            double angle = theta1 + (j * step);
            double half = j * step / 2.0;
            double middle = theta1 + half;
            double halfSine = DeterministicMath.Sin(half);
            (double pointX, double pointY) = Rotate(
                -2.0 * rx * DeterministicMath.Sin(middle) * halfSine,
                2.0 * ry * DeterministicMath.Cos(middle) * halfSine,
                cosPhi,
                sinPhi);
            (double tangentX, double tangentY) = Rotate(-rx * DeterministicMath.Sin(angle), ry * DeterministicMath.Cos(angle), cosPhi, sinPhi);

            double endX;
            double endY;
            if (j == n)
            {
                endX = x;
                endY = y;
                pointX = -2.0 * hx;
                pointY = -2.0 * hy;
            }
            else
            {
                endX = x0 + Math.ScaleB(pointX, exponent);
                endY = y0 + Math.ScaleB(pointY, exponent);
            }

            pieces[j - 1] = new SvgCubic(
                x0 + Math.ScaleB(previousX + (k * previousTangentX), exponent),
                y0 + Math.ScaleB(previousY + (k * previousTangentY), exponent),
                x0 + Math.ScaleB(pointX - (k * tangentX), exponent),
                y0 + Math.ScaleB(pointY - (k * tangentY), exponent),
                endX,
                endY);
            previousX = pointX;
            previousY = pointY;
            previousTangentX = tangentX;
            previousTangentY = tangentY;
        }

        count = n;
        return SvgArcOutcome.Curves;
    }

    // The cosine and sine of an angle in degrees, exact for the multiples of 90°.
    private static (double Cos, double Sin) RotationOf(double degrees)
    {
        double turned = degrees % 360.0;
        if (turned < 0.0)
        {
            turned += 360.0;
        }

        if (turned == 0.0 || turned >= 360.0)
        {
            return (1.0, 0.0);
        }

        if (turned == 90.0)
        {
            return (0.0, 1.0);
        }

        if (turned == 180.0)
        {
            return (-1.0, 0.0);
        }

        if (turned == 270.0)
        {
            return (0.0, -1.0);
        }

        double radians = turned * RadiansPerDegree;
        return (DeterministicMath.Cos(radians), DeterministicMath.Sin(radians));
    }

    private static (double X, double Y) Rotate(double x, double y, double cos, double sin)
    {
        return ((cos * x) - (sin * y), (sin * x) + (cos * y));
    }
}
