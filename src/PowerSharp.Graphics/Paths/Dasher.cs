// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Describes one dash in the output of <see cref="Dasher"/>: a polyline of consecutive points of the point buffer, plus which of
/// its ends are original subpath ends.
/// </summary>
/// <param name="Start">The index of the dash's first point, counted from the first point that the call wrote.</param>
/// <param name="Count">The number of points of the dash. At least 2, except for the single point of a zero-length subpath that starts inside a dash.</param>
/// <param name="IsClosed">
/// Whether the dash is a whole closed subpath that lies inside one dash: its last point joins back to its first, there is no
/// end, and <see cref="StartIsSubpathEnd"/> and <see cref="EndIsSubpathEnd"/> are <see langword="false"/>.
/// </param>
/// <param name="StartIsSubpathEnd">Whether the first point is the start of an open subpath, so that the stroker caps it even when <see cref="StrokeStyle.CapsOnDashes"/> is <see langword="false"/>.</param>
/// <param name="EndIsSubpathEnd">Whether the last point is the end of an open subpath, so that the stroker caps it even when <see cref="StrokeStyle.CapsOnDashes"/> is <see langword="false"/>.</param>
public readonly record struct DashRun(int Start, int Count, bool IsClosed, bool StartIsSubpathEnd, bool EndIsSubpathEnd)
{
    /// <summary>Tells whether the stroker puts a cap on the first point of the dash.</summary>
    /// <param name="capsOnDashes">The <see cref="StrokeStyle.CapsOnDashes"/> value of the style being stroked.</param>
    /// <returns><see langword="true"/> when <paramref name="capsOnDashes"/> is <see langword="true"/> or the point is an original subpath end; always <see langword="false"/> for a closed dash.</returns>
    public bool HasStartCap(bool capsOnDashes)
    {
        return !IsClosed && (capsOnDashes || StartIsSubpathEnd);
    }

    /// <summary>Tells whether the stroker puts a cap on the last point of the dash.</summary>
    /// <param name="capsOnDashes">The <see cref="StrokeStyle.CapsOnDashes"/> value of the style being stroked.</param>
    /// <returns><see langword="true"/> when <paramref name="capsOnDashes"/> is <see langword="true"/> or the point is an original subpath end; always <see langword="false"/> for a closed dash.</returns>
    public bool HasEndCap(bool capsOnDashes)
    {
        return !IsClosed && (capsOnDashes || EndIsSubpathEnd);
    }
}

/// <summary>
/// Splits flattened subpaths into dashes by walking arc length along the centerline (spec 03 sections 4.4 and 6.3,
/// FR-DLS-027, NFR-DLS-003, TR-DLS-003).
/// </summary>
/// <remarks>
/// <para>
/// <b>Pattern.</b> The dash array alternates dash and gap lengths and starts with a dash. Arc length is measured in the space of
/// the points, along the flattened centerline. Every subpath restarts the pattern at <c>offset</c> taken modulo the pattern
/// length, with negative offsets counted backwards from the end of the pattern (an offset of −1 with the pattern [4, 2] starts
/// 5 units into it, one unit before the end of the gap). Dash lengths are user-space lengths, so flatten a path in user space,
/// with <see cref="Flattener.UserSpaceTolerance(Matrix3x2, float)"/> as tolerance when the target space is transformed, and
/// transform the dashes afterwards.
/// </para>
/// <para>
/// <b>Joins.</b> A dash that crosses a vertex keeps the vertex as an interior point, so the stroker joins it. The closing
/// segment of a closed subpath is part of the walk: the pattern continues across it, and when the walk ends inside a dash that
/// began inside a dash at the subpath's start point, the two are one dash that passes through the start point, emitted as the
/// last dash of the subpath. A closed subpath that lies inside a single dash is returned as one closed run (no ends).
/// </para>
/// <para>
/// <b>Ends and caps.</b> A <see cref="DashRun"/> marks which of its ends are the start and end of an open subpath. The
/// stroker caps every dash end when <see cref="StrokeStyle.CapsOnDashes"/> is <see langword="true"/> and only those original
/// ends otherwise (<see cref="DashRun.HasStartCap(bool)"/>, <see cref="DashRun.HasEndCap(bool)"/>). A dash that ends exactly at
/// the end of an open subpath (a boundary that coincides with the end) counts as ending at the original end; a gap that ends
/// exactly there starts no dash.
/// </para>
/// <para>
/// <b>Zero length.</b> A dash is never zero length except in one case: a subpath whose points all coincide (a zero-length
/// subpath, which strokes draw caps for) yields one single-point run with both ends original when the pattern is inside a
/// dash at the offset, and nothing when it is inside a gap.
/// </para>
/// <para>
/// <b>Limit.</b> A subpath that would split into more than <see cref="MaxDashesPerSubpath"/> dashes (a dash pattern much finer
/// than the path is long) is returned undashed, as one solid run, instead of exhausting memory.
/// </para>
/// <para>
/// <b>Determinism.</b> Arc length, the pattern phase and the dash end points are computed in <see cref="double"/> with
/// correctly rounded <c>+ − × ÷</c> and <see cref="Math.Sqrt(double)"/> in a fixed order and converted to <see cref="float"/>
/// once per coordinate, so the output is bit-identical on every platform. Vertices are copied unchanged; only the points where
/// a dash starts or ends inside a segment are computed.
/// </para>
/// <para>
/// <b>Allocation.</b> The methods write to caller-supplied <see cref="IBufferWriter{T}"/> instances and reuse per-thread scratch
/// buffers, so a call allocates nothing after warm-up (NFR-DLS-003).
/// </para>
/// </remarks>
public static class Dasher
{
    /// <summary>The largest number of dashes one subpath is split into; a finer split returns the subpath solid.</summary>
    public const int MaxDashesPerSubpath = 1_000_000;

    /// <summary>The number of dashes up to which a subpath keeps all its dashes under a clip: their outlines are small, and a whole outline can be used again at another place of the page.</summary>
    internal const int MinDashesToClip = 1024;

    /// <summary>Flattens a path in its own space and splits every subpath into dashes.</summary>
    /// <param name="path">The path to dash.</param>
    /// <param name="dashArray">Alternating dash and gap lengths in the path's space, starting with a dash: an even number of positive finite entries, or empty for a solid result.</param>
    /// <param name="offset">The distance into the pattern at which every subpath starts; any finite value, negative values included.</param>
    /// <param name="tolerance">The flattening tolerance in the path's space (see <see cref="Flattener"/>); it must be positive and finite.</param>
    /// <param name="points">Receives the points of all dashes in drawing order.</param>
    /// <param name="dashes">Receives one <see cref="DashRun"/> per dash, in drawing order.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="dashArray"/> has an odd number of entries, an entry that is not positive and finite or a total that is not finite, or <paramref name="offset"/> is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static void Dash(Path path, ReadOnlySpan<float> dashArray, float offset, float tolerance, IBufferWriter<Vector2> points, IBufferWriter<DashRun> dashes)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(dashes);
        double period = ValidatePattern(dashArray, offset);

        ArrayBufferWriter<Vector2> flatPoints = PathScratch.RentPoints();
        ArrayBufferWriter<FlatSubpath> flatSubpaths = PathScratch.RentSubpaths();
        try
        {
            Flattener.Flatten(path, tolerance, flatPoints, flatSubpaths);
            _ = DashCore(flatPoints.WrittenSpan, flatSubpaths.WrittenSpan, dashArray, period, offset, null, points, dashes);
        }
        finally
        {
            PathScratch.ReturnPoints(flatPoints);
            PathScratch.ReturnSubpaths(flatSubpaths);
        }
    }

    /// <summary>Flattens a path in its own space and splits every subpath into dashes by the dash pattern of a stroke style.</summary>
    /// <param name="path">The path to dash.</param>
    /// <param name="style">The style whose <see cref="StrokeStyle.DashArray"/> and <see cref="StrokeStyle.DashOffset"/> are used.</param>
    /// <param name="tolerance">The flattening tolerance in the path's space; it must be positive and finite.</param>
    /// <param name="points">Receives the points of all dashes in drawing order.</param>
    /// <param name="dashes">Receives one <see cref="DashRun"/> per dash, in drawing order.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static void Dash(Path path, StrokeStyle style, float tolerance, IBufferWriter<Vector2> points, IBufferWriter<DashRun> dashes)
    {
        ArgumentNullException.ThrowIfNull(style);
        Dash(path, style.DashArray, style.DashOffset, tolerance, points, dashes);
    }

    /// <summary>Splits already flattened subpaths into dashes.</summary>
    /// <param name="flatPoints">The points of all subpaths, as <see cref="Flattener"/> writes them.</param>
    /// <param name="subpaths">The subpaths, as ranges of <paramref name="flatPoints"/>; a closed subpath's closing segment is implied.</param>
    /// <param name="dashArray">Alternating dash and gap lengths in the space of the points, starting with a dash: an even number of positive finite entries, or empty for a solid result.</param>
    /// <param name="offset">The distance into the pattern at which every subpath starts; any finite value, negative values included.</param>
    /// <param name="points">Receives the points of all dashes in drawing order.</param>
    /// <param name="dashes">Receives one <see cref="DashRun"/> per dash, in drawing order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> or <paramref name="dashes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="dashArray"/> has an odd number of entries, an entry that is not positive and finite or a total that is not finite, <paramref name="offset"/> is not finite, or a subpath range is empty or outside <paramref name="flatPoints"/>.</exception>
    public static void Dash(ReadOnlySpan<Vector2> flatPoints, ReadOnlySpan<FlatSubpath> subpaths, ReadOnlySpan<float> dashArray, float offset, IBufferWriter<Vector2> points, IBufferWriter<DashRun> dashes)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(dashes);
        double period = ValidatePattern(dashArray, offset);
        _ = DashCore(flatPoints, subpaths, dashArray, period, offset, null, points, dashes);
    }

    /// <summary>
    /// Dashes flattened polylines and leaves out, of each one with more than <see cref="MinDashesToClip"/> dashes, the dashes that lie outside a rectangle. The dashes
    /// that are kept are those of the call without a rectangle, point for point.
    /// </summary>
    /// <param name="flatPoints">The points of all polylines.</param>
    /// <param name="subpaths">The polylines, as ranges of <paramref name="flatPoints"/>.</param>
    /// <param name="dashArray">The dash pattern.</param>
    /// <param name="offset">The dash offset.</param>
    /// <param name="clip">The rectangle, grown by the reach of the stroke; <see langword="null"/> to keep every dash.</param>
    /// <param name="points">Receives the points of the dashes.</param>
    /// <param name="dashes">Receives the dashes.</param>
    /// <returns><see langword="true"/> when a dash was left out.</returns>
    /// <exception cref="ArgumentException">The pattern, the offset or a range is invalid.</exception>
    internal static bool Dash(ReadOnlySpan<Vector2> flatPoints, ReadOnlySpan<FlatSubpath> subpaths, ReadOnlySpan<float> dashArray, float offset, DashClip? clip, IBufferWriter<Vector2> points, IBufferWriter<DashRun> dashes)
    {
        double period = ValidatePattern(dashArray, offset);
        return DashCore(flatPoints, subpaths, dashArray, period, offset, clip, points, dashes);
    }

    private static double ValidatePattern(ReadOnlySpan<float> dashArray, float offset)
    {
        if (!float.IsFinite(offset))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"DashOffset is {offset}; it must be finite (FR-DLS-013)."), nameof(offset));
        }

        if (dashArray.Length % 2 != 0)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"DashArray has {dashArray.Length} entries; a dash array must have an even number of entries (FR-DLS-013)."),
                nameof(dashArray));
        }

        double period = 0.0;
        for (int i = 0; i < dashArray.Length; i++)
        {
            float entry = dashArray[i];
            if (!float.IsFinite(entry) || entry <= 0f)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"DashArray[{i}] is {entry}; it must be a finite value greater than 0 (FR-DLS-013)."),
                    nameof(dashArray));
            }

            period += entry;
        }

        if (!double.IsFinite(period))
        {
            throw new ArgumentException("The sum of DashArray is not finite (FR-DLS-013).", nameof(dashArray));
        }

        return period;
    }

    private static bool DashCore(
        ReadOnlySpan<Vector2> flatPoints,
        ReadOnlySpan<FlatSubpath> subpaths,
        ReadOnlySpan<float> pattern,
        double period,
        float offset,
        DashClip? clip,
        IBufferWriter<Vector2> points,
        IBufferWriter<DashRun> dashes)
    {
        foreach (FlatSubpath subpath in subpaths)
        {
            if (subpath.Count < 1 || subpath.Start < 0 || subpath.Start > flatPoints.Length - subpath.Count)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"A subpath (Start {subpath.Start}, Count {subpath.Count}) is empty or lies outside the {flatPoints.Length} points."),
                    nameof(subpaths));
            }
        }

        ArrayBufferWriter<Vector2> head = PathScratch.RentHead();
        ArrayBufferWriter<Vector2>? held = clip is null ? null : PathScratch.RentDash();
        try
        {
            var walker = new Walker(pattern, period, Phase(offset, period), points, dashes, head, clip.GetValueOrDefault(), held);
            foreach (FlatSubpath subpath in subpaths)
            {
                walker.DashSubpath(flatPoints.Slice(subpath.Start, subpath.Count), subpath.IsClosed);
            }

            return walker.HasLeftOut;
        }
        finally
        {
            PathScratch.ReturnHead(head);
            if (held is not null)
            {
                PathScratch.ReturnDash(held);
            }
        }
    }

    private static double SegmentLength(ReadOnlySpan<Vector2> pts, int index)
    {
        Vector2 a = pts[index];
        Vector2 b = pts[index + 1 == pts.Length ? 0 : index + 1];
        double dx = (double)b.X - a.X;
        double dy = (double)b.Y - a.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        return double.IsFinite(length) ? length : 0.0;
    }


    // The offset taken modulo the pattern length, in [0, period); 0 for a solid stroke.
    private static double Phase(float offset, double period)
    {
        if (!(period > 0.0))
        {
            return 0.0;
        }

        double phase = offset % period;
        if (phase < 0.0)
        {
            phase += period;
        }

        return phase >= period ? 0.0 : phase;
    }

    private ref struct Walker
    {
        private readonly ReadOnlySpan<float> _pattern;
        private readonly double _period;
        private readonly double _phase;
        private readonly IBufferWriter<Vector2>? _points;
        private readonly IBufferWriter<DashRun>? _runs;
        private readonly ArrayBufferWriter<Vector2>? _head;

        // Under a clip the points of a dash wait in _held until the dash ends and its bounds are known; _clipping says so for the current subpath.
        private readonly DashClip _clip;
        private readonly ArrayBufferWriter<Vector2>? _held;
        private bool _clipping;

        // The number of points written to _points so far in this call.
        private int _written;

        // The pattern position.
        private int _index;
        private double _remaining;
        private bool _on;

        // The dash being built; its first point waits in _pending until the dash has a second point, so that a dash that
        // would be a single point is dropped.
        private bool _inDash;
        private bool _hasPending;
        private Vector2 _pending;
        private int _runStart;
        private int _runCount;
        private bool _runStartIsEnd;

        // The dash that starts at the start point of a subpath when the pattern is on there. In the main pass of a subpath
        // whose last dash continues into it, its points go to _head instead of _points.
        private bool _firstDashPending;
        private bool _firstDashEnded;
        private bool _firstDashEndedBeforeEnd;
        private bool _toHead;
        private bool _headDone;
        private bool _openAtEnd;

        internal Walker(ReadOnlySpan<float> pattern, double period, double phase, IBufferWriter<Vector2>? points, IBufferWriter<DashRun>? runs, ArrayBufferWriter<Vector2>? head, DashClip clip, ArrayBufferWriter<Vector2>? held)
        {
            _pattern = pattern;
            _period = period;
            _phase = phase;
            _points = points;
            _runs = runs;
            _head = head;
            _clip = clip;
            _held = held;
            _clipping = false;
            HasLeftOut = false;
            _written = 0;
            _index = 0;
            _remaining = 0.0;
            _on = false;
            _inDash = false;
            _hasPending = false;
            _pending = default;
            _runStart = 0;
            _runCount = 0;
            _runStartIsEnd = false;
            _firstDashPending = false;
            _firstDashEnded = false;
            _firstDashEndedBeforeEnd = false;
            _toHead = false;
            _headDone = false;
            _openAtEnd = false;
        }

        // Whether a dash was left out because it lies outside the clip.
        internal bool HasLeftOut { get; private set; }

        internal void DashSubpath(ReadOnlySpan<Vector2> pts, bool closed)
        {
            int n = pts.Length;
            int segments = closed ? n : n - 1;

            // The total length and the last segment that has a length.
            double total = 0.0;
            int lastSegment = -1;
            for (int k = 0; k < segments; k++)
            {
                double length = SegmentLength(pts, k);
                if (length > 0.0)
                {
                    total += length;
                    lastSegment = k;
                }
            }

            double dashes = _pattern.Length == 0 ? 0.0 : total / _period * (_pattern.Length / 2.0);
            _clipping = false;
            if (_pattern.Length == 0 || dashes > MaxDashesPerSubpath)
            {
                EmitSolid(pts, closed);
                return;
            }

            if (lastSegment < 0)
            {
                // A zero-length subpath: a single point, drawn when the pattern is inside a dash there.
                InitPattern();
                if (_on)
                {
                    WritePoint(pts[0]);
                    EmitRun(new DashRun(_written - 1, 1, false, true, true));
                }

                return;
            }

            _clipping = _held is not null && dashes > MinDashesToClip;
            bool mergeHead = false;
            InitPattern();
            if (closed && _on)
            {
                // A counting pass finds out whether the first dash ends before the walk does and whether the walk then ends
                // inside a dash, which continues into the first dash.
                var probe = new Walker(_pattern, _period, _phase, null, null, null, default, null);
                probe.Walk(pts, closed: true, lastSegment, mergeHead: false);
                if (!probe._firstDashEndedBeforeEnd)
                {
                    // The whole closed subpath is inside one dash.
                    for (int i = 0; i < n; i++)
                    {
                        WritePoint(pts[i]);
                    }

                    EmitRun(new DashRun(_written - n, n, true, false, false));
                    return;
                }

                mergeHead = probe._openAtEnd;
            }

            Walk(pts, closed, lastSegment, mergeHead);
        }

        private void Walk(ReadOnlySpan<Vector2> pts, bool closed, int lastSegment, bool mergeHead)
        {
            int n = pts.Length;
            int segments = closed ? n : n - 1;

            InitPattern();
            _inDash = false;
            _hasPending = false;
            _firstDashEnded = false;
            _headDone = false;
            _toHead = mergeHead;
            _firstDashPending = _on;
            if (mergeHead)
            {
                _head!.ResetWrittenCount();
            }

            if (_on)
            {
                BeginDash(pts[0], !closed);
            }

            for (int k = 0; k < segments; k++)
            {
                double length = SegmentLength(pts, k);
                if (!(length > 0.0))
                {
                    continue;
                }

                Vector2 a = pts[k];
                Vector2 b = pts[k + 1 == n ? 0 : k + 1];
                double dx = (double)b.X - a.X;
                double dy = (double)b.Y - a.Y;
                bool last = k == lastSegment;
                double t = 0.0;
                while (true)
                {
                    double left = length - t;
                    if (_remaining < left)
                    {
                        // The pattern element ends inside the segment.
                        t += _remaining;
                        double u = t / length;
                        var q = new Vector2((float)(a.X + (dx * u)), (float)(a.Y + (dy * u)));
                        if (_on)
                        {
                            Add(q);
                            EndDash(false);
                        }
                        else
                        {
                            BeginDash(q, false);
                        }

                        Advance();
                    }
                    else
                    {
                        // The segment ends inside the pattern element, or exactly where it ends.
                        _remaining -= left;
                        if (_on)
                        {
                            Add(b);
                        }

                        if (_remaining == 0.0)
                        {
                            if (_on)
                            {
                                EndDash(!closed && last);
                            }
                            else if (!last)
                            {
                                BeginDash(b, false);
                            }

                            Advance();
                        }

                        break;
                    }
                }
            }

            _firstDashEndedBeforeEnd = _firstDashEnded;
            _openAtEnd = _inDash;
            if (_inDash)
            {
                if (mergeHead && _headDone)
                {
                    // The dash that reaches the start point continues into the first dash, which is held in _head.
                    ReadOnlySpan<Vector2> head = _head!.WrittenSpan;
                    for (int i = 1; i < head.Length; i++)
                    {
                        Add(head[i]);
                    }

                    EndDash(false);
                }
                else
                {
                    EndDash(!closed);
                }
            }
        }

        private void InitPattern()
        {
            int index = 0;
            double rest = _phase;
            while (index < _pattern.Length && rest >= _pattern[index])
            {
                rest -= _pattern[index];
                index++;
            }

            if (index == _pattern.Length)
            {
                index = 0;
                rest = 0.0;
            }

            _index = index;
            _remaining = _pattern[index] - rest;
            _on = (index & 1) == 0;
        }

        private void Advance()
        {
            _index = _index + 1 == _pattern.Length ? 0 : _index + 1;
            _on = (_index & 1) == 0;
            _remaining = _pattern[_index];
        }

        private void BeginDash(Vector2 point, bool startIsSubpathEnd)
        {
            _inDash = true;
            _pending = point;
            _hasPending = true;
            _runCount = 0;
            _runStart = _written;
            _runStartIsEnd = startIsSubpathEnd;
        }

        private void Add(Vector2 point)
        {
            if (_hasPending)
            {
                _hasPending = false;
                WriteDashPoint(_pending);
            }

            WriteDashPoint(point);
        }

        private void EndDash(bool endIsSubpathEnd)
        {
            _inDash = false;
            bool first = _firstDashPending;
            _firstDashPending = false;
            if (first)
            {
                _firstDashEnded = true;
                if (_toHead)
                {
                    _toHead = false;
                    _headDone = true;
                    return;
                }
            }

            if (_hasPending)
            {
                // A dash that never got a second point has no length; drop it.
                _hasPending = false;
                return;
            }

            EmitRun(new DashRun(_runStart, _runCount, false, _runStartIsEnd, endIsSubpathEnd));
        }

        private void WriteDashPoint(Vector2 point)
        {
            if (_toHead)
            {
                if (_head is not null)
                {
                    _head.GetSpan(1)[0] = point;
                    _head.Advance(1);
                }
            }
            else
            {
                WritePoint(point);
            }

            _runCount++;
        }

        private void WritePoint(Vector2 point)
        {
            if (_clipping)
            {
                _held!.GetSpan(1)[0] = point;
                _held.Advance(1);
            }
            else if (_points is not null)
            {
                _points.GetSpan(1)[0] = point;
                _points.Advance(1);
            }

            _written++;
        }

        private void EmitRun(DashRun run)
        {
            if (_clipping)
            {
                // Every point since the last run belongs to this one.
                ReadOnlySpan<Vector2> held = _held!.WrittenSpan;
                bool outside = _clip.IsOutside(held);
                if (!outside)
                {
                    _points!.Write(held);
                }

                _held.ResetWrittenCount();
                if (outside)
                {
                    _written -= run.Count;
                    HasLeftOut = true;
                    return;
                }
            }

            if (_runs is not null)
            {
                _runs.GetSpan(1)[0] = run;
                _runs.Advance(1);
            }
        }

        private void EmitSolid(ReadOnlySpan<Vector2> pts, bool closed)
        {
            int n = pts.Length;
            for (int i = 0; i < n; i++)
            {
                WritePoint(pts[i]);
            }

            bool ring = closed && n >= 2;
            EmitRun(new DashRun(_written - n, n, ring, !ring, !ring));
        }
    }
}
