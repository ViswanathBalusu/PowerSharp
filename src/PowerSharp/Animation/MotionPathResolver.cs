// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>The kind of a <see cref="ResolvedSegment"/>.</summary>
internal enum ResolvedKind
{
    /// <summary>A jump of the current point; no length.</summary>
    Move,

    /// <summary>A straight line.</summary>
    Line,

    /// <summary>A cubic Bézier curve.</summary>
    Curve,

    /// <summary>A line back to the start of the sub-path, possibly of length zero.</summary>
    Close,
}

/// <summary>A segment of a path with every point in absolute coordinates: the point the segment starts at, the control points and the end point.</summary>
/// <param name="Kind">The kind of the segment.</param>
/// <param name="Start">The current point before the segment.</param>
/// <param name="Control1">The first control point of a curve; the start of every other segment.</param>
/// <param name="Control2">The second control point of a curve; the end of every other segment.</param>
/// <param name="End">The current point after the segment.</param>
internal readonly record struct ResolvedSegment(ResolvedKind Kind, SlidePoint Start, SlidePoint Control1, SlidePoint Control2, SlidePoint End);

/// <summary>
/// Turns the segments of a <see cref="MotionPath"/> into absolute ones, which every function of geometry works with (spec 20 section 6.8,
/// FR-ANI-230): the current point starts at the origin (0, 0), a relative segment is measured from the current point at its start (all
/// three points of a curve), a close goes back to the start of the sub-path (the point of the latest move, or the origin) and makes it the
/// current point, and the end command ends the path, so that nothing after it counts.
/// </summary>
internal static class MotionPathResolver
{
    /// <summary>
    /// The largest absolute value a resolved coordinate has. Sums of relative offsets are limited to it so that no length or area computed
    /// from them overflows to infinity; no real slide coordinate comes near it.
    /// </summary>
    internal const double CoordinateLimit = 1e9;

    /// <summary>Resolves a path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="hasEnd">Whether the path has an end command, which ended the walk.</param>
    /// <returns>The segments up to the end command, in order; the end command itself is not among them.</returns>
    internal static ResolvedSegment[] Resolve(MotionPath path, out bool hasEnd)
    {
        var result = new List<ResolvedSegment>(path.Segments.Count);
        SlidePoint current = default;
        SlidePoint subpathStart = default;
        hasEnd = false;
        foreach (MotionPathSegment segment in path.Segments)
        {
            if (segment.Command == MotionPathCommand.End)
            {
                hasEnd = true;
                break;
            }

            if (segment.Command is MotionPathCommand.MoveTo or MotionPathCommand.LineTo)
            {
                SlidePoint target = Resolve(segment, 0, current);
                bool isMove = segment.Command == MotionPathCommand.MoveTo;
                result.Add(new ResolvedSegment(isMove ? ResolvedKind.Move : ResolvedKind.Line, current, current, target, target));
                current = target;
                if (isMove)
                {
                    subpathStart = target;
                }
            }
            else if (segment.Command == MotionPathCommand.CurveTo)
            {
                SlidePoint control1 = Resolve(segment, 0, current);
                SlidePoint control2 = Resolve(segment, 1, current);
                SlidePoint end = Resolve(segment, 2, current);
                result.Add(new ResolvedSegment(ResolvedKind.Curve, current, control1, control2, end));
                current = end;
            }
            else
            {
                result.Add(new ResolvedSegment(ResolvedKind.Close, current, current, subpathStart, subpathStart));
                current = subpathStart;
            }
        }

        return [.. result];
    }

    private static SlidePoint Resolve(MotionPathSegment segment, int index, SlidePoint current)
    {
        SlidePoint point = segment.Points[index];
        return segment.IsRelative
            ? new SlidePoint(Limit(current.X + point.X), Limit(current.Y + point.Y))
            : new SlidePoint(Limit(point.X), Limit(point.Y));
    }

    private static double Limit(double value)
    {
        return Math.Clamp(value, -CoordinateLimit, CoordinateLimit);
    }
}
