// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>The position of a tile origin or an anchor inside a rectangle (<c>ST_RectAlignment</c>, FR-FMT-001).</summary>
public enum RectAlignment
{
    /// <summary>Top left corner (<c>tl</c>).</summary>
    TopLeft,

    /// <summary>Middle of the top edge (<c>t</c>).</summary>
    Top,

    /// <summary>Top right corner (<c>tr</c>).</summary>
    TopRight,

    /// <summary>Middle of the left edge (<c>l</c>).</summary>
    Left,

    /// <summary>Centre (<c>ctr</c>).</summary>
    Center,

    /// <summary>Middle of the right edge (<c>r</c>).</summary>
    Right,

    /// <summary>Bottom left corner (<c>bl</c>).</summary>
    BottomLeft,

    /// <summary>Middle of the bottom edge (<c>b</c>).</summary>
    Bottom,

    /// <summary>Bottom right corner (<c>br</c>).</summary>
    BottomRight,
}
