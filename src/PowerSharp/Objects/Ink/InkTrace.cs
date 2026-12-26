// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Primitives;

namespace PowerSharp.Objects;

/// <summary>
/// One sample of an ink trace (W3C InkML §3.2, the channels X, Y, F and T; spec 15 FR-MED-181, FR-MED-183): a position, and
/// where the device reported them, a pressure and a time. Immutable (IR-MED-006).
/// </summary>
/// <param name="X">The horizontal position in content-part local coordinates (EMU, after the canvas transform of the context).</param>
/// <param name="Y">The vertical position in content-part local coordinates.</param>
/// <param name="Pressure">The pen pressure (channel F) as the device reported it, not negative and finite; <see langword="null"/> when the trace has no pressure channel.</param>
/// <param name="Time">The time of the sample (channel T) relative to the start of the trace; <see langword="null"/> when the trace has no time channel.</param>
public readonly record struct InkPoint(Length X, Length Y, float? Pressure, TimeSpan? Time);

/// <summary>
/// A stroke of ink (W3C InkML §3.1, <c>inkml:trace</c>; spec 15 FR-MED-181): a brush and the points the pen passed through, in
/// document order. Immutable (IR-MED-006): the point list is copied when the trace is made and can not be changed.
/// </summary>
/// <remarks>
/// Equality is by value: two traces are equal when their ID, brush, timing and points are equal in order. A trace that is held by
/// an <see cref="InkShape"/> is replaced, not edited, when its brush changes (<see cref="InkShape.SetBrush"/>).
/// </remarks>
/// <param name="Id">The InkML <c>xml:id</c> of the trace, or <see langword="null"/> when it has none.</param>
/// <param name="Brush">The brush the trace is drawn with; never <see langword="null"/>.</param>
/// <param name="Points">The points of the trace; at least one, copied and read-only.</param>
/// <param name="Start">The start of the trace on the time line of the ink (<c>timeOffset</c> in InkML), or <see langword="null"/> when it is not timed.</param>
/// <param name="Duration">The duration of the trace, or <see langword="null"/> when it is not timed; not negative.</param>
/// <exception cref="ArgumentNullException"><paramref name="Brush"/> or <paramref name="Points"/> is <see langword="null"/>.</exception>
/// <exception cref="ArgumentException"><paramref name="Points"/> is empty, or the pressure of a point is negative, infinite or not a number.</exception>
/// <exception cref="ArgumentOutOfRangeException"><paramref name="Duration"/> is negative.</exception>
public sealed record InkTrace(string? Id, InkBrush Brush, IReadOnlyList<InkPoint> Points, TimeSpan? Start, TimeSpan? Duration)
{
    private readonly InkBrush _brush = RequireBrush(Brush);
    private readonly ReadOnlyCollection<InkPoint> _points = Snapshot(Points, nameof(Points));
    private readonly TimeSpan? _duration = RequireDuration(Duration, nameof(Duration));

    /// <summary>Gets the brush the trace is drawn with; never <see langword="null"/>.</summary>
    /// <remarks>Maps to <c>inkml:trace@brushRef</c> (W3C InkML).</remarks>
    public InkBrush Brush
    {
        get => _brush;
        init => _brush = RequireBrush(value);
    }

    /// <summary>Gets the points of the trace in order; at least one, read-only.</summary>
    /// <remarks>Maps to <c>inkml:trace</c> (W3C InkML).</remarks>
    public IReadOnlyList<InkPoint> Points
    {
        get => _points;
        init => _points = Snapshot(value, nameof(Points));
    }

    /// <summary>Gets the duration of the trace, or <see langword="null"/> when it is not timed; not negative.</summary>
    /// <remarks>Maps to <c>inkml:trace@duration</c> (W3C InkML).</remarks>
    public TimeSpan? Duration
    {
        get => _duration;
        init => _duration = RequireDuration(value, nameof(Duration));
    }

    /// <summary>Determines whether another trace has the same ID, brush, timing and points in the same order.</summary>
    /// <param name="other">The trace to compare with.</param>
    /// <returns><see langword="true"/> when the traces are equal.</returns>
    public bool Equals(InkTrace? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (!string.Equals(Id, other.Id, StringComparison.Ordinal)
            || !_brush.Equals(other._brush)
            || Start != other.Start
            || _duration != other._duration
            || _points.Count != other._points.Count)
        {
            return false;
        }

        for (int i = 0; i < _points.Count; i++)
        {
            if (!_points[i].Equals(other._points[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns a hash code that agrees with <see cref="Equals(InkTrace)"/>: it combines the ID, brush, timing, and the count and ends of the points.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(Id, _brush, Start, _duration, _points.Count, _points[0], _points[^1]);
    }

    private static InkBrush RequireBrush(InkBrush? brush)
    {
        ArgumentNullException.ThrowIfNull(brush);
        return brush;
    }

    private static TimeSpan? RequireDuration(TimeSpan? duration, string paramName)
    {
        if (duration is { } value && value < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "A trace duration is not negative.");
        }

        return duration;
    }

    private static ReadOnlyCollection<InkPoint> Snapshot(IReadOnlyList<InkPoint>? points, string paramName)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points is InkPointList own)
        {
            return own;
        }

        int count = points.Count;
        if (count == 0)
        {
            throw new ArgumentException("A trace has at least one point.", paramName);
        }

        var copy = new InkPoint[count];
        for (int i = 0; i < copy.Length; i++)
        {
            InkPoint point = points[i];
            if (point.Pressure is { } pressure && (!float.IsFinite(pressure) || pressure < 0f))
            {
                throw new ArgumentException("The pressure of a point is finite and not negative; point " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " is not.", paramName);
            }

            copy[i] = point;
        }

        return new InkPointList(copy);
    }

    // The list a trace holds: marks a copy this library made, so that a trace made from another trace's points does not copy again.
    private sealed class InkPointList : ReadOnlyCollection<InkPoint>
    {
        internal InkPointList(InkPoint[] points)
            : base(points)
        {
        }
    }
}
