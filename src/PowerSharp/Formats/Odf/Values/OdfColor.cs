// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Values;

/// <summary>
/// Colors of ODF attributes (SR-ODP-004, ODF 1.4 Part 3 section 18.3.9 <c>color</c>): <c>#rrggbb</c>, with the hexadecimal digits in either case when
/// read and in lowercase when written. The opacity and transparency percentages (<c>draw:opacity</c>, <c>svg:stroke-opacity</c>,
/// <c>draw:transparency</c>) map to alpha and the intensity percentages (<c>draw:start-intensity</c>, <c>draw:end-intensity</c>) to a tint or a
/// shade, as the methods below define.
/// </summary>
internal static class OdfColor
{
    private const int Whole = Ratio.UnitsPerWhole;

    /// <summary>Parses <c>#rrggbb</c>.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The color, or black when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a number sign and six hexadecimal digits.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out Rgb24 value)
    {
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        if (body.Length == 7 && body[0] == '#')
        {
            return Rgb24.TryParseHex(body[1..], out value);
        }

        value = default;
        return false;
    }

    /// <summary>Reads a color attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The color, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryRead(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out Rgb24 value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = default;
        if (text is null)
        {
            return false;
        }

        if (TryParse(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Writes a color as <c>#rrggbb</c> in lowercase.</summary>
    /// <param name="value">The color.</param>
    /// <returns>The text, for example <c>#4472c4</c>.</returns>
    public static string Format(Rgb24 value)
    {
        return "#" + value.ToHex().ToLowerInvariant();
    }

    /// <summary>Maps an opacity percentage (100 percent is opaque) to the alpha of the model, limited to 0 to 100 percent.</summary>
    /// <param name="opacity">The opacity.</param>
    /// <returns>The alpha, 0 (transparent) to 100 percent (opaque).</returns>
    public static Ratio OpacityToAlpha(Ratio opacity)
    {
        return Clamp(opacity);
    }

    /// <summary>Maps a transparency percentage (<c>draw:transparency</c>, 100 percent is invisible) to the alpha of the model, limited to 0 to 100 percent.</summary>
    /// <param name="transparency">The transparency.</param>
    /// <returns>The alpha, 100 percent minus the transparency.</returns>
    public static Ratio TransparencyToAlpha(Ratio transparency)
    {
        return new Ratio(Whole - Clamp(transparency).Units);
    }

    /// <summary>Maps the alpha of the model back to an opacity percentage, limited to 0 to 100 percent.</summary>
    /// <param name="alpha">The alpha.</param>
    /// <returns>The opacity.</returns>
    public static Ratio AlphaToOpacity(Ratio alpha)
    {
        return Clamp(alpha);
    }

    /// <summary>Maps the alpha of the model back to a transparency percentage, limited to 0 to 100 percent.</summary>
    /// <param name="alpha">The alpha.</param>
    /// <returns>The transparency, 100 percent minus the alpha.</returns>
    public static Ratio AlphaToTransparency(Ratio alpha)
    {
        return new Ratio(Whole - Clamp(alpha).Units);
    }

    /// <summary>Converts an alpha to the 8-bit alpha of <see cref="Rgba32"/>, rounded to the nearest value with ties away from zero.</summary>
    /// <param name="alpha">The alpha; a value outside 0 to 100 percent is limited to it.</param>
    /// <returns>The 8-bit alpha, 0 to 255.</returns>
    public static byte AlphaToByte(Ratio alpha)
    {
        long scaled = (long)Clamp(alpha).Units * 255;
        long quotient = scaled / Whole;
        if ((scaled % Whole) * 2 >= Whole)
        {
            quotient++;
        }

        return (byte)quotient;
    }

    /// <summary>
    /// Maps an intensity percentage to a color transform: up to 100 percent the color is mixed with black (<see cref="ColorTransform.Shade(Ratio)"/>
    /// keeping that much of it), above 100 percent it is mixed with white (<see cref="ColorTransform.Tint(Ratio)"/> keeping 200 percent minus the
    /// intensity, and nothing of it from 200 percent on). A negative intensity is 0 percent.
    /// </summary>
    /// <param name="intensity">The intensity.</param>
    /// <returns>A shade or a tint.</returns>
    public static ColorTransform IntensityToTransform(Ratio intensity)
    {
        int units = Math.Max(intensity.Units, 0);
        if (units <= Whole)
        {
            return ColorTransform.Shade(new Ratio(units));
        }

        return ColorTransform.Tint(new Ratio((int)Math.Max(2L * Whole - units, 0)));
    }

    /// <summary>Scales the three channels of a color by an intensity percentage (spec 23 section 6.6): each channel times the intensity, rounded to the nearest value with ties away from zero and limited to 0 to 255.</summary>
    /// <param name="color">The color.</param>
    /// <param name="intensity">The intensity; a negative value is 0 percent.</param>
    /// <returns>The scaled color.</returns>
    public static Rgb24 ApplyIntensity(Rgb24 color, Ratio intensity)
    {
        int units = Math.Max(intensity.Units, 0);
        return new Rgb24(Scale(color.R, units), Scale(color.G, units), Scale(color.B, units));
    }

    private static byte Scale(byte channel, int units)
    {
        long scaled = (long)channel * units;
        long quotient = scaled / Whole;
        if ((scaled % Whole) * 2 >= Whole)
        {
            quotient++;
        }

        return (byte)Math.Min(quotient, 255);
    }

    private static Ratio Clamp(Ratio value)
    {
        return new Ratio(Math.Clamp(value.Units, 0, Whole));
    }
}
