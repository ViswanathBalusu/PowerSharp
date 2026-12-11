// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// The position of the first tile of an <see cref="ImagePaint"/> within the area it fills, one of nine positions (spec 03
/// section 4.3, FR-DLS-036); the values correspond to the <c>algn</c> attribute of an OOXML <c>a:tile</c> element.
/// </summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding. <see cref="TopLeft"/> is zero because it is the default.</remarks>
public enum ImageAlignment
{
    /// <summary>The top-left corner. The default.</summary>
    TopLeft = 0,

    /// <summary>The middle of the top edge.</summary>
    Top = 1,

    /// <summary>The top-right corner.</summary>
    TopRight = 2,

    /// <summary>The middle of the left edge.</summary>
    Left = 3,

    /// <summary>The center.</summary>
    Center = 4,

    /// <summary>The middle of the right edge.</summary>
    Right = 5,

    /// <summary>The bottom-left corner.</summary>
    BottomLeft = 6,

    /// <summary>The middle of the bottom edge.</summary>
    Bottom = 7,

    /// <summary>The bottom-right corner.</summary>
    BottomRight = 8,
}
