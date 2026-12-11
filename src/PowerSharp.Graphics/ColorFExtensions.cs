// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics;

/// <summary>
/// Premultiplication and 8-bit conversion of <see cref="ColorF"/> for the display list (IR-DLS-002). The display list
/// defines no color type of its own: <see cref="ColorF"/> and <see cref="Rgba32"/> come from PowerSharp.Primitives, and every
/// 8-bit quantization goes through <see cref="Quantization"/>, so the tie rule of FR-CORE-198 lives in one place.
/// </summary>
public static class ColorFExtensions
{
    /// <summary>Multiplies the red, green and blue components by the alpha.</summary>
    /// <param name="color">The straight color. Components outside [0, 1] are not clamped.</param>
    /// <returns>The premultiplied color; for alpha 0 it is transparent black.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A component of <paramref name="color"/> is NaN or infinite.</exception>
    public static PremultipliedColorF Premultiply(this ColorF color)
    {
        ThrowIfNotFinite(color.R, "R", nameof(color));
        ThrowIfNotFinite(color.G, "G", nameof(color));
        ThrowIfNotFinite(color.B, "B", nameof(color));
        ThrowIfNotFinite(color.A, "A", nameof(color));

        float alpha = color.A;
        return new PremultipliedColorF(color.R * alpha, color.G * alpha, color.B * alpha, alpha);
    }

    /// <summary>Divides the red, green and blue components by the alpha.</summary>
    /// <param name="color">The premultiplied color.</param>
    /// <returns>The straight color. For alpha 0 or less the color is lost and the result is transparent black.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A component of <paramref name="color"/> is NaN or infinite.</exception>
    public static ColorF Unpremultiply(this PremultipliedColorF color)
    {
        ThrowIfNotFinite(color.R, "R", nameof(color));
        ThrowIfNotFinite(color.G, "G", nameof(color));
        ThrowIfNotFinite(color.B, "B", nameof(color));
        ThrowIfNotFinite(color.A, "A", nameof(color));

        float alpha = color.A;
        if (alpha <= 0f)
        {
            return default;
        }

        return new ColorF(color.R / alpha, color.G / alpha, color.B / alpha, alpha);
    }

    /// <summary>Converts an 8-bit color with straight alpha to a <see cref="ColorF"/>; each component is <c>value / 255</c> (IR-DLS-002).</summary>
    /// <param name="color">The 8-bit color.</param>
    /// <returns>The color. <see cref="ToRgba8(ColorF)"/> maps it back to <paramref name="color"/> exactly.</returns>
    public static ColorF FromRgba8(Rgba32 color)
    {
        return Quantization.ToColorF(color);
    }

    /// <summary>Quantizes a <see cref="ColorF"/> to 8 bits per component with the tie rule of FR-CORE-198 (IR-DLS-002).</summary>
    /// <param name="color">The straight color. Each component is clamped to [0, 1]; NaN counts as 0.</param>
    /// <returns>The 8-bit color with straight alpha.</returns>
    public static Rgba32 ToRgba8(this ColorF color)
    {
        return Quantization.ToRgba32(color);
    }

    private static void ThrowIfNotFinite(float value, string component, string paramName)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                value,
                $"The {component} component must be a finite number.");
        }
    }
}
