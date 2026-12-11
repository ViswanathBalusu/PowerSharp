// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// The distances from the four edges of a rectangle to an inner or outer rectangle, with exact <see cref="Length"/>
/// components (margins, padding and text insets; FR-CORE-080, FR-CORE-085). The default value is zero on every side.
/// </summary>
/// <remarks>
/// Components are stored exactly as given; a negative inset moves its edge the other way. Equality and hashing use the
/// four EMU values. <see cref="Rect2D.Inflate(Insets)"/> and <see cref="Rect2D.Deflate(Insets)"/> apply them.
/// </remarks>
/// <param name="Left">The distance on the left edge.</param>
/// <param name="Top">The distance on the top edge.</param>
/// <param name="Right">The distance on the right edge.</param>
/// <param name="Bottom">The distance on the bottom edge.</param>
public readonly record struct Insets(Length Left, Length Top, Length Right, Length Bottom)
{
    /// <summary>Insets of zero on every side. Equal to <see langword="default"/>.</summary>
    public static readonly Insets Zero = new Insets(Length.Zero, Length.Zero, Length.Zero, Length.Zero);

    /// <summary>Gets the sum of the left and right insets, with checked arithmetic.</summary>
    /// <exception cref="System.OverflowException">The sum does not fit in 64 bits of EMU.</exception>
    public Length Horizontal => Left + Right;

    /// <summary>Gets the sum of the top and bottom insets, with checked arithmetic.</summary>
    /// <exception cref="System.OverflowException">The sum does not fit in 64 bits of EMU.</exception>
    public Length Vertical => Top + Bottom;

    /// <summary>Gets a value that tells whether all four insets are zero.</summary>
    public bool IsZero => Left.Emu == 0 && Top.Emu == 0 && Right.Emu == 0 && Bottom.Emu == 0;

    /// <summary>Creates insets with the same value on every side.</summary>
    /// <param name="all">The inset of each edge.</param>
    /// <returns>The insets.</returns>
    public static Insets Uniform(Length all)
    {
        return new Insets(all, all, all, all);
    }

    /// <summary>Formats the insets as <c>(Left, Top, Right, Bottom)</c> in EMU with the invariant culture.</summary>
    /// <returns>The text form, for example <c>(91440, 45720, 91440, 45720)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({Left.Emu}, {Top.Emu}, {Right.Emu}, {Bottom.Emu})");
    }
}
