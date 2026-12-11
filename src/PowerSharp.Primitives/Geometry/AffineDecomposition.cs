// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// The parts of a two-dimensional affine transform: a translation, a scale along each axis, a skew (shear) and a
/// rotation (FR-CORE-093). It is the result of <see cref="Affine.Decompose(Matrix3x2)"/>.
/// </summary>
/// <remarks>
/// <para>
/// The linear part of the matrix is the product, in the row-vector order of <see cref="Matrix3x2"/> (the left factor is
/// applied first), <c>Scale(ScaleX, ScaleY) × Skew(SkewFactor) × Rotation(RotationRadians)</c>, followed by the translation:
/// </para>
/// <code>
/// M11 = ScaleX · cos r                          M12 = ScaleX · sin r
/// M21 = ScaleY · (SkewFactor · cos r − sin r)   M22 = ScaleY · (SkewFactor · sin r + cos r)
/// M31 = Translation.X                           M32 = Translation.Y
/// </code>
/// <para>
/// The rotation <c>r</c> is clockwise in y-down page space, like <see cref="Affine.Rotation(Angle, PointF)"/>. The skew
/// tilts the image of the y axis from the perpendicular of the image of the x axis by <c>atan(SkewFactor)</c>, towards the
/// image of the x axis when positive. A reflection is expressed as a negative <see cref="ScaleX"/> and never as a negative
/// <see cref="ScaleY"/>, so <see cref="ScaleY"/> is never negative.
/// </para>
/// <para>
/// The values are computed in double precision from the six float entries, with the deterministic functions of
/// <see cref="DeterministicMath"/>, so they are identical on every platform. Rotation and skew are kept as double radians
/// and a double factor because the 1/60,000 degree unit of <see cref="Angle"/> is too coarse to recompose a matrix within
/// 1e-6; <see cref="Rotation"/> offers the nearest <see cref="Angle"/>. A matrix with a non-finite entry decomposes to NaN
/// scales, rotation and skew.
/// </para>
/// </remarks>
/// <param name="Translation">The translation, <c>(M31, M32)</c>, exactly as stored in the matrix.</param>
/// <param name="ScaleX">The scale along the rotated x axis, the length of <c>(M11, M12)</c>; negative when the matrix reflects (negative determinant).</param>
/// <param name="ScaleY">The scale along the rotated y axis; never negative.</param>
/// <param name="RotationRadians">The clockwise rotation in radians, in <c>(-π, π]</c>.</param>
/// <param name="SkewFactor">The shear factor <c>tan(skew)</c>: how far the y axis image leans, in units of <see cref="ScaleY"/>, along the image of the x axis.</param>
[SuppressMessage(
    "PowerSharp.Api",
    "PSR003",
    Justification = "Rotation and skew are double radians because Angle (1/60,000 degree) is too coarse to recompose a matrix within 1e-6 (FR-CORE-093); Rotation offers the Angle form.")]
public readonly record struct AffineDecomposition(PointF Translation, double ScaleX, double ScaleY, double RotationRadians, double SkewFactor)
{
    /// <summary>The decomposition of the identity matrix: no translation, scale 1, no rotation, no skew.</summary>
    public static readonly AffineDecomposition Identity = new AffineDecomposition(default, 1.0, 1.0, 0.0, 0.0);

    /// <summary>Gets the skew in radians, <c>atan(SkewFactor)</c>, in <c>(-π/2, π/2)</c>; zero for an orthogonal matrix.</summary>
    public double SkewRadians => DeterministicMath.Atan(SkewFactor);

    /// <summary>Gets the rotation as an <see cref="Angle"/>, rounded to the nearest 1/60,000 degree and normalized to <c>[0°, 360°)</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="RotationRadians"/> is NaN or infinite.</exception>
    public Angle Rotation => Angle.FromRadians(RotationRadians).Normalize();

    /// <summary>Gets a value that tells whether the matrix reflects (mirrors) the plane, which is when <see cref="ScaleX"/> is negative.</summary>
    public bool IsReflection => ScaleX < 0.0;

    /// <summary>Rebuilds the matrix from the parts, the inverse of <see cref="Affine.Decompose(Matrix3x2)"/>.</summary>
    /// <remarks>
    /// The entries are evaluated in double precision in a fixed order, without fused multiply-add, and converted to
    /// <see cref="float"/> once; a negative zero becomes a positive zero.
    /// </remarks>
    /// <returns>The matrix. For a matrix that was not singular it equals the decomposed matrix within 1e-6 per entry.</returns>
    public Matrix3x2 ToMatrix()
    {
        (double sin, double cos) = DeterministicMath.SinCos(RotationRadians);
        double m11 = ScaleX * cos;
        double m12 = ScaleX * sin;
        double m21 = ScaleY * ((SkewFactor * cos) - sin);
        double m22 = ScaleY * ((SkewFactor * sin) + cos);
        return new Matrix3x2(Entry(m11), Entry(m12), Entry(m21), Entry(m22), Translation.X, Translation.Y);
    }

    /// <summary>Formats the parts for diagnostics with the invariant culture.</summary>
    /// <returns>The text form, <c>translate(x, y) scale(sx, sy) rotate(r rad) skew(k)</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"translate({Translation.X}, {Translation.Y}) scale({ScaleX}, {ScaleY}) rotate({RotationRadians} rad) skew({SkewFactor})");
    }

    private static float Entry(double value)
    {
        return (float)(value + 0.0);
    }
}

public static partial class Affine
{
    /// <summary>
    /// Splits a matrix into translation, scale, rotation and skew such that <see cref="AffineDecomposition.ToMatrix"/>
    /// reproduces it within 1e-6 per entry, expressing a reflection as a negative scale X (FR-CORE-093).
    /// </summary>
    /// <remarks>
    /// <para>
    /// With row 1 <c>(M11, M12)</c> the image of the x axis and row 2 <c>(M21, M22)</c> the image of the y axis, and the
    /// determinant <c>det = M11·M22 − M12·M21</c>:
    /// </para>
    /// <list type="bullet">
    /// <item><description><c>ScaleX = ±|row 1|</c>, negative when <c>det &lt; 0</c>; the unit vector <c>u = row 1 / ScaleX</c> gives the rotation <c>atan2(u.y, u.x)</c>, so a pure horizontal flip is <c>ScaleX = -1</c> with rotation 0.</description></item>
    /// <item><description><c>ScaleY = det / ScaleX</c>, the component of row 2 perpendicular to <c>u</c>; the component along <c>u</c> gives <c>SkewFactor = (row 2 · u) / ScaleY</c>.</description></item>
    /// <item><description>When row 1 is zero the rotation is taken from row 2 (<c>ScaleX = 0</c>, <c>ScaleY = |row 2|</c>, no skew); when both rows are zero all of them are 0.</description></item>
    /// <item><description>When <c>det = 0</c> but row 1 is not zero, <c>ScaleY = 0</c> and the skew cannot be expressed: it is reported as 0 and the part of row 2 along row 1 is lost (a singular matrix does not recompose). For every other matrix the recomposition holds.</description></item>
    /// </list>
    /// The computation uses only IEEE basic operations, <see cref="Math.Sqrt(double)"/> (correctly rounded, FR-CORE-111) and
    /// <see cref="DeterministicMath.Atan2(double, double)"/>, in a fixed order. A matrix with a NaN or infinite entry gives NaN for the scales, rotation and skew.
    /// </remarks>
    /// <param name="m">The matrix to decompose.</param>
    /// <returns>The parts of the matrix.</returns>
    public static AffineDecomposition Decompose(Matrix3x2 m)
    {
        var translation = new PointF(m.M31, m.M32);
        double a = m.M11;
        double b = m.M12;
        double c = m.M21;
        double d = m.M22;
        if (!double.IsFinite(a + b + c + d))
        {
            return new AffineDecomposition(translation, double.NaN, double.NaN, double.NaN, double.NaN);
        }

        double det = (a * d) - (b * c);
        double length1 = Math.Sqrt((a * a) + (b * b));
        if (length1 > 0.0)
        {
            double scaleX = det < 0.0 ? 0.0 - length1 : length1;

            // The unit vector of row 1 divided by the signed scale: (a, b) / scaleX. Dividing by the sign only avoids a rounding.
            double ux = det < 0.0 ? 0.0 - a : a;
            double uy = det < 0.0 ? 0.0 - b : b;
            double rotation = DeterministicMath.Atan2(uy, ux);
            double scaleY = det / scaleX;
            double skew = 0.0;
            if (scaleY != 0.0)
            {
                double along = ((c * ux) + (d * uy)) / length1;
                skew = along / scaleY;
            }

            return new AffineDecomposition(translation, Clean(scaleX), Clean(scaleY), Clean(rotation), Clean(skew));
        }

        double length2 = Math.Sqrt((c * c) + (d * d));
        if (length2 > 0.0)
        {
            // Row 1 is zero: the y axis image is the direction (c, d) = ScaleY · (-sin r, cos r), so r = atan2(-c, d).
            double rotation = DeterministicMath.Atan2(0.0 - c, d);
            return new AffineDecomposition(translation, 0.0, length2, Clean(rotation), 0.0);
        }

        return new AffineDecomposition(translation, 0.0, 0.0, 0.0, 0.0);
    }

    // Adding +0.0 turns negative zero into positive zero, so equal matrices give bit-equal results.
    private static double Clean(double value)
    {
        return value + 0.0;
    }
}
