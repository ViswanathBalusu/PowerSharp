// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors.Transforms;

/// <summary>
/// The hue, saturation and luminance families of color transforms (spec 04 section 6.8, FR-CORE-169, FR-CORE-170). They work
/// on the hue, saturation and lightness of the HSL hexcone model of section 6.7, which the engine derives from the
/// gamma-encoded components. Hue is in degrees and is normalized to [0, 360) after each step; lightness is
/// clamped to [0, 1]. The saturation is not: PowerPoint lets <c>satMod</c> push a fully saturated color further, and clamps the
/// red, green and blue components that result (FR-CORE-170).
/// </summary>
internal static class HslTransforms
{
    private const double FullTurn = 360.0;

    /// <summary>Tells whether a kind belongs to the hue, saturation or luminance families.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for the nine kinds <c>hue</c> to <c>lumMod</c>.</returns>
    internal static bool IsHslKind(ColorTransformKind kind)
    {
        return kind is >= ColorTransformKind.Hue and <= ColorTransformKind.LuminanceModulation;
    }

    /// <summary>
    /// Applies one hue, saturation or luminance transform to HSL components. The hue of an achromatic color is carried along
    /// but has no effect while the saturation is 0 (FR-CORE-174).
    /// </summary>
    /// <param name="transform">The transform; for a kind outside the three families the components are only normalized.</param>
    /// <param name="hue">The hue in degrees, in [0, 360).</param>
    /// <param name="saturation">The saturation, in [0, 1].</param>
    /// <param name="lightness">The lightness, in [0, 1].</param>
    internal static void Apply(ColorTransform transform, ref double hue, ref double saturation, ref double lightness)
    {
        double ratio = transform.RatioValue.ToFraction();
        switch (transform.Kind)
        {
            case ColorTransformKind.Hue:
                hue = transform.AngleValue.Degrees;
                break;
            case ColorTransformKind.HueOffset:
                hue += transform.AngleValue.Degrees;
                break;
            case ColorTransformKind.HueModulation:
                hue *= ratio;
                break;
            case ColorTransformKind.Saturation:
                saturation = ratio;
                break;
            case ColorTransformKind.SaturationOffset:
                saturation += ratio;
                break;
            case ColorTransformKind.SaturationModulation:
                saturation *= ratio;
                break;
            case ColorTransformKind.Luminance:
                lightness = ratio;
                break;
            case ColorTransformKind.LuminanceOffset:
                lightness += ratio;
                break;
            case ColorTransformKind.LuminanceModulation:
                lightness *= ratio;
                break;
            default:
                break;
        }

        hue = NormalizeHue(hue);
        lightness = TransformEngine.Clamp01(lightness);
    }

    /// <summary>Normalizes a hue to [0, 360) with an exact floating-point remainder; a non-finite hue becomes 0.</summary>
    /// <param name="degrees">The hue in degrees.</param>
    /// <returns>The hue in [0, 360).</returns>
    internal static double NormalizeHue(double degrees)
    {
        if (!double.IsFinite(degrees))
        {
            return 0.0;
        }

        double hue = degrees % FullTurn;
        if (hue < 0.0)
        {
            hue += FullTurn;
        }

        // A tiny negative remainder plus 360 rounds to exactly 360; the interval is half-open.
        return hue >= FullTurn ? 0.0 : hue;
    }
}
