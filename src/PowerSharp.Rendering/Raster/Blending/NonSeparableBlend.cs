// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;

namespace PowerSharp.Rendering.Raster.Blending;

/// <summary>
/// The non-separable blend functions B(C_b, C_s) of W3C Compositing and Blending Level 1, section 10.2 (spec 25 FR-RAS-203, RR-RAS-009,
/// T25.05.04): <see cref="BlendMode.Hue"/>, <see cref="BlendMode.Saturation"/>, <see cref="BlendMode.Color"/> and
/// <see cref="BlendMode.Luminosity"/>, built from the auxiliary functions <see cref="Lum"/>, <see cref="ClipColor"/>, <see cref="SetLum"/>,
/// <see cref="Sat"/> and <see cref="SetSat"/> of that section, each applied to the three colour channels together.
/// </summary>
/// <remarks>
/// <para>
/// The arguments are unpremultiplied gamma-encoded colours in [0, 1] (C = c ÷ α, 0 when α = 0): C_b of the backdrop and C_s of the source.
/// <see cref="Lum"/> is the W3C luminosity 0.3 R + 0.59 G + 0.11 B; these are the coefficients of the blend modes, which differ from the
/// BT.709 weights of luminosity soft masks (spec 25 section 6.4).
/// </para>
/// <para>
/// Every function is a fixed sequence of float32 additions, subtractions, multiplications, divisions and comparisons. Each operation is
/// parenthesized so that the order is that of the source text, and no fused multiply-add is used (the .NET JIT never contracts
/// a × b + c), so the results are the same bits on every platform and in the native core (spec 25 section 6.4).
/// </para>
/// <para>
/// Three cases that exact arithmetic never meets are fixed so that float32 cannot produce a NaN or leave the cube: <see cref="SetSat"/> of
/// a grey colour (maximum equal to minimum) is black, as the standard says; <see cref="ClipColor"/> collapses a colour to its luminosity
/// when the divisor l − n or x − l is not positive (a grey colour that rounding put a hair outside [0, 1]); and the result of
/// <see cref="Evaluate"/> is limited to [0, 1] on every channel, which only removes the rounding of the divisions in
/// <see cref="ClipColor"/>.
/// </para>
/// </remarks>
internal static class NonSeparableBlend
{
    /// <summary>The weight of red in <see cref="Lum"/>.</summary>
    internal const float RedWeight = 0.3f;

    /// <summary>The weight of green in <see cref="Lum"/>.</summary>
    internal const float GreenWeight = 0.59f;

    /// <summary>The weight of blue in <see cref="Lum"/>.</summary>
    internal const float BlueWeight = 0.11f;

    /// <summary>Tells whether a blend mode is one of the 4 non-separable modes.</summary>
    /// <param name="mode">The blend mode.</param>
    /// <returns><see langword="true"/> for <see cref="BlendMode.Hue"/> to <see cref="BlendMode.Luminosity"/>.</returns>
    internal static bool IsNonSeparable(BlendMode mode)
    {
        return mode >= BlendMode.Hue && mode <= BlendMode.Luminosity;
    }

    /// <summary>Evaluates the non-separable blend function of a mode.</summary>
    /// <param name="mode">The blend mode; one for which <see cref="IsNonSeparable"/> is <see langword="true"/>.</param>
    /// <param name="backdrop">The unpremultiplied backdrop colour C_b, every channel in [0, 1].</param>
    /// <param name="source">The unpremultiplied source colour C_s, every channel in [0, 1].</param>
    /// <returns>B(C_b, C_s), every channel in [0, 1].</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not non-separable.</exception>
    internal static BlendColor Evaluate(BlendMode mode, BlendColor backdrop, BlendColor source)
    {
        BlendColor result = mode switch
        {
            BlendMode.Hue => SetLum(SetSat(source, Sat(backdrop)), Lum(backdrop)),
            BlendMode.Saturation => SetLum(SetSat(backdrop, Sat(source)), Lum(backdrop)),
            BlendMode.Color => SetLum(source, Lum(backdrop)),
            BlendMode.Luminosity => SetLum(backdrop, Lum(source)),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The blend mode is not non-separable."),
        };
        return new BlendColor(Unit(result.R), Unit(result.G), Unit(result.B));
    }

    /// <summary>Lum(C) = 0.3 R + 0.59 G + 0.11 B, evaluated as ((0.3 × R) + (0.59 × G)) + (0.11 × B).</summary>
    /// <param name="color">The colour.</param>
    /// <returns>The luminosity.</returns>
    internal static float Lum(BlendColor color)
    {
        return ((RedWeight * color.R) + (GreenWeight * color.G)) + (BlueWeight * color.B);
    }

    /// <summary>Sat(C) = max(R, G, B) − min(R, G, B).</summary>
    /// <param name="color">The colour.</param>
    /// <returns>The saturation.</returns>
    internal static float Sat(BlendColor color)
    {
        return Max(color) - Min(color);
    }

    /// <summary>
    /// ClipColor(C): with l = Lum(C), n = min(C) and x = max(C), C = l + ((C − l) × l) ÷ (l − n) when n &lt; 0, then
    /// C = l + ((C − l) × (1 − l)) ÷ (x − l) when x &gt; 1, with l, n and x those of the colour passed in (as in the standard).
    /// </summary>
    /// <param name="color">The colour, which may lie outside [0, 1].</param>
    /// <returns>The colour moved towards its luminosity until it lies in [0, 1], up to the rounding of the division.</returns>
    internal static BlendColor ClipColor(BlendColor color)
    {
        float l = Lum(color);
        float n = Min(color);
        float x = Max(color);
        if (n < 0f)
        {
            float divisor = l - n;
            color = divisor > 0f
                ? new BlendColor(
                    l + (((color.R - l) * l) / divisor),
                    l + (((color.G - l) * l) / divisor),
                    l + (((color.B - l) * l) / divisor))
                : new BlendColor(l, l, l);
        }

        if (x > 1f)
        {
            float divisor = x - l;
            float room = 1f - l;
            color = divisor > 0f
                ? new BlendColor(
                    l + (((color.R - l) * room) / divisor),
                    l + (((color.G - l) * room) / divisor),
                    l + (((color.B - l) * room) / divisor))
                : new BlendColor(l, l, l);
        }

        return color;
    }

    /// <summary>SetLum(C, l): d = l − Lum(C), then ClipColor(C + d).</summary>
    /// <param name="color">The colour.</param>
    /// <param name="luminosity">The wanted luminosity, in [0, 1].</param>
    /// <returns>The colour with that luminosity, clipped into [0, 1].</returns>
    internal static BlendColor SetLum(BlendColor color, float luminosity)
    {
        float d = luminosity - Lum(color);
        return ClipColor(new BlendColor(color.R + d, color.G + d, color.B + d));
    }

    /// <summary>
    /// SetSat(C, s): the largest channel becomes s, the smallest 0 and the middle one ((C_mid − C_min) × s) ÷ (C_max − C_min); a grey colour
    /// (C_max = C_min) becomes black. Channels equal to the maximum all become s, channels equal to the minimum all become 0.
    /// </summary>
    /// <param name="color">The colour.</param>
    /// <param name="saturation">The wanted saturation, in [0, 1].</param>
    /// <returns>The colour with that saturation and the order of the channels kept.</returns>
    internal static BlendColor SetSat(BlendColor color, float saturation)
    {
        float max = Max(color);
        float min = Min(color);
        if (!(max > min))
        {
            return default;
        }

        float range = max - min;
        return new BlendColor(
            SatChannel(color.R, min, max, range, saturation),
            SatChannel(color.G, min, max, range, saturation),
            SatChannel(color.B, min, max, range, saturation));
    }

    private static float SatChannel(float value, float min, float max, float range, float saturation)
    {
        if (value == max)
        {
            return saturation;
        }

        return value == min ? 0f : ((value - min) * saturation) / range;
    }

    private static float Max(BlendColor color)
    {
        float max = color.R > color.G ? color.R : color.G;
        return color.B > max ? color.B : max;
    }

    private static float Min(BlendColor color)
    {
        float min = color.R < color.G ? color.R : color.G;
        return color.B < min ? color.B : min;
    }

    // Limits a channel to [0, 1]; a NaN, which valid inputs never give, becomes 0.
    private static float Unit(float value)
    {
        return value > 0f ? (value < 1f ? value : 1f) : 0f;
    }
}

/// <summary>An unpremultiplied float32 RGB colour, the argument and result of <see cref="NonSeparableBlend"/>.</summary>
/// <param name="R">The red channel.</param>
/// <param name="G">The green channel.</param>
/// <param name="B">The blue channel.</param>
internal readonly record struct BlendColor(float R, float G, float B);
