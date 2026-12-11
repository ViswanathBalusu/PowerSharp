// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The result of <see cref="TileMapping.Map(double, double)"/>: the tile that holds a point and where the point lies within it.
/// </summary>
/// <remarks>
/// <see cref="X"/> and <see cref="Y"/> are measured from the top-left corner of the tile, in the units of the tile (so within
/// [0, tile width] and [0, tile height]), in the coordinate system of the tile content: in a tile that is mirrored along an axis
/// the coordinate runs backwards, so the content of every tile is the same picture and a seam between a tile and its mirrored
/// neighbour is continuous. When <see cref="IsCovered"/> is <see langword="false"/> the point is not painted and
/// <see cref="X"/> and <see cref="Y"/> are zero; for <see cref="ImageTileMode.None"/> the indexes then still name the cell of the
/// grid that holds the point, and for a point that has no finite position or lies more than 2^53 tiles away they are zero.
/// </remarks>
/// <param name="IndexX">The column of the tile; 0 is the tile whose top-left corner is the origin of the mapping, negative columns lie to its left.</param>
/// <param name="IndexY">The row of the tile; 0 is the tile whose top-left corner is the origin of the mapping, negative rows lie above it.</param>
/// <param name="X">The horizontal position within the tile content.</param>
/// <param name="Y">The vertical position within the tile content.</param>
/// <param name="IsCovered">Whether the point is painted: always for a repeating mapping, and only inside the single tile for <see cref="ImageTileMode.None"/>.</param>
internal readonly record struct TileSample(long IndexX, long IndexY, double X, double Y, bool IsCovered);
