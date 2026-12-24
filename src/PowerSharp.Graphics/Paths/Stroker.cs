// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Turns a stroked path into an outline that fills with the <see cref="FillRule.NonZero"/> rule (spec 03 sections 4.4 and 6.3,
/// FR-DLS-026, FR-DLS-021, NFR-DLS-003, TR-DLS-003): the centerline offset by half the width on both sides, with joins, caps
/// and the miter-limit fallback of <see cref="StrokeStyle"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Outline.</b> The centerline is flattened at half the tolerance and every polyline is offset by w/2 on both sides. An
/// open polyline becomes one closed contour: one side forward, the end cap, the other side backward, the start cap. A closed
/// polyline becomes two closed contours, one per side, joined at every vertex including its start point, without caps. The
/// outline is made of straight segments only; every contour is closed.
/// </para>
/// <para>
/// <b>Nonzero fill.</b> As a sum of edges, each output contour equals a set of pieces that all wind the same way: one rectangle
/// per segment, one wedge per join on the outer side of a turn, and the caps. On the inner side of a turn the outline goes
/// through the intersection of the two offset lines when it lies within both segments, and through the centerline vertex
/// (a pivot) otherwise. Because every piece has the same orientation, the winding number is non-zero exactly on the union
/// of the pieces, so filling with <see cref="FillRule.NonZero"/> draws the stroke however the path overlaps itself; the even-odd
/// rule does not.
/// </para>
/// <para>
/// <b>Joins.</b> At a vertex where the path has a corner, <see cref="StrokeJoin.Miter"/> extends the two outer offset lines to
/// their intersection, unless 1/sin(θ/2) exceeds <see cref="StrokeStyle.MiterLimit"/> (θ the angle between the segments),
/// where it falls back to <see cref="StrokeJoin.Bevel"/>; <see cref="StrokeJoin.Round"/> adds a circular arc of radius w/2;
/// <see cref="StrokeJoin.Bevel"/> connects the two offset ends with a straight line. Vertices that flattening adds inside a
/// curve, and segment boundaries where the tangent is continuous within the tolerance, are not corners: they get a round join,
/// which makes the outline the offset of the curve itself, within the tolerance however wide the stroke (FR-DLS-026).
/// </para>
/// <para>
/// <b>Caps.</b> <see cref="StrokeCap.Flat"/> ends the stroke at the end point, <see cref="StrokeCap.Square"/> extends it by
/// w/2 and <see cref="StrokeCap.Round"/> adds a half disk of radius w/2. A zero-length subpath (all its points coincide, open
/// or closed) draws a disk of radius w/2 with round caps, an axis-aligned square of side w with square caps, and nothing with
/// flat caps (FR-DLS-022).
/// </para>
/// <para>
/// <b>Dashes.</b> A dashed style is split into dashes by <see cref="Dasher"/> along the flattened centerline first; every dash
/// is stroked as an open polyline (or as a closed one when a whole closed subpath lies inside one dash), capped at both ends
/// when <see cref="StrokeStyle.CapsOnDashes"/> is <see langword="true"/> and only at the original subpath ends otherwise.
/// </para>
/// <para>
/// <b>Space and tolerance.</b> Widths, dashes and the miter limit apply in the user space of the path; the outline is computed
/// there and mapped through the transform, so a non-uniform transform gives the elliptical pen that PDF and SVG specify. The
/// tolerance is a distance in target space (default <see cref="Flattener.DefaultTolerance"/>); it is converted to user space
/// with <see cref="Flattener.UserSpaceTolerance(Matrix3x2, float)"/>. Half of it goes to flattening the centerline and half to
/// the polygons that approximate round joins and caps, which are inscribed in their circles. Every outline point therefore
/// lies within the tolerance of the exact offset, and miter tips and square caps lie where the rules put them.
/// </para>
/// <para>
/// <b>Hairlines.</b> A width of 0 is a hairline, which backends draw one device pixel wide; it is never turned into an
/// outline, so the methods reject it (FR-DLS-028, <see cref="Hairline"/>).
/// </para>
/// <para>
/// <b>Determinism and allocation.</b> Offsets, joins and caps are computed in <see cref="double"/> with correctly rounded
/// <c>+ − × ÷</c> and <see cref="Math.Sqrt(double)"/> in a fixed order, without fused multiply-add or transcendental functions,
/// and converted to <see cref="float"/> once per point after the transform, so the outline is bit-identical on every platform.
/// The overloads that write to <see cref="IBufferWriter{T}"/> instances reuse per-thread scratch buffers and allocate nothing
/// after warm-up (NFR-DLS-003); the overloads that return a <see cref="Path"/> allocate only the path.
/// </para>
/// </remarks>
public static class Stroker
{
    /// <summary>Strokes a path in its own space.</summary>
    /// <param name="path">The path whose centerline is stroked.</param>
    /// <param name="style">The stroke style; its width must be positive.</param>
    /// <param name="tolerance">The largest accepted distance between the outline and the exact stroke boundary, in the space of the path; it must be positive and finite.</param>
    /// <returns>The outline, made of closed contours of straight segments, to be filled with <see cref="FillRule.NonZero"/>; <see cref="Path.Empty"/> when nothing is drawn.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="style"/> is a hairline (width 0), or the outline overflows the <see cref="float"/> range.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static Path Stroke(Path path, StrokeStyle style, float tolerance)
    {
        return Stroke(path, style, Matrix3x2.Identity, tolerance);
    }

    /// <summary>Strokes a path in its own (user) space and maps the outline into target space.</summary>
    /// <param name="path">The path whose centerline is stroked.</param>
    /// <param name="style">The stroke style, in user space; its width must be positive.</param>
    /// <param name="transform">The transform from user space to target space, in the row-vector convention of spec 03 section 3.</param>
    /// <param name="tolerance">The largest accepted distance between the outline and the exact stroke boundary, in target space; it must be positive and finite.</param>
    /// <returns>The target-space outline, made of closed contours of straight segments, to be filled with <see cref="FillRule.NonZero"/>; <see cref="Path.Empty"/> when nothing is drawn.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="style"/> is a hairline (width 0), <paramref name="transform"/> has a component that is not finite, or the outline overflows the <see cref="float"/> range.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static Path Stroke(Path path, StrokeStyle style, Matrix3x2 transform, float tolerance)
    {
        ArgumentNullException.ThrowIfNull(path);
        Validate(style, transform, tolerance);

        var scratch = StrokerScratch.Rent();
        try
        {
            ArrayBufferWriter<Vector2> points = scratch.OutlinePoints;
            ArrayBufferWriter<FlatSubpath> contours = scratch.OutlineContours;
            _ = StrokePathCore(path, style, transform, tolerance, null, points, contours, scratch);
            return ToPath(points.WrittenSpan, contours.WrittenSpan);
        }
        finally
        {
            StrokerScratch.Return(scratch);
        }
    }

    /// <summary>Strokes a path in its own (user) space and writes the target-space outline to caller-supplied buffers.</summary>
    /// <param name="path">The path whose centerline is stroked.</param>
    /// <param name="style">The stroke style, in user space; its width must be positive.</param>
    /// <param name="transform">The transform from user space to target space, in the row-vector convention of spec 03 section 3.</param>
    /// <param name="tolerance">The largest accepted distance between the outline and the exact stroke boundary, in target space; it must be positive and finite.</param>
    /// <param name="points">Receives the points of all contours in drawing order.</param>
    /// <param name="contours">Receives one <see cref="FlatSubpath"/> per contour, always closed and with at least three points, indexed from the first point this call wrote.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="style"/> is a hairline (width 0), <paramref name="transform"/> has a component that is not finite, or the outline overflows the <see cref="float"/> range (the buffers then hold a partial outline).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static void Stroke(Path path, StrokeStyle style, Matrix3x2 transform, float tolerance, IBufferWriter<Vector2> points, IBufferWriter<FlatSubpath> contours)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(contours);
        Validate(style, transform, tolerance);

        var scratch = StrokerScratch.Rent();
        try
        {
            _ = StrokePathCore(path, style, transform, tolerance, null, points, contours, scratch);
        }
        finally
        {
            StrokerScratch.Return(scratch);
        }
    }

    /// <summary>Strokes a path in its own space for a picture of a part of it, unless the stroke has more dashes there than a file can hold.</summary>
    /// <param name="path">The path whose centerline is stroked.</param>
    /// <param name="style">The stroke style; its width must be positive.</param>
    /// <param name="tolerance">The largest accepted distance between the outline and the exact stroke boundary.</param>
    /// <param name="clip">The rectangle that is seen, in the space of the path and without the reach of the stroke; <see langword="null"/> to keep every dash.</param>
    /// <param name="maxDashes">The largest number of dashes.</param>
    /// <param name="outline">The outline, to be filled with <see cref="FillRule.NonZero"/>; of a path with many dashes only the part that meets the rectangle.</param>
    /// <returns><see langword="false"/> when there are more dashes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="style"/> is a hairline, or the outline overflows the <see cref="float"/> range.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    internal static bool TryStrokeWithin(Path path, StrokeStyle style, float tolerance, DashClip? clip, int maxDashes, out Path outline)
    {
        ArgumentNullException.ThrowIfNull(path);
        Validate(style, Matrix3x2.Identity, tolerance);

        var scratch = StrokerScratch.Rent();
        try
        {
            ArrayBufferWriter<Vector2> points = scratch.OutlinePoints;
            ArrayBufferWriter<FlatSubpath> contours = scratch.OutlineContours;
            _ = StrokePathCore(path, style, Matrix3x2.Identity, tolerance, clip, points, contours, scratch, maxDashes);
            if (style.IsDashed && scratch.Dashes.WrittenCount > maxDashes)
            {
                outline = Path.Empty;
                return false;
            }

            outline = ToPath(points.WrittenSpan, contours.WrittenSpan);
            return true;
        }
        finally
        {
            StrokerScratch.Return(scratch);
        }
    }

    /// <summary>
    /// Strokes a path in its own space like <see cref="Stroke(Path, StrokeStyle, Matrix3x2, float, IBufferWriter{Vector2}, IBufferWriter{FlatSubpath})"/>, and leaves out the dashes of a long path
    /// that cannot reach a rectangle, so that the outline of a path much longer than the picture stays small (FR-RAS-381).
    /// </summary>
    /// <param name="path">The path whose centerline is stroked.</param>
    /// <param name="style">The stroke style; its width must be positive.</param>
    /// <param name="tolerance">The largest accepted distance between the outline and the exact stroke boundary.</param>
    /// <param name="clip">The rectangle that is drawn, in the space of the path and without the reach of the stroke; <see langword="null"/> to keep every dash.</param>
    /// <param name="points">Receives the points of all contours in drawing order.</param>
    /// <param name="contours">Receives one closed <see cref="FlatSubpath"/> per contour.</param>
    /// <returns><see langword="true"/> when a dash was left out, so that the outline holds only for this rectangle.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="style"/> is a hairline, or the outline overflows the <see cref="float"/> range.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    internal static bool StrokeWithin(Path path, StrokeStyle style, float tolerance, DashClip? clip, IBufferWriter<Vector2> points, IBufferWriter<FlatSubpath> contours)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(contours);
        Validate(style, Matrix3x2.Identity, tolerance);

        var scratch = StrokerScratch.Rent();
        try
        {
            return StrokePathCore(path, style, Matrix3x2.Identity, tolerance, clip, points, contours, scratch);
        }
        finally
        {
            StrokerScratch.Return(scratch);
        }
    }

    /// <summary>
    /// Strokes already flattened polylines, solid: the dash pattern of the style is not applied (use
    /// <see cref="StrokeDashes(ReadOnlySpan{Vector2}, ReadOnlySpan{DashRun}, StrokeStyle, Matrix3x2, float, IBufferWriter{Vector2}, IBufferWriter{FlatSubpath})"/>
    /// for the output of <see cref="Dasher"/>). Every vertex is a corner joined with the style's join.
    /// </summary>
    /// <param name="flatPoints">The user-space points of all polylines, as <see cref="Flattener"/> writes them.</param>
    /// <param name="subpaths">The polylines, as ranges of <paramref name="flatPoints"/>; a closed polyline's closing segment is implied. Open polylines are capped at both ends.</param>
    /// <param name="style">The stroke style, in user space; its width must be positive.</param>
    /// <param name="transform">The transform from user space to target space.</param>
    /// <param name="tolerance">The tolerance in target space; round joins and caps stay within half of it, the other half being for the flattening of the polylines, which <see cref="Stroke(Path, StrokeStyle, Matrix3x2, float)"/> does at half the tolerance. It must be positive and finite.</param>
    /// <param name="points">Receives the points of all contours in drawing order.</param>
    /// <param name="contours">Receives one closed <see cref="FlatSubpath"/> per contour, indexed from the first point this call wrote.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/>, <paramref name="points"/> or <paramref name="contours"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="style"/> is a hairline, <paramref name="transform"/> is not finite, a subpath range is empty or outside <paramref name="flatPoints"/>, or the outline overflows the <see cref="float"/> range.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static void StrokePolylines(
        ReadOnlySpan<Vector2> flatPoints,
        ReadOnlySpan<FlatSubpath> subpaths,
        StrokeStyle style,
        Matrix3x2 transform,
        float tolerance,
        IBufferWriter<Vector2> points,
        IBufferWriter<FlatSubpath> contours)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(contours);
        Validate(style, transform, tolerance);
        foreach (FlatSubpath subpath in subpaths)
        {
            ValidateRange(subpath.Start, subpath.Count, flatPoints.Length, nameof(subpaths));
        }

        var scratch = StrokerScratch.Rent();
        try
        {
            StrokeGeometry geometry = Geometry(style, transform, tolerance, out _);
            OutlineSink sink = scratch.Sink;
            sink.Begin(points, contours, transform);
            StrokeSubpaths(flatPoints, subpaths, style.Cap, geometry, default, sink, scratch);
            sink.End();
        }
        finally
        {
            StrokerScratch.Return(scratch);
        }
    }

    /// <summary>
    /// Strokes the dashes that <see cref="Dasher"/> produced: each dash is an open polyline capped where
    /// <see cref="DashRun.HasStartCap(bool)"/> and <see cref="DashRun.HasEndCap(bool)"/> say for the style's
    /// <see cref="StrokeStyle.CapsOnDashes"/>, or a closed polyline for a closed run. Every vertex is a corner joined with the
    /// style's join.
    /// </summary>
    /// <param name="dashPoints">The user-space points of all dashes.</param>
    /// <param name="dashes">The dashes, as ranges of <paramref name="dashPoints"/>.</param>
    /// <param name="style">The stroke style, in user space; its width must be positive. Its dash pattern is not applied again.</param>
    /// <param name="transform">The transform from user space to target space.</param>
    /// <param name="tolerance">The tolerance in target space; round joins and caps stay within half of it. It must be positive and finite.</param>
    /// <param name="points">Receives the points of all contours in drawing order.</param>
    /// <param name="contours">Receives one closed <see cref="FlatSubpath"/> per contour, indexed from the first point this call wrote.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/>, <paramref name="points"/> or <paramref name="contours"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="style"/> is a hairline, <paramref name="transform"/> is not finite, a dash range is empty or outside <paramref name="dashPoints"/>, or the outline overflows the <see cref="float"/> range.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static void StrokeDashes(
        ReadOnlySpan<Vector2> dashPoints,
        ReadOnlySpan<DashRun> dashes,
        StrokeStyle style,
        Matrix3x2 transform,
        float tolerance,
        IBufferWriter<Vector2> points,
        IBufferWriter<FlatSubpath> contours)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(contours);
        Validate(style, transform, tolerance);
        foreach (DashRun dash in dashes)
        {
            ValidateRange(dash.Start, dash.Count, dashPoints.Length, nameof(dashes));
        }

        var scratch = StrokerScratch.Rent();
        try
        {
            StrokeGeometry geometry = Geometry(style, transform, tolerance, out _);
            OutlineSink sink = scratch.Sink;
            sink.Begin(points, contours, transform);
            StrokeDashRuns(dashPoints, dashes, style, geometry, default, sink, scratch);
            sink.End();
        }
        finally
        {
            StrokerScratch.Return(scratch);
        }
    }

    private static void Validate(StrokeStyle style, Matrix3x2 transform, float tolerance)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (style.IsHairline)
        {
            throw new ArgumentException(
                "Width is 0, a hairline. Hairlines stay hairlines: backends draw them one device pixel wide and the stroker never turns them into outlines (FR-DLS-028).",
                nameof(style));
        }

        if (!(tolerance > 0f) || !float.IsFinite(tolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be positive and finite (FR-DLS-026).");
        }

        if (!float.IsFinite(transform.M11) || !float.IsFinite(transform.M12) || !float.IsFinite(transform.M21)
            || !float.IsFinite(transform.M22) || !float.IsFinite(transform.M31) || !float.IsFinite(transform.M32))
        {
            throw new ArgumentException("Transform has a component that is not finite (FR-DLS-013).", nameof(transform));
        }
    }

    private static void ValidateRange(int start, int count, int length, string parameter)
    {
        if (count < 1 || start < 0 || start > length - count)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A range (Start {start}, Count {count}) is empty or lies outside the {length} points."),
                parameter);
        }
    }

    // The user-space geometry of a stroke: half the width, the join, the miter limit and the tolerance for joins and caps,
    // which is half the user-space tolerance; the other half (returned) is for flattening the centerline.
    private static StrokeGeometry Geometry(StrokeStyle style, Matrix3x2 transform, float tolerance, out float flatteningTolerance)
    {
        float userTolerance = Flattener.UserSpaceTolerance(transform, tolerance);
        float half = userTolerance * 0.5f;
        if (!(half > 0f))
        {
            half = userTolerance;
        }

        flatteningTolerance = half;
        return new StrokeGeometry(style.Width * 0.5, style.Join, style.MiterLimit, half);
    }

    private static bool StrokePathCore(
        Path path,
        StrokeStyle style,
        Matrix3x2 transform,
        float tolerance,
        DashClip? clip,
        IBufferWriter<Vector2> points,
        IBufferWriter<FlatSubpath> contours,
        StrokerScratch scratch,
        int maxDashes = int.MaxValue)
    {
        StrokeGeometry geometry = Geometry(style, transform, tolerance, out float flatteningTolerance);
        ArrayBufferWriter<Vector2> centerline = scratch.Centerline;
        ArrayBufferWriter<FlatSubpath> subpaths = scratch.Subpaths;
        Flattener.Flatten(path, flatteningTolerance, centerline, subpaths);
        var corners = new CornerSet(StrokeCorners.Collect(path, geometry, scratch));

        OutlineSink sink = scratch.Sink;
        sink.Begin(points, contours, transform);
        bool leftOut = false;
        if (style.IsDashed)
        {
            ArrayBufferWriter<Vector2> dashPoints = scratch.DashPoints;
            ArrayBufferWriter<DashRun> dashes = scratch.Dashes;

            // The outline of a dash reaches half the width from its centerline, and further at a miter or at the corner of a square cap.
            DashClip? reached = clip?.Grow((geometry.HalfWidth * Math.Max(style.MiterLimit, 1.5)) + tolerance);
            leftOut = Dasher.Dash(centerline.WrittenSpan, subpaths.WrittenSpan, style.DashArray, style.DashOffset, reached, dashPoints, dashes);
            if (dashes.WrittenCount <= maxDashes)
            {
                StrokeDashRuns(dashPoints.WrittenSpan, dashes.WrittenSpan, style, geometry, corners, sink, scratch);
            }
        }
        else
        {
            StrokeSubpaths(centerline.WrittenSpan, subpaths.WrittenSpan, style.Cap, geometry, corners, sink, scratch);
        }

        sink.End();
        return leftOut;
    }

    private static void StrokeSubpaths(
        ReadOnlySpan<Vector2> flatPoints,
        ReadOnlySpan<FlatSubpath> subpaths,
        StrokeCap cap,
        in StrokeGeometry geometry,
        CornerSet corners,
        OutlineSink sink,
        StrokerScratch scratch)
    {
        foreach (FlatSubpath subpath in subpaths)
        {
            StrokeRun(flatPoints.Slice(subpath.Start, subpath.Count), subpath.IsClosed, cap, cap, cap, geometry, corners, sink, scratch);
        }
    }

    private static void StrokeDashRuns(
        ReadOnlySpan<Vector2> dashPoints,
        ReadOnlySpan<DashRun> dashes,
        StrokeStyle style,
        in StrokeGeometry geometry,
        CornerSet corners,
        OutlineSink sink,
        StrokerScratch scratch)
    {
        StrokeCap cap = style.Cap;
        bool capsOnDashes = style.CapsOnDashes;
        foreach (DashRun dash in dashes)
        {
            bool startCapped = dash.HasStartCap(capsOnDashes);
            bool endCapped = dash.HasEndCap(capsOnDashes);
            StrokeCap startCap = startCapped ? cap : StrokeCap.Flat;
            StrokeCap endCap = endCapped ? cap : StrokeCap.Flat;
            StrokeCap dotCap = dash.IsClosed || startCapped || endCapped ? cap : StrokeCap.Flat;
            StrokeRun(dashPoints.Slice(dash.Start, dash.Count), dash.IsClosed, startCap, endCap, dotCap, geometry, corners, sink, scratch);
        }
    }

    // Strokes one polyline. Consecutive duplicate points are dropped first (and, for a closed polyline, trailing points equal
    // to the first), so every remaining segment has a length.
    private static void StrokeRun(
        ReadOnlySpan<Vector2> source,
        bool closed,
        StrokeCap startCap,
        StrokeCap endCap,
        StrokeCap dotCap,
        in StrokeGeometry geometry,
        CornerSet corners,
        OutlineSink sink,
        StrokerScratch scratch)
    {
        Span<Vector2> buffer = scratch.Polyline(source.Length);
        int count = 0;
        foreach (Vector2 point in source)
        {
            if (count == 0 || point != buffer[count - 1])
            {
                buffer[count++] = point;
            }
        }

        if (closed)
        {
            while (count > 1 && buffer[count - 1] == buffer[0])
            {
                count--;
            }
        }

        ReadOnlySpan<Vector2> pts = buffer[..count];
        if (count == 1)
        {
            StrokeCaps.Dot(sink, dotCap, pts[0], geometry);
            sink.Close();
            return;
        }

        if (closed)
        {
            WalkClosed(pts, reverse: false, geometry, corners, sink);
            sink.Close();
            WalkClosed(pts, reverse: true, geometry, corners, sink);
            sink.Close();
            return;
        }

        WalkOpen(pts, reverse: false, geometry, corners, sink);
        Vector2 end = pts[count - 1];
        Direction(pts[count - 2], end, out double endX, out double endY);
        StrokeCaps.Cap(sink, endCap, end, endX, endY, geometry);

        WalkOpen(pts, reverse: true, geometry, corners, sink);
        Vector2 start = pts[0];
        Direction(pts[1], start, out double startX, out double startY);
        StrokeCaps.Cap(sink, startCap, start, startX, startY, geometry);
        sink.Close();
    }

    // Walks one side of an open polyline: from the offset of its first point, through the joins at its interior vertices, to
    // the offset of its last point. The side is the left of the walking direction, n = (−dy, dx); the reverse walk is the
    // other side.
    private static void WalkOpen(ReadOnlySpan<Vector2> pts, bool reverse, in StrokeGeometry geometry, CornerSet corners, OutlineSink sink)
    {
        int count = pts.Length;
        double h = geometry.HalfWidth;
        Vector2 first = At(pts, 0, reverse);
        Vector2 vertex = At(pts, 1, reverse);
        double length0 = Direction(first, vertex, out double d0x, out double d0y);
        sink.Add(first.X + (-d0y * h), first.Y + (d0x * h));
        for (int k = 1; k < count - 1; k++)
        {
            Vector2 next = At(pts, k + 1, reverse);
            double length1 = Direction(vertex, next, out double d1x, out double d1y);
            StrokeJoins.Vertex(sink, vertex, d0x, d0y, length0, d1x, d1y, length1, corners.IsCorner(vertex), geometry);
            vertex = next;
            d0x = d1x;
            d0y = d1y;
            length0 = length1;
        }

        sink.Add(vertex.X + (-d0y * h), vertex.Y + (d0x * h));
    }

    // Walks one side of a closed polyline, joining at every vertex, starting with the join at its first point.
    private static void WalkClosed(ReadOnlySpan<Vector2> pts, bool reverse, in StrokeGeometry geometry, CornerSet corners, OutlineSink sink)
    {
        int count = pts.Length;
        Vector2 vertex = At(pts, 0, reverse);
        double length0 = Direction(At(pts, count - 1, reverse), vertex, out double d0x, out double d0y);
        for (int k = 0; k < count; k++)
        {
            Vector2 next = At(pts, k + 1 == count ? 0 : k + 1, reverse);
            double length1 = Direction(vertex, next, out double d1x, out double d1y);
            StrokeJoins.Vertex(sink, vertex, d0x, d0y, length0, d1x, d1y, length1, corners.IsCorner(vertex), geometry);
            vertex = next;
            d0x = d1x;
            d0y = d1y;
            length0 = length1;
        }
    }

    private static Vector2 At(ReadOnlySpan<Vector2> pts, int index, bool reverse)
    {
        return reverse ? pts[pts.Length - 1 - index] : pts[index];
    }

    // The unit direction from a to b and the distance, in double. The difference of two floats is exact in double, so the
    // reverse direction is exactly the negated one.
    private static double Direction(Vector2 a, Vector2 b, out double dx, out double dy)
    {
        double x = (double)b.X - a.X;
        double y = (double)b.Y - a.Y;
        double length = Math.Sqrt((x * x) + (y * y));
        dx = x / length;
        dy = y / length;
        return length;
    }

    private static Path ToPath(ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> contours)
    {
        if (contours.IsEmpty)
        {
            return Path.Empty;
        }

        var verbs = new PathVerb[points.Length + contours.Length];
        int v = 0;
        foreach (FlatSubpath contour in contours)
        {
            verbs[v++] = PathVerb.MoveTo;
            for (int i = 1; i < contour.Count; i++)
            {
                verbs[v++] = PathVerb.LineTo;
            }

            verbs[v++] = PathVerb.Close;
        }

        return new Path(verbs, points.ToArray(), contours.Length);
    }
}

/// <summary>The user-space parameters of a stroke that the join and cap code needs.</summary>
internal readonly struct StrokeGeometry
{
    internal StrokeGeometry(double halfWidth, StrokeJoin join, float miterLimit, double arcTolerance)
    {
        HalfWidth = halfWidth;
        Join = join;
        MiterLimitSquared = (double)miterLimit * miterLimit;
        ArcTolerance = arcTolerance;
    }

    /// <summary>Gets half the stroke width.</summary>
    internal double HalfWidth { get; }

    /// <summary>Gets the join used at corners.</summary>
    internal StrokeJoin Join { get; }

    /// <summary>Gets the square of the miter limit.</summary>
    internal double MiterLimitSquared { get; }

    /// <summary>Gets the largest distance between a round join or cap and the polygon that approximates it.</summary>
    internal double ArcTolerance { get; }
}

/// <summary>
/// The vertices of a flattened centerline that are corners of the path, as a sorted list of point keys; the default value
/// treats every vertex as a corner.
/// </summary>
internal readonly ref struct CornerSet
{
    private readonly ReadOnlySpan<long> _keys;
    private readonly bool _listed;

    internal CornerSet(ReadOnlySpan<long> sortedKeys)
    {
        _keys = sortedKeys;
        _listed = true;
    }

    /// <summary>Gets the key of a point: the bit patterns of its coordinates.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The key; points with identical bits have identical keys.</returns>
    internal static long Key(Vector2 point)
    {
        return ((long)BitConverter.SingleToInt32Bits(point.X) << 32) | (uint)BitConverter.SingleToInt32Bits(point.Y);
    }

    /// <summary>Tells whether a vertex gets the style's join (a corner) or a round join (a smooth vertex inside a curve).</summary>
    /// <param name="vertex">The vertex.</param>
    /// <returns><see langword="true"/> for a corner.</returns>
    internal bool IsCorner(Vector2 vertex)
    {
        return !_listed || _keys.BinarySearch(Key(vertex)) >= 0;
    }
}

/// <summary>
/// Receives the outline: maps user-space points through the transform, rounds them to <see cref="float"/> once, drops
/// consecutive duplicates and writes each finished contour that encloses something.
/// </summary>
internal sealed class OutlineSink
{
    private IBufferWriter<Vector2>? _points;
    private IBufferWriter<FlatSubpath>? _contours;
    private Matrix3x2 _transform;
    private bool _identity;
    private Vector2[] _contour = new Vector2[256];
    private int _count;
    private int _written;
    private bool _overflow;

    /// <summary>Gets the capacity of the contour buffer.</summary>
    internal int Capacity => _contour.Length;

    /// <summary>Starts writing an outline.</summary>
    /// <param name="points">Receives the points.</param>
    /// <param name="contours">Receives the contours.</param>
    /// <param name="transform">The transform from user space to target space.</param>
    internal void Begin(IBufferWriter<Vector2> points, IBufferWriter<FlatSubpath> contours, Matrix3x2 transform)
    {
        _points = points;
        _contours = contours;
        _transform = transform;
        _identity = transform.IsIdentity;
        _count = 0;
        _written = 0;
        _overflow = false;
    }

    /// <summary>Finishes the outline and releases the buffers.</summary>
    /// <exception cref="ArgumentException">A point of the outline overflowed the <see cref="float"/> range.</exception>
    internal void End()
    {
        _points = null;
        _contours = null;
        if (_overflow)
        {
            throw new ArgumentException("The stroke outline overflows the float range; the path, the width or the transform is too large.");
        }
    }

    /// <summary>Adds a user-space point to the current contour.</summary>
    /// <param name="x">The x coordinate in user space.</param>
    /// <param name="y">The y coordinate in user space.</param>
    internal void Add(double x, double y)
    {
        Vector2 point;
        if (_identity)
        {
            point = new Vector2((float)x, (float)y);
        }
        else
        {
            double tx = ((x * _transform.M11) + (y * _transform.M21)) + _transform.M31;
            double ty = ((x * _transform.M12) + (y * _transform.M22)) + _transform.M32;
            point = new Vector2((float)tx, (float)ty);
        }

        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
        {
            _overflow = true;
            return;
        }

        if (_count != 0 && _contour[_count - 1] == point)
        {
            return;
        }

        if (_count == _contour.Length)
        {
            Array.Resize(ref _contour, _count * 2);
        }

        _contour[_count++] = point;
    }

    /// <summary>Closes the current contour and writes it unless it has fewer than three distinct points.</summary>
    internal void Close()
    {
        int count = _count;
        _count = 0;
        while (count > 1 && _contour[count - 1] == _contour[0])
        {
            count--;
        }

        if (count < 3 || _points is null || _contours is null)
        {
            return;
        }

        _contour.AsSpan(0, count).CopyTo(_points.GetSpan(count));
        _points.Advance(count);
        _contours.GetSpan(1)[0] = new FlatSubpath(_written, count, true);
        _contours.Advance(1);
        _written += count;
    }
}

/// <summary>
/// Per-thread scratch buffers of the stroker, so that a call allocates nothing after warm-up (NFR-DLS-003). The instance is
/// taken out of its slot while a call uses it, so reentrant use gets a fresh one.
/// </summary>
internal sealed class StrokerScratch
{
    // Buffers that grew past this many elements are dropped instead of being kept for the next call.
    private const int MaxRetainedCapacity = 1 << 20;

    [ThreadStatic]
    private static StrokerScratch? s_cached;

    private Vector2[] _polyline = new Vector2[64];
    private long[] _corners = new long[32];

    /// <summary>Gets the flattened centerline points.</summary>
    internal ArrayBufferWriter<Vector2> Centerline { get; } = new();

    /// <summary>Gets the flattened centerline subpaths.</summary>
    internal ArrayBufferWriter<FlatSubpath> Subpaths { get; } = new();

    /// <summary>Gets the dash points.</summary>
    internal ArrayBufferWriter<Vector2> DashPoints { get; } = new();

    /// <summary>Gets the dashes.</summary>
    internal ArrayBufferWriter<DashRun> Dashes { get; } = new();

    /// <summary>Gets the outline points of the overloads that return a path.</summary>
    internal ArrayBufferWriter<Vector2> OutlinePoints { get; } = new();

    /// <summary>Gets the outline contours of the overloads that return a path.</summary>
    internal ArrayBufferWriter<FlatSubpath> OutlineContours { get; } = new();

    /// <summary>Gets the outline sink.</summary>
    internal OutlineSink Sink { get; } = new();

    /// <summary>Takes this thread's scratch buffers, or new ones when they are in use.</summary>
    /// <returns>Empty scratch buffers.</returns>
    internal static StrokerScratch Rent()
    {
        StrokerScratch? scratch = s_cached;
        if (scratch is null)
        {
            return new StrokerScratch();
        }

        s_cached = null;
        return scratch;
    }

    /// <summary>Gives scratch buffers back for the next call on this thread.</summary>
    /// <param name="scratch">The buffers.</param>
    internal static void Return(StrokerScratch scratch)
    {
        scratch.Centerline.ResetWrittenCount();
        scratch.Subpaths.ResetWrittenCount();
        scratch.DashPoints.ResetWrittenCount();
        scratch.Dashes.ResetWrittenCount();
        scratch.OutlinePoints.ResetWrittenCount();
        scratch.OutlineContours.ResetWrittenCount();
        if (scratch.Centerline.Capacity > MaxRetainedCapacity
            || scratch.DashPoints.Capacity > MaxRetainedCapacity
            || scratch.OutlinePoints.Capacity > MaxRetainedCapacity
            || scratch.Subpaths.Capacity > MaxRetainedCapacity
            || scratch.Dashes.Capacity > MaxRetainedCapacity
            || scratch.OutlineContours.Capacity > MaxRetainedCapacity
            || scratch._polyline.Length > MaxRetainedCapacity
            || scratch._corners.Length > MaxRetainedCapacity
            || scratch.Sink.Capacity > MaxRetainedCapacity)
        {
            return;
        }

        s_cached = scratch;
    }

    /// <summary>Gets a buffer of at least the given length for a cleaned polyline.</summary>
    /// <param name="length">The length needed.</param>
    /// <returns>The buffer.</returns>
    internal Span<Vector2> Polyline(int length)
    {
        if (_polyline.Length < length)
        {
            _polyline = new Vector2[Math.Max(length, _polyline.Length * 2)];
        }

        return _polyline;
    }

    /// <summary>Gets a buffer of at least the given length for corner keys.</summary>
    /// <param name="length">The length needed.</param>
    /// <returns>The buffer.</returns>
    internal long[] Corners(int length)
    {
        if (_corners.Length < length)
        {
            _corners = new long[Math.Max(length, _corners.Length * 2)];
        }

        return _corners;
    }
}
