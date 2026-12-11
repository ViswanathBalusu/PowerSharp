// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// How the texels that lie beyond the edge of a tile are addressed along one axis when an image is sampled with interpolation
/// (spec 03 section 6.4, FR-DLS-036): the rule that makes a filtered tiled image continuous across tile seams.
/// </summary>
internal enum TileAddressing
{
    /// <summary>The edge texel repeats; the image is not tiled along this axis (<see cref="ImageTileMode.None"/>).</summary>
    Clamp = 0,

    /// <summary>The texels of the next tile are the texels of the same image, so the opposite edge is the neighbour (tiles that are not flipped along this axis).</summary>
    Wrap = 1,

    /// <summary>The next tile is mirrored, so the edge texel is its own neighbour across the seam (tiles that are flipped along this axis).</summary>
    Mirror = 2,
}
