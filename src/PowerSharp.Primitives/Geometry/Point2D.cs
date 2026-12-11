// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// A point in model space with exact <see cref="Length"/> coordinates (OOXML <c>CT_Point2D</c>, FR-CORE-080).
/// The default value is the origin.
/// </summary>
/// <remarks>
/// <para>
/// The coordinates are stored exactly as given, including values outside the <c>ST_Coordinate</c> range; the
/// arithmetic of <see cref="Length"/> (and so of <see cref="Offset(Length, Length)"/>) is checked and throws
/// <see cref="System.OverflowException"/>. Equality and hashing use the two EMU values.
/// </para>
/// <para>
/// <see cref="ToPagePoint"/> and the explicit conversion to <see cref="PointF"/> convert each component with
/// <see cref="Length.ToPagePoints"/> (FR-CORE-088).
/// </para>
/// </remarks>
/// <param name="X">The horizontal coordinate; it grows to the right.</param>
/// <param name="Y">The vertical coordinate; it grows downward.</param>
public readonly record struct Point2D(Length X, Length Y)
{
    /// <summary>The origin, <c>(0, 0)</c>. Equal to <see langword="default"/>.</summary>
    public static readonly Point2D Zero = new Point2D(Length.Zero, Length.Zero);

    /// <summary>Returns the point moved by the given distances, with checked arithmetic.</summary>
    /// <param name="dx">The distance to add to <see cref="X"/>.</param>
    /// <param name="dy">The distance to add to <see cref="Y"/>.</param>
    /// <returns>The moved point.</returns>
    /// <exception cref="System.OverflowException">A coordinate does not fit in 64 bits of EMU.</exception>
    public Point2D Offset(Length dx, Length dy)
    {
        return new Point2D(X + dx, Y + dy);
    }

    /// <summary>Converts the point to page space: each coordinate with <see cref="Length.ToPagePoints"/> (FR-CORE-088).</summary>
    /// <returns>The point in points, as 32-bit floats.</returns>
    public PointF ToPagePoint()
    {
        return new PointF(X.ToPagePoints(), Y.ToPagePoints());
    }

    /// <summary>Converts a point to page space; see <see cref="ToPagePoint"/>. The conversion is explicit because it can lose precision.</summary>
    /// <param name="point">The point to convert.</param>
    public static explicit operator PointF(Point2D point)
    {
        return point.ToPagePoint();
    }

    /// <summary>Formats the point as <c>(X, Y)</c> in EMU with the invariant culture, for example <c>(914400, -12700)</c>.</summary>
    /// <returns>The text form.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({X.Emu}, {Y.Emu})");
    }
}
