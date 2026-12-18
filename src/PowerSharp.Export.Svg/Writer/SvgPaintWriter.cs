// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Writes solid paints as SVG presentation attributes (spec 29 FR-SVG-024, SR-SVG-004): <c>fill</c> or <c>stroke</c> as <c>#rrggbb</c> in lower case, and
/// <c>fill-opacity</c> or <c>stroke-opacity</c> when the alpha is below 1.
/// </summary>
/// <remarks>
/// <para>
/// <b>Color.</b> The three channels are quantized to 8 bits as every backend does (<see cref="ColorFExtensions.ToRgba8"/>, which clamps to [0, 1]), so the hex
/// digits are the pixel values of the managed rasterizer. The alpha is not quantized: it is clamped to [0, 1] and written with three fractional digits
/// (1/1000 of full opacity, finer than the 8 bits of a color), without trailing zeros, so <c>0.5</c> reads <c>0.5</c>.
/// </para>
/// <para>
/// <b>Opacity.</b> The attribute is written when the alpha, as it would be written, is not <c>1</c>: an alpha of 0.9999 is opaque in the file and gets no
/// attribute. An alpha that would be written as <c>0</c> draws nothing; <see cref="IsVisible"/> tells the emitter, which leaves such a fill or stroke out
/// instead of writing an element that has no effect.
/// </para>
/// <para>
/// <b>Not here.</b> Gradients and patterns are paints of another kind (S29.04). A caller that meets one does not call this writer.
/// </para>
/// </remarks>
internal static class SvgPaintWriter
{
    /// <summary>The name of the attribute that holds the color of a fill.</summary>
    public const string FillAttribute = "fill";

    /// <summary>The name of the attribute that holds the opacity of a fill.</summary>
    public const string FillOpacityAttribute = "fill-opacity";

    /// <summary>The name of the attribute that holds the color of a stroke.</summary>
    public const string StrokeAttribute = "stroke";

    /// <summary>The name of the attribute that holds the opacity of a stroke.</summary>
    public const string StrokeOpacityAttribute = "stroke-opacity";

    // Opacity is not a coordinate: three digits are 1/1000 of full opacity, finer than the 8 bits of a color.
    private const int OpacityDecimals = 3;

    /// <summary>Formats a color as <c>#rrggbb</c> (FR-SVG-024).</summary>
    /// <param name="color">The color; the alpha is ignored.</param>
    /// <returns>Seven characters: <c>#</c> and six lower-case hexadecimal digits of the 8-bit channels.</returns>
    public static string FormatColor(ColorF color)
    {
        return FormatColor(color.ToRgba8());
    }

    /// <summary>Formats a color as <c>#rrggbb</c> (FR-SVG-024).</summary>
    /// <param name="color">The color; the alpha is ignored.</param>
    /// <returns>Seven characters: <c>#</c> and six lower-case hexadecimal digits.</returns>
    public static string FormatColor(Rgba32 color)
    {
        const string Digits = "0123456789abcdef";
        return string.Create(7, color, static (span, c) =>
        {
            span[0] = '#';
            span[1] = Digits[c.R >> 4];
            span[2] = Digits[c.R & 0xF];
            span[3] = Digits[c.G >> 4];
            span[4] = Digits[c.G & 0xF];
            span[5] = Digits[c.B >> 4];
            span[6] = Digits[c.B & 0xF];
        });
    }

    /// <summary>Formats the alpha of a color as the value of an opacity attribute.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The alpha clamped to [0, 1] with at most three fractional digits and no trailing zeros: <c>1</c> for an opaque color, <c>0</c> for a transparent one.</returns>
    public static string FormatOpacity(ColorF color)
    {
        float alpha = color.A;
        if (!(alpha > 0f))
        {
            // Also NaN: the display list holds finite colors only, and a color that is not a number draws nothing.
            return "0";
        }

        return SvgNumberFormat.Format(Math.Min(alpha, 1f), OpacityDecimals);
    }

    /// <summary>Tells whether painting with a color changes the page.</summary>
    /// <param name="color">The color.</param>
    /// <returns><see langword="false"/> when the alpha is written as <c>0</c>, so that nothing would be drawn.</returns>
    public static bool IsVisible(ColorF color)
    {
        return FormatOpacity(color) != "0";
    }

    /// <summary>Writes <c>fill</c> and, below full opacity, <c>fill-opacity</c> on the open start tag (FR-SVG-024).</summary>
    /// <param name="buffer">The buffer; a start tag is open.</param>
    /// <param name="color">The color of the fill.</param>
    /// <exception cref="ArgumentNullException"><paramref name="buffer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No start tag is open.</exception>
    public static void WriteFill(SvgPageBuffer buffer, ColorF color)
    {
        Write(buffer, color, FillAttribute, FillOpacityAttribute);
    }

    /// <summary>Writes <c>stroke</c> and, below full opacity, <c>stroke-opacity</c> on the open start tag (FR-SVG-024).</summary>
    /// <param name="buffer">The buffer; a start tag is open.</param>
    /// <param name="color">The color of the stroke.</param>
    /// <exception cref="ArgumentNullException"><paramref name="buffer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No start tag is open.</exception>
    public static void WriteStroke(SvgPageBuffer buffer, ColorF color)
    {
        Write(buffer, color, StrokeAttribute, StrokeOpacityAttribute);
    }

    private static void Write(SvgPageBuffer buffer, ColorF color, string colorAttribute, string opacityAttribute)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        _ = buffer.Attribute(colorAttribute, FormatColor(color));
        string opacity = FormatOpacity(color);
        if (opacity != "1")
        {
            _ = buffer.Attribute(opacityAttribute, opacity);
        }
    }
}
