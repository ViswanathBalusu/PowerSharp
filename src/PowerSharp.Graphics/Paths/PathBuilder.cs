// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Builds an immutable <see cref="Path"/> one verb at a time (FR-DLS-022). Methods return the builder so that calls chain.
/// </summary>
/// <remarks>
/// <para>The builder keeps the canonical form described on <see cref="Path"/>:</para>
/// <list type="bullet">
/// <item><see cref="MoveTo(Vector2)"/> starts a new subpath. A <see cref="MoveTo(Vector2)"/> directly after another replaces it,
/// and a <see cref="MoveTo(Vector2)"/> at the end of the path is left out of <see cref="ToPath"/>: a subpath without segments draws
/// nothing, not even caps (SVG 1.1 section 11.4).</item>
/// <item>A drawing verb without a current subpath inserts an implicit <see cref="PathVerb.MoveTo"/>: at the start point of the
/// subpath closed last when the previous verb was <see cref="Close"/>, and at the origin (0, 0) when the path has no verbs yet.</item>
/// <item><see cref="Close"/> ends the current subpath with a segment back to its start point, which becomes the current point
/// and the start of the next subpath unless <see cref="MoveTo(Vector2)"/> follows. <see cref="Close"/> without a current
/// subpath (at the start or directly after another <see cref="Close"/>) does nothing.</item>
/// <item>Zero-length subpaths are kept: <c>MoveTo(p).Close()</c> and <c>MoveTo(p).LineTo(p)</c> both stay in the path, because
/// stroking draws round and square caps for them.</item>
/// </list>
/// <para>
/// Every point must be finite; a NaN or infinite coordinate is rejected with an <see cref="ArgumentException"/> naming the
/// parameter and component (FR-DLS-013), and the builder is left unchanged. <see cref="ToPath"/> copies the verbs and
/// points, so the builder can keep going or be <see cref="Clear">cleared</see> and reused without affecting paths already built.
/// A builder is not thread-safe; the paths it builds are.
/// </para>
/// </remarks>
public sealed class PathBuilder
{
    private readonly List<PathVerb> _verbs = [];
    private readonly List<Vector2> _points = [];
    private Vector2 _currentPoint;
    private Vector2 _subpathStart;
    private bool _subpathOpen;

    /// <summary>
    /// Gets the current point: the end point of the last verb, the start point of the subpath closed last, or (0, 0) when the
    /// builder is empty.
    /// </summary>
    public Vector2 CurrentPoint => _currentPoint;

    /// <summary>Starts a new subpath at a point.</summary>
    /// <param name="point">The start point of the subpath.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="point"/> has a NaN or infinite component.</exception>
    public PathBuilder MoveTo(Vector2 point)
    {
        ThrowIfNotFinite(point, nameof(point));
        if (_verbs.Count != 0 && _verbs[^1] == PathVerb.MoveTo)
        {
            _points[^1] = point;
        }
        else
        {
            _verbs.Add(PathVerb.MoveTo);
            _points.Add(point);
        }

        _currentPoint = point;
        _subpathStart = point;
        _subpathOpen = true;
        return this;
    }

    /// <summary>Adds a straight segment from the current point to <paramref name="point"/>.</summary>
    /// <param name="point">The end point of the segment.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="point"/> has a NaN or infinite component.</exception>
    public PathBuilder LineTo(Vector2 point)
    {
        ThrowIfNotFinite(point, nameof(point));
        BeginSegment();
        _verbs.Add(PathVerb.LineTo);
        _points.Add(point);
        _currentPoint = point;
        return this;
    }

    /// <summary>Adds a quadratic Bézier segment from the current point.</summary>
    /// <param name="control">The control point.</param>
    /// <param name="end">The end point of the segment.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">A point has a NaN or infinite component.</exception>
    public PathBuilder QuadTo(Vector2 control, Vector2 end)
    {
        ThrowIfNotFinite(control, nameof(control));
        ThrowIfNotFinite(end, nameof(end));
        BeginSegment();
        _verbs.Add(PathVerb.QuadTo);
        _points.Add(control);
        _points.Add(end);
        _currentPoint = end;
        return this;
    }

    /// <summary>Adds a cubic Bézier segment from the current point.</summary>
    /// <param name="control1">The first control point.</param>
    /// <param name="control2">The second control point.</param>
    /// <param name="end">The end point of the segment.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">A point has a NaN or infinite component.</exception>
    public PathBuilder CubicTo(Vector2 control1, Vector2 control2, Vector2 end)
    {
        ThrowIfNotFinite(control1, nameof(control1));
        ThrowIfNotFinite(control2, nameof(control2));
        ThrowIfNotFinite(end, nameof(end));
        BeginSegment();
        _verbs.Add(PathVerb.CubicTo);
        _points.Add(control1);
        _points.Add(control2);
        _points.Add(end);
        _currentPoint = end;
        return this;
    }

    /// <summary>
    /// Adds an elliptical arc given by its center, as cubic Bézier segments of at most 90° each (FR-DLS-023), connected to the
    /// current point the way a canvas arc is: the subpath continues with a line to the arc's start point, or starts there when
    /// no subpath is open.
    /// </summary>
    /// <param name="center">The center of the ellipse.</param>
    /// <param name="radii">The semi-axes before rotation: <c>X</c> along the ellipse's x axis, <c>Y</c> along its y axis. Negative values count as their absolute value.</param>
    /// <param name="rotationRadians">The rotation of the ellipse's x axis in radians, clockwise in y-down space.</param>
    /// <param name="startRadians">The parametric start angle in radians: the arc starts at <c>center + R·(rx·cos t, ry·sin t)</c>, with <c>R</c> the rotation. For a circle it is the polar angle; for an ellipse see <see cref="EllipseMath.ParametricFromPolar(double, double, double)"/>.</param>
    /// <param name="sweepRadians">The signed sweep in radians; positive turns clockwise in y-down space. Values beyond ±360° are clamped to ±360° (a full ellipse).</param>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// <para>
    /// The sweep is split into the fewest equal segments of at most 90°, each with control distance <c>4/3·tan(θ/4)</c>, which
    /// keeps the radial error of the arc at or below 0.03% of the radius. A full turn ends exactly at its start point. A sweep of
    /// zero adds only the connection to the start point. When a radius is zero the ellipse is a line segment, and the arc is a
    /// line to the point at the end angle. The end points of all segments are computed with <see cref="DeterministicMath"/> and
    /// rounded to <see cref="float"/> once, so the result is identical on every platform.
    /// </para>
    /// <para>
    /// The line to the start point is left out when the current point is within <see cref="Tolerance.PagePoints"/> of it on both
    /// axes, so arcs chained end to start (and arcs started at a point computed from the arc) stay one unbroken curve.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">An argument is NaN or infinite, or a computed point is not finite.</exception>
    [SuppressMessage(
        "PowerSharp.Api",
        "PSR003",
        Justification = "Arc parameters are float radians and page-space floats like the other path members (spec 03 section 4.2, FR-DLS-023); a 60000th-degree Angle cannot hold SVG rotations exactly.")]
    public PathBuilder ArcTo(Vector2 center, Vector2 radii, float rotationRadians, float startRadians, float sweepRadians)
    {
        ThrowIfNotFinite(center, nameof(center));
        ThrowIfNotFinite(radii, nameof(radii));
        ThrowIfNotFinite(rotationRadians, nameof(rotationRadians));
        ThrowIfNotFinite(startRadians, nameof(startRadians));
        ThrowIfNotFinite(sweepRadians, nameof(sweepRadians));

        double radiusX = Math.Abs((double)radii.X);
        double radiusY = Math.Abs((double)radii.Y);
        (double sinRotation, double cosRotation) = DeterministicMath.SinCos(rotationRadians);
        var ellipse = new ArcEllipse(center.X, center.Y, radiusX, radiusY, sinRotation, cosRotation);
        double sweep = Math.Clamp((double)sweepRadians, -ArcConverter.MaxSweepRadians, ArcConverter.MaxSweepRadians);

        Vector2 startPoint = ArcConverter.PointAt(ellipse, startRadians);
        ThrowIfNotFinite(startPoint, nameof(center));
        ConnectToArcStart(startPoint);
        if (sweep == 0.0)
        {
            return this;
        }

        if (radiusX == 0.0 || radiusY == 0.0)
        {
            return LineTo(ArcConverter.PointAt(ellipse, startRadians + sweep));
        }

        bool fullTurn = Math.Abs(sweep) == ArcConverter.MaxSweepRadians;
        AddArcCubics(ellipse, startRadians, sweep, fullTurn, startPoint);
        return this;
    }

    /// <summary>
    /// Adds an elliptical arc from the current point to <paramref name="end"/> in the endpoint form of SVG, as cubic Bézier
    /// segments of at most 90° each (FR-DLS-023).
    /// </summary>
    /// <param name="radii">The semi-axes before rotation: <c>X</c> along the ellipse's x axis, <c>Y</c> along its y axis. Negative values count as their absolute value; radii that are too small to reach <paramref name="end"/> are scaled up uniformly.</param>
    /// <param name="rotationRadians">The rotation of the ellipse's x axis in radians, clockwise in y-down space.</param>
    /// <param name="largeArc">Selects the arc that sweeps more than 180° of the two ellipses through both points (the SVG large-arc flag).</param>
    /// <param name="clockwise">Selects the arc that runs in the direction of increasing angle, clockwise in y-down space (the SVG sweep flag).</param>
    /// <param name="end">The end point of the arc.</param>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// The center, start angle and sweep follow SVG 1.1 Appendix F.6.5 and F.6.6. When <paramref name="end"/> equals the current
    /// point the arc is left out, and when a radius is zero it becomes a line to <paramref name="end"/> (F.6.2). The last segment
    /// ends exactly at <paramref name="end"/>. See <see cref="ArcTo(Vector2, Vector2, float, float, float)"/> for the segment
    /// construction.
    /// </remarks>
    /// <exception cref="ArgumentException">An argument is NaN or infinite, or a computed point is not finite.</exception>
    [SuppressMessage(
        "PowerSharp.Api",
        "PSR003",
        Justification = "Arc parameters are float radians and page-space floats like the other path members (spec 03 section 4.2, FR-DLS-023); a 60000th-degree Angle cannot hold SVG rotations exactly.")]
    public PathBuilder ArcTo(Vector2 radii, float rotationRadians, bool largeArc, bool clockwise, Vector2 end)
    {
        ThrowIfNotFinite(radii, nameof(radii));
        ThrowIfNotFinite(rotationRadians, nameof(rotationRadians));
        ThrowIfNotFinite(end, nameof(end));

        Vector2 from = _currentPoint;
        if (from == end)
        {
            return this;
        }

        double radiusX = Math.Abs((double)radii.X);
        double radiusY = Math.Abs((double)radii.Y);
        if (radiusX == 0.0 || radiusY == 0.0)
        {
            return LineTo(end);
        }

        ArcConverter.EndpointToCenter(from, end, radiusX, radiusY, rotationRadians, largeArc, clockwise, out ArcEllipse ellipse, out double start, out double sweep);
        AddArcCubics(ellipse, start, sweep, true, end);
        return this;
    }

    /// <summary>
    /// Closes the current subpath with a segment back to its start point, which becomes the current point. Does nothing when
    /// no subpath is open.
    /// </summary>
    /// <returns>This builder.</returns>
    public PathBuilder Close()
    {
        if (_subpathOpen)
        {
            _verbs.Add(PathVerb.Close);
            _currentPoint = _subpathStart;
            _subpathOpen = false;
        }

        return this;
    }

    /// <summary>Makes room for lines and curves, so that a path whose size is known does not grow in steps.</summary>
    /// <param name="verbs">The number of verbs.</param>
    /// <param name="points">The number of points.</param>
    internal void EnsureCapacity(int verbs, int points)
    {
        _ = _verbs.EnsureCapacity(verbs);
        _ = _points.EnsureCapacity(points);
    }

    /// <summary>Removes every verb and point and resets the current point to (0, 0), so the builder can build another path.</summary>
    /// <returns>This builder.</returns>
    public PathBuilder Clear()
    {
        _verbs.Clear();
        _points.Clear();
        _currentPoint = Vector2.Zero;
        _subpathStart = Vector2.Zero;
        _subpathOpen = false;
        return this;
    }

    /// <summary>Creates an immutable path from the verbs and points added so far; the builder is not changed.</summary>
    /// <returns>A new path, or <see cref="Path.Empty"/> when there is nothing to draw. A trailing <see cref="PathVerb.MoveTo"/> is left out.</returns>
    public Path ToPath()
    {
        ReadOnlySpan<PathVerb> verbs = CollectionsMarshal.AsSpan(_verbs);
        ReadOnlySpan<Vector2> points = CollectionsMarshal.AsSpan(_points);
        if (!verbs.IsEmpty && verbs[^1] == PathVerb.MoveTo)
        {
            verbs = verbs[..^1];
            points = points[..^1];
        }

        if (verbs.IsEmpty)
        {
            return Path.Empty;
        }

        int subpaths = MemoryMarshal.AsBytes(verbs).Count((byte)PathVerb.MoveTo);
        return new Path(verbs.ToArray(), points.ToArray(), subpaths);
    }

    private static void ThrowIfNotFinite(float value, string parameterName)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{parameterName} is {value}; arc parameters must be finite (FR-DLS-013)."), parameterName);
        }
    }

    // Continues the subpath with a line to the start of an arc given by its center, or starts the subpath there.
    private void ConnectToArcStart(Vector2 startPoint)
    {
        if (!_subpathOpen)
        {
            MoveTo(startPoint);
        }
        else if (!Tolerance.NearlyEqual(_currentPoint.X, startPoint.X) || !Tolerance.NearlyEqual(_currentPoint.Y, startPoint.Y))
        {
            LineTo(startPoint);
        }
    }

    // Adds the cubic segments of an arc; the last end point is replaced by lastPoint when snapLast is set.
    private void AddArcCubics(in ArcEllipse ellipse, double startRadians, double sweepRadians, bool snapLast, Vector2 lastPoint)
    {
        Span<Vector2> points = stackalloc Vector2[3 * ArcConverter.MaxSegments];
        int count = ArcConverter.WriteCubics(ellipse, startRadians, sweepRadians, points);
        if (snapLast && count > 0)
        {
            points[(3 * count) - 1] = lastPoint;
        }

        for (int i = 0; i < count; i++)
        {
            CubicTo(points[3 * i], points[(3 * i) + 1], points[(3 * i) + 2]);
        }
    }

    private static void ThrowIfNotFinite(Vector2 point, string parameterName)
    {
        if (!float.IsFinite(point.X))
        {
            throw new ArgumentException(NotFiniteMessage(parameterName, "X", point.X), parameterName);
        }

        if (!float.IsFinite(point.Y))
        {
            throw new ArgumentException(NotFiniteMessage(parameterName, "Y", point.Y), parameterName);
        }
    }

    private static string NotFiniteMessage(string parameterName, string component, float value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{parameterName}.{component} is {value}; path coordinates must be finite (FR-DLS-013).");
    }

    // Starts a subpath for a drawing verb when none is open: at the start of the subpath closed last, or at the origin.
    private void BeginSegment()
    {
        if (!_subpathOpen)
        {
            _verbs.Add(PathVerb.MoveTo);
            _points.Add(_currentPoint);
            _subpathStart = _currentPoint;
            _subpathOpen = true;
        }
    }
}
