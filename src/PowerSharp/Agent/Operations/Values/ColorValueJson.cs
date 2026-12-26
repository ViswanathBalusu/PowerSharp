// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// A color in an operation, as an agent writes it (spec 10 section 12.3, FR-FMT-401, spec 38 section 6.6): a string, or an object with one base
/// color and optional adjustments. The value holds the <see cref="ColorSpec"/> that the string or the object means.
/// </summary>
/// <remarks>
/// <para>
/// <b>Use it as the type of an operation member</b>: <c>public ColorValueJson? Color { get; init; }</c> or
/// <c>public required ColorValueJson Color { get; init; }</c>. A source-generated context needs nothing else: the type names its converter
/// (<see cref="ColorValueJsonConverter"/>) and the schema export writes the shared definition <c>colorValue</c>, which lists every allowed
/// string and object member. The applier reads <see cref="Color"/>. A value that does not parse is rejected when the request is read, with the
/// code of the shared literals (<c>PSA0404</c> invalid color, <c>PSA0405</c> unknown name, <c>PSA0410</c> too long; <c>PSA1001</c> for a rejected object), the JSON Pointer of the value (or of the member of a color object that is wrong), and the nearest theme slot and preset
/// color names.
/// </para>
/// <para>
/// <b>Strings</b> (names are matched without regard to case, and spaces, hyphens and underscores are ignored): <c>#RGB</c>, <c>#RRGGBB</c> and
/// <c>#RRGGBBAA</c> (the last two digits are an alpha); a theme slot, <c>accent1</c> to <c>accent6</c>, <c>dk1</c>, <c>lt1</c>, <c>dk2</c>,
/// <c>lt2</c>, <c>tx1</c>, <c>tx2</c>, <c>bg1</c>, <c>bg2</c>, <c>hlink</c>, <c>folHlink</c>, <c>phClr</c>, with the aliases <c>text1</c>,
/// <c>background1</c>, <c>dark1</c>, <c>light1</c>, <c>hyperlink</c> and so on; a preset color name such as <c>steelBlue</c>; and
/// <c>sys:</c> followed by a system color name such as <c>sys:windowText</c>.
/// </para>
/// <para>
/// <b>Objects</b> have exactly one of <c>theme</c> (a slot name), <c>rgb</c> (<c>#RRGGBB</c>), <c>system</c> (a system color name) or
/// <c>hsl</c> (<c>[hue in degrees, saturation, lightness]</c> with the last two as fractions from 0 to 1). A <c>theme</c> color takes the
/// adjustments <c>lumMod</c>, <c>lumOff</c>, <c>tint</c>, <c>shade</c> and <c>satMod</c>, and a <c>theme</c>, <c>rgb</c> or <c>hsl</c> color takes
/// <c>alpha</c>. Fractions are JSON numbers (0.75) or percent strings (<c>"75%"</c>); the adjustments are applied in the fixed order
/// lumMod, lumOff, tint, shade, satMod, alpha, whatever the order in the object.
/// </para>
/// <para>
/// Strings follow the whole color literal grammar of spec 04 section 6.13: also <c>rgb(68 114 196 / 50%)</c>, <c>hsl(210deg 50% 40%)</c>,
/// <c>scrgb(100% 0% 0%)</c> and transform calls such as <c>accent1 lumMod(75%) lumOff(10%)</c> or <c>steelBlue lighter(40%)</c>. Objects may
/// also name the base <c>scheme</c>, <c>hex</c> or <c>preset</c> and list <c>transforms</c>. The type is immutable.
/// </para>
/// </remarks>
[JsonConverter(typeof(ColorValueJsonConverter))]
public sealed record ColorValueJson
{
    private ColorValueJson(ColorSpec color)
    {
        Color = color;
    }

    /// <summary>Gets the color that the value means; it is never <see langword="null"/>.</summary>
    public ColorSpec Color { get; }

    /// <summary>Wraps a color.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    public static ColorValueJson FromColor(ColorSpec color)
    {
        ArgumentNullException.ThrowIfNull(color);
        return new ColorValueJson(color);
    }

    /// <summary>Parses the string form of a color: a hex color, a theme slot, a preset color name or <c>sys:</c> and a system color name.</summary>
    /// <param name="text">The text, for example <c>#4472C4</c>, <c>accent1</c>, <c>steelBlue</c> or <c>sys:windowText</c>.</param>
    /// <param name="value">The color, or <see langword="null"/> when the text is not a color.</param>
    /// <returns><see langword="true"/> when the text is a color.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out ColorValueJson? value)
    {
        if (text is not null && ColorLiteralParser.TryParse(text, out ColorSpec? color, out _))
        {
            value = new ColorValueJson(color);
            return true;
        }

        value = null;
        return false;
    }

    /// <summary>Returns a short description of the color for a message: its string form when it has one, otherwise its kind.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return ColorLiteralJson.TryFormatString(Color, out string? text) ? text : Color.Kind.ToString();
    }

    /// <summary>Creates a value from a color that the converter has read.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The value.</returns>
    internal static ColorValueJson Wrap(ColorSpec color)
    {
        return new ColorValueJson(color);
    }
}
