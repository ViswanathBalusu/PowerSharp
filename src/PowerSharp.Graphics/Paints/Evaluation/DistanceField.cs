// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// A sampled approximation of the distance from a shape boundary, for rasterizers that cannot afford an exact query per
/// pixel (spec 03 section 6.5, FR-DLS-035): the exact distances at the nodes of a regular grid, read back by bilinear interpolation.
/// </summary>
/// <remarks>
/// <para>
/// <b>Error bound.</b> The grid spacing is <see cref="NodeSpacingInPixels"/> (0.6) device pixels. The distance to a set is
/// 1-Lipschitz, and a bilinear interpolation is a convex combination of the four corner values, so inside a cell its error is at
/// most <c>Σ wᵢ |p − nᵢ|</c> for the bilinear weights wᵢ, which peaks at the cell center with the value <c>spacing × √2 / 2</c> = <see cref="InterpolationErrorInPixels"/>
/// (about 0.424) device pixel; this holds for any boundary, including near corners and medial axes. The boundary is flattened
/// with a tolerance of at most 0.05 pixel, so the field is within 0.475 pixel of the distance to the true curve and within
/// <see cref="InterpolationErrorInPixels"/> of the exact distance to the flattened boundary. Node values are stored as
/// <see cref="float"/>, which adds a relative 6e-8 of the largest distance (below 0.001 pixel for fields of at most 2500 pixels).
/// </para>
/// <para>
/// <b>Coverage.</b> The grid covers the bounds of the flattened boundary plus a margin of two cells on each side
/// (<see cref="Left"/>, <see cref="Top"/>, <see cref="Width"/>, <see cref="Height"/>). The bound above holds inside that
/// rectangle. Outside it a query returns the value at the nearest point of the rectangle plus the distance to it, an upper
/// bound of the exact distance (by the Lipschitz property) that exceeds it by at most the bound above plus twice the distance
/// outside the rectangle.
/// </para>
/// <para>
/// <b>Size.</b> The field has at most <see cref="MaxNodes"/> nodes (64 MiB), which limits the extent of the boundary to about
/// 2400 device pixels on a side. Building costs one exact query per node. The field is immutable, deterministic, and safe to read
/// from any number of threads.
/// </para>
/// </remarks>
internal sealed class DistanceField
{
    /// <summary>The spacing of the grid nodes in device pixels.</summary>
    internal const double NodeSpacingInPixels = 0.6;

    /// <summary>The largest error of the interpolation against the exact distance to the flattened boundary, in device pixels.</summary>
    internal const double InterpolationErrorInPixels = NodeSpacingInPixels * 0.70710678118654757;

    /// <summary>The largest number of nodes of a field.</summary>
    internal const int MaxNodes = 1 << 24;

    private const double MaxFlatteningToleranceInPixels = 0.05;
    private const double MarginInCells = 2.0;

    private readonly float[] _values;
    private readonly int _columns;
    private readonly int _rows;
    private readonly double _left;
    private readonly double _top;
    private readonly double _spacing;

    private DistanceField(float[] values, int columns, int rows, double left, double top, double spacing, double pixelSize, RectangleF focus)
    {
        _values = values;
        _columns = columns;
        _rows = rows;
        _left = left;
        _top = top;
        _spacing = spacing;
        PixelSize = pixelSize;
        Focus = focus;
    }

    /// <summary>Gets the size of a device pixel, in the units of the path.</summary>
    internal double PixelSize { get; }

    /// <summary>Gets the focus rectangle that t is measured from.</summary>
    internal RectangleF Focus { get; }

    /// <summary>Gets the number of grid columns; 0 when the boundary has no segment.</summary>
    internal int Columns => _columns;

    /// <summary>Gets the number of grid rows; 0 when the boundary has no segment.</summary>
    internal int Rows => _rows;

    /// <summary>Gets the distance between grid nodes, in the units of the path.</summary>
    internal double Spacing => _spacing;

    /// <summary>Gets the x coordinate of the left edge of the covered rectangle.</summary>
    internal double Left => _left;

    /// <summary>Gets the y coordinate of the top edge of the covered rectangle.</summary>
    internal double Top => _top;

    /// <summary>Gets the width of the covered rectangle.</summary>
    internal double Width => _columns == 0 ? 0.0 : (_columns - 1) * _spacing;

    /// <summary>Gets the height of the covered rectangle.</summary>
    internal double Height => _rows == 0 ? 0.0 : (_rows - 1) * _spacing;

    /// <summary>Gets the node values in row-major order: the distance from the node at column <c>i</c> and row <c>j</c> is at index <c>j × Columns + i</c>.</summary>
    internal ReadOnlySpan<float> Values => _values;

    /// <summary>Gets a value that tells whether the boundary has no segment, so every distance is infinite and every t is 0.</summary>
    internal bool IsEmpty => _columns == 0;

    /// <summary>Builds the field of a shape.</summary>
    /// <param name="path">The shape boundary; every subpath is treated as closed.</param>
    /// <param name="focus">The focus rectangle, in the space of the path.</param>
    /// <param name="pixelSize">The size of a device pixel in the units of the path; positive and finite.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="pixelSize"/> is not positive and finite, <paramref name="focus"/> has a field that is not finite, or the
    /// boundary is so large for the pixel size that the grid would need more than <see cref="MaxNodes"/> nodes.
    /// </exception>
    internal static DistanceField Build(Path path, RectangleF focus, float pixelSize)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!(pixelSize > 0f) || !float.IsFinite(pixelSize))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelSize), pixelSize, "The pixel size must be positive and finite.");
        }

        if (!focus.IsFinite)
        {
            throw new ArgumentOutOfRangeException(nameof(focus), focus, "The focus rectangle must be finite.");
        }

        float tolerance = Math.Min(BoundaryIndex.FlatteningTolerance(path), (float)(MaxFlatteningToleranceInPixels * pixelSize));
        if (!(tolerance > 0f))
        {
            tolerance = float.Epsilon;
        }

        var index = BoundaryIndex.Create(path, tolerance);
        if (index.IsEmpty)
        {
            return new DistanceField([], 0, 0, 0.0, 0.0, 0.0, pixelSize, focus);
        }

        double spacing = NodeSpacingInPixels * pixelSize;
        double margin = MarginInCells * spacing;
        double left = index.MinX - margin;
        double top = index.MinY - margin;
        double columnsEstimate = Math.Ceiling((index.MaxX - index.MinX + (2.0 * margin)) / spacing) + 1.0;
        double rowsEstimate = Math.Ceiling((index.MaxY - index.MinY + (2.0 * margin)) / spacing) + 1.0;
        if (!(columnsEstimate * rowsEstimate <= MaxNodes))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelSize), pixelSize, "The boundary needs more grid nodes than a distance field may have.");
        }

        int columns = (int)columnsEstimate;
        int rows = (int)rowsEstimate;
        float[] values = new float[columns * rows];
        for (int j = 0; j < rows; j++)
        {
            double y = top + (j * spacing);
            for (int i = 0; i < columns; i++)
            {
                values[(j * columns) + i] = (float)index.Distance(left + (i * spacing), y);
            }
        }

        return new DistanceField(values, columns, rows, left, top, spacing, pixelSize, focus);
    }

    /// <summary>Gets the approximate distance from a point to the boundary.</summary>
    /// <param name="x">The x coordinate, in the space of the path.</param>
    /// <param name="y">The y coordinate, in the space of the path.</param>
    /// <returns>The interpolated distance (see the remarks of the type for its error); positive infinity when the boundary has no segment; NaN when a coordinate is NaN.</returns>
    internal double DistanceToBoundary(double x, double y)
    {
        if (_columns == 0)
        {
            return double.PositiveInfinity;
        }

        if (double.IsNaN(x) || double.IsNaN(y))
        {
            return double.NaN;
        }

        double u = (x - _left) / _spacing;
        double v = (y - _top) / _spacing;
        double maxU = _columns - 1;
        double maxV = _rows - 1;
        double extra = 0.0;
        if (u < 0.0 || u > maxU || v < 0.0 || v > maxV)
        {
            double cu = Math.Min(Math.Max(u, 0.0), maxU);
            double cv = Math.Min(Math.Max(v, 0.0), maxV);
            double dx = (u - cu) * _spacing;
            double dy = (v - cv) * _spacing;
            extra = Math.Sqrt((dx * dx) + (dy * dy));
            u = cu;
            v = cv;
        }

        int i0 = Math.Min((int)u, _columns - 2);
        int j0 = Math.Min((int)v, _rows - 2);
        double fx = u - i0;
        double fy = v - j0;
        int k = (j0 * _columns) + i0;
        double top = (_values[k] * (1.0 - fx)) + (_values[k + 1] * fx);
        double bottom = (_values[k + _columns] * (1.0 - fx)) + (_values[k + _columns + 1] * fx);
        return (top * (1.0 - fy)) + (bottom * fy) + extra;
    }

    /// <summary>Gets the gradient parameter of a point from the sampled distance and the exact distance to the focus rectangle.</summary>
    /// <param name="x">The x coordinate, in the space of the path.</param>
    /// <param name="y">The y coordinate, in the space of the path.</param>
    /// <returns>t in [0, 1]; NaN when a coordinate is NaN.</returns>
    internal double T(double x, double y)
    {
        if (double.IsNaN(x) || double.IsNaN(y))
        {
            return double.NaN;
        }

        double focusDistance = ShapeGradient.DistanceToRectangle(Focus, x, y);
        return focusDistance <= 0.0 ? 0.0 : ShapeGradient.Combine(focusDistance, DistanceToBoundary(x, y));
    }
}
