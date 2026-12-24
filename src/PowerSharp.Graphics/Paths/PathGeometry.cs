// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Geometry operations on whole paths that every backend shares, so that their results match (spec 03 section 4.2, FR-DLS-021,
/// FR-DLS-100). Transform, bounds, flattening, stroking, dashing and hit testing live in <see cref="PathTransform"/>,
/// <see cref="PathBounds"/>, <see cref="Flattener"/>, <see cref="Stroker"/>, <see cref="Dasher"/> and <see cref="HitTester"/>.
/// </summary>
public static class PathGeometry
{
    /// <summary>
    /// Builds one outline that covers exactly the area that any of the paths covers when it is filled with the nonzero rule: the
    /// boolean union of outlines for compound lines, glow and synthetic bold (FR-DLS-100).
    /// </summary>
    /// <param name="paths">The outlines. Each one is filled with the nonzero rule on its own, its open subpaths closed as a fill closes them, so the direction of one path's contours never cancels another path's area.</param>
    /// <param name="tolerance">The flattening tolerance, in the space of the paths; it must be positive and finite. The result follows the true outline within this tolerance plus the snapping drift described below.</param>
    /// <returns>
    /// A path of straight closed contours, or <see cref="Path.Empty"/> when the union covers no area. Its winding number is 1
    /// inside the union and 0 outside, so it fills the same area with either fill rule.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Method.</b> Every path is flattened with <paramref name="tolerance"/> (<see cref="Flattener"/>), its edges are split at every
    /// crossing and labelled with their winding numbers by <see cref="SweepLine"/>, and the edges between an area of nonzero winding and
    /// one of zero winding are kept and chained into contours. The contours of all paths, which now have winding 1 inside and 0
    /// outside each path, go through the sweep line once more, and the edges between covered and uncovered area form the result.
    /// A single path needs only the first sweep.
    /// </para>
    /// <para>
    /// <b>Grid.</b> Points are snapped to a square grid whose step is the largest power of two not above <paramref name="tolerance"/>
    /// / 16, coarsened when needed so that every coordinate stays within 2²⁴ grid units (then the step is the float spacing of the
    /// largest coordinate). Every output coordinate is a whole multiple of the step and exact in <see cref="float"/>. Snap rounding
    /// moves an edge by about half a step per sweep; coordinates that are already multiples of the step come out unchanged.
    /// </para>
    /// <para>
    /// <b>Canonical form.</b> The area lies on the left of every contour edge (left as in <see cref="SweepEdge"/>): outer contours
    /// have positive signed area, which is counterclockwise when the y axis points up and clockwise on the y-down page, and holes
    /// negative. Consecutive collinear edges are merged. Where two pieces of the area touch at one point, each piece keeps its own
    /// contour. Each contour starts at its smallest vertex in the order of x, then y (the next vertex breaks the tie when a contour
    /// passes a vertex twice), and the contours are ordered by their first and second vertices. The result does not depend on the
    /// order of the paths, of their subpaths or of the start points of their contours, and it is bit-identical on every platform
    /// (FR-DLS-103).
    /// </para>
    /// <para>
    /// The call allocates working memory proportional to the number of flattened edges.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paths"/> contains <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    public static Path Union(IReadOnlyList<Path> paths, float tolerance)
    {
        return PathUnion.Union(paths, tolerance, CancellationToken.None);
    }

    /// <summary>Builds one outline that covers exactly the area of any of the paths, as <see cref="Union(IReadOnlyList{Path}, float)"/> does, until it is told to stop.</summary>
    /// <param name="paths">The outlines, each one filled with the nonzero rule on its own.</param>
    /// <param name="tolerance">The flattening tolerance, in the space of the paths; it must be positive and finite.</param>
    /// <param name="cancellationToken">Stops the work. The union of an outline with many crossings takes a while.</param>
    /// <returns>The path that <see cref="Union(IReadOnlyList{Path}, float)"/> gives.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paths"/> contains <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not positive and finite.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static Path Union(IReadOnlyList<Path> paths, float tolerance, CancellationToken cancellationToken)
    {
        return PathUnion.Union(paths, tolerance, cancellationToken);
    }
}
