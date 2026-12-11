// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The t formula of <see cref="ShapeGradientPaint"/> as the reference evaluator uses it (spec 03 section 6.5, FR-DLS-035):
/// <c>t = d_focus / (d_focus + d_boundary)</c> with exact distances, the boundary being the flattened shape outline.
/// </summary>
/// <remarks>
/// <para>
/// <c>d_focus</c> is the Euclidean distance from the point to the focus rectangle (0 inside it, on its edge or when the
/// rectangle is empty and the point is on it) and <c>d_boundary</c> the exact distance from the point to the nearest segment of the
/// flattened boundary (see <see cref="BoundaryIndex"/>). t is 0 anywhere in the focus rectangle, 1 on the boundary outside the
/// focus rectangle, and in between it grows with the distance from the focus rectangle and falls with the distance to the
/// boundary; it always lies in [0, 1], so the gradient has no extend mode.
/// </para>
/// <para>
/// The formula uses unsigned distances and does not test whether the point is inside the shape, as the paint is applied to
/// a fill, stroke or text that lies in the shape, and the formula needs no fill rule. A point outside the shape gets the
/// value of the same formula, which stays in [0, 1].
/// </para>
/// <para>
/// A boundary without segments (an empty path, or subpaths of one point) has no distance to normalize with: d_boundary is
/// infinite and t is 0 everywhere, the limit of the formula. The boundary is flattened once, within
/// <see cref="BoundaryIndex.FlatteningTolerance(Path)"/> (1e-4 of the larger extent of the control points), so the distance to the
/// true curve differs from the evaluated one by at most that tolerance. An instance keeps no mutable state and may be queried from
/// any number of threads; building it costs the flattening and the tree, so a caller that evaluates many points should
/// reuse it.
/// </para>
/// </remarks>
internal sealed class ShapeGradient
{
    private readonly BoundaryIndex _boundary;
    private readonly double _focusLeft;
    private readonly double _focusTop;
    private readonly double _focusRight;
    private readonly double _focusBottom;

    /// <summary>Prepares the evaluator for a boundary and a focus rectangle.</summary>
    /// <param name="boundary">The shape boundary, in paint space.</param>
    /// <param name="focus">The focus rectangle, in paint space.</param>
    /// <exception cref="ArgumentNullException"><paramref name="boundary"/> is <see langword="null"/>.</exception>
    internal ShapeGradient(Path boundary, RectangleF focus)
        : this(BoundaryIndex.Create(boundary, BoundaryIndex.FlatteningTolerance(boundary)), focus)
    {
    }

    /// <summary>Prepares the evaluator from an already built boundary index.</summary>
    /// <param name="boundary">The index of the flattened boundary.</param>
    /// <param name="focus">The focus rectangle, in paint space.</param>
    internal ShapeGradient(BoundaryIndex boundary, RectangleF focus)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        _boundary = boundary;
        _focusLeft = focus.X;
        _focusTop = focus.Y;
        _focusRight = (double)focus.X + focus.Width;
        _focusBottom = (double)focus.Y + focus.Height;
    }

    /// <summary>Gets the Euclidean distance from a point to a rectangle, which is 0 inside it and on its edge.</summary>
    /// <param name="focus">The rectangle.</param>
    /// <param name="x">The x coordinate of the point.</param>
    /// <param name="y">The y coordinate of the point.</param>
    /// <returns>The distance.</returns>
    internal static double DistanceToRectangle(RectangleF focus, double x, double y)
    {
        double left = focus.X;
        double top = focus.Y;
        return DistanceToRectangle(left, top, left + focus.Width, top + focus.Height, x, y);
    }

    /// <summary>Combines the two distances into t.</summary>
    /// <param name="focusDistance">The distance to the focus rectangle.</param>
    /// <param name="boundaryDistance">The distance to the boundary; positive infinity when there is none.</param>
    /// <returns>t in [0, 1]; NaN when an argument is NaN.</returns>
    internal static double Combine(double focusDistance, double boundaryDistance)
    {
        if (double.IsNaN(focusDistance) || double.IsNaN(boundaryDistance))
        {
            return double.NaN;
        }

        if (focusDistance <= 0.0 || double.IsPositiveInfinity(boundaryDistance))
        {
            return 0.0;
        }

        double t = focusDistance / (focusDistance + boundaryDistance);
        return t < 1.0 ? t : 1.0;
    }

    /// <summary>Gets the exact distance from a point to the flattened boundary.</summary>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>The distance; positive infinity when the boundary has no segment.</returns>
    internal double DistanceToBoundary(double x, double y)
    {
        return _boundary.Distance(x, y);
    }

    /// <summary>Gets the distance from a point to the focus rectangle.</summary>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>The distance; 0 inside the rectangle.</returns>
    internal double DistanceToFocus(double x, double y)
    {
        return DistanceToRectangle(_focusLeft, _focusTop, _focusRight, _focusBottom, x, y);
    }

    /// <summary>Gets the gradient parameter of a point.</summary>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>t in [0, 1]; NaN when a coordinate is NaN.</returns>
    internal double T(double x, double y)
    {
        if (double.IsNaN(x) || double.IsNaN(y))
        {
            return double.NaN;
        }

        double focusDistance = DistanceToFocus(x, y);
        if (focusDistance <= 0.0)
        {
            return 0.0;
        }

        return Combine(focusDistance, _boundary.Distance(x, y));
    }

    /// <summary>Gets the color of the gradient at a point of its paint space.</summary>
    /// <param name="ramp">The ramp prepared from the stops, space and alpha mode of the paint.</param>
    /// <param name="x">The x coordinate in paint space.</param>
    /// <param name="y">The y coordinate in paint space.</param>
    /// <returns>The straight-alpha color; transparent black when a coordinate is NaN.</returns>
    internal ColorF Evaluate(GradientRamp ramp, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(ramp);
        return ramp.Evaluate(T(x, y));
    }

    private static double DistanceToRectangle(double left, double top, double right, double bottom, double x, double y)
    {
        double dx = Math.Max(Math.Max(left - x, x - right), 0.0);
        double dy = Math.Max(Math.Max(top - y, y - bottom), 0.0);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
