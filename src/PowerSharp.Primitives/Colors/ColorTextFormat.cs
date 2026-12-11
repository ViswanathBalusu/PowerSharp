// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>The text forms <see cref="ColorText.Format(ColorF, ColorTextFormat)"/> writes (FR-CORE-213).</summary>
public enum ColorTextFormat
{
    /// <summary>Six uppercase hexadecimal digits without '#' and without alpha, <c>RRGGBB</c>, the form of <c>ST_HexColorRGB</c>.</summary>
    Hex6,

    /// <summary>Eight uppercase hexadecimal digits without '#', <c>RRGGBBAA</c>, with the straight alpha last.</summary>
    Hex8,

    /// <summary>
    /// CSS hexadecimal notation in lowercase: <c>#rrggbb</c>, or <c>#rrggbbaa</c> when the alpha is below 1 (that is, below 255 once
    /// quantized to 8 bits).
    /// </summary>
    CssHex,

    /// <summary>
    /// CSS Color 4 space-separated functional notation, <c>rgb(r g b / a)</c>: integer components from 0 to 255 and the alpha as a
    /// number from 0 to 1 with at most three decimals, always written (for example <c>rgb(68 114 196 / 0.5)</c> and <c>rgb(68 114 196 / 1)</c>).
    /// </summary>
    CssRgb,

    /// <summary>The VML color string <c>#rrggbb</c> in lowercase. VML colors carry no alpha, so the alpha is not written.</summary>
    Vml,
}
