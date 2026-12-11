// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// A size in model space with exact <see cref="Length"/> extents (OOXML <c>CT_PositiveSize2D</c> when both extents
/// are not negative; FR-CORE-080). The default value is the zero size.
/// </summary>
/// <remarks>
/// The extents are stored exactly as given, including negative values, which a file may contain; use
/// <see cref="IsNonNegative"/> to tell whether the size is a valid <c>CT_PositiveSize2D</c> and <see cref="IsEmpty"/>
/// to tell whether it has no area. Equality and hashing use the two EMU values.
/// </remarks>
/// <param name="Width">The extent along x.</param>
/// <param name="Height">The extent along y.</param>
public readonly record struct Size2D(Length Width, Length Height)
{
    /// <summary>The zero size. Equal to <see langword="default"/>.</summary>
    public static readonly Size2D Zero = new Size2D(Length.Zero, Length.Zero);

    /// <summary>Gets a value that tells whether the size has no area: the width or the height is zero or negative.</summary>
    public bool IsEmpty => Width.Emu <= 0 || Height.Emu <= 0;

    /// <summary>Gets a value that tells whether neither extent is negative, as <c>CT_PositiveSize2D</c> requires.</summary>
    public bool IsNonNegative => Width.Emu >= 0 && Height.Emu >= 0;

    /// <summary>Converts the size to page space: each extent with <see cref="Length.ToPagePoints"/> (FR-CORE-088).</summary>
    /// <returns>The size in points, as 32-bit floats.</returns>
    public SizeF ToPageSize()
    {
        return new SizeF(Width.ToPagePoints(), Height.ToPagePoints());
    }

    /// <summary>Converts a size to page space; see <see cref="ToPageSize"/>. The conversion is explicit because it can lose precision.</summary>
    /// <param name="size">The size to convert.</param>
    public static explicit operator SizeF(Size2D size)
    {
        return size.ToPageSize();
    }

    /// <summary>Formats the size as <c>Width x Height</c> in EMU with the invariant culture, for example <c>9144000 x 6858000</c>.</summary>
    /// <returns>The text form.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Width.Emu} x {Height.Emu}");
    }
}
