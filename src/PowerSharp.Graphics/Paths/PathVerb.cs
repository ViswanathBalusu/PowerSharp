// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// One drawing instruction of a <see cref="Path"/> (spec 03 section 4.2, FR-DLS-020). Each verb consumes a fixed number of
/// points from the path's point array; see <see cref="PathVerbExtensions.PointCount(PathVerb)"/>.
/// </summary>
/// <remarks>
/// The enumeration is one byte wide so that a path stores its verbs compactly. The numeric values are stable; they are
/// written to the binary display-list encoding and hashed by resource interning.
/// </remarks>
public enum PathVerb : byte
{
    /// <summary>Starts a new subpath at one point; it draws nothing by itself.</summary>
    MoveTo = 0,

    /// <summary>A straight segment from the current point to one end point.</summary>
    LineTo = 1,

    /// <summary>A quadratic Bézier segment from the current point, with one control point and one end point.</summary>
    QuadTo = 2,

    /// <summary>A cubic Bézier segment from the current point, with two control points and one end point.</summary>
    CubicTo = 3,

    /// <summary>
    /// Closes the current subpath with a straight segment back to its start point; it has no points. The next subpath starts
    /// at the same start point unless a <see cref="MoveTo"/> follows.
    /// </summary>
    Close = 4,
}
