// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// The conversions between unit-range color components and 8-bit components (FR-CORE-198). Every quantization in the
/// library goes through <see cref="ToByte(double)"/>, so the tie rule lives in exactly one place
/// (<see cref="RoundScaled(double)"/>).
/// </summary>
public static class Quantization
{
    private const double ByteMax = 255.0;

    /// <summary>Quantizes a component: clamps it to [0, 1] and computes <c>round(c × 255)</c>, ties away from zero (FR-CORE-198).</summary>
    /// <param name="component">The component. NaN counts as 0.</param>
    /// <returns>The 8-bit component.</returns>
    public static byte ToByte(double component)
    {
        if (!(component > 0.0))
        {
            return 0;
        }

        if (component >= 1.0)
        {
            return byte.MaxValue;
        }

        return (byte)RoundScaled(component * ByteMax);
    }

    /// <summary>Quantizes a component of a <see cref="ColorF"/> with <see cref="ToByte(double)"/>.</summary>
    /// <param name="component">The component. NaN counts as 0.</param>
    /// <returns>The 8-bit component.</returns>
    public static byte ToByte(float component)
    {
        return ToByte((double)component);
    }

    /// <summary>Quantizes a resolved color to 8 bits per component (FR-CORE-198).</summary>
    /// <param name="color">The color.</param>
    /// <returns>The 8-bit color with straight alpha.</returns>
    public static Rgba32 ToRgba32(ColorF color)
    {
        return new Rgba32(ToByte(color.R), ToByte(color.G), ToByte(color.B), ToByte(color.A));
    }

    /// <summary>Quantizes double-precision components to 8 bits per component (FR-CORE-198).</summary>
    /// <param name="r">The red component.</param>
    /// <param name="g">The green component.</param>
    /// <param name="b">The blue component.</param>
    /// <param name="a">The straight alpha.</param>
    /// <returns>The 8-bit color with straight alpha.</returns>
    public static Rgba32 ToRgba32(double r, double g, double b, double a)
    {
        return new Rgba32(ToByte(r), ToByte(g), ToByte(b), ToByte(a));
    }

    /// <summary>Quantizes the color components of a <see cref="ColorF"/> and drops the alpha.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The opaque 8-bit color.</returns>
    public static Rgb24 ToRgb24(ColorF color)
    {
        return new Rgb24(ToByte(color.R), ToByte(color.G), ToByte(color.B));
    }

    /// <summary>Converts an 8-bit component to a unit-range component, <c>value / 255</c>.</summary>
    /// <param name="value">The 8-bit component.</param>
    /// <returns>The component in [0, 1].</returns>
    public static double ToUnit(byte value)
    {
        return value / ByteMax;
    }

    /// <summary>Converts an 8-bit color to a <see cref="ColorF"/>; each component is <c>value / 255</c> rounded to the nearest float.</summary>
    /// <param name="color">The 8-bit color.</param>
    /// <returns>The color. <see cref="ToRgba32(ColorF)"/> maps it back to <paramref name="color"/> exactly.</returns>
    public static ColorF ToColorF(Rgba32 color)
    {
        return new ColorF((float)ToUnit(color.R), (float)ToUnit(color.G), (float)ToUnit(color.B), (float)ToUnit(color.A));
    }

    /// <summary>Converts an opaque 8-bit color to a <see cref="ColorF"/> with alpha 1.</summary>
    /// <param name="color">The 8-bit color.</param>
    /// <returns>The opaque color.</returns>
    public static ColorF ToColorF(Rgb24 color)
    {
        return new ColorF((float)ToUnit(color.R), (float)ToUnit(color.G), (float)ToUnit(color.B), 1f);
    }

    /// <summary>The single place of the tie rule: rounds a value in [0, 255] to the nearest integer, ties away from zero.</summary>
    /// <param name="scaled">The component multiplied by 255.</param>
    /// <returns>The rounded value.</returns>
    internal static double RoundScaled(double scaled)
    {
        return Math.Round(scaled, MidpointRounding.AwayFromZero);
    }
}
