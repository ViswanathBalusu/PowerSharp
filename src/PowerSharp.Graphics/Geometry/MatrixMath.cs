// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Graphics.Geometry;

/// <summary>
/// Scale and alignment queries on <see cref="Matrix3x2"/> transforms in the row-vector convention of spec 03 section 3
/// (<c>p' = p × M</c>), used to choose flattening tolerances, stroke widths and raster resolutions (IR-DLS-008).
/// </summary>
/// <remarks>
/// <para>
/// Matrix construction, bounds transformation, inversion (<see cref="PowerSharp.Primitives.Geometry.Affine.TryInvert(Matrix3x2, out Matrix3x2)"/>)
/// and decomposition (<see cref="PowerSharp.Primitives.Geometry.Affine.Decompose(Matrix3x2)"/>) belong to
/// <see cref="PowerSharp.Primitives.Geometry.Affine"/>; this class adds only the display-list queries that
/// <c>Affine</c> does not offer.
/// </para>
/// <para>
/// Sums and square roots are computed in <see cref="double"/> in a fixed order and converted to <see cref="float"/> once;
/// <see cref="Math.Sqrt(double)"/> is correctly rounded, so results are identical on every platform. A matrix with a NaN
/// or infinite entry gives NaN or infinity, never an exception.
/// </para>
/// </remarks>
public static class MatrixMath
{
    /// <summary>
    /// Gets the lengths of the images of the unit x and y vectors: the scale the matrix applies along each source axis.
    /// </summary>
    /// <remarks>
    /// <c>X = √(M11² + M12²)</c> and <c>Y = √(M21² + M22²)</c>. Both are non-negative: a reflection is not visible in them (see
    /// <see cref="PowerSharp.Primitives.Geometry.Affine.Decompose(Matrix3x2)"/> for signed scales). With a skew the y scale is the length
    /// of the sheared y axis, not the perpendicular extent. The translation does not take part.
    /// </remarks>
    /// <param name="matrix">The transform.</param>
    /// <returns>A vector whose <c>X</c> is the scale along the source x axis and whose <c>Y</c> is the scale along the source y axis.</returns>
    public static Vector2 AxisScales(Matrix3x2 matrix)
    {
        double xx = matrix.M11;
        double xy = matrix.M12;
        double yx = matrix.M21;
        double yy = matrix.M22;
        return new Vector2((float)Math.Sqrt((xx * xx) + (xy * xy)), (float)Math.Sqrt((yx * yx) + (yy * yy)));
    }

    /// <summary>
    /// Gets the uniform scale that has the same effect on areas as the matrix: <c>√|det|</c> of its linear part, the geometric
    /// mean of the two axis scales when there is no skew.
    /// </summary>
    /// <remarks>
    /// The determinant <c>M11·M22 − M12·M21</c> is computed in double precision. The result is 0 for a singular matrix and does
    /// not change under rotation or reflection. For a matrix without skew it equals the geometric mean of the
    /// <see cref="AxisScales(Matrix3x2)"/> components; with a skew it can be smaller, because a shear changes lengths but not areas.
    /// </remarks>
    /// <param name="matrix">The transform.</param>
    /// <returns>The non-negative area-preserving uniform scale.</returns>
    public static float GeometricMeanScale(Matrix3x2 matrix)
    {
        double determinant = ((double)matrix.M11 * matrix.M22) - ((double)matrix.M12 * matrix.M21);
        return (float)Math.Sqrt(Math.Abs(determinant));
    }

    /// <summary>
    /// Tells whether the matrix maps every axis-aligned rectangle to an axis-aligned rectangle: it has no rotation or skew other
    /// than a multiple of a quarter turn.
    /// </summary>
    /// <remarks>
    /// True when <c>M12 = M21 = 0</c> (scales, flips and translations) or <c>M11 = M22 = 0</c> (quarter turns, with or without flips
    /// and scales). The test is exact: entries that are only nearly zero give false, so callers that want a tolerance round the matrix
    /// first. The all-zero matrix is axis-aligned; a matrix with a NaN in a deciding entry is not.
    /// </remarks>
    /// <param name="matrix">The transform.</param>
    /// <returns><see langword="true"/> when the matrix keeps axis-aligned rectangles axis-aligned.</returns>
    public static bool IsAxisAligned(Matrix3x2 matrix)
    {
        bool diagonal = matrix.M12 == 0f && matrix.M21 == 0f;
        bool antiDiagonal = matrix.M11 == 0f && matrix.M22 == 0f;
        return diagonal || antiDiagonal;
    }
}
