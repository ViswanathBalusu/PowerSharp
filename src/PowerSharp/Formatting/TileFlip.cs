// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>How a tile is mirrored when it repeats (<c>ST_TileFlipMode</c>, FR-FMT-001).</summary>
public enum TileFlip
{
    /// <summary>Tiles repeat without mirroring (<c>none</c>).</summary>
    None,

    /// <summary>Alternate tiles are mirrored horizontally (<c>x</c>).</summary>
    X,

    /// <summary>Alternate tiles are mirrored vertically (<c>y</c>).</summary>
    Y,

    /// <summary>Alternate tiles are mirrored horizontally and vertically (<c>xy</c>).</summary>
    XY,
}
