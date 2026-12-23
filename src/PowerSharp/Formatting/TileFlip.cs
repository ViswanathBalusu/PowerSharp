// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>How a tile is mirrored when it repeats (<c>ST_TileFlipMode</c>, FR-FMT-001).</summary>
/// <remarks>Maps to ST_TileFlipMode (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum TileFlip
{
    /// <summary>Tiles repeat without mirroring (<c>none</c>).</summary>
    /// <remarks>A value of ST_TileFlipMode (ECMA-376 Part 1).</remarks>
    None,

    /// <summary>Alternate tiles are mirrored horizontally (<c>x</c>).</summary>
    /// <remarks>A value of ST_TileFlipMode (ECMA-376 Part 1).</remarks>
    X,

    /// <summary>Alternate tiles are mirrored vertically (<c>y</c>).</summary>
    /// <remarks>A value of ST_TileFlipMode (ECMA-376 Part 1).</remarks>
    Y,

    /// <summary>Alternate tiles are mirrored horizontally and vertically (<c>xy</c>).</summary>
    /// <remarks>A value of ST_TileFlipMode (ECMA-376 Part 1).</remarks>
    XY,
}
