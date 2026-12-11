// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The content of the tiles of a <see cref="PatternPaint"/> as the reference evaluator sees it (spec 03 section 4.3,
/// FR-DLS-033, FR-DLS-036): the color of the tile at a point. The seam keeps <c>PowerSharp.Graphics</c> free of a rasterizer, which
/// is what draws a sub-list.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PatternEvaluator"/> finds the tile and the position within it and asks the source for the color there. A tile that is a
/// sub-list is drawn by a rasterizer, so the implementation is the business of the test or backend that has one; for a tile that is
/// an image <see cref="ImageTileSource"/> is one. A source may be called from several threads when the evaluator is, so an implementation
/// that has state guards it.
/// </para>
/// <para>
/// The position is in <em>tile space</em>, the space in which the sub-list is drawn and in which <see cref="PatternPaint.TileRect"/>
/// is given, and lies within <see cref="PatternPaint.TileRect"/> (the right and bottom edges can be reached through rounding). It is
/// the same for every tile of the grid, because a pattern does not flip; whether the source reports a point on the edge of the tile as
/// part of this tile or of its neighbour is up to the picture, and the evaluator maps points on the left and top edge of a tile into
/// this tile.
/// </para>
/// </remarks>
internal interface ITileSource
{
    /// <summary>Gets the color of the tile content at a point of tile space.</summary>
    /// <param name="pattern">The pattern whose tile is asked for; it names the sub-list or image and the tile rectangle.</param>
    /// <param name="x">The x coordinate in tile space, within the horizontal extent of <see cref="PatternPaint.TileRect"/>.</param>
    /// <param name="y">The y coordinate in tile space, within the vertical extent of <see cref="PatternPaint.TileRect"/>.</param>
    /// <returns>The straight-alpha color; transparent black where the tile is empty.</returns>
    ColorF Sample(PatternPaint pattern, double x, double y);
}
