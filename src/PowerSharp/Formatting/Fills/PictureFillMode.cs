// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

/// <summary>
/// How a picture fill is laid out in its box (FR-FMT-050): <see cref="StretchMode"/> (<c>a:stretch</c>) or <see cref="TileMode"/> (<c>a:tile</c>).
/// A <see langword="null"/> mode on a <see cref="PictureFill"/> means neither element was declared and the fill renders like <see cref="TileMode.Default"/>, as in PowerPoint.
/// </summary>
/// <remarks>Maps to <c>a:stretch</c> and <c>a:tile</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract record PictureFillMode
{
    private protected PictureFillMode()
    {
    }
}

/// <summary>
/// Stretch the (cropped) image over the fill box inset by an optional fill rectangle (<c>a:stretch</c> with <c>a:fillRect</c>).
/// </summary>
/// <remarks>
/// A <see langword="null"/> <see cref="FillRect"/> (no <c>a:fillRect</c> child) and <see cref="RelativeRect.None"/> (an empty <c>a:fillRect</c>) paint the same
/// but are different values, so a file round-trips as it was written. Negative offsets push the image beyond the box.
/// </remarks>
/// <param name="FillRect">The fill rectangle as ratios of the box, or <see langword="null"/> when the file declares none.</param>
public sealed record StretchMode(RelativeRect? FillRect) : PictureFillMode;

/// <summary>
/// Repeat the (cropped) image as tiles (<c>a:tile</c>): the offsets, scales, flip and alignment of the first tile (FR-FMT-050, SR-FMT-036).
/// </summary>
/// <param name="OffsetX">The horizontal offset of the first tile from the alignment point (<c>tx</c>, default 0).</param>
/// <param name="OffsetY">The vertical offset of the first tile from the alignment point (<c>ty</c>, default 0).</param>
/// <param name="ScaleX">The horizontal scale of the tile (<c>sx</c>, default 100 percent).</param>
/// <param name="ScaleY">The vertical scale of the tile (<c>sy</c>, default 100 percent).</param>
/// <param name="Flip">How alternate tiles are mirrored (<c>flip</c>, default <see cref="TileFlip.None"/>).</param>
/// <param name="Alignment">Where the first tile is anchored in the box (<c>algn</c>, default <see cref="RectAlignment.TopLeft"/>).</param>
/// <remarks>Maps to <c>a:tile</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record TileMode(Length OffsetX, Length OffsetY, Ratio ScaleX, Ratio ScaleY, TileFlip Flip, RectAlignment Alignment) : PictureFillMode
{
    /// <summary>Gets the tile with every attribute at its schema default: no offset, 100 percent scale, no flip, top-left alignment.</summary>
    /// <remarks>Part of the mapping of <c>a:tile</c> (ECMA-376 Part 1).</remarks>
    public static TileMode Default { get; } = new(Length.Zero, Length.Zero, Ratio.One, Ratio.One, TileFlip.None, RectAlignment.TopLeft);
}
