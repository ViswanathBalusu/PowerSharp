// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Cuts decorations where the parts of a line meet (FR-SCN-502), so that dashes and waves go on over the cuts. The outlines of decorations have straight sides
/// only.
/// </summary>
internal static class DecorationSplitter
{
    // Edges that differ by less are the same after rounding.
    private const float Tolerance = 0.001f;

    /// <summary>Adds a decoration to the segments whose text has it.</summary>
    internal static void Split(TextDecoration decoration, List<TextSegment> segments)
    {
        RectangleF bounds = decoration.Outline.Bounds;
        int first = TextUnits.FindAt(segments, bounds.Left + Tolerance);
        var owners = new List<TextSegment>();
        for (int i = first; i < segments.Count && (i == first || segments[i].Left < bounds.Right - Tolerance); i++)
        {
            // A wave can reach below the next text, which has none of it.
            if (HasDecoration(segments[i], decoration))
            {
                owners.Add(segments[i]);
            }
        }

        if (owners.Count == 0)
        {
            owners.Add(segments[first]);
        }

        if (owners.Count == 1)
        {
            owners[0].Decorations.Add(decoration);
            return;
        }

        for (int i = 0; i < owners.Count; i++)
        {
            float left = i == 0 ? float.NegativeInfinity : owners[i].Left;
            float right = i == owners.Count - 1 ? float.PositiveInfinity : owners[i + 1].Left;
            Path part = Cut(decoration.Outline, left, right);
            if (!part.IsEmpty)
            {
                owners[i].Decorations.Add(decoration with { Outline = part });
            }
        }
    }

    private static bool HasDecoration(TextSegment segment, TextDecoration decoration)
    {
        // Tabs have no glyphs.
        return segment.Glyphs.Count == 0 || segment.Glyphs.Exists(run => decoration.Kind switch
        {
            TextDecorationKind.Highlight => run.Style.HighlightKey is not null,
            TextDecorationKind.Underline => run.Style.StyleKey == decoration.StyleKey && run.Style.Underline != UnderlineStyle.None,
            _ => run.Style.StyleKey == decoration.StyleKey && run.Style.Strike != StrikeStyle.None,
        });
    }

    /// <summary>Gets the part of an outline between two upright lines.</summary>
    private static Path Cut(Path outline, float left, float right)
    {
        var result = new PathBuilder();
        foreach (Subpath subpath in outline.EnumerateSubpaths())
        {
            ReadOnlySpan<Vector2> points = subpath.Points;
            (float from, float to) = (float.PositiveInfinity, float.NegativeInfinity);
            foreach (Vector2 point in points)
            {
                (from, to) = (Math.Min(from, point.X), Math.Max(to, point.X));
            }

            if (to <= left + Tolerance || from >= right - Tolerance)
            {
                continue;
            }

            if (subpath.Verbs[^1] == PathVerb.Close)
            {
                AddPolygon(result, CutPolygon(CutPolygon([.. points], left, 1), right, -1));
            }
            else
            {
                AddLines(result, points, left, right);
            }
        }

        return result.ToPath();
    }

    // Keeps the side of an upright line that the sign says (Sutherland and Hodgman).
    private static List<Vector2> CutPolygon(List<Vector2> points, float x, int sign)
    {
        if (float.IsInfinity(x))
        {
            return points;
        }

        var result = new List<Vector2>(points.Count + 2);
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 a = points[i];
            Vector2 b = points[(i + 1) % points.Count];
            bool isInside = (a.X - x) * sign >= 0;
            if (isInside)
            {
                result.Add(a);
            }

            if (isInside != ((b.X - x) * sign >= 0))
            {
                result.Add(GetPoint(a, b, x));
            }
        }

        return result;
    }

    private static void AddPolygon(PathBuilder result, List<Vector2> points)
    {
        if (points.Count < 3)
        {
            return;
        }

        _ = result.MoveTo(points[0]);
        for (int i = 1; i < points.Count; i++)
        {
            _ = result.LineTo(points[i]);
        }

        _ = result.Close();
    }

    private static void AddLines(PathBuilder result, ReadOnlySpan<Vector2> points, float left, float right)
    {
        Vector2? pen = null;
        for (int i = 1; i < points.Length; i++)
        {
            // Lines go from left to right.
            (Vector2 a, Vector2 b) = (points[i - 1], points[i]);
            if (b.X <= left || a.X >= right)
            {
                continue;
            }

            Vector2 start = a.X < left ? GetPoint(a, b, left) : a;
            Vector2 end = b.X > right ? GetPoint(a, b, right) : b;
            if (pen != start)
            {
                _ = result.MoveTo(start);
            }

            _ = result.LineTo(end);
            pen = end;
        }
    }

    private static Vector2 GetPoint(Vector2 a, Vector2 b, float x)
    {
        return new Vector2(x, a.Y + ((b.Y - a.Y) * ((x - a.X) / (b.X - a.X))));
    }
}
