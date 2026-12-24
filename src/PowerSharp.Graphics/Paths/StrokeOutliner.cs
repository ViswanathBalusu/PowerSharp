// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Makes the outlines of strokes that a vector file cannot draw as strokes, for example because its format caps every dash. A file with the outline of every dash of a very fine pattern takes gigabytes, so
/// of a path with many dashes only those near what is seen are outlined, and a stroke with more than <see cref="MaxDashes"/> there has to be a picture.
/// </summary>
internal static class StrokeOutliner
{
    /// <summary>The largest number of dashes that are written as outlines; each takes some hundred characters.</summary>
    internal const int MaxDashes = 50_000;

    /// <summary>Makes the outline of a stroke in the space of its path.</summary>
    /// <param name="path">The stroked path.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="transform">The transform from the space of the path to the page.</param>
    /// <param name="tolerance">The largest distance between the outline and the exact stroke boundary, in points of the page.</param>
    /// <param name="visible">What is seen, in the space of the path, or <see langword="null"/> when it is not known.</param>
    /// <param name="outline">The outline, to be filled with the nonzero rule; <see cref="Path.Empty"/> when the stroke draws nothing and on failure.</param>
    /// <param name="isTooFine">Whether the stroke has more dashes than a file can hold.</param>
    /// <returns><see langword="false"/> for a hairline, which has no outline, when the outline overflows the range of single-precision numbers, and when the stroke is too fine.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(Path path, StrokeStyle style, Matrix3x2 transform, float tolerance, RectangleF? visible, out Path outline, out bool isTooFine)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        outline = Path.Empty;
        isTooFine = false;
        if (style.IsHairline)
        {
            return false;
        }

        try
        {
            isTooFine = !Stroker.TryStrokeWithin(path, style, Flattener.UserSpaceTolerance(transform, tolerance), ClipOf(visible), MaxDashes, out outline);
            return !isTooFine;
        }
        catch (ArgumentException)
        {
            // Only an outline beyond the float range fails here (the style and the tolerance are valid).
            return false;
        }
    }

    // The visible rectangle with as much again on every side, for effects that carry content into view.
    private static DashClip? ClipOf(RectangleF? visible)
    {
        return visible is { } seen
            ? new DashClip((double)seen.Left - seen.Width, (double)seen.Top - seen.Height, (double)seen.Right + seen.Width, (double)seen.Bottom + seen.Height)
            : null;
    }
}
