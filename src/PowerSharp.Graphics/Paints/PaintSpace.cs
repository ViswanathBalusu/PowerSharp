// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// The definition of paint space (spec 03 section 3 and 4.3, FR-DLS-037): the space in which the geometry of a paint (the axis of a
/// gradient, the tile of a pattern) is written, and the matrix that maps it to the page.
/// </summary>
/// <remarks>
/// <para>
/// Paint space is the paint transform times the current transform, <c>paintSpace = paintTransform × current</c>, in the row-vector
/// convention of spec 03 section 3: a point of the paint is mapped by the paint transform into the space of the command that uses the
/// paint, and then by the transform that is current when the command is drawn into page space. <see cref="Compose"/> is that product.
/// The reference evaluator (<c>PaintEvaluator</c>) takes points in the space of the command, so it needs the paint transform alone;
/// a backend that evaluates in page space needs the whole product.
/// </para>
/// <para>
/// Paint space must be invertible, because a backend maps a device pixel back into paint space to find its color. When the product
/// has no inverse (a degenerate scale in the paint transform, in the current transform, or a product that overflows) the paint draws
/// nothing. The display-list builder drops such a command and reports <c>PS0304</c> (FR-DLS-037); <see cref="TryCompute"/> is the
/// test it applies, which uses the singularity rule of <see cref="Affine.TryInvert(Matrix3x2, out Matrix3x2)"/>. A solid paint has
/// no geometry, so it has no paint space to invert and is never dropped by this rule.
/// </para>
/// <para>
/// The product is computed in double precision in a fixed operation order and rounded to float once, so it is the same on every
/// platform and does not depend on the vectorization of <see cref="Matrix3x2"/> multiplication.
/// </para>
/// </remarks>
public static class PaintSpace
{
    /// <summary>Gets the transform of a paint: the matrix that maps paint space to the space of the command that uses the paint.</summary>
    /// <param name="paint">The paint.</param>
    /// <returns>The transform of the paint; the identity for a <see cref="SolidPaint"/>, which has none, and for a paint that was created without one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static Matrix3x2 TransformOf(Paint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return paint switch
        {
            SolidPaint => Matrix3x2.Identity,
            LinearGradientPaint linear => linear.Transform,
            RadialGradientPaint radial => radial.Transform,
            SweepGradientPaint sweep => sweep.Transform,
            RectGradientPaint rect => rect.Transform,
            ShapeGradientPaint shape => shape.Transform,
            PatternPaint pattern => pattern.Transform,
            ImagePaint image => image.Transform,
            _ => throw new ArgumentException("The paint is of a kind that has no known transform.", nameof(paint)),
        };
    }

    /// <summary>Composes a paint transform with the current transform: <c>paintTransform × currentTransform</c>.</summary>
    /// <param name="paintTransform">The transform from paint space to the space of the command.</param>
    /// <param name="currentTransform">The transform from the space of the command to page space.</param>
    /// <returns>
    /// The matrix that maps paint space to page space, applying <paramref name="paintTransform"/> first. An entry is NaN or infinite
    /// when an input is not finite or the product overflows a <see cref="float"/>.
    /// </returns>
    public static Matrix3x2 Compose(Matrix3x2 paintTransform, Matrix3x2 currentTransform)
    {
        double a11 = paintTransform.M11;
        double a12 = paintTransform.M12;
        double a21 = paintTransform.M21;
        double a22 = paintTransform.M22;
        double a31 = paintTransform.M31;
        double a32 = paintTransform.M32;
        double b11 = currentTransform.M11;
        double b12 = currentTransform.M12;
        double b21 = currentTransform.M21;
        double b22 = currentTransform.M22;
        double b31 = currentTransform.M31;
        double b32 = currentTransform.M32;
        return new Matrix3x2(
            (float)((a11 * b11) + (a12 * b21)),
            (float)((a11 * b12) + (a12 * b22)),
            (float)((a21 * b11) + (a22 * b21)),
            (float)((a21 * b12) + (a22 * b22)),
            (float)((a31 * b11) + (a32 * b21) + b31),
            (float)((a31 * b12) + (a32 * b22) + b32));
    }

    /// <summary>
    /// Computes the paint space of a paint that is drawn under a transform and tells whether it can be inverted, which is the test of
    /// FR-DLS-037.
    /// </summary>
    /// <param name="paint">The paint.</param>
    /// <param name="currentTransform">The transform that is current where the command is drawn.</param>
    /// <param name="paintSpace">
    /// <see cref="TransformOf(Paint)"/> of the paint times <paramref name="currentTransform"/>, also when it cannot be inverted (the
    /// entries may then be NaN or infinite). For a <see cref="SolidPaint"/> it is <paramref name="currentTransform"/>.
    /// </param>
    /// <returns>
    /// <see langword="false"/> when a command that draws with the paint must draw nothing: the paint space is singular by the rule of
    /// <see cref="Affine.TryInvert(Matrix3x2, out Matrix3x2)"/> or has a NaN or infinite entry. <see langword="true"/> otherwise, and
    /// always for a <see cref="SolidPaint"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static bool TryCompute(Paint paint, Matrix3x2 currentTransform, out Matrix3x2 paintSpace)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (paint is SolidPaint)
        {
            paintSpace = currentTransform;
            return true;
        }

        paintSpace = Compose(TransformOf(paint), currentTransform);
        return IsFinite(paintSpace) && Affine.TryInvert(paintSpace, out _);
    }

    private static bool IsFinite(Matrix3x2 m)
    {
        return float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M21)
            && float.IsFinite(m.M22) && float.IsFinite(m.M31) && float.IsFinite(m.M32);
    }
}
