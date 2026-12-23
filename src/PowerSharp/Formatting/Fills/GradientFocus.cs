// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

/// <summary>
/// The PowerPoint "direction" presets of a path gradient (FR-FMT-024): from the center and from each of the four corners, as the
/// focus rectangle (<c>a:fillToRect</c>) and tile rectangle (<c>a:tileRect</c>) that PowerPoint writes for them. Use the pair
/// with the path-gradient helper of <see cref="Fill"/>, or put the focus in a <see cref="PathShading"/> and the tile in
/// <see cref="GradientFill.TileRect"/>.
/// </summary>
/// <remarks>
/// The center preset has a point focus in the middle of the tile rectangle (all four insets 50 percent) and an empty tile
/// rectangle. A corner preset has a point focus at that corner and a tile rectangle that extends the fill box by 100 percent
/// on the two sides away from the corner, so the last stop lies at the far corner of the doubled box.
/// </remarks>
public static class GradientFocus
{
    private const int Half = 50_000;
    private const int Whole = 100_000;

    /// <summary>Gets the focus and tile rectangles of the "from center" preset: <c>l=t=r=b=50000</c> and an empty tile rectangle.</summary>
    /// <remarks>Part of the mapping of <c>a:fillToRect</c> (ECMA-376 Part 1).</remarks>
    public static (RelativeRect Focus, RelativeRect Tile) Center => (
        new RelativeRect(new Ratio(Half), new Ratio(Half), new Ratio(Half), new Ratio(Half)),
        RelativeRect.None);

    /// <summary>Gets the focus and tile rectangles of a "from corner" preset.</summary>
    /// <param name="corner">The corner the gradient starts from.</param>
    /// <returns>
    /// The focus rectangle, a point at <paramref name="corner"/>, and the tile rectangle, which extends the fill box by
    /// 100 percent (<c>-100000</c>) on the two sides away from the corner.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="corner"/> is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:fillToRect</c> (ECMA-376 Part 1).</remarks>
    public static (RelativeRect Focus, RelativeRect Tile) FromCorner(RectCorner corner)
    {
        // Order of the rectangle members: left, top, right, bottom.
        return corner switch
        {
            RectCorner.TopLeft => (Rect(0, 0, Whole, Whole), Rect(0, 0, -Whole, -Whole)),
            RectCorner.TopRight => (Rect(Whole, 0, 0, Whole), Rect(-Whole, 0, 0, -Whole)),
            RectCorner.BottomLeft => (Rect(0, Whole, Whole, 0), Rect(0, -Whole, -Whole, 0)),
            RectCorner.BottomRight => (Rect(Whole, Whole, 0, 0), Rect(-Whole, -Whole, 0, 0)),
            _ => throw new ArgumentOutOfRangeException(nameof(corner), corner, "The corner is not a defined member."),
        };
    }

    private static RelativeRect Rect(int left, int top, int right, int bottom)
    {
        return new RelativeRect(new Ratio(left), new Ratio(top), new Ratio(right), new Ratio(bottom));
    }
}

/// <summary>A corner of a rectangle, the starting point of a <see cref="GradientFocus.FromCorner(RectCorner)"/> preset.</summary>
/// <remarks>Maps to ST_RectAlignment (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum RectCorner
{
    /// <summary>The top-left corner.</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    TopLeft,

    /// <summary>The top-right corner.</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    TopRight,

    /// <summary>The bottom-left corner.</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    BottomLeft,

    /// <summary>The bottom-right corner.</summary>
    /// <remarks>A value of ST_RectAlignment (ECMA-376 Part 1).</remarks>
    BottomRight,
}
