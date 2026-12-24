// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// Where the local box of a shape lies on the slide: the rigid matrix that maps the shape's local coordinates onto slide
/// coordinates, composed through every enclosing group, and the size of the local box after the groups' scaling (spec 09
/// section 6.2, FR-SHP-053, FR-SHP-054, FR-SHP-055).
/// </summary>
/// <remarks>
/// <para>
/// The local box of a shape is <c>(0..W, 0..H)</c> in EMU, where <c>W × H</c> is <see cref="LocalSize"/>: the declared extent
/// of the shape multiplied by the scale of every enclosing group (step 3 of section 6.2). Group scale is propagated into the
/// frames of the children and never into points, so the matrix is always rigid: its linear part only rotates and mirrors
/// (<see cref="IsRigid"/>), and a rotated child of a group that is scaled unevenly is never sheared (FR-SHP-054). Geometry
/// evaluates at <see cref="LocalSize"/>, so rounded corners and arrowheads keep their proportions under group scaling.
/// </para>
/// <para>
/// The matrix uses row vectors like <see cref="System.Numerics.Matrix3x2"/> (<c>p' = p × M</c>, spec 03 section 3):
/// <c>x' = x·M11 + y·M21 + M31</c> and <c>y' = x·M12 + y·M22 + M32</c>. Its entries are EMU-valued doubles (spec 09
/// section 3.2), computed in a fixed order without fused multiply-add, so they are identical on every platform; scene
/// construction converts them to points. <see langword="default"/> is the all-zero matrix of an empty box, which is not rigid.
/// </para>
/// The mapping that the <c>a:xfrm</c> of a shape and of its groups give, with <c>a:chOff</c> and <c>a:chExt</c> (ECMA-376 Part 1, section 20.1.7).
/// </remarks>
public readonly record struct ShapeTransform
{
    /// <summary>The largest deviation from an orthonormal linear part that <see cref="IsRigid"/> accepts (1e-9).</summary>
    private const double RigidTolerance = 1e-9;

    /// <summary>Initializes a transform from its matrix entries and the exact size of the local box.</summary>
    /// <param name="m11">The x component of the image of the local x axis.</param>
    /// <param name="m12">The y component of the image of the local x axis.</param>
    /// <param name="m21">The x component of the image of the local y axis.</param>
    /// <param name="m22">The y component of the image of the local y axis.</param>
    /// <param name="m31">The slide x coordinate of the local origin, in EMU.</param>
    /// <param name="m32">The slide y coordinate of the local origin, in EMU.</param>
    /// <param name="localWidth">The exact width of the local box, in EMU.</param>
    /// <param name="localHeight">The exact height of the local box, in EMU.</param>
    internal ShapeTransform(double m11, double m12, double m21, double m22, double m31, double m32, double localWidth, double localHeight)
    {
        M11 = m11 + 0.0;
        M12 = m12 + 0.0;
        M21 = m21 + 0.0;
        M22 = m22 + 0.0;
        M31 = m31 + 0.0;
        M32 = m32 + 0.0;
        LocalWidth = localWidth;
        LocalHeight = localHeight;
    }

    /// <summary>Gets the x component of the image of the local x axis (cosine of the rotation, negated by a horizontal flip).</summary>
    public double M11 { get; }

    /// <summary>Gets the y component of the image of the local x axis.</summary>
    public double M12 { get; }

    /// <summary>Gets the x component of the image of the local y axis.</summary>
    public double M21 { get; }

    /// <summary>Gets the y component of the image of the local y axis.</summary>
    public double M22 { get; }

    /// <summary>Gets the slide x coordinate, in EMU, of the local origin (the top-left corner of the local box before rotation and flips).</summary>
    public double M31 { get; }

    /// <summary>Gets the slide y coordinate, in EMU, of the local origin.</summary>
    public double M32 { get; }

    /// <summary>
    /// Gets the size of the local box at which the shape's geometry is evaluated (section 6.2 step 4): the declared extent scaled
    /// by every enclosing group, each component rounded to the nearest EMU with ties away from zero and limited to
    /// <c>ST_PositiveCoordinate</c>.
    /// </summary>
    public Size2D LocalSize => new(RoundExtent(LocalWidth), RoundExtent(LocalHeight));

    /// <summary>
    /// Gets a value indicating whether the linear part is orthonormal within 1e-9: both axis images have length 1 and are
    /// perpendicular, so the matrix only rotates, mirrors and translates. Every transform that the composer builds is rigid.
    /// </summary>
    public bool IsRigid
    {
        get
        {
            double lengthX = (M11 * M11) + (M12 * M12);
            double lengthY = (M21 * M21) + (M22 * M22);
            double dot = (M11 * M21) + (M12 * M22);
            return Math.Abs(lengthX - 1.0) <= RigidTolerance
                && Math.Abs(lengthY - 1.0) <= RigidTolerance
                && Math.Abs(dot) <= RigidTolerance;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the transform mirrors the shape (its determinant is negative): an odd number of flips
    /// along the chain of the shape and its groups.
    /// </summary>
    public bool IsMirrored => ((M11 * M22) - (M12 * M21)) < 0.0;

    /// <summary>Gets the exact width of the local box, in EMU, before rounding.</summary>
    internal double LocalWidth { get; }

    /// <summary>Gets the exact height of the local box, in EMU, before rounding.</summary>
    internal double LocalHeight { get; }

    /// <summary>Maps a point of the local box to slide coordinates.</summary>
    /// <param name="x">The local x coordinate, in EMU; 0 is the left edge of the local box.</param>
    /// <param name="y">The local y coordinate, in EMU; 0 is the top edge of the local box.</param>
    /// <returns>The slide coordinates, in EMU.</returns>
    public (double X, double Y) TransformPoint(double x, double y)
    {
        double slideX = (x * M11) + (y * M21) + M31;
        double slideY = (x * M12) + (y * M22) + M32;
        return (slideX + 0.0, slideY + 0.0);
    }

    /// <summary>Formats the matrix and the local box with the invariant culture, for diagnostics.</summary>
    /// <returns>The text form, <c>[M11, M12; M21, M22; M31, M32] local W × H</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"[{M11:R}, {M12:R}; {M21:R}, {M22:R}; {M31:R}, {M32:R}] local {LocalWidth:R} × {LocalHeight:R}");
    }

    /// <summary>
    /// Composes this transform with an outer one: the result first applies this transform, then <paramref name="outer"/>
    /// (<c>this × outer</c> in the row-vector convention). The local box stays the one of this transform.
    /// </summary>
    /// <param name="outer">The transform applied second, for example the local-to-slide transform of the enclosing group.</param>
    /// <returns>The composed transform.</returns>
    internal ShapeTransform Then(in ShapeTransform outer)
    {
        double m11 = (M11 * outer.M11) + (M12 * outer.M21);
        double m12 = (M11 * outer.M12) + (M12 * outer.M22);
        double m21 = (M21 * outer.M11) + (M22 * outer.M21);
        double m22 = (M21 * outer.M12) + (M22 * outer.M22);
        double m31 = (M31 * outer.M11) + (M32 * outer.M21) + outer.M31;
        double m32 = (M31 * outer.M12) + (M32 * outer.M22) + outer.M32;
        return new ShapeTransform(m11, m12, m21, m22, m31, m32, LocalWidth, LocalHeight);
    }

    private static Length RoundExtent(double value)
    {
        double max = Length.MaxCoordinate.Emu;
        if (!(value > 0.0))
        {
            return Length.Zero;
        }

        return value >= max ? Length.MaxCoordinate : new Length((long)Math.Round(value, MidpointRounding.AwayFromZero));
    }
}
