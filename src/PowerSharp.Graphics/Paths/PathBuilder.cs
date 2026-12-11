// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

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
