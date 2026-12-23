// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Scene;

/// <summary>Where the dashes of a closed outline start (FR-SCN-100).</summary>
/// <remarks>
/// Measured in PowerPoint: the dashes of a closed figure are counted from its last corner, so that the side which closes the figure comes first. A figure
/// whose last segment ends at its first point, an ellipse for example, has no such side and starts at its first point.
/// </remarks>
internal static class DashStart
{
    /// <summary>Gets the path with every closed figure starting at its last corner; the picture of a solid line does not change.</summary>
    internal static Path Move(Path path)
    {
        if (!path.Verbs.Contains(PathVerb.Close))
        {
            return path;
        }

        var builder = new PathBuilder();
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        ReadOnlySpan<Vector2> points = path.Points;
        while (!verbs.IsEmpty)
        {
            int next = verbs[1..].IndexOf(PathVerb.MoveTo) + 1;
            int count = next == 0 ? verbs.Length : next;
            int used = 0;
            foreach (PathVerb verb in verbs[..count])
            {
                used += verb.PointCount();
            }

            Append(builder, verbs[..count], points[..used]);
            verbs = verbs[count..];
            points = points[used..];
        }

        return builder.ToPath();
    }

    private static void Append(PathBuilder builder, ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points)
    {
        bool moves = verbs.Length > 2 && verbs[^1] == PathVerb.Close && points[^1] != points[0];
        _ = builder.MoveTo(moves ? points[^1] : points[0]);
        if (moves)
        {
            _ = builder.LineTo(points[0]);
        }

        points = points[1..];
        foreach (PathVerb verb in verbs[1..])
        {
            _ = verb switch
            {
                PathVerb.LineTo => builder.LineTo(points[0]),
                PathVerb.QuadTo => builder.QuadTo(points[0], points[1]),
                PathVerb.CubicTo => builder.CubicTo(points[0], points[1], points[2]),
                _ => builder.Close(),
            };
            points = points[verb.PointCount()..];
        }
    }
}
