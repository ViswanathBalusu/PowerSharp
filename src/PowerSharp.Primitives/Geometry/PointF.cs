// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// A point in page space: points (1/72 inch), origin at the top-left corner of the page, x to the right and y
/// downward, stored as 32-bit floats (spec 03 section 3, FR-CORE-087). The default value is the origin.
/// </summary>
/// <remarks>
/// <para>
/// The type does not depend on <c>System.Drawing</c>; it converts to and from <see cref="Vector2"/> without loss.
/// </para>
/// <para>
/// The type is a plain value carrier and never validates its components: NaN and infinities are stored as given,
/// follow IEEE 754 arithmetic and are reported by <see cref="IsFinite"/>. Equality and hashing use the
/// <see cref="float"/> rules, so NaN equals NaN and <c>0</c> equals <c>-0</c> (with equal hash codes); use
/// <see cref="Tolerance"/> for epsilon comparisons.
/// </para>
/// </remarks>
/// <param name="X">The horizontal coordinate in points.</param>
/// <param name="Y">The vertical coordinate in points; it grows downward.</param>
public readonly record struct PointF(float X, float Y)
{
    /// <summary>Gets a value that tells whether both coordinates are finite (neither NaN nor infinite).</summary>
    public bool IsFinite => float.IsFinite(X) && float.IsFinite(Y);

    /// <summary>Converts the point to a <see cref="Vector2"/> with the same components.</summary>
    /// <returns>A vector with <c>X</c> and <c>Y</c> of this point.</returns>
    public Vector2 ToVector2()
    {
        return new Vector2(X, Y);
    }

    /// <summary>Creates a point from a <see cref="Vector2"/>.</summary>
    /// <param name="vector">The vector whose components become the coordinates.</param>
    /// <returns>The point with the components of <paramref name="vector"/>.</returns>
    public static PointF FromVector2(Vector2 vector)
    {
        return new PointF(vector.X, vector.Y);
    }

    /// <summary>Converts a point to a <see cref="Vector2"/>; see <see cref="ToVector2"/>.</summary>
    /// <param name="point">The point to convert.</param>
    public static implicit operator Vector2(PointF point)
    {
        return point.ToVector2();
    }

    /// <summary>Converts a <see cref="Vector2"/> to a point; see <see cref="FromVector2(Vector2)"/>.</summary>
    /// <param name="vector">The vector to convert.</param>
    public static implicit operator PointF(Vector2 vector)
    {
        return FromVector2(vector);
    }

    /// <summary>Returns the point moved by the given distances.</summary>
    /// <param name="dx">The distance to add to <see cref="X"/>.</param>
    /// <param name="dy">The distance to add to <see cref="Y"/>.</param>
    /// <returns>The moved point.</returns>
    public PointF Offset(float dx, float dy)
    {
        return new PointF(X + dx, Y + dy);
    }

    /// <summary>Formats the point as <c>(X, Y)</c> with the invariant culture and the shortest round-trippable digits.</summary>
    /// <returns>The text form, for example <c>(1.5, -2)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({X}, {Y})");
    }
}
