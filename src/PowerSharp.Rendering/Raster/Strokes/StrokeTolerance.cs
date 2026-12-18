// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Rendering.Raster.Geometry;

namespace PowerSharp.Rendering.Raster.Strokes;

/// <summary>
/// The flattening tolerance of a stroke outline in user space (spec 25 section 4.6, FR-RAS-110, T25.02.01): the device tolerance of
/// 0.1 pixel divided by the largest scale of the current transform, so that the outline is as accurate in device pixels under any
/// scale, rotation or skew.
/// </summary>
/// <remarks>
/// The scale s_max is the largest singular value of the 2 × 2 part of the transform, the largest factor by which it lengthens a
/// vector. It is computed in <see cref="double"/> from the sum S of the squares of the four entries and the determinant D, as
/// <c>s_max² = (S + √(S² − 4·D²)) ÷ 2</c>, with correctly rounded operations only, so that it is the same on every platform. A
/// transform whose s_max is 0, not finite, or whose inverse is not finite cannot place a stroke on the surface; <see cref="TryFor"/>
/// tells so and the stroke draws nothing.
/// </remarks>
internal static class StrokeTolerance
{
    /// <summary>
    /// Gets the largest singular value of the 2 × 2 part of a matrix: the largest factor by which it lengthens a vector.
    /// </summary>
    /// <param name="matrix">The transform from user space to device space.</param>
    /// <returns>s_max, which is 0 for a matrix that maps everything onto a line or a point and infinite when it overflows.</returns>
    internal static double LargestScale(Matrix3x2 matrix)
    {
        double a = matrix.M11;
        double b = matrix.M12;
        double c = matrix.M21;
        double d = matrix.M22;
        double sum = (a * a) + (b * b) + (c * c) + (d * d);
        double determinant = (a * d) - (b * c);
        double root = Math.Sqrt(Math.Max((sum * sum) - (4.0 * determinant * determinant), 0.0));
        return Math.Sqrt((sum + root) / 2.0);
    }

    /// <summary>
    /// Gets the tolerance in which the outline of a stroke is flattened in user space under a transform: 0.1 ÷ s_max, in user-space
    /// points.
    /// </summary>
    /// <param name="matrix">The transform from user space to device space.</param>
    /// <returns>The tolerance, or 0 when <see cref="TryFor"/> says that the transform draws nothing.</returns>
    internal static float For(Matrix3x2 matrix)
    {
        return TryFor(matrix, out float tolerance) ? tolerance : 0f;
    }

    /// <summary>Gets the user-space tolerance of a stroke under a transform, if the transform can draw a stroke.</summary>
    /// <param name="matrix">The transform from user space to device space.</param>
    /// <param name="tolerance">0.1 ÷ s_max when the result is <see langword="true"/>; it is positive and finite.</param>
    /// <returns>
    /// <see langword="false"/> when s_max is 0 or not finite, when the matrix has no inverse or when its inverse is not finite, and
    /// when the tolerance is not a positive finite <see cref="float"/>: such a transform draws nothing.
    /// </returns>
    internal static bool TryFor(Matrix3x2 matrix, out float tolerance)
    {
        tolerance = 0f;
        double scale = LargestScale(matrix);
        if (!(scale > 0.0) || double.IsInfinity(scale) || !HasFiniteInverse(matrix))
        {
            return false;
        }

        float result = (float)(DeviceFlattener.Tolerance / scale);
        if (!(result > 0f) || !float.IsFinite(result))
        {
            return false;
        }

        tolerance = result;
        return true;
    }

    private static bool HasFiniteInverse(Matrix3x2 matrix)
    {
        if (!Matrix3x2.Invert(matrix, out Matrix3x2 inverse))
        {
            return false;
        }

        return float.IsFinite(inverse.M11) && float.IsFinite(inverse.M12) && float.IsFinite(inverse.M21)
            && float.IsFinite(inverse.M22) && float.IsFinite(inverse.M31) && float.IsFinite(inverse.M32);
    }
}
