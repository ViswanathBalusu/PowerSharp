// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// A size in page space, in points (1/72 inch), stored as 32-bit floats (spec 03 section 3, FR-CORE-087).
/// The default value is the zero size.
/// </summary>
/// <remarks>
/// <para>
/// The type does not depend on <c>System.Drawing</c>; it converts to and from <see cref="Vector2"/> as
/// (<see cref="Width"/>, <see cref="Height"/>). The conversions are explicit because a size is not a displacement.
/// </para>
/// <para>
/// Components are stored as given, including negative values, NaN and infinities (see <see cref="PointF"/> for the
/// NaN and infinity policy). <see cref="IsEmpty"/> is true for such sizes as well; they are never normalized.
/// </para>
/// </remarks>
/// <param name="Width">The extent along x in points.</param>
/// <param name="Height">The extent along y in points.</param>
public readonly record struct SizeF(float Width, float Height)
{
    /// <summary>Gets a value that tells whether the size has no area: the width or the height is zero, negative or NaN.</summary>
    public bool IsEmpty => !(Width > 0f && Height > 0f);

    /// <summary>Gets a value that tells whether both components are finite (neither NaN nor infinite).</summary>
    public bool IsFinite => float.IsFinite(Width) && float.IsFinite(Height);

    /// <summary>Converts the size to a <see cref="Vector2"/> of (<see cref="Width"/>, <see cref="Height"/>).</summary>
    /// <returns>A vector whose <c>X</c> is the width and whose <c>Y</c> is the height.</returns>
    public Vector2 ToVector2()
    {
        return new Vector2(Width, Height);
    }

    /// <summary>Creates a size from a <see cref="Vector2"/> of (width, height).</summary>
    /// <param name="vector">The vector whose <c>X</c> becomes the width and whose <c>Y</c> becomes the height.</param>
    /// <returns>The size with the components of <paramref name="vector"/>.</returns>
    public static SizeF FromVector2(Vector2 vector)
    {
        return new SizeF(vector.X, vector.Y);
    }

    /// <summary>Converts a size to a <see cref="Vector2"/>; see <see cref="ToVector2"/>.</summary>
    /// <param name="size">The size to convert.</param>
    public static explicit operator Vector2(SizeF size)
    {
        return size.ToVector2();
    }

    /// <summary>Converts a <see cref="Vector2"/> to a size; see <see cref="FromVector2(Vector2)"/>.</summary>
    /// <param name="vector">The vector to convert.</param>
    public static explicit operator SizeF(Vector2 vector)
    {
        return FromVector2(vector);
    }

    /// <summary>Formats the size as <c>Width x Height</c> with the invariant culture and the shortest round-trippable digits.</summary>
    /// <returns>The text form, for example <c>720 x 540</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Width} x {Height}");
    }
}
