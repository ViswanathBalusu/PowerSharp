// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Export.Pdf.Content;

/// <summary>
/// Writes the path construction operators of a display-list <see cref="Path"/> (ISO 32000-2 section 8.5.2): <c>m</c>, <c>l</c>,
/// <c>c</c> and <c>h</c>, every quadratic segment as the cubic segment that traces exactly the same curve, and a closed axis-aligned
/// four-point rectangle as <c>re</c> (spec 27 FR-PDF-053).
/// </summary>
/// <remarks>
/// <para>
/// <b>Quadratic segments.</b> The quadratic with end points P0, P2 and control point Q is the cubic with control points
/// (P0 + 2·Q) / 3 and (P2 + 2·Q) / 3 (degree elevation), which is the same curve at every parameter, not an approximation.
/// </para>
/// <para>
/// <b>Rectangles.</b> <c>x y w h re</c> is defined as <c>x y m</c>, <c>x+w y l</c>, <c>x+w y+h l</c>, <c>x y+h l</c>, <c>h</c>.
/// A subpath <c>M p0 L p1 L p2 L p3 Z</c> whose first edge is horizontal and whose edges alternate between horizontal and vertical is
/// therefore written as <c>p0.x p0.y (p1.x−p0.x) (p2.y−p1.y) re</c>, which keeps its points, direction and start point. A path that
/// is filled or used as a clip may start elsewhere, because the start point changes nothing there: a rectangle whose first edge is
/// vertical is then written from p3, in the same direction, and a fifth point that returns to p0 before the close is accepted. A
/// stroke keeps the start point, because it decides where the dash pattern starts.
/// </para>
/// </remarks>
internal static class PathWriter
{
    /// <summary>Writes the path construction operators of a path.</summary>
    /// <param name="writer">The content writer, inside the scope where the path is painted.</param>
    /// <param name="path">The path, in the canonical form of <see cref="PathBuilder"/>; it must not be empty.</param>
    /// <param name="forStroke"><see langword="true"/> when the path is stroked, so every subpath keeps its start point.</param>
    public static void Write(PdfContentWriter writer, Path path, bool forStroke)
    {
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        ReadOnlySpan<Vector2> points = path.Points;
        int point = 0;
        Vector2 current = default;
        Vector2 start = default;
        for (int verb = 0; verb < verbs.Length; verb++)
        {
            switch (verbs[verb])
            {
                case PathVerb.MoveTo:
                    int rectangleVerbs = MatchRectangle(verbs[verb..], points[point..], forStroke, out double x, out double y, out double width, out double height);
                    if (rectangleVerbs != 0)
                    {
                        writer.EmitReal(x);
                        writer.EmitReal(y);
                        writer.EmitReal(width);
                        writer.EmitReal(height);
                        writer.EmitOperator("re"u8);

                        // The close of re leaves the current point at (x, y); a canonical path moves next anyway.
                        current = new Vector2((float)x, (float)y);
                        start = current;
                        point += rectangleVerbs - 1;
                        verb += rectangleVerbs - 1;
                        break;
                    }

                    current = points[point++];
                    start = current;
                    writer.EmitPoint(current);
                    writer.EmitOperator("m"u8);
                    break;
                case PathVerb.LineTo:
                    current = points[point++];
                    writer.EmitPoint(current);
                    writer.EmitOperator("l"u8);
                    break;
                case PathVerb.QuadTo:
                    Vector2 control = points[point];
                    Vector2 end = points[point + 1];
                    point += 2;
                    writer.EmitReal((current.X + (2.0 * control.X)) / 3.0);
                    writer.EmitReal((current.Y + (2.0 * control.Y)) / 3.0);
                    writer.EmitReal((end.X + (2.0 * control.X)) / 3.0);
                    writer.EmitReal((end.Y + (2.0 * control.Y)) / 3.0);
                    writer.EmitPoint(end);
                    writer.EmitOperator("c"u8);
                    current = end;
                    break;
                case PathVerb.CubicTo:
                    writer.EmitPoint(points[point]);
                    writer.EmitPoint(points[point + 1]);
                    current = points[point + 2];
                    point += 3;
                    writer.EmitPoint(current);
                    writer.EmitOperator("c"u8);
                    break;
                default:
                    writer.EmitOperator("h"u8);
                    current = start;
                    break;
            }
        }
    }

    /// <summary>
    /// Tells whether a subpath with at least one segment has all its points at one place, which PDF paints only with round caps while
    /// the display list draws a square for square caps (ISO 32000-2 section 8.5.3.2, spec 03 FR-DLS-022).
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> when some subpath is degenerate.</returns>
    public static bool HasDegenerateSubpath(Path path)
    {
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        ReadOnlySpan<Vector2> points = path.Points;
        int point = 0;
        Vector2 start = default;
        bool degenerate = false;
        bool hasSegment = false;
        foreach (PathVerb verb in verbs)
        {
            if (verb == PathVerb.MoveTo)
            {
                if (degenerate && hasSegment)
                {
                    return true;
                }

                start = points[point++];
                degenerate = true;
                hasSegment = false;
                continue;
            }

            hasSegment = true;
            int count = verb.PointCount();
            for (int index = 0; index < count; index++)
            {
                degenerate &= points[point + index] == start;
            }

            point += count;
        }

        return degenerate && hasSegment;
    }

    // Returns the number of verbs of a rectangle subpath at the start of the spans (5, or 6 with the explicit return to p0), or 0.
    private static int MatchRectangle(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points, bool forStroke, out double x, out double y, out double width, out double height)
    {
        x = y = width = height = 0;
        if (verbs.Length < 5 || verbs[1] != PathVerb.LineTo || verbs[2] != PathVerb.LineTo || verbs[3] != PathVerb.LineTo)
        {
            return 0;
        }

        int verbCount;
        if (verbs[4] == PathVerb.Close)
        {
            verbCount = 5;
        }
        else if (!forStroke && verbs.Length >= 6 && verbs[4] == PathVerb.LineTo && verbs[5] == PathVerb.Close && points[4] == points[0])
        {
            verbCount = 6;
        }
        else
        {
            return 0;
        }

        Vector2 p0 = points[0];
        Vector2 p1 = points[1];
        Vector2 p2 = points[2];
        Vector2 p3 = points[3];
        if (p0.Y == p1.Y && p1.X == p2.X && p2.Y == p3.Y && p3.X == p0.X)
        {
            x = p0.X;
            y = p0.Y;
            width = (double)p1.X - p0.X;
            height = (double)p2.Y - p1.Y;
            return verbCount;
        }

        if (!forStroke && p0.X == p1.X && p1.Y == p2.Y && p2.X == p3.X && p3.Y == p0.Y)
        {
            // The same cycle started at p3: p3 → p0 is horizontal, p0 → p1 vertical, and so on.
            x = p3.X;
            y = p3.Y;
            width = (double)p0.X - p3.X;
            height = (double)p1.Y - p0.Y;
            return verbCount;
        }

        return 0;
    }
}
