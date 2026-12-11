// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// An opaque color of three 8-bit sRGB components, the value of <c>ST_HexColorRGB</c> (FR-CORE-142).
/// The default value is black.
/// </summary>
/// <param name="R">The red component, 0 to 255.</param>
/// <param name="G">The green component, 0 to 255.</param>
/// <param name="B">The blue component, 0 to 255.</param>
public readonly record struct Rgb24(byte R, byte G, byte B)
{
    private const string HexDigits = "0123456789ABCDEF";

    /// <summary>Reads six hexadecimal digits, in either case and without a leading '#'.</summary>
    /// <param name="text">The digits, for example <c>4472C4</c>.</param>
    /// <param name="value">The color, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is exactly six ASCII hexadecimal digits.</returns>
    public static bool TryParseHex(ReadOnlySpan<char> text, out Rgb24 value)
    {
        if (text.Length != 6)
        {
            value = default;
            return false;
        }

        Span<byte> parts = stackalloc byte[3];
        for (int i = 0; i < 3; i++)
        {
            char high = text[2 * i];
            char low = text[(2 * i) + 1];
            if (!char.IsAsciiHexDigit(high) || !char.IsAsciiHexDigit(low))
            {
                value = default;
                return false;
            }

            parts[i] = (byte)((HexValue(high) << 4) | HexValue(low));
        }

        value = new Rgb24(parts[0], parts[1], parts[2]);
        return true;
    }

    /// <summary>Writes the color as six uppercase hexadecimal digits, the form writers emit (SR-CORE-001).</summary>
    /// <returns>The digits without a leading '#', for example <c>4472C4</c>.</returns>
    public string ToHex()
    {
        return string.Create(6, this, static (span, color) =>
        {
            span[0] = HexDigits[color.R >> 4];
            span[1] = HexDigits[color.R & 0xF];
            span[2] = HexDigits[color.G >> 4];
            span[3] = HexDigits[color.G & 0xF];
            span[4] = HexDigits[color.B >> 4];
            span[5] = HexDigits[color.B & 0xF];
        });
    }

    private static int HexValue(char digit)
    {
        return digit <= '9' ? digit - '0' : (digit | 0x20) - 'a' + 10;
    }
}

/// <summary>An 8-bit sRGB color with straight (unpremultiplied) alpha, the result of quantizing a <see cref="ColorF"/> (FR-CORE-142, FR-CORE-198).</summary>
/// <param name="R">The red component, 0 to 255.</param>
/// <param name="G">The green component, 0 to 255.</param>
/// <param name="B">The blue component, 0 to 255.</param>
/// <param name="A">The alpha, 0 (transparent) to 255 (opaque).</param>
public readonly record struct Rgba32(byte R, byte G, byte B, byte A);

/// <summary>
/// A resolved color: gamma-encoded sRGB components with straight (unpremultiplied) alpha, each in [0, 1]
/// (FR-CORE-142). This is the color of the display list and the result of color resolution.
/// </summary>
/// <param name="R">The encoded red component in [0, 1].</param>
/// <param name="G">The encoded green component in [0, 1].</param>
/// <param name="B">The encoded blue component in [0, 1].</param>
/// <param name="A">The straight alpha in [0, 1].</param>
public readonly record struct ColorF(float R, float G, float B, float A);

/// <summary>
/// The value of an <c>a:scrgbClr</c> element: linear-light red, green and blue as ratios, where 100 percent is full
/// intensity. Values are kept as read, including values outside 0 to 100 percent (FR-CORE-199).
/// </summary>
/// <param name="R">The linear red component.</param>
/// <param name="G">The linear green component.</param>
/// <param name="B">The linear blue component.</param>
public readonly record struct ScRgbValue(Ratio R, Ratio G, Ratio B);

/// <summary>
/// The value of an <c>a:hslClr</c> element. Values are kept as read, including saturation and luminance outside
/// 0 to 100 percent (FR-CORE-199).
/// </summary>
/// <param name="Hue">The hue angle.</param>
/// <param name="Saturation">The saturation.</param>
/// <param name="Luminance">The luminance (lightness).</param>
public readonly record struct HslValue(Angle Hue, Ratio Saturation, Ratio Luminance);
