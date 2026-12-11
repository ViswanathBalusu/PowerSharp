// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors.Transforms;

/// <summary>
/// The alpha family of color transforms (spec 04 section 6.8, FR-CORE-168): <c>alpha</c> sets the opacity, <c>alphaOff</c>
/// adds to it and <c>alphaMod</c> multiplies it, each result clamped to [0, 1]. They act on the alpha channel only, so they
/// never need the color components in any space.
/// </summary>
internal static class AlphaTransforms
{
    /// <summary>Tells whether a kind belongs to the alpha family.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for <c>alpha</c>, <c>alphaOff</c> and <c>alphaMod</c>.</returns>
    internal static bool IsAlphaKind(ColorTransformKind kind)
    {
        return kind is ColorTransformKind.Alpha or ColorTransformKind.AlphaOffset or ColorTransformKind.AlphaModulation;
    }

    /// <summary>Applies one alpha transform to an alpha value.</summary>
    /// <param name="transform">The transform; its kind must be an alpha kind, otherwise the alpha is returned clamped but unchanged.</param>
    /// <param name="alpha">The running alpha, in [0, 1].</param>
    /// <returns>The new alpha, clamped to [0, 1].</returns>
    internal static double Apply(ColorTransform transform, double alpha)
    {
        double value = transform.RatioValue.ToFraction();
        double result = transform.Kind switch
        {
            ColorTransformKind.Alpha => value,
            ColorTransformKind.AlphaOffset => alpha + value,
            ColorTransformKind.AlphaModulation => alpha * value,
            _ => alpha,
        };

        return TransformEngine.Clamp01(result);
    }
}
