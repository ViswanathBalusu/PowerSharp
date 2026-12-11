// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // Sizes, radii, bounds and lengths of a motion path are fractions of the slide, not Length values.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// A motion path flattened to a polyline with a table of its arc length (spec 20 section 6.8, FR-ANI-453): the points in order and, for
/// each, the length of the polyline from the first point. Positions along the path are found by interpolating linearly along that
/// length. It is created by <see cref="MotionPathGeometry.Flatten(MotionPath, double)"/>.
/// </summary>
/// <remarks>
/// Lengths are Euclidean distances in slide-fraction coordinates, not in a physical unit, so a step of 0.1 right and a step of 0.1 down
/// are equally long on a slide that is wider than tall. A move command is a jump: it adds a point and no length, and the position at a
/// length is never in the middle of a jump.
/// </remarks>
public sealed class FlattenedMotionPath
{
    private readonly SlidePoint[] _points;
    private readonly double[] _lengths;

    internal FlattenedMotionPath(SlidePoint[] points, double[] lengths, double tolerance)
    {
        _points = points;
        _lengths = lengths;
        Tolerance = tolerance;
    }

    /// <summary>Gets the points of the polyline, in order; never empty.</summary>
    public ReadOnlySpan<SlidePoint> Points => _points;

    /// <summary>Gets the length of the polyline up to each point, in the order of <see cref="Points"/>; the first is 0, and the values never decrease.</summary>
    public ReadOnlySpan<double> Lengths => _lengths;

    /// <summary>Gets the length of the whole polyline, in slide fractions.</summary>
    public double TotalLength => _lengths[^1];

    /// <summary>Gets the tolerance that the curves were flattened with: no point of a curve is farther than this from the polyline.</summary>
    public double Tolerance { get; }

    /// <summary>Gets the position at a length along the path.</summary>
    /// <param name="length">The length from the start; below 0 it is 0, and beyond <see cref="TotalLength"/> it is the end.</param>
    /// <returns>
    /// The position, interpolated linearly in the segment that holds the length. At a length that is the end of one segment and the start
    /// of the next, it is the common point; a jump (a move) is passed over, so the position after it is the start of the next segment.
    /// A path without length has its first point at length 0 and its last point at every other length.
    /// </returns>
    public SlidePoint PointAtLength(double length)
    {
        if (double.IsNaN(length) || length <= 0.0)
        {
            return FirstDrawnPoint();
        }

        double total = TotalLength;
        if (length >= total)
        {
            return _points[^1];
        }

        // The first point whose length is above the wanted one ends the segment that holds it; zero-length segments are skipped by the search.
        int low = 1;
        int high = _lengths.Length - 1;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (_lengths[middle] > length)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        double before = _lengths[low - 1];
        double span = _lengths[low] - before;
        double t = (length - before) / span;
        SlidePoint from = _points[low - 1];
        SlidePoint to = _points[low];
        return new SlidePoint(from.X + ((to.X - from.X) * t), from.Y + ((to.Y - from.Y) * t));
    }

    /// <summary>Gets the position at a fraction of the total length (FR-ANI-453, FR-ANI-417).</summary>
    /// <param name="fraction">The fraction; below 0 it is 0, above 1 it is 1, and NaN is 0.</param>
    /// <returns>The position; see <see cref="PointAtLength(double)"/>.</returns>
    public SlidePoint PointAtFraction(double fraction)
    {
        if (double.IsNaN(fraction) || fraction <= 0.0)
        {
            return FirstDrawnPoint();
        }

        return fraction >= 1.0 ? _points[^1] : PointAtLength(fraction * TotalLength);
    }

    // The path starts where the first segment of length starts: a move at the start only places the first point.
    private SlidePoint FirstDrawnPoint()
    {
        for (int i = 1; i < _lengths.Length; i++)
        {
            if (_lengths[i] > 0.0)
            {
                return _points[i - 1];
            }
        }

        return _points[0];
    }
}

/// <summary>
/// Pure functions on motion paths (spec 20 section 6.8, FR-ANI-451 to FR-ANI-454): flattening with the tolerance of FR-ANI-453, arc
/// length, the position at a fraction of the length, rotation about a center and scaling of preset templates to a target.
/// </summary>
/// <remarks>
/// <para>
/// A curve is flattened by cutting its parameter range into equal parts. The number of parts is the smallest one for which the chord
/// error bound of the cubic, <c>M / (8 n²)</c> with <c>M</c> the bound 6·max(|P0 − 2P1 + P2|, |P1 − 2P2 + P3|) of the second derivative,
/// is at most the tolerance, so every point of the curve is within the tolerance of the polyline. The number of parts of one curve is
/// limited to <see cref="MaxCurveParts"/>, which holds the tolerance for control points up to about 140 slide fractions from a straight
/// line; farther-out control points, which no slide shows, are flattened with that many parts and a larger error. The polyline is never
/// longer than the curve it replaces, and is shorter by an amount that falls with the square of the part size; the tests check that
/// the length of a circle drawn by <see cref="MotionPathBuilder.Circle(SlidePoint, double, double, Angle, bool)"/> is within 0.05%
/// of its circumference at the default tolerance, which is mostly the error of the Bézier approximation of the circle itself.
/// </para>
/// <para>
/// Coordinates are those of the path text and are fractions of the slide; a coordinate or a sum of relative offsets beyond ±1e9 is
/// limited to that value so that no length overflows. Positions, lengths and bounds are computed with <see cref="double"/> arithmetic of
/// basic operations only, and so are the same on every platform.
/// </para>
/// </remarks>
public static class MotionPathGeometry
{
    /// <summary>The tolerance of flattening in slide fractions, 0.0001 (FR-ANI-453).</summary>
    public const double DefaultTolerance = 0.0001;

    /// <summary>The largest number of parts that one curve is cut into, 1,024.</summary>
    public const int MaxCurveParts = 1024;

    /// <summary>Flattens a path into a polyline with a table of arc length.</summary>
    /// <param name="path">The path. Nothing after an end command counts.</param>
    /// <param name="tolerance">The largest distance of the polyline from a curve, in slide fractions; greater than zero.</param>
    /// <returns>The polyline; a path without points gives the single point (0, 0).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not a finite number greater than zero.</exception>
    public static FlattenedMotionPath Flatten(MotionPath path, double tolerance = DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!double.IsFinite(tolerance) || tolerance <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be a finite number greater than zero.");
        }

        ResolvedSegment[] segments = MotionPathResolver.Resolve(path, out _);
        var points = new List<SlidePoint>(segments.Length + 1);
        var lengths = new List<double>(segments.Length + 1);
        double total = 0.0;
        foreach (ResolvedSegment segment in segments)
        {
            switch (segment.Kind)
            {
                case ResolvedKind.Move:
                    // A jump: the new point has the length of the last one. The very first move only places the first point.
                    Add(points, lengths, segment.End, ref total, points.Count > 0);
                    break;
                case ResolvedKind.Line:
                    Start(points, lengths, segment.Start);
                    Add(points, lengths, segment.End, ref total, false);
                    break;
                case ResolvedKind.Curve:
                    Start(points, lengths, segment.Start);
                    FlattenCurve(points, lengths, segment, tolerance, ref total);
                    break;
                default:
                    Start(points, lengths, segment.Start);
                    if (segment.End != segment.Start)
                    {
                        Add(points, lengths, segment.End, ref total, false);
                    }

                    break;
            }
        }

        if (points.Count == 0)
        {
            points.Add(default);
            lengths.Add(0.0);
        }

        return new FlattenedMotionPath([.. points], [.. lengths], tolerance);
    }

    /// <summary>Measures the length of a path, as the length of its flattened polyline.</summary>
    /// <param name="path">The path.</param>
    /// <param name="tolerance">The tolerance of flattening; see <see cref="Flatten(MotionPath, double)"/>.</param>
    /// <returns>The length in slide fractions; 0 for a path that only moves.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not a finite number greater than zero.</exception>
    public static double Length(MotionPath path, double tolerance = DefaultTolerance)
    {
        return Flatten(path, tolerance).TotalLength;
    }

    /// <summary>Gets the position at a fraction of the length of a path; flattens the path on every call, so for many positions flatten once and use <see cref="FlattenedMotionPath"/>.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fraction">The fraction of the length, clamped to [0, 1].</param>
    /// <param name="tolerance">The tolerance of flattening.</param>
    /// <returns>The position in slide fractions.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not a finite number greater than zero.</exception>
    public static SlidePoint PointAtFraction(MotionPath path, double fraction, double tolerance = DefaultTolerance)
    {
        return Flatten(path, tolerance).PointAtFraction(fraction);
    }

    /// <summary>
    /// Rotates a path about a center (FR-ANI-452): the angle is that of <c>rAng</c> and the center that of <c>rCtr</c>. A positive angle
    /// turns clockwise on the slide (y grows downward). The turn is done on the slide fractions as they are, so on a slide that is not
    /// square the shape is sheared as seen on the slide.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="center">The center of the rotation, in the coordinates of the path.</param>
    /// <param name="angle">The angle; a multiple of 90 degrees gives exact coordinates.</param>
    /// <returns>The rotated path. Absolute points are rotated about the center, relative offsets are rotated; see <see cref="MotionPath.Transform(System.Numerics.Matrix3x2)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The center is not finite.</exception>
    public static MotionPath Rotate(MotionPath path, SlidePoint center, Angle angle)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!double.IsFinite(center.X) || !double.IsFinite(center.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(center), center, "The center must be finite.");
        }

        if (angle.Units % Angle.FullCircleUnits == 0)
        {
            return path;
        }

        (double sin, double cos) = angle.SinCos();
        double dx = center.X - ((center.X * cos) - (center.Y * sin));
        double dy = center.Y - ((center.X * sin) + (center.Y * cos));
        return path.Transform(new PathAffine(cos, sin, -sin, cos, dx, dy));
    }

    /// <summary>Scales every coordinate of a path about the origin of the path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="scaleX">The factor of x, finite; it may be negative to mirror.</param>
    /// <param name="scaleY">The factor of y, finite; it may be negative to mirror.</param>
    /// <returns>The scaled path; absolute points and relative offsets are scaled alike, so segments stay relative.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A factor is NaN or infinite.</exception>
    public static MotionPath Scale(MotionPath path, double scaleX, double scaleY)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!double.IsFinite(scaleX))
        {
            throw new ArgumentOutOfRangeException(nameof(scaleX), scaleX, "A scale factor must be finite.");
        }

        if (!double.IsFinite(scaleY))
        {
            throw new ArgumentOutOfRangeException(nameof(scaleY), scaleY, "A scale factor must be finite.");
        }

        return path.Transform(new PathAffine(scaleX, 0.0, 0.0, scaleY, 0.0, 0.0));
    }

    /// <summary>
    /// Scales a preset path template from its reference size to a target (FR-ANI-454): horizontal coordinates by target width ÷ slide
    /// width ÷ reference width, vertical ones by the height ratio.
    /// </summary>
    /// <param name="template">The path of the template, whose coordinates are for a target of the reference size.</param>
    /// <param name="referenceWidth">The width of the reference target as a fraction of the slide width; greater than zero.</param>
    /// <param name="referenceHeight">The height of the reference target as a fraction of the slide height; greater than zero.</param>
    /// <param name="targetWidth">The width of the target, in the unit of <paramref name="slideWidth"/>; greater than zero.</param>
    /// <param name="targetHeight">The height of the target, in the unit of <paramref name="slideHeight"/>; greater than zero.</param>
    /// <param name="slideWidth">The width of the slide; greater than zero.</param>
    /// <param name="slideHeight">The height of the slide; greater than zero.</param>
    /// <param name="keepTemplateLength"><see langword="true"/> for the line and arc presets whose template says that they keep their length: the template is returned as it is.</param>
    /// <returns>The scaled path, or <paramref name="template"/> itself when <paramref name="keepTemplateLength"/> is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is not a finite number greater than zero.</exception>
    public static MotionPath ScaleToTarget(
        MotionPath template,
        double referenceWidth,
        double referenceHeight,
        double targetWidth,
        double targetHeight,
        double slideWidth,
        double slideHeight,
        bool keepTemplateLength = false)
    {
        ArgumentNullException.ThrowIfNull(template);
        CheckSize(referenceWidth, nameof(referenceWidth));
        CheckSize(referenceHeight, nameof(referenceHeight));
        CheckSize(targetWidth, nameof(targetWidth));
        CheckSize(targetHeight, nameof(targetHeight));
        CheckSize(slideWidth, nameof(slideWidth));
        CheckSize(slideHeight, nameof(slideHeight));
        if (keepTemplateLength)
        {
            return template;
        }

        return Scale(template, targetWidth / slideWidth / referenceWidth, targetHeight / slideHeight / referenceHeight);
    }

    private static void CheckSize(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0.0)
        {
            throw new ArgumentOutOfRangeException(name, value, "A size must be a finite number greater than zero.");
        }
    }

    // A segment that is not a move starts where the previous one ended; when nothing was added yet, that is the origin or the point given.
    private static void Start(List<SlidePoint> points, List<double> lengths, SlidePoint start)
    {
        if (points.Count == 0)
        {
            points.Add(start);
            lengths.Add(0.0);
        }
    }

    private static void Add(List<SlidePoint> points, List<double> lengths, SlidePoint point, ref double total, bool jump)
    {
        if (points.Count == 0)
        {
            points.Add(point);
            lengths.Add(0.0);
            return;
        }

        if (!jump)
        {
            SlidePoint last = points[^1];
            double dx = point.X - last.X;
            double dy = point.Y - last.Y;
            total += Math.Sqrt((dx * dx) + (dy * dy));
        }

        points.Add(point);
        lengths.Add(total);
    }

    private static void FlattenCurve(List<SlidePoint> points, List<double> lengths, in ResolvedSegment curve, double tolerance, ref double total)
    {
        SlidePoint p0 = curve.Start;
        SlidePoint p1 = curve.Control1;
        SlidePoint p2 = curve.Control2;
        SlidePoint p3 = curve.End;

        // M bounds the second derivative of the cubic by 6 M; the chord of a part of parameter width 1/n is at most 6 M / (8 n^2) off.
        double ax = p0.X - (2.0 * p1.X) + p2.X;
        double ay = p0.Y - (2.0 * p1.Y) + p2.Y;
        double bx = p1.X - (2.0 * p2.X) + p3.X;
        double by = p1.Y - (2.0 * p2.Y) + p3.Y;
        double m = Math.Max(Math.Sqrt((ax * ax) + (ay * ay)), Math.Sqrt((bx * bx) + (by * by)));
        double wanted = Math.Ceiling(Math.Sqrt(0.75 * m / tolerance));
        int parts = wanted >= MaxCurveParts ? MaxCurveParts : Math.Max(1, (int)wanted);

        for (int i = 1; i < parts; i++)
        {
            double t = i / (double)parts;
            double u = 1.0 - t;
            double w0 = u * u * u;
            double w1 = 3.0 * u * u * t;
            double w2 = 3.0 * u * t * t;
            double w3 = t * t * t;
            var point = new SlidePoint(
                (w0 * p0.X) + (w1 * p1.X) + (w2 * p2.X) + (w3 * p3.X),
                (w0 * p0.Y) + (w1 * p1.Y) + (w2 * p2.Y) + (w3 * p3.Y));
            Add(points, lengths, point, ref total, false);
        }

        Add(points, lengths, p3, ref total, false);
    }
}
