// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The reference evaluator of <see cref="PatternPaint"/> (spec 03 section 4.3, FR-DLS-033, FR-DLS-036): the color of a pattern at
/// a point is the color of its tile at the position that the point has within the tile.
/// </summary>
/// <remarks>
/// <para>
/// The point is in the space of the command that uses the paint. The evaluator maps it into tile space with the inverse of
/// <see cref="PatternPaint.Transform"/>, finds the tile with <see cref="TileMapping.ForPattern(RectangleF)"/> (tiles of the size of
/// <see cref="PatternPaint.TileRect"/> from its origin, repeated without bound and without flipping) and asks the
/// <see cref="ITileSource"/> for the color at the position within the tile, in tile space. A transform that cannot be inverted draws
/// nothing (FR-DLS-037), as for the other paints, and so does a point that has a NaN or infinite coordinate.
/// </para>
/// <para>
/// The tiles are not resampled. How the tile source filters its content, nearest-neighbour for the 8 by 8 hatch tiles of chapter 10
/// or bilinear for an image, is its own rule, so the reference result of a pattern is exactly as precise as the source.
/// The evaluator keeps no state and is as thread-safe as the source.
/// </para>
/// </remarks>
internal static class PatternEvaluator
{
    /// <summary>Gets the color of a pattern at a point, with straight alpha.</summary>
    /// <param name="paint">The pattern.</param>
    /// <param name="point">The point in the space of the command that uses the paint.</param>
    /// <param name="tiles">The source of the tile content.</param>
    /// <returns>The straight-alpha color; transparent black where the pattern draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> or <paramref name="tiles"/> is <see langword="null"/>.</exception>
    internal static ColorF Evaluate(PatternPaint paint, PointF point, ITileSource tiles)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(tiles);
        if (!PaintEvaluator.TryToPaintSpace(paint.Transform, point, out double x, out double y))
        {
            return default;
        }

        TileSample sample = TileMapping.ForPattern(paint.TileRect).Map(x, y);
        if (!sample.IsCovered)
        {
            return default;
        }

        return tiles.Sample(paint, paint.TileRect.X + sample.X, paint.TileRect.Y + sample.Y);
    }
}
