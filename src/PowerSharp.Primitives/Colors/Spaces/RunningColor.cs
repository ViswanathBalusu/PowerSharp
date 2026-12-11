// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors.Spaces;

/// <summary>
/// The running color of the transform engine (spec 04 sections 6.7 and 6.9): gamma-encoded sRGB components and a straight
/// alpha in double precision. Nothing is quantized between transform steps (FR-CORE-173); the components are clamped and
/// narrowed to <see cref="ColorF"/> or 8 bits only when the final color is produced.
/// </summary>
/// <param name="R">The encoded red component.</param>
/// <param name="G">The encoded green component.</param>
/// <param name="B">The encoded blue component.</param>
/// <param name="A">The straight alpha.</param>
internal readonly record struct RunningColor(double R, double G, double B, double A)
{
    /// <summary>Widens a resolved color without changing any value.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The running color.</returns>
    public static RunningColor FromColorF(ColorF color)
    {
        return new RunningColor(color.R, color.G, color.B, color.A);
    }

    /// <summary>Converts an opaque 8-bit color, each component being <c>value / 255</c>.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The opaque running color.</returns>
    public static RunningColor FromRgb24(Rgb24 color)
    {
        return new RunningColor(Quantization.ToUnit(color.R), Quantization.ToUnit(color.G), Quantization.ToUnit(color.B), 1.0);
    }

    /// <summary>Converts an 8-bit color with alpha, each component being <c>value / 255</c>.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The running color.</returns>
    public static RunningColor FromRgba32(Rgba32 color)
    {
        return new RunningColor(Quantization.ToUnit(color.R), Quantization.ToUnit(color.G), Quantization.ToUnit(color.B), Quantization.ToUnit(color.A));
    }

    /// <summary>Builds the color of a hue, saturation and lightness with the conversion of spec 04 section 6.7.</summary>
    /// <param name="hue">The hue in degrees.</param>
    /// <param name="saturation">The saturation.</param>
    /// <param name="lightness">The lightness.</param>
    /// <param name="alpha">The straight alpha.</param>
    /// <returns>The running color, not clamped.</returns>
    public static RunningColor FromHsl(double hue, double saturation, double lightness, double alpha)
    {
        HslConversion.HslToRgb(hue, saturation, lightness, out double r, out double g, out double b);
        return new RunningColor(r, g, b, alpha);
    }

    /// <summary>Gets the hue, saturation and lightness of the encoded components (spec 04 section 6.7).</summary>
    /// <param name="hue">The hue in degrees, in [0, 360).</param>
    /// <param name="saturation">The saturation.</param>
    /// <param name="lightness">The lightness.</param>
    public void ToHsl(out double hue, out double saturation, out double lightness)
    {
        HslConversion.RgbToHsl(R, G, B, out hue, out saturation, out lightness);
    }

    /// <summary>Clamps every component, alpha included, to [0, 1]; NaN becomes 0.</summary>
    /// <returns>The clamped color.</returns>
    public RunningColor Clamped()
    {
        return new RunningColor(Clamp01(R), Clamp01(G), Clamp01(B), Clamp01(A));
    }

    /// <summary>Applies the sRGB decoding function to the color components, taking them from encoded to linear light. Alpha is unchanged.</summary>
    /// <returns>The linear-light color.</returns>
    public RunningColor ToLinear()
    {
        return new RunningColor(SrgbTransfer.Decode(R), SrgbTransfer.Decode(G), SrgbTransfer.Decode(B), A);
    }

    /// <summary>Applies the sRGB encoding function to the color components, taking them from linear light to encoded. Alpha is unchanged.</summary>
    /// <returns>The encoded color.</returns>
    public RunningColor ToEncoded()
    {
        return new RunningColor(SrgbTransfer.Encode(R), SrgbTransfer.Encode(G), SrgbTransfer.Encode(B), A);
    }

    /// <summary>Clamps the color and narrows each component to <see cref="float"/> with round-to-nearest-even (spec 04 section 6.9 step 4).</summary>
    /// <returns>The resolved color.</returns>
    public ColorF ToColorF()
    {
        return new ColorF((float)Clamp01(R), (float)Clamp01(G), (float)Clamp01(B), (float)Clamp01(A));
    }

    /// <summary>Quantizes the color to 8 bits per component with <see cref="Quantization"/> (FR-CORE-198).</summary>
    /// <returns>The 8-bit color.</returns>
    public Rgba32 ToRgba32()
    {
        return Quantization.ToRgba32(R, G, B, A);
    }

    private static double Clamp01(double value)
    {
        if (!(value > 0.0))
        {
            return 0.0;
        }

        return value > 1.0 ? 1.0 : value;
    }
}
