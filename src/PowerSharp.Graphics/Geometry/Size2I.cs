// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Geometry;

/// <summary>
/// An integer size in device pixels (spec 03 section 3, IR-DLS-008). The default value is the zero size.
/// </summary>
/// <remarks>
/// <para>
/// Page space is measured in points and uses <see cref="SizeF"/>; <see cref="Size2I"/> is used where a count of pixels is
/// meant, for example the target size of an image materialization or a raster island. The type does not depend on
/// <c>System.Drawing</c>.
/// </para>
/// <para>
/// Components are stored as given, including negative values; <see cref="IsEmpty"/> is true for them and
/// <see cref="PixelCount"/> is zero. Consumers that cannot accept an empty size check <see cref="IsEmpty"/>.
/// </para>
/// </remarks>
/// <param name="Width">The extent along x in pixels.</param>
/// <param name="Height">The extent along y in pixels.</param>
public readonly record struct Size2I(int Width, int Height)
{
    /// <summary>Gets a value that tells whether the size has no pixels: the width or the height is zero or negative.</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Gets the number of pixels, <c>Width × Height</c>, computed in 64 bits; zero when <see cref="IsEmpty"/> is true.</summary>
    public long PixelCount => IsEmpty ? 0L : (long)Width * Height;

    /// <summary>Converts the size to the float size <see cref="SizeF"/> with the same numeric extents.</summary>
    /// <returns>A <see cref="SizeF"/> whose width and height are the integer components converted to <see cref="float"/>.</returns>
    public SizeF ToSizeF()
    {
        return new SizeF(Width, Height);
    }

    /// <summary>Formats the size as <c>Width x Height</c> with the invariant culture.</summary>
    /// <returns>The text form, for example <c>1920 x 1080</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Width} x {Height}");
    }
}
