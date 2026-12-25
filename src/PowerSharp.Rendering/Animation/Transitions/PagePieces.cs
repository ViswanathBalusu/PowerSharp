// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws parts of a page that have been moved, bent or folded.</summary>
internal static class PagePieces
{
    // A piece that is seen from its edge has no area.
    private const float Thin = 1e-6f;

    /// <summary>Draws a part of a page.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="page">The page.</param>
    /// <param name="piece">The part, in the space of the page.</param>
    /// <param name="place">Where the part goes.</param>
    /// <param name="opacity">Its opacity.</param>
    /// <param name="shade">How much black lies on it.</param>
    internal static void Draw(TransitionFrame frame, TransitionPage page, Path piece, Matrix3x2 place, double opacity = 1, double shade = 0)
    {
        if (piece.IsEmpty || !(opacity > 0) || !(MathF.Abs(place.GetDeterminant()) > Thin) || !frame.IsSeen(piece, place))
        {
            return;
        }

        // The page is drawn as a whole before it is cut, so that the edges of the piece are blended once and not with every object on the page.
        using BuilderScope transform = frame.Builder.Transform(place);
        using BuilderScope clip = frame.Builder.Clip(frame.Builder.AddPath(piece));
        using BuilderScope whole = frame.Builder.Layer(new LayerParams((float)opacity, isolated: true));
        frame.Draw(page, shade: shade);
    }

    /// <summary>Gets the matrix that takes three points to three others.</summary>
    internal static Matrix3x2 FromTriangle(ReadOnlySpan<Vector2> from, ReadOnlySpan<Vector2> to)
    {
        var source = new Matrix3x2(from[1].X - from[0].X, from[1].Y - from[0].Y, from[2].X - from[0].X, from[2].Y - from[0].Y, from[0].X, from[0].Y);
        var target = new Matrix3x2(to[1].X - to[0].X, to[1].Y - to[0].Y, to[2].X - to[0].X, to[2].Y - to[0].Y, to[0].X, to[0].Y);
        return Matrix3x2.Invert(source, out Matrix3x2 inverse) ? inverse * target : default;
    }

    /// <summary>Gets the matrix that turns what is beyond a line about that line, as seen from above.</summary>
    /// <param name="point">A point on the line.</param>
    /// <param name="normal">The unit vector across the line.</param>
    /// <param name="cos">The cosine of the angle: 1 leaves the part where it is and -1 has it folded over.</param>
    /// <returns>The matrix.</returns>
    internal static Matrix3x2 Fold(Vector2 point, Vector2 normal, double cos)
    {
        float k = (float)(cos - 1);
        float across = Vector2.Dot(point, normal);
        return new Matrix3x2(1 + (k * normal.X * normal.X), k * normal.X * normal.Y, k * normal.X * normal.Y, 1 + (k * normal.Y * normal.Y), -k * across * normal.X, -k * across * normal.Y);
    }

    /// <summary>Gets the part of a convex polygon that is not beyond a line.</summary>
    /// <param name="polygon">The polygon.</param>
    /// <param name="point">A point on the line.</param>
    /// <param name="normal">The vector across the line that points to what is cut off.</param>
    /// <returns>The part; it is empty when nothing is left.</returns>
    internal static Vector2[] Cut(ReadOnlySpan<Vector2> polygon, Vector2 point, Vector2 normal)
    {
        var rest = new List<Vector2>(polygon.Length + 1);
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 from = polygon[i];
            Vector2 to = polygon[(i + 1) % polygon.Length];
            float before = Vector2.Dot(from - point, normal);
            float after = Vector2.Dot(to - point, normal);
            if (before <= 0)
            {
                rest.Add(from);
            }

            if ((before < 0 && after > 0) || (before > 0 && after < 0))
            {
                rest.Add(Vector2.Lerp(from, to, before / (before - after)));
            }
        }

        return rest.Count < 3 ? [] : [.. rest];
    }

    /// <summary>Gets the corners of the page.</summary>
    internal static Vector2[] Corners(TransitionFrame frame)
    {
        return [Vector2.Zero, new Vector2(frame.Width, 0), new Vector2(frame.Width, frame.Height), new Vector2(0, frame.Height)];
    }

    /// <summary>Makes the path of a polygon, which may be empty.</summary>
    internal static Path ToPath(ReadOnlySpan<Vector2> polygon)
    {
        return polygon.IsEmpty ? new PathBuilder().ToPath() : TransitionFrame.Polygon(polygon);
    }

    /// <summary>Draws a page that is bent about upright axes, as flat strips (FR-ANI-505).</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="page">The page.</param>
    /// <param name="strips">The number of strips.</param>
    /// <param name="shape">Where the top end of the upright line at a part of the width, from 0 to 1, is in space: its distances from the left and the top of the frame, and its depth away from the eye.</param>
    /// <param name="shade">How much black lies on the strip around that line, or <see langword="null"/> for none.</param>
    /// <param name="from">Where the drawn part of the page starts.</param>
    /// <param name="to">Where it ends.</param>
    internal static void DrawBent(TransitionFrame frame, TransitionPage page, int strips, Func<double, Vector3> shape, Func<double, double>? shade = null, double from = 0, double to = 1)
    {
        var lines = new Vector3[strips + 1];
        int[] order = new int[strips];
        float[] depths = new float[strips];
        for (int i = 0; i <= strips; i++)
        {
            lines[i] = shape(from + ((to - from) * i / strips));
        }

        // What is deeper is drawn first.
        for (int i = 0; i < strips; i++)
        {
            order[i] = i;
            depths[i] = -(lines[i].Z + lines[i + 1].Z);
        }

        Array.Sort(order, (a, b) => depths[a] != depths[b] ? depths[a].CompareTo(depths[b]) : a.CompareTo(b));
        float eye = (float)StripPerspective.GetDistance(frame);
        float middle = frame.Height / 2;
        float overlap = StripPerspective.GetOverlap(frame);
        foreach (int i in order)
        {
            Vector3 first = lines[i];
            Vector3 last = lines[i + 1];
            if (!(eye + first.Z > 0 && eye + last.Z > 0))
            {
                continue;
            }

            float start = (float)(frame.Width * (from + ((to - from) * i / strips)));
            float length = (float)(frame.Width * (to - from) / strips);
            float k0 = eye / (eye + first.Z);
            float k1 = eye / (eye + last.Z);
            float left = frame.Center.X + ((first.X - frame.Center.X) * k0);
            float right = frame.Center.X + ((last.X - frame.Center.X) * k1);
            float rise = (last.Y * k1) - (first.Y * k0);
            float scale = Math.Max(k0, k1);
            var place = new Matrix3x2((right - left) / length, rise / length, 0, scale, 0, 0);
            place.Translation = new Vector2(left, middle + (first.Y * k0)) - Vector2.Transform(new Vector2(start, middle), place);
            float reach = i == strips - 1 ? 0 : right > left ? overlap : -overlap;
            Path outline = TransitionFrame.Polygon(
            [
                new Vector2(left, middle + ((first.Y - middle) * k0)),
                new Vector2(right + reach, middle + ((last.Y - middle) * k1)),
                new Vector2(right + reach, middle + ((last.Y + middle) * k1)),
                new Vector2(left, middle + ((first.Y + middle) * k0)),
            ]);
            if (MathF.Abs(right - left) > 0.01f && frame.IsSeen(outline, Matrix3x2.Identity))
            {
                using BuilderScope clip = frame.Builder.Clip(frame.Builder.AddPath(outline));
                using BuilderScope whole = frame.Builder.Layer(new LayerParams(1, isolated: true));
                frame.Draw(page, place, shade: shade?.Invoke(from + ((to - from) * (i + 0.5) / strips)) ?? 0);
            }
        }
    }
}
