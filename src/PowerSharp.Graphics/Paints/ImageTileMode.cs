// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// How an <see cref="ImagePaint"/> repeats its image (spec 03 section 4.3, FR-DLS-036); the values correspond to the
/// <c>flip</c> attribute of an OOXML <c>a:tile</c> element.
/// </summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding.</remarks>
public enum ImageTileMode
{
    /// <summary>The image is placed once and the rest of the filled area stays unpainted.</summary>
    None = 0,

    /// <summary>The image repeats in both directions without flipping.</summary>
    Tile = 1,

    /// <summary>The image repeats in both directions and every second column is mirrored horizontally.</summary>
    FlipX = 2,

    /// <summary>The image repeats in both directions and every second row is mirrored vertically.</summary>
    FlipY = 3,

    /// <summary>The image repeats in both directions and every second column and every second row is mirrored.</summary>
    FlipXY = 4,
}
