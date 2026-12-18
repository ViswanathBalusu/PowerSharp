// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;

namespace PowerSharp.Rendering.Raster.Blending;

/// <summary>
/// The separable blend functions B(C_b, C_s) of W3C Compositing and Blending Level 1, section 10.1 (spec 25 FR-RAS-202, RR-RAS-009,
/// T25.05.03): <see cref="BlendMode.Multiply"/>, <see cref="BlendMode.Screen"/>, <see cref="BlendMode.Overlay"/>,
/// <see cref="BlendMode.Darken"/>, <see cref="BlendMode.Lighten"/>, <see cref="BlendMode.ColorDodge"/>, <see cref="BlendMode.ColorBurn"/>,
/// <see cref="BlendMode.HardLight"/>, <see cref="BlendMode.SoftLight"/>, <see cref="BlendMode.Difference"/> and
/// <see cref="BlendMode.Exclusion"/>, each applied to one colour channel at a time.
/// </summary>
/// <remarks>
/// <para>
/// The arguments are unpremultiplied gamma-encoded colours in [0, 1] (C = c ÷ α, 0 when α = 0): C_b of the backdrop and C_s of the source.
/// Every function is written as a fixed sequence of float32 additions, subtractions, multiplications, divisions, comparisons and, for the
/// D(x) of <see cref="BlendMode.SoftLight"/>, <see cref="MathF.Sqrt(float)"/>, which IEEE 754 rounds correctly on every platform. Each
/// operation is parenthesized so that the order is that of the source text, and no fused multiply-add is used (the .NET JIT never
/// contracts a × b + c), so the results are the same bits on every platform and in the native core (spec 25 section 6.4).
/// </para>
/// <para>
/// The special cases of the standard are kept: <see cref="BlendMode.ColorDodge"/> gives 0 when C_b = 0 (even when C_s = 1) and 1 when
/// C_s = 1; <see cref="BlendMode.ColorBurn"/> gives 1 when C_b = 1 (even when C_s = 0) and 0 when C_s = 0;
/// <see cref="BlendMode.HardLight"/> and <see cref="BlendMode.SoftLight"/> take their first branch when C_s ≤ 0.5, and the D(x) of
/// <see cref="BlendMode.SoftLight"/> its polynomial branch when C_b ≤ 0.25.
/// </para>
/// </remarks>
internal static class SeparableBlend
{
    /// <summary>Tells whether a blend mode is one of the 11 separable modes.</summary>
    /// <param name="mode">The blend mode.</param>
    /// <returns><see langword="true"/> for <see cref="BlendMode.Multiply"/> to <see cref="BlendMode.Exclusion"/>.</returns>
    internal static bool IsSeparable(BlendMode mode)
    {
        return mode >= BlendMode.Multiply && mode <= BlendMode.Exclusion;
    }

    /// <summary>Evaluates the separable blend function of a mode on one channel.</summary>
    /// <param name="mode">The blend mode; one for which <see cref="IsSeparable"/> is <see langword="true"/>.</param>
    /// <param name="backdrop">The unpremultiplied backdrop colour C_b, in [0, 1].</param>
    /// <param name="source">The unpremultiplied source colour C_s, in [0, 1].</param>
    /// <returns>B(C_b, C_s), in [0, 1].</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not separable.</exception>
    internal static float Evaluate(BlendMode mode, float backdrop, float source)
    {
        return mode switch
        {
            BlendMode.Multiply => Multiply(backdrop, source),
            BlendMode.Screen => Screen(backdrop, source),
            BlendMode.Overlay => Overlay(backdrop, source),
            BlendMode.Darken => Darken(backdrop, source),
            BlendMode.Lighten => Lighten(backdrop, source),
            BlendMode.ColorDodge => ColorDodge(backdrop, source),
            BlendMode.ColorBurn => ColorBurn(backdrop, source),
            BlendMode.HardLight => HardLight(backdrop, source),
            BlendMode.SoftLight => SoftLight(backdrop, source),
            BlendMode.Difference => Difference(backdrop, source),
            BlendMode.Exclusion => Exclusion(backdrop, source),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The blend mode is not separable."),
        };
    }

    /// <summary>Multiply: C_b × C_s.</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float Multiply(float backdrop, float source)
    {
        return backdrop * source;
    }

    /// <summary>Screen: C_b + C_s − C_b × C_s, evaluated as (C_b + C_s) − (C_b × C_s).</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float Screen(float backdrop, float source)
    {
        return (backdrop + source) - (backdrop * source);
    }

    /// <summary>Overlay: <see cref="HardLight"/> with backdrop and source exchanged, HardLight(C_s, C_b).</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float Overlay(float backdrop, float source)
    {
        return HardLight(source, backdrop);
    }

    /// <summary>Darken: min(C_b, C_s).</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float Darken(float backdrop, float source)
    {
        return source < backdrop ? source : backdrop;
    }

    /// <summary>Lighten: max(C_b, C_s).</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float Lighten(float backdrop, float source)
    {
        return source > backdrop ? source : backdrop;
    }

    /// <summary>Color dodge: 0 when C_b = 0, 1 when C_s = 1, otherwise min(1, C_b ÷ (1 − C_s)).</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float ColorDodge(float backdrop, float source)
    {
        if (backdrop == 0f)
        {
            return 0f;
        }

        if (source >= 1f)
        {
            return 1f;
        }

        float quotient = backdrop / (1f - source);
        return quotient < 1f ? quotient : 1f;
    }

    /// <summary>Color burn: 1 when C_b = 1, 0 when C_s = 0, otherwise 1 − min(1, (1 − C_b) ÷ C_s).</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float ColorBurn(float backdrop, float source)
    {
        if (backdrop >= 1f)
        {
            return 1f;
        }

        if (source == 0f)
        {
            return 0f;
        }

        float quotient = (1f - backdrop) / source;
        return 1f - (quotient < 1f ? quotient : 1f);
    }

    /// <summary>Hard light: Multiply(C_b, 2 C_s) when C_s ≤ 0.5, otherwise Screen(C_b, 2 C_s − 1).</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float HardLight(float backdrop, float source)
    {
        return source <= 0.5f
            ? Multiply(backdrop, 2f * source)
            : Screen(backdrop, (2f * source) - 1f);
    }

    /// <summary>
    /// Soft light: C_b − (1 − 2 C_s) × C_b × (1 − C_b) when C_s ≤ 0.5, otherwise C_b + (2 C_s − 1) × (D(C_b) − C_b), with
    /// D(x) = ((16 x − 12) x + 4) x when x ≤ 0.25 and √x otherwise.
    /// </summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float SoftLight(float backdrop, float source)
    {
        if (source <= 0.5f)
        {
            return backdrop - (((1f - (2f * source)) * backdrop) * (1f - backdrop));
        }

        float d = backdrop <= 0.25f
            ? ((((16f * backdrop) - 12f) * backdrop) + 4f) * backdrop
            : MathF.Sqrt(backdrop);
        return backdrop + (((2f * source) - 1f) * (d - backdrop));
    }

    /// <summary>Difference: |C_b − C_s|.</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float Difference(float backdrop, float source)
    {
        return backdrop >= source ? backdrop - source : source - backdrop;
    }

    /// <summary>Exclusion: C_b + C_s − 2 C_b C_s, evaluated as (C_b + C_s) − ((2 × C_b) × C_s).</summary>
    /// <param name="backdrop">C_b.</param>
    /// <param name="source">C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float Exclusion(float backdrop, float source)
    {
        return (backdrop + source) - ((2f * backdrop) * source);
    }
}
