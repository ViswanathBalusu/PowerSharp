// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Transforms a <see cref="Path"/> by an affine matrix (FR-DLS-021, FR-DLS-025).
/// </summary>
/// <remarks>
/// <para>
/// Matrices use the row-vector convention of <see cref="Matrix3x2"/> and spec 03 section 3: <c>x' = x·M11 + y·M21 + M31</c>
/// and <c>y' = x·M12 + y·M22 + M32</c>. Each coordinate is computed in <see cref="double"/> in that order and rounded to
/// <see cref="float"/> once, so results are identical on every platform. An affine map takes a quadratic Bézier curve to a
/// quadratic and a cubic to a cubic, so the verbs stay the same and only the points change; subpaths, closing and zero-length
/// subpaths are preserved (a singular matrix flattens the geometry but keeps its structure).
/// </para>
/// <para>
/// The bounds of the result are not the transformed bounds of the source: <see cref="Path.Bounds"/> of the new path is computed
/// from the transformed geometry (FR-DLS-025), which is tighter for rotations and skews.
/// </para>
/// </remarks>
public static class PathTransform
{
    /// <summary>Returns a path whose points are the points of <paramref name="path"/> mapped by <paramref name="matrix"/>.</summary>
    /// <param name="path">The path to transform; it is not changed.</param>
    /// <param name="matrix">The transform, with <c>p' = p × M</c>.</param>
    /// <returns>
    /// The transformed path. The identity matrix and an empty path give <paramref name="path"/> itself, since paths are
    /// immutable.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="matrix"/> has a NaN or infinite entry, or maps a point outside the range of <see cref="float"/> (FR-DLS-013).</exception>
    public static Path Transform(Path path, Matrix3x2 matrix)
    {
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfNotFinite(matrix, nameof(matrix));
        if (path.IsEmpty || matrix == Matrix3x2.Identity)
        {
            return path;
        }

        ReadOnlySpan<Vector2> source = path.Points;
        var points = new Vector2[source.Length];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = TransformPoint(source[i], matrix);
        }

        return new Path(path.Verbs.ToArray(), points, path.SubpathCount);
    }

    // Maps one point; throws when the result leaves the float range, because paths hold only finite points.
    internal static Vector2 TransformPoint(Vector2 point, in Matrix3x2 matrix)
    {
        double x = point.X;
        double y = point.Y;
        float tx = (float)((x * matrix.M11) + (y * matrix.M21) + matrix.M31);
        float ty = (float)((x * matrix.M12) + (y * matrix.M22) + matrix.M32);
        if (!float.IsFinite(tx) || !float.IsFinite(ty))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The matrix maps the point ({point.X}, {point.Y}) outside the range of float; path coordinates must be finite (FR-DLS-013)."),
                nameof(matrix));
        }

        return new Vector2(tx, ty);
    }

    internal static void ThrowIfNotFinite(in Matrix3x2 matrix, string parameterName)
    {
        if (!float.IsFinite(matrix.M11) || !float.IsFinite(matrix.M12) || !float.IsFinite(matrix.M21)
            || !float.IsFinite(matrix.M22) || !float.IsFinite(matrix.M31) || !float.IsFinite(matrix.M32))
        {
            throw new ArgumentException("The matrix has a NaN or infinite entry; path transforms need finite matrices (FR-DLS-013).", parameterName);
        }
    }
}
