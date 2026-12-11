// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // Sizes, radii, bounds and lengths of a motion path are fractions of the slide, not Length values.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Animation;

/// <summary>
/// Builds a <see cref="MotionPath"/> in code (spec 20 section 6.8, FR-ANI-234): segments are added one by one, or a whole shape is made
/// by a static method for a line, an arc, a circle or ellipse, a polygon or a Bézier curve. Coordinates are fractions of the slide
/// width (x) and height (y); angles are <see cref="Angle"/> values that grow clockwise on the slide, with 0 pointing right, because y
/// grows downward. The path that is built formats to the canonical form (<see cref="MotionPath.ToCanonicalString"/>).
/// </summary>
/// <remarks>
/// <para>
/// Arcs are cubic Bézier curves, one per quarter turn or part of it, with the usual control distance of 4/3·tan(φ/4) of the radius,
/// which keeps every point within 0.03% of the radius of the true ellipse; the points at multiples of 90 degrees are exact. The static
/// methods end the path with an end command, as PowerPoint writes paths; the instance methods add exactly what they are called for, and
/// <see cref="End"/> adds the end.
/// </para>
/// <para>A builder is not thread-safe. The path it builds does not change when the builder is used further.</para>
/// </remarks>
public sealed class MotionPathBuilder
{
    private const int UnitsPerQuarter = Angle.FullCircleUnits / 4;
    private const int UnitsPerHalfTurn = Angle.FullCircleUnits / 2;

    private readonly List<MotionPathSegment> _segments = [];
    private SlidePoint _current;
    private SlidePoint _subpathStart;

    /// <summary>Gets the number of segments added so far.</summary>
    public int SegmentCount => _segments.Count;

    /// <summary>Creates a path with one straight line from a point to another.</summary>
    /// <param name="from">The start.</param>
    /// <param name="to">The end.</param>
    /// <returns>The path <c>M from L to E</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public static MotionPath Line(SlidePoint from, SlidePoint to)
    {
        return new MotionPathBuilder().MoveTo(from).LineTo(to).End().Build();
    }

    /// <summary>Creates a path with one arc of an ellipse.</summary>
    /// <param name="center">The center of the ellipse.</param>
    /// <param name="radiusX">The horizontal radius, greater than zero.</param>
    /// <param name="radiusY">The vertical radius, greater than zero.</param>
    /// <param name="start">The angle of the start point; 0 is the rightmost point and 90 degrees the lowest one.</param>
    /// <param name="sweep">The angle the arc covers; positive is clockwise, negative counterclockwise; not zero and at most a full turn.</param>
    /// <returns>The path of a move to the start point and the curves of the arc, with an end command.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite, a radius is not greater than zero, or <paramref name="sweep"/> is zero or more than a full turn.</exception>
    public static MotionPath Arc(SlidePoint center, double radiusX, double radiusY, Angle start, Angle sweep)
    {
        return new MotionPathBuilder().ArcTo(center, radiusX, radiusY, start, sweep).End().Build();
    }

    /// <summary>Creates a closed path around a circle or an ellipse.</summary>
    /// <param name="center">The center of the ellipse.</param>
    /// <param name="radiusX">The horizontal radius, greater than zero.</param>
    /// <param name="radiusY">The vertical radius, greater than zero.</param>
    /// <param name="start">The angle of the point where the path starts and ends; 0 is the rightmost point.</param>
    /// <param name="clockwise"><see langword="true"/> to go around clockwise on the slide.</param>
    /// <returns>The path of a move to the start point, four curves, a close and an end command; it starts and ends at exactly the same point.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite, or a radius is not greater than zero.</exception>
    public static MotionPath Circle(SlidePoint center, double radiusX, double radiusY, Angle start = default, bool clockwise = true)
    {
        var sweep = new Angle(clockwise ? Angle.FullCircleUnits : -Angle.FullCircleUnits);
        return new MotionPathBuilder().ArcTo(center, radiusX, radiusY, start, sweep).Close().End().Build();
    }

    /// <summary>Creates a path through the corners of a polygon.</summary>
    /// <param name="vertices">The corners in order; at least two.</param>
    /// <param name="closed"><see langword="true"/> to return to the first corner with a close command.</param>
    /// <returns>The path of a move to the first corner, a line to each of the others, an optional close and an end command.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="vertices"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="vertices"/> has fewer than two corners.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public static MotionPath Polygon(IEnumerable<SlidePoint> vertices, bool closed = true)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        var builder = new MotionPathBuilder();
        foreach (SlidePoint vertex in vertices)
        {
            if (builder.SegmentCount == 0)
            {
                builder.MoveTo(vertex);
            }
            else
            {
                builder.LineTo(vertex);
            }
        }

        if (builder.SegmentCount < 2)
        {
            throw new ArgumentException("A polygon needs at least two corners.", nameof(vertices));
        }

        if (closed)
        {
            builder.Close();
        }

        return builder.End().Build();
    }

    /// <summary>Creates a path of one cubic Bézier curve.</summary>
    /// <param name="start">The start point.</param>
    /// <param name="control1">The first control point.</param>
    /// <param name="control2">The second control point.</param>
    /// <param name="end">The end point.</param>
    /// <returns>The path <c>M start C control1 control2 end E</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public static MotionPath Bezier(SlidePoint start, SlidePoint control1, SlidePoint control2, SlidePoint end)
    {
        return new MotionPathBuilder().MoveTo(start).CurveTo(control1, control2, end).End().Build();
    }

    /// <summary>Adds a move of the current point.</summary>
    /// <param name="point">The new position.</param>
    /// <param name="relative"><see langword="true"/> when <paramref name="point"/> is an offset from the current point.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public MotionPathBuilder MoveTo(SlidePoint point, bool relative = false)
    {
        _segments.Add(MotionPathSegment.MoveTo(point, relative));
        _current = relative ? Offset(_current, point) : point;
        _subpathStart = _current;
        return this;
    }

    /// <summary>Adds a straight line.</summary>
    /// <param name="point">The end of the line.</param>
    /// <param name="relative"><see langword="true"/> when <paramref name="point"/> is an offset from the current point.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public MotionPathBuilder LineTo(SlidePoint point, bool relative = false)
    {
        _segments.Add(MotionPathSegment.LineTo(point, relative));
        _current = relative ? Offset(_current, point) : point;
        return this;
    }

    /// <summary>Adds a cubic Bézier curve.</summary>
    /// <param name="control1">The first control point.</param>
    /// <param name="control2">The second control point.</param>
    /// <param name="end">The end of the curve.</param>
    /// <param name="relative"><see langword="true"/> when the points are offsets from the current point.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public MotionPathBuilder CurveTo(SlidePoint control1, SlidePoint control2, SlidePoint end, bool relative = false)
    {
        _segments.Add(MotionPathSegment.CurveTo(control1, control2, end, relative));
        _current = relative ? Offset(_current, end) : end;
        return this;
    }

    /// <summary>
    /// Adds an arc of an ellipse. The arc starts with a move to its start point when nothing has been added, and with a line to it when the
    /// current point is another point; when the current point is the start point, the curves follow directly.
    /// </summary>
    /// <param name="center">The center of the ellipse.</param>
    /// <param name="radiusX">The horizontal radius, greater than zero.</param>
    /// <param name="radiusY">The vertical radius, greater than zero.</param>
    /// <param name="start">The angle of the start point; 0 is the rightmost point and 90 degrees the lowest one.</param>
    /// <param name="sweep">The angle the arc covers; positive is clockwise, negative counterclockwise; not zero and at most a full turn.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite, a radius is not greater than zero, or <paramref name="sweep"/> is zero or more than a full turn.</exception>
    public MotionPathBuilder ArcTo(SlidePoint center, double radiusX, double radiusY, Angle start, Angle sweep)
    {
        if (!double.IsFinite(center.X) || !double.IsFinite(center.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(center), center, "The center must be finite.");
        }

        if (!double.IsFinite(radiusX) || radiusX <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(radiusX), radiusX, "A radius must be a finite number greater than zero.");
        }

        if (!double.IsFinite(radiusY) || radiusY <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(radiusY), radiusY, "A radius must be a finite number greater than zero.");
        }

        if (sweep.Units == 0 || Math.Abs((long)sweep.Units) > Angle.FullCircleUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(sweep), sweep, "An arc covers more than nothing and at most a full turn.");
        }

        int pieces = (int)((Math.Abs((long)sweep.Units) + UnitsPerQuarter - 1) / UnitsPerQuarter);
        double pieceUnits = sweep.Units / (double)pieces;
        double k = 4.0 / 3.0 * DeterministicMath.Tan(pieceUnits * Math.PI / (4.0 * UnitsPerHalfTurn));

        (double sin0, double cos0) = SinCos(start.Units);
        var first = new SlidePoint(center.X + (radiusX * cos0), center.Y + (radiusY * sin0));
        if (_segments.Count == 0)
        {
            MoveTo(first);
        }
        else if (_current != first)
        {
            LineTo(first);
        }

        for (int i = 1; i <= pieces; i++)
        {
            (double sin1, double cos1) = SinCos(start.Units + (pieceUnits * i));
            var control1 = new SlidePoint(center.X + (radiusX * (cos0 - (k * sin0))), center.Y + (radiusY * (sin0 + (k * cos0))));
            var control2 = new SlidePoint(center.X + (radiusX * (cos1 + (k * sin1))), center.Y + (radiusY * (sin1 - (k * cos1))));
            var end = new SlidePoint(center.X + (radiusX * cos1), center.Y + (radiusY * sin1));

            // A full turn ends exactly where it started, whatever the rounding of the last angle.
            if (i == pieces && Math.Abs((long)sweep.Units) == Angle.FullCircleUnits)
            {
                end = first;
            }

            CurveTo(control1, control2, end);
            (sin0, cos0) = (sin1, cos1);
        }

        return this;
    }

    /// <summary>Adds a close command, which returns to the start of the current sub-path.</summary>
    /// <returns>This builder.</returns>
    public MotionPathBuilder Close()
    {
        _segments.Add(MotionPathSegment.Close());
        _current = _subpathStart;
        return this;
    }

    /// <summary>Adds the end command.</summary>
    /// <returns>This builder.</returns>
    public MotionPathBuilder End()
    {
        _segments.Add(MotionPathSegment.End());
        return this;
    }

    /// <summary>Creates the path of the segments added so far.</summary>
    /// <returns>The path, with the canonical text. The builder can be used further.</returns>
    /// <exception cref="InvalidOperationException">No segment was added.</exception>
    public MotionPath Build()
    {
        if (_segments.Count == 0)
        {
            throw new InvalidOperationException("A motion path needs at least one segment.");
        }

        return MotionPath.Create(_segments);
    }

    private static SlidePoint Offset(SlidePoint current, SlidePoint offset)
    {
        return new SlidePoint(current.X + offset.X, current.Y + offset.Y);
    }

    // The sine and cosine of an angle in units of 1/60,000 degree, exact for the multiples of 90 degrees.
    private static (double Sin, double Cos) SinCos(double units)
    {
        double quarters = units / UnitsPerQuarter;
        if (quarters == Math.Floor(quarters))
        {
            return QuarterSinCos((long)quarters);
        }

        return DeterministicMath.SinCos(units * Math.PI / UnitsPerHalfTurn);
    }

    private static (double Sin, double Cos) QuarterSinCos(long quarters)
    {
        return (quarters & 3) switch
        {
            0 => (0.0, 1.0),
            1 => (1.0, 0.0),
            2 => (0.0, -1.0),
            _ => (-1.0, 0.0),
        };
    }
}
