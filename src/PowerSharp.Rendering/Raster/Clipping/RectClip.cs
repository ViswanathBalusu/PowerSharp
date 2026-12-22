// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Coverage;

namespace PowerSharp.Rendering.Raster.Clipping;

/// <summary>
/// An integer rectangle of whole device pixels, <c>[Left, Right) × [Top, Bottom)</c>: the clip that needs no mask (spec 25 section 4.4,
/// FR-RAS-071, T25.01.07). It is also the bounds that every clip and every clip mask keeps, so a clip is never bigger than the pixels it
/// can change.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which clips are rectangles.</b> <see cref="TryFromPath"/> recognizes a path of one subpath that is a rectangle after the device
/// transform: four corners (an open path, or one that repeats its first point or closes), whose edges alternate between horizontal and
/// vertical, and whose edges all lie on whole pixels. The test is made on the 24.8 fixed-point values of the corners that the coverage walk
/// would use (<see cref="FixedPoint.ToFixed(float)"/>), so a clip that this type accepts gives exactly coverage 255 inside and 0 outside
/// when it is rasterized as a path; keeping it as a rectangle changes no pixel, it only saves the mask. The fill rule and the antialias flag
/// of such a clip do not matter. A rectangle of no width or no height has no area: it is an empty clip, not a mask.
/// </para>
/// <para>
/// <b>Arithmetic.</b> All coordinates are <see cref="int"/>; the corners are limited to the range of the fixed-point format (±2^23 pixels),
/// and every rectangle that a clip stack keeps lies inside the target surface. An empty rectangle is normalized to the default value, so
/// two empty rectangles are equal.
/// </para>
/// </remarks>
/// <param name="Left">The first column.</param>
/// <param name="Top">The first row.</param>
/// <param name="Right">The column after the last.</param>
/// <param name="Bottom">The row after the last.</param>
internal readonly record struct RectClip(int Left, int Top, int Right, int Bottom)
{
    /// <summary>Gets the empty rectangle, which contains no pixel.</summary>
    internal static RectClip Empty => default;

    /// <summary>Gives the pixels of a rectangle of layer surfaces as a clip box.</summary>
    /// <param name="rect">The rectangle.</param>
    internal static RectClip Of(Surfaces.LayerRect rect)
    {
        return new RectClip(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }

    /// <summary>Gets a value that tells whether the rectangle contains no pixel.</summary>
    internal bool IsEmpty => Right <= Left || Bottom <= Top;

    /// <summary>Gets the width in pixels, 0 for an empty rectangle.</summary>
    internal int Width => IsEmpty ? 0 : Right - Left;

    /// <summary>Gets the height in pixels, 0 for an empty rectangle.</summary>
    internal int Height => IsEmpty ? 0 : Bottom - Top;

    /// <summary>Tells whether a pixel is inside the rectangle.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns><see langword="true"/> when the pixel is inside.</returns>
    internal bool Contains(int x, int y)
    {
        return x >= Left && x < Right && y >= Top && y < Bottom;
    }

    /// <summary>Gives the pixels that two rectangles have in common.</summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns>The intersection, or <see cref="Empty"/> when there is none.</returns>
    internal RectClip Intersect(RectClip other)
    {
        if (IsEmpty || other.IsEmpty)
        {
            return default;
        }

        int left = Math.Max(Left, other.Left);
        int top = Math.Max(Top, other.Top);
        int right = Math.Min(Right, other.Right);
        int bottom = Math.Min(Bottom, other.Bottom);
        return right <= left || bottom <= top ? default : new RectClip(left, top, right, bottom);
    }

    /// <summary>
    /// Gives the whole pixels that a rectangle of floating-point bounds touches, rounded outward (the floor of the minimum, the ceiling of
    /// the maximum), cut to a limit.
    /// </summary>
    /// <param name="bounds">The bounds in device pixels; bounds that are not finite give the empty rectangle.</param>
    /// <param name="limit">The rectangle that the result must lie in.</param>
    /// <returns>The pixels, or <see cref="Empty"/>.</returns>
    internal static RectClip FromBoundsOutward(RectangleF bounds, RectClip limit)
    {
        if (limit.IsEmpty || !bounds.IsFinite)
        {
            return default;
        }

        // Double arithmetic, cut to the limit before the conversion, so that no value leaves the range of an int.
        double left = Math.Max(Math.Floor((double)bounds.X), limit.Left);
        double top = Math.Max(Math.Floor((double)bounds.Y), limit.Top);
        double right = Math.Min(Math.Ceiling((double)bounds.X + bounds.Width), limit.Right);
        double bottom = Math.Min(Math.Ceiling((double)bounds.Y + bounds.Height), limit.Bottom);
        if (!(right > left) || !(bottom > top))
        {
            return default;
        }

        return new RectClip((int)left, (int)top, (int)right, (int)bottom);
    }

    /// <summary>
    /// Tells whether a clip path is an axis-aligned rectangle on whole device pixels under a transform, and gives it (FR-RAS-071).
    /// </summary>
    /// <param name="path">The clip path in the space that <paramref name="transform"/> maps from.</param>
    /// <param name="transform">The transform to device space, in the row-vector convention of spec 03 section 3.</param>
    /// <param name="rectangle">The rectangle, when the result is <see langword="true"/>; empty for a rectangle without area.</param>
    /// <returns>
    /// <see langword="true"/> when the path is such a rectangle and needs no mask; <see langword="false"/> for every other path, which the
    /// caller rasterizes into a mask.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    internal static bool TryFromPath(Path path, in Matrix3x2 transform, out RectClip rectangle)
    {
        ArgumentNullException.ThrowIfNull(path);
        rectangle = default;
        if (path.SubpathCount != 1 || !HasRectangleVerbs(path.Verbs, out int pointCount) || path.Points.Length != pointCount)
        {
            return false;
        }

        ReadOnlySpan<Vector2> points = path.Points;
        if (pointCount == 5 && points[4] != points[0])
        {
            return false;
        }

        Span<int> x = stackalloc int[4];
        Span<int> y = stackalloc int[4];
        for (int i = 0; i < 4; i++)
        {
            (x[i], y[i]) = ToFixed(points[i], in transform);
        }

        // The edges must alternate between horizontal and vertical, either way round, in the fixed-point values that the walk uses.
        bool horizontalFirst = y[0] == y[1] && x[1] == x[2] && y[2] == y[3] && x[3] == x[0];
        bool verticalFirst = x[0] == x[1] && y[1] == y[2] && x[2] == x[3] && y[3] == y[0];
        if (!horizontalFirst && !verticalFirst)
        {
            return false;
        }

        int minX = Math.Min(Math.Min(x[0], x[1]), Math.Min(x[2], x[3]));
        int maxX = Math.Max(Math.Max(x[0], x[1]), Math.Max(x[2], x[3]));
        int minY = Math.Min(Math.Min(y[0], y[1]), Math.Min(y[2], y[3]));
        int maxY = Math.Max(Math.Max(y[0], y[1]), Math.Max(y[2], y[3]));
        if (((minX | maxX | minY | maxY) & FixedPoint.FractionMask) != 0)
        {
            return false;
        }

        // Whole pixels: the shifts are exact, also for negative values, and the values are inside the 24.8 range.
        rectangle = maxX > minX && maxY > minY
            ? new RectClip(minX >> FixedPoint.FractionBits, minY >> FixedPoint.FractionBits, maxX >> FixedPoint.FractionBits, maxY >> FixedPoint.FractionBits)
            : default;
        return true;
    }

    // M, then three lines, then optionally a fourth line back to the start, then optionally Close.
    private static bool HasRectangleVerbs(ReadOnlySpan<PathVerb> verbs, out int pointCount)
    {
        pointCount = 0;
        int count = verbs.Length;
        if (count > 0 && verbs[count - 1] == PathVerb.Close)
        {
            count--;
        }

        if (count is not (4 or 5) || verbs[0] != PathVerb.MoveTo)
        {
            return false;
        }

        for (int i = 1; i < count; i++)
        {
            if (verbs[i] != PathVerb.LineTo)
            {
                return false;
            }
        }

        pointCount = count;
        return true;
    }

    // The device point of a path point in fixed point: the arithmetic of DeviceFlattener (double, rounded to float once), then the
    // conversion of the walk.
    private static (int X, int Y) ToFixed(Vector2 point, in Matrix3x2 m)
    {
        if (m.IsIdentity)
        {
            return (FixedPoint.ToFixed(point.X), FixedPoint.ToFixed(point.Y));
        }

        double px = point.X;
        double py = point.Y;
        double mx = ((px * m.M11) + (py * m.M21)) + m.M31;
        double my = ((px * m.M12) + (py * m.M22)) + m.M32;
        return (FixedPoint.ToFixed((float)mx), FixedPoint.ToFixed((float)my));
    }
}
