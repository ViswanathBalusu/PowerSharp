// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>The position of a tile origin or an anchor inside a rectangle (<c>ST_RectAlignment</c>, FR-FMT-001).</summary>
/// <remarks>Maps to ST_RectAlignment (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum RectAlignment
{
    /// <summary>Top left corner (<c>tl</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    TopLeft,

    /// <summary>Middle of the top edge (<c>t</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    Top,

    /// <summary>Top right corner (<c>tr</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    TopRight,

    /// <summary>Middle of the left edge (<c>l</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    Left,

    /// <summary>Centre (<c>ctr</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    Center,

    /// <summary>Middle of the right edge (<c>r</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    Right,

    /// <summary>Bottom left corner (<c>bl</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    BottomLeft,

    /// <summary>Middle of the bottom edge (<c>b</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    Bottom,

    /// <summary>Bottom right corner (<c>br</c>).</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    BottomRight,
}
