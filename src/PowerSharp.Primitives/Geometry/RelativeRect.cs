// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// Four edge offsets expressed as <see cref="Ratio"/> values of the width and height of a reference rectangle:
/// DrawingML <c>CT_RelativeRect</c> (<c>a:srcRect</c>, <c>a:fillRect</c>, <c>a:fillToRect</c>, <c>a:tileRect</c> with the
/// attributes <c>l</c>, <c>t</c>, <c>r</c> and <c>b</c>; FR-CORE-086). The default value is <see cref="None"/>.
/// </summary>
/// <remarks>
/// <para>
/// A positive ratio moves its edge inward, a negative ratio moves it outward: a picture crop of 10 percent on the left is
/// <c>Left = 10%</c>, and padding of 25 percent on the right is <c>Right = -25%</c>. The left and right ratios are fractions
/// of the width of the reference rectangle, the top and bottom ratios fractions of its height. The ratios are stored
/// exactly as given (they are not clamped); the schema type <c>ST_Percentage</c> allows any value, and a file may hold
/// offsets that sum to 100 percent or more.
/// </para>
/// <para>
/// Equality and hashing use the four <see cref="Ratio.Units"/> values.
/// </para>
/// </remarks>
/// <param name="Left">The inward offset of the left edge, as a ratio of the width.</param>
/// <param name="Top">The inward offset of the top edge, as a ratio of the height.</param>
/// <param name="Right">The inward offset of the right edge, as a ratio of the width.</param>
/// <param name="Bottom">The inward offset of the bottom edge, as a ratio of the height.</param>
public readonly record struct RelativeRect(Ratio Left, Ratio Top, Ratio Right, Ratio Bottom)
{
    /// <summary>The relative rectangle with zero offsets on every side, the schema default of every attribute. Equal to <see langword="default"/>.</summary>
    public static readonly RelativeRect None = new RelativeRect(Ratio.Zero, Ratio.Zero, Ratio.Zero, Ratio.Zero);

    /// <summary>Gets a value that tells whether all four offsets are zero, so that <see cref="ApplyTo(Rect2D)"/> returns its argument unchanged.</summary>
    public bool IsNone => Left.Units == 0 && Top.Units == 0 && Right.Units == 0 && Bottom.Units == 0;

    /// <summary>
    /// Applies the offsets to a reference rectangle and returns the resulting rectangle (FR-CORE-086).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The new left edge is <c>bounds.Left + Left.Of(bounds.Width)</c>, the new right edge is
    /// <c>bounds.Right - Right.Of(bounds.Width)</c>, and likewise for the top and bottom edges with the height. Each
    /// offset is computed exactly with <see cref="Ratio.Of(Length)"/> (rounded once to the nearest EMU, ties away from
    /// zero), so the offsets do not depend on each other and rounding never accumulates. The width and height of the result
    /// are the differences of the edges.
    /// </para>
    /// <para>
    /// Offsets that sum to 100 percent or more on one axis give a zero or negative extent, which is kept as is (like
    /// <see cref="Rect2D.Inflate(Insets)"/> and <see cref="Rect2D.Deflate(Insets)"/>); callers check <see cref="Rect2D.IsEmpty"/>.
    /// A reference rectangle with negative extents is used as given, so the result is the mirror image of the one for its
    /// normalized form; call <see cref="Rect2D.Normalize"/> first when that is not wanted.
    /// </para>
    /// </remarks>
    /// <param name="bounds">The reference rectangle, for example the extent of an image or the bounds of a shape.</param>
    /// <returns>The rectangle with the four edges moved.</returns>
    /// <exception cref="System.OverflowException">An offset or an edge does not fit in 64 bits of EMU.</exception>
    public Rect2D ApplyTo(Rect2D bounds)
    {
        Length width = bounds.Width;
        Length height = bounds.Height;
        Length left = bounds.Left + Left.Of(width);
        Length top = bounds.Top + Top.Of(height);
        Length right = bounds.Right - Right.Of(width);
        Length bottom = bounds.Bottom - Bottom.Of(height);
        return Rect2D.FromEdges(left, top, right, bottom);
    }

    /// <summary>Formats the offsets as <c>(Left, Top, Right, Bottom)</c> in percent with the invariant culture.</summary>
    /// <returns>The text form, for example <c>(10%, 0%, -25%, 12.5%)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({Left}, {Top}, {Right}, {Bottom})");
    }
}
