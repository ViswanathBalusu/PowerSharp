// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Html;

/// <summary>A color that CSS names (FR-IMP-356): an sRGB color with an alpha, or <c>currentcolor</c>.</summary>
/// <param name="Rgb">The color in sRGB, 8 bits per component; black for <c>currentcolor</c>, which has no color of its own.</param>
/// <param name="Alpha">The opacity, 0 (transparent) to 1 (opaque).</param>
/// <param name="IsCurrentColor">Whether the value is <c>currentcolor</c>, which the cascade replaces with the inherited color (SR-IMP-067).</param>
internal readonly record struct CssColor(Rgb24 Rgb, double Alpha, bool IsCurrentColor)
{
    /// <summary>Gets <c>transparent</c>, which is black with an alpha of 0.</summary>
    public static CssColor Transparent => new(default, 0.0, false);

    /// <summary>Gets <c>currentcolor</c>.</summary>
    public static CssColor CurrentColor => new(default, 1.0, true);
}

/// <summary>
/// Reads CSS colors as CSS Color Module Level 4 defines them (FR-IMP-356): the named colors, <c>transparent</c>, <c>currentcolor</c>, hexadecimal notation with
/// 3, 4, 6 and 8 digits, <c>rgb()</c> and <c>rgba()</c>, <c>hsl()</c> and <c>hsla()</c> (comma and space syntax), <c>hwb()</c>, <c>lab()</c>, <c>lch()</c>, <c>oklab()</c>,
/// <c>oklch()</c> and <c>color()</c> with the spaces <c>srgb</c>, <c>srgb-linear</c>, <c>display-p3</c>, <c>display-p3-linear</c>, <c>a98-rgb</c>, <c>prophoto-rgb</c>, <c>rec2020</c>,
/// <c>xyz</c>, <c>xyz-d50</c> and <c>xyz-d65</c>, each converted to 8-bit sRGB.
/// </summary>
/// <remarks>
/// <para>
/// Syntax. Legacy syntax has commas and, for <c>rgb()</c>, three numbers or three percentages (not mixed); in <c>hsl()</c> the saturation and lightness are percentages.
/// Modern syntax has white space, a <c>/</c> before the alpha, numbers and percentages mixed freely (a percentage is a part of the reference range of the component:
/// 255 for <c>rgb()</c>, 100 for <c>hsl()</c>, <c>hwb()</c> and the lightness of <c>lab()</c> and <c>lch()</c>, 125 and 150 for the axes and the chroma of <c>lab()</c> and <c>lch()</c>,
/// 1 for the lightness of <c>oklab()</c> and <c>oklch()</c> and for <c>color()</c>, and 0.4 for their axes and chroma) and <c>none</c> for a missing component, which counts as 0.
/// A hue is a number of degrees or an angle in <c>deg</c>, <c>grad</c>, <c>rad</c> or <c>turn</c>. An alpha is a number from 0 to 1 or a percentage, clamped to that range.
/// <c>hwb()</c>, <c>lab()</c>, <c>lch()</c>, <c>oklab()</c>, <c>oklch()</c> and <c>color()</c> have no legacy syntax.
/// </para>
/// <para>
/// Conversion. Components are clamped to their ranges at parse time as the specification says (<c>rgb()</c> to 0..255, saturation, lightness, whiteness and blackness
/// to 0..100%, lightness of the Lab family to its range, chroma to at least 0). The color is then carried through CIE XYZ (the matrices and the Bradford adaptation between D50 and
/// D65 of section 17 and the Oklab matrices of section 9) to linear sRGB, and a component outside the gamut of sRGB is clipped to 0 or 1 before the transfer
/// function is applied and the result is rounded to 8 bits. Clipping, not the CSS gamut-mapping algorithm of section 13, is what FR-IMP-356 asks for. The
/// arithmetic is IEEE 754 double arithmetic and <see cref="DeterministicMath"/>, so it does not depend on the culture or the platform.
/// </para>
/// <para>
/// Not supported (<see cref="CssValueStatus.Unsupported"/>): the system colors, <c>color-mix()</c>, <c>light-dark()</c> and the other functions of CSS Color Level 5, the
/// relative color syntax (<c>from</c>), <c>color()</c> with a custom color space, and any nested function such as <c>calc()</c> or <c>var()</c>. Any other malformed value is
/// <see cref="CssValueStatus.Invalid"/>.
/// </para>
/// </remarks>
internal static class CssColors
{
    private const double RgbRange = 255.0;
    private const double LabAxisRange = 125.0;
    private const double LchChromaRange = 150.0;
    private const double OklabAxisRange = 0.4;
    private const double MaxMagnitude = 1e6;

    private static readonly FrozenDictionary<string, int> s_named = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        // CSS Color Module Level 4 section 6.1, "Named Colors": 148 keywords.
        ["aliceblue"] = 0xF0F8FF,
        ["antiquewhite"] = 0xFAEBD7,
        ["aqua"] = 0x00FFFF,
        ["aquamarine"] = 0x7FFFD4,
        ["azure"] = 0xF0FFFF,
        ["beige"] = 0xF5F5DC,
        ["bisque"] = 0xFFE4C4,
        ["black"] = 0x000000,
        ["blanchedalmond"] = 0xFFEBCD,
        ["blue"] = 0x0000FF,
        ["blueviolet"] = 0x8A2BE2,
        ["brown"] = 0xA52A2A,
        ["burlywood"] = 0xDEB887,
        ["cadetblue"] = 0x5F9EA0,
        ["chartreuse"] = 0x7FFF00,
        ["chocolate"] = 0xD2691E,
        ["coral"] = 0xFF7F50,
        ["cornflowerblue"] = 0x6495ED,
        ["cornsilk"] = 0xFFF8DC,
        ["crimson"] = 0xDC143C,
        ["cyan"] = 0x00FFFF,
        ["darkblue"] = 0x00008B,
        ["darkcyan"] = 0x008B8B,
        ["darkgoldenrod"] = 0xB8860B,
        ["darkgray"] = 0xA9A9A9,
        ["darkgreen"] = 0x006400,
        ["darkgrey"] = 0xA9A9A9,
        ["darkkhaki"] = 0xBDB76B,
        ["darkmagenta"] = 0x8B008B,
        ["darkolivegreen"] = 0x556B2F,
        ["darkorange"] = 0xFF8C00,
        ["darkorchid"] = 0x9932CC,
        ["darkred"] = 0x8B0000,
        ["darksalmon"] = 0xE9967A,
        ["darkseagreen"] = 0x8FBC8F,
        ["darkslateblue"] = 0x483D8B,
        ["darkslategray"] = 0x2F4F4F,
        ["darkslategrey"] = 0x2F4F4F,
        ["darkturquoise"] = 0x00CED1,
        ["darkviolet"] = 0x9400D3,
        ["deeppink"] = 0xFF1493,
        ["deepskyblue"] = 0x00BFFF,
        ["dimgray"] = 0x696969,
        ["dimgrey"] = 0x696969,
        ["dodgerblue"] = 0x1E90FF,
        ["firebrick"] = 0xB22222,
        ["floralwhite"] = 0xFFFAF0,
        ["forestgreen"] = 0x228B22,
        ["fuchsia"] = 0xFF00FF,
        ["gainsboro"] = 0xDCDCDC,
        ["ghostwhite"] = 0xF8F8FF,
        ["gold"] = 0xFFD700,
        ["goldenrod"] = 0xDAA520,
        ["gray"] = 0x808080,
        ["green"] = 0x008000,
        ["greenyellow"] = 0xADFF2F,
        ["grey"] = 0x808080,
        ["honeydew"] = 0xF0FFF0,
        ["hotpink"] = 0xFF69B4,
        ["indianred"] = 0xCD5C5C,
        ["indigo"] = 0x4B0082,
        ["ivory"] = 0xFFFFF0,
        ["khaki"] = 0xF0E68C,
        ["lavender"] = 0xE6E6FA,
        ["lavenderblush"] = 0xFFF0F5,
        ["lawngreen"] = 0x7CFC00,
        ["lemonchiffon"] = 0xFFFACD,
        ["lightblue"] = 0xADD8E6,
        ["lightcoral"] = 0xF08080,
        ["lightcyan"] = 0xE0FFFF,
        ["lightgoldenrodyellow"] = 0xFAFAD2,
        ["lightgray"] = 0xD3D3D3,
        ["lightgreen"] = 0x90EE90,
        ["lightgrey"] = 0xD3D3D3,
        ["lightpink"] = 0xFFB6C1,
        ["lightsalmon"] = 0xFFA07A,
        ["lightseagreen"] = 0x20B2AA,
        ["lightskyblue"] = 0x87CEFA,
        ["lightslategray"] = 0x778899,
        ["lightslategrey"] = 0x778899,
        ["lightsteelblue"] = 0xB0C4DE,
        ["lightyellow"] = 0xFFFFE0,
        ["lime"] = 0x00FF00,
        ["limegreen"] = 0x32CD32,
        ["linen"] = 0xFAF0E6,
        ["magenta"] = 0xFF00FF,
        ["maroon"] = 0x800000,
        ["mediumaquamarine"] = 0x66CDAA,
        ["mediumblue"] = 0x0000CD,
        ["mediumorchid"] = 0xBA55D3,
        ["mediumpurple"] = 0x9370DB,
        ["mediumseagreen"] = 0x3CB371,
        ["mediumslateblue"] = 0x7B68EE,
        ["mediumspringgreen"] = 0x00FA9A,
        ["mediumturquoise"] = 0x48D1CC,
        ["mediumvioletred"] = 0xC71585,
        ["midnightblue"] = 0x191970,
        ["mintcream"] = 0xF5FFFA,
        ["mistyrose"] = 0xFFE4E1,
        ["moccasin"] = 0xFFE4B5,
        ["navajowhite"] = 0xFFDEAD,
        ["navy"] = 0x000080,
        ["oldlace"] = 0xFDF5E6,
        ["olive"] = 0x808000,
        ["olivedrab"] = 0x6B8E23,
        ["orange"] = 0xFFA500,
        ["orangered"] = 0xFF4500,
        ["orchid"] = 0xDA70D6,
        ["palegoldenrod"] = 0xEEE8AA,
        ["palegreen"] = 0x98FB98,
        ["paleturquoise"] = 0xAFEEEE,
        ["palevioletred"] = 0xDB7093,
        ["papayawhip"] = 0xFFEFD5,
        ["peachpuff"] = 0xFFDAB9,
        ["peru"] = 0xCD853F,
        ["pink"] = 0xFFC0CB,
        ["plum"] = 0xDDA0DD,
        ["powderblue"] = 0xB0E0E6,
        ["purple"] = 0x800080,
        ["rebeccapurple"] = 0x663399,
        ["red"] = 0xFF0000,
        ["rosybrown"] = 0xBC8F8F,
        ["royalblue"] = 0x4169E1,
        ["saddlebrown"] = 0x8B4513,
        ["salmon"] = 0xFA8072,
        ["sandybrown"] = 0xF4A460,
        ["seagreen"] = 0x2E8B57,
        ["seashell"] = 0xFFF5EE,
        ["sienna"] = 0xA0522D,
        ["silver"] = 0xC0C0C0,
        ["skyblue"] = 0x87CEEB,
        ["slateblue"] = 0x6A5ACD,
        ["slategray"] = 0x708090,
        ["slategrey"] = 0x708090,
        ["snow"] = 0xFFFAFA,
        ["springgreen"] = 0x00FF7F,
        ["steelblue"] = 0x4682B4,
        ["tan"] = 0xD2B48C,
        ["teal"] = 0x008080,
        ["thistle"] = 0xD8BFD8,
        ["tomato"] = 0xFF6347,
        ["turquoise"] = 0x40E0D0,
        ["violet"] = 0xEE82EE,
        ["wheat"] = 0xF5DEB3,
        ["white"] = 0xFFFFFF,
        ["whitesmoke"] = 0xF5F5F5,
        ["yellow"] = 0xFFFF00,
        ["yellowgreen"] = 0x9ACD32,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    // Section 6.2 (system colors): valid keywords whose value belongs to the user agent, so the importer does not support them.
    private static readonly FrozenSet<string> s_systemColors = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "accentcolor",
        "accentcolortext",
        "activetext",
        "buttonborder",
        "buttonface",
        "buttontext",
        "canvas",
        "canvastext",
        "field",
        "fieldtext",
        "graytext",
        "highlight",
        "highlighttext",
        "linktext",
        "mark",
        "marktext",
        "selecteditem",
        "selecteditemtext",
        "visitedtext");

    // Functions that are valid in a color position but that the importer does not read: CSS Color Level 5, and the functions that hold other values.
    private static readonly FrozenSet<string> s_unsupportedFunctions = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "attr",
        "calc",
        "clamp",
        "color-contrast",
        "color-mix",
        "contrast-color",
        "device-cmyk",
        "env",
        "light-dark",
        "max",
        "min",
        "var");

    private enum Space
    {
        Srgb,
        SrgbLinear,
        DisplayP3,
        DisplayP3Linear,
        A98Rgb,
        ProPhotoRgb,
        Rec2020,
        XyzD50,
        XyzD65,
    }

    private static readonly FrozenDictionary<string, Space> s_spaces = new Dictionary<string, Space>(StringComparer.OrdinalIgnoreCase)
    {
        ["srgb"] = Space.Srgb,
        ["srgb-linear"] = Space.SrgbLinear,
        ["display-p3"] = Space.DisplayP3,
        ["display-p3-linear"] = Space.DisplayP3Linear,
        ["a98-rgb"] = Space.A98Rgb,
        ["prophoto-rgb"] = Space.ProPhotoRgb,
        ["rec2020"] = Space.Rec2020,
        ["xyz"] = Space.XyzD65,
        ["xyz-d50"] = Space.XyzD50,
        ["xyz-d65"] = Space.XyzD65,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the number of named colors, 148 (CSS Color Level 4 section 6.1; <c>transparent</c> is not counted).</summary>
    public static int NamedColorCount => s_named.Count;

    /// <summary>Gets the sRGB value of a named color.</summary>
    /// <param name="name">The keyword, for example <c>rebeccapurple</c>, in any case.</param>
    /// <param name="color">The color, black when <paramref name="name"/> is not a named color.</param>
    /// <returns><see langword="true"/> when <paramref name="name"/> is one of the 148 named colors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public static bool TryGetNamed(string name, out Rgb24 color)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (s_named.TryGetValue(name, out int rgb))
        {
            color = new Rgb24((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }

        color = default;
        return false;
    }

    /// <summary>Reads a value that must be one color.</summary>
    /// <param name="value">The tokens of the declaration value (<see cref="CssDeclaration.Value"/>).</param>
    /// <param name="color">The color, <c>default</c> unless the result is <see cref="CssValueStatus.Valid"/>.</param>
    /// <returns>The status of the value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static CssValueStatus TryParse(IReadOnlyList<CssToken> value, out CssColor color)
    {
        ArgumentNullException.ThrowIfNull(value);
        color = default;
        int first = 0;
        int last = value.Count - 1;
        while (first <= last && value[first].Kind == CssTokenKind.Whitespace)
        {
            first++;
        }

        while (last >= first && value[last].Kind == CssTokenKind.Whitespace)
        {
            last--;
        }

        if (first > last)
        {
            return CssValueStatus.Invalid;
        }

        CssToken head = value[first];
        switch (head.Kind)
        {
            case CssTokenKind.Ident when first == last:
                return FromKeyword(head.Value, out color);
            case CssTokenKind.Hash when first == last:
                return FromHex(head.Value, out color) ? CssValueStatus.Valid : CssValueStatus.Invalid;
            case CssTokenKind.Function:
                return FromFunction(value, first, last, out color);
            default:
                return CssValueStatus.Invalid;
        }
    }

    private static CssValueStatus FromKeyword(string keyword, out CssColor color)
    {
        if (keyword.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            color = CssColor.Transparent;
            return CssValueStatus.Valid;
        }

        if (keyword.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            color = CssColor.CurrentColor;
            return CssValueStatus.Valid;
        }

        if (TryGetNamed(keyword, out Rgb24 named))
        {
            color = new CssColor(named, 1.0, false);
            return CssValueStatus.Valid;
        }

        color = default;
        return s_systemColors.Contains(keyword) ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
    }

    // Section 5.2: #rgb, #rgba, #rrggbb and #rrggbbaa; each digit of the short forms is doubled.
    private static bool FromHex(string digits, out CssColor color)
    {
        color = default;
        int count = digits.Length;
        if (count is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        Span<int> components = stackalloc int[4];
        components[3] = 255;
        int perComponent = count <= 4 ? 1 : 2;
        for (int component = 0; component * perComponent < count; component++)
        {
            int number = 0;
            for (int i = 0; i < perComponent; i++)
            {
                char c = digits[(component * perComponent) + i];
                if (!char.IsAsciiHexDigit(c))
                {
                    return false;
                }

                number = (number << 4) | (c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10);
            }

            components[component] = perComponent == 1 ? number * 17 : number;
        }

        color = new CssColor(new Rgb24((byte)components[0], (byte)components[1], (byte)components[2]), components[3] / 255.0, false);
        return true;
    }

    private static CssValueStatus FromFunction(IReadOnlyList<CssToken> value, int first, int last, out CssColor color)
    {
        color = default;
        string name = value[first].Value;
        bool isRgb = name.Equals("rgb", StringComparison.OrdinalIgnoreCase) || name.Equals("rgba", StringComparison.OrdinalIgnoreCase);
        bool isHsl = name.Equals("hsl", StringComparison.OrdinalIgnoreCase) || name.Equals("hsla", StringComparison.OrdinalIgnoreCase);
        bool isModern = name.Equals("hwb", StringComparison.OrdinalIgnoreCase)
            || name.Equals("lab", StringComparison.OrdinalIgnoreCase)
            || name.Equals("lch", StringComparison.OrdinalIgnoreCase)
            || name.Equals("oklab", StringComparison.OrdinalIgnoreCase)
            || name.Equals("oklch", StringComparison.OrdinalIgnoreCase)
            || name.Equals("color", StringComparison.OrdinalIgnoreCase);
        if (!isRgb && !isHsl && !isModern)
        {
            return s_unsupportedFunctions.Contains(name) ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
        }

        if (value[last].Kind != CssTokenKind.RightParenthesis)
        {
            return CssValueStatus.Invalid;
        }

        // The arguments without white space; a nested function or block makes the value one that is not supported.
        var parts = new List<CssToken>(8);
        for (int i = first + 1; i < last; i++)
        {
            CssToken token = value[i];
            switch (token.Kind)
            {
                case CssTokenKind.Whitespace:
                    break;
                case CssTokenKind.Number or CssTokenKind.Percentage or CssTokenKind.Dimension or CssTokenKind.Ident or CssTokenKind.Comma:
                    parts.Add(token);
                    break;
                case CssTokenKind.Delim when token.Delimiter == '/':
                    parts.Add(token);
                    break;
                case CssTokenKind.Function or CssTokenKind.LeftParenthesis or CssTokenKind.LeftBracket or CssTokenKind.LeftBrace:
                    return CssValueStatus.Unsupported;
                default:
                    return CssValueStatus.Invalid;
            }
        }

        if (parts.Count > 0 && parts[0].Kind == CssTokenKind.Ident && parts[0].Value.Equals("from", StringComparison.OrdinalIgnoreCase))
        {
            // The relative color syntax of CSS Color Level 5.
            return CssValueStatus.Unsupported;
        }

        if (isRgb)
        {
            return FromRgb(parts, out color);
        }

        if (isHsl)
        {
            return FromHsl(parts, out color);
        }

        return name.ToLowerInvariant() switch
        {
            "hwb" => FromHwb(parts, out color),
            "lab" => FromLab(parts, isLch: false, out color),
            "lch" => FromLab(parts, isLch: true, out color),
            "oklab" => FromOklab(parts, isOklch: false, out color),
            "oklch" => FromOklab(parts, isOklch: true, out color),
            _ => FromColorFunction(parts, out color),
        };
    }

    // The arguments of a function with three components: legacy "c, c, c[, a]" or modern "c c c[ / a]". Fills the components and the alpha token.
    private static bool Split(List<CssToken> parts, bool allowLegacy, out bool legacy, out CssToken c0, out CssToken c1, out CssToken c2, out bool hasAlpha, out CssToken alpha)
    {
        legacy = false;
        c0 = c1 = c2 = alpha = default;
        hasAlpha = false;
        int count = parts.Count;
        bool hasComma = false;
        foreach (CssToken part in parts)
        {
            hasComma |= part.Kind == CssTokenKind.Comma;
        }

        if (hasComma)
        {
            if (!allowLegacy || (count != 5 && count != 7) || parts[1].Kind != CssTokenKind.Comma || parts[3].Kind != CssTokenKind.Comma || (count == 7 && parts[5].Kind != CssTokenKind.Comma))
            {
                return false;
            }

            legacy = true;
            c0 = parts[0];
            c1 = parts[2];
            c2 = parts[4];
            hasAlpha = count == 7;
            alpha = hasAlpha ? parts[6] : default;
            return true;
        }

        if (count == 3)
        {
            c0 = parts[0];
            c1 = parts[1];
            c2 = parts[2];
            return true;
        }

        if (count == 5 && parts[3].IsDelimiter('/'))
        {
            c0 = parts[0];
            c1 = parts[1];
            c2 = parts[2];
            hasAlpha = true;
            alpha = parts[4];
            return true;
        }

        return false;
    }

    private static bool IsNone(CssToken token)
    {
        return token.Kind == CssTokenKind.Ident && token.Value.Equals("none", StringComparison.OrdinalIgnoreCase);
    }

    // <number> | <percentage> | none, where 100% is percentOf100. Values are bounded so that no conversion overflows.
    private static bool TryComponent(CssToken token, double percentOf100, bool allowNone, out double value)
    {
        value = 0;
        switch (token.Kind)
        {
            case CssTokenKind.Number:
                value = Bound(token.Number);
                return true;
            case CssTokenKind.Percentage:
                value = Bound(token.Number * percentOf100 / 100.0);
                return true;
            default:
                return allowNone && IsNone(token);
        }
    }

    // <hue> | none: a number of degrees or an angle, reduced to [0, 360).
    private static bool TryHue(CssToken token, bool allowNone, out double degrees)
    {
        degrees = 0;
        double raw;
        switch (token.Kind)
        {
            case CssTokenKind.Number:
                raw = token.Number;
                break;
            case CssTokenKind.Dimension:
                if (token.Value.Equals("deg", StringComparison.OrdinalIgnoreCase))
                {
                    raw = token.Number;
                }
                else if (token.Value.Equals("grad", StringComparison.OrdinalIgnoreCase))
                {
                    raw = token.Number * 0.9;
                }
                else if (token.Value.Equals("rad", StringComparison.OrdinalIgnoreCase))
                {
                    raw = token.Number * (180.0 / Math.PI);
                }
                else if (token.Value.Equals("turn", StringComparison.OrdinalIgnoreCase))
                {
                    raw = token.Number * 360.0;
                }
                else
                {
                    return false;
                }

                break;
            default:
                return allowNone && IsNone(token);
        }

        double reduced = Math.IEEERemainder(Bound(raw), 360.0);
        degrees = reduced < 0 ? reduced + 360.0 : reduced;
        return true;
    }

    // <alpha-value> | none: a number or a percentage, clamped to [0, 1].
    private static bool TryAlpha(bool hasAlpha, CssToken token, bool allowNone, out double alpha)
    {
        alpha = 1.0;
        if (!hasAlpha)
        {
            return true;
        }

        if (!TryComponent(token, 1.0, allowNone, out double value))
        {
            return false;
        }

        alpha = Clamp01(value);
        return true;
    }

    private static CssValueStatus FromRgb(List<CssToken> parts, out CssColor color)
    {
        color = default;
        if (!Split(parts, allowLegacy: true, out bool legacy, out CssToken c0, out CssToken c1, out CssToken c2, out bool hasAlpha, out CssToken alphaToken))
        {
            return CssValueStatus.Invalid;
        }

        if (legacy && (c0.Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) || c1.Kind != c0.Kind || c2.Kind != c0.Kind))
        {
            return CssValueStatus.Invalid;
        }

        if (!TryComponent(c0, RgbRange, !legacy, out double r) || !TryComponent(c1, RgbRange, !legacy, out double g) || !TryComponent(c2, RgbRange, !legacy, out double b)
            || !TryAlpha(hasAlpha, alphaToken, !legacy, out double alpha))
        {
            return CssValueStatus.Invalid;
        }

        color = new CssColor(new Rgb24(ToByte(r / RgbRange), ToByte(g / RgbRange), ToByte(b / RgbRange)), alpha, false);
        return CssValueStatus.Valid;
    }

    private static CssValueStatus FromHsl(List<CssToken> parts, out CssColor color)
    {
        color = default;
        if (!Split(parts, allowLegacy: true, out bool legacy, out CssToken c0, out CssToken c1, out CssToken c2, out bool hasAlpha, out CssToken alphaToken))
        {
            return CssValueStatus.Invalid;
        }

        // The legacy syntax takes percentages for the saturation and the lightness; the modern one also takes numbers.
        if (legacy && (c1.Kind != CssTokenKind.Percentage || c2.Kind != CssTokenKind.Percentage))
        {
            return CssValueStatus.Invalid;
        }

        if (!TryHue(c0, !legacy, out double hue) || !TryComponent(c1, 100.0, !legacy, out double s) || !TryComponent(c2, 100.0, !legacy, out double l)
            || !TryAlpha(hasAlpha, alphaToken, !legacy, out double alpha))
        {
            return CssValueStatus.Invalid;
        }

        HslConversion.HslToRgb(hue, Math.Clamp(s, 0.0, 100.0) / 100.0, Math.Clamp(l, 0.0, 100.0) / 100.0, out double r, out double g, out double b);
        color = new CssColor(new Rgb24(ToByte(r), ToByte(g), ToByte(b)), alpha, false);
        return CssValueStatus.Valid;
    }

    // Section 8: whiteness and blackness that sum to 100% or more give a gray; otherwise the pure hue is mixed with white and black.
    private static CssValueStatus FromHwb(List<CssToken> parts, out CssColor color)
    {
        color = default;
        if (!Split(parts, allowLegacy: false, out _, out CssToken c0, out CssToken c1, out CssToken c2, out bool hasAlpha, out CssToken alphaToken)
            || !TryHue(c0, allowNone: true, out double hue) || !TryComponent(c1, 100.0, allowNone: true, out double whiteness) || !TryComponent(c2, 100.0, allowNone: true, out double blackness)
            || !TryAlpha(hasAlpha, alphaToken, allowNone: true, out double alpha))
        {
            return CssValueStatus.Invalid;
        }

        double w = Math.Clamp(whiteness, 0.0, 100.0) / 100.0;
        double k = Math.Clamp(blackness, 0.0, 100.0) / 100.0;
        double r;
        double g;
        double b;
        if (w + k >= 1.0)
        {
            r = g = b = w / (w + k);
        }
        else
        {
            HslConversion.HslToRgb(hue, 1.0, 0.5, out r, out g, out b);
            double scale = 1.0 - w - k;
            r = (r * scale) + w;
            g = (g * scale) + w;
            b = (b * scale) + w;
        }

        color = new CssColor(new Rgb24(ToByte(r), ToByte(g), ToByte(b)), alpha, false);
        return CssValueStatus.Valid;
    }

    // lab(L a b) and lch(L C H), CIE Lab relative to D50 (section 9).
    private static CssValueStatus FromLab(List<CssToken> parts, bool isLch, out CssColor color)
    {
        color = default;
        if (!Split(parts, allowLegacy: false, out _, out CssToken c0, out CssToken c1, out CssToken c2, out bool hasAlpha, out CssToken alphaToken)
            || !TryComponent(c0, 100.0, allowNone: true, out double lightness)
            || !TryAlpha(hasAlpha, alphaToken, allowNone: true, out double alpha))
        {
            return CssValueStatus.Invalid;
        }

        double l = Math.Clamp(lightness, 0.0, 100.0);
        double a;
        double b;
        if (isLch)
        {
            if (!TryComponent(c1, LchChromaRange, allowNone: true, out double chroma) || !TryHue(c2, allowNone: true, out double hue))
            {
                return CssValueStatus.Invalid;
            }

            PolarToAxes(Math.Max(chroma, 0.0), hue, out a, out b);
        }
        else if (!TryComponent(c1, LabAxisRange, allowNone: true, out a) || !TryComponent(c2, LabAxisRange, allowNone: true, out b))
        {
            return CssValueStatus.Invalid;
        }

        LabToXyzD50(l, a, b, out double x, out double y, out double z);
        XyzD50ToXyzD65(x, y, z, out x, out y, out z);
        color = new CssColor(FromXyzD65(x, y, z), alpha, false);
        return CssValueStatus.Valid;
    }

    // oklab(L a b) and oklch(L C H) (section 9).
    private static CssValueStatus FromOklab(List<CssToken> parts, bool isOklch, out CssColor color)
    {
        color = default;
        if (!Split(parts, allowLegacy: false, out _, out CssToken c0, out CssToken c1, out CssToken c2, out bool hasAlpha, out CssToken alphaToken)
            || !TryComponent(c0, 1.0, allowNone: true, out double lightness)
            || !TryAlpha(hasAlpha, alphaToken, allowNone: true, out double alpha))
        {
            return CssValueStatus.Invalid;
        }

        double l = Clamp01(lightness);
        double a;
        double b;
        if (isOklch)
        {
            if (!TryComponent(c1, OklabAxisRange, allowNone: true, out double chroma) || !TryHue(c2, allowNone: true, out double hue))
            {
                return CssValueStatus.Invalid;
            }

            PolarToAxes(Math.Max(chroma, 0.0), hue, out a, out b);
        }
        else if (!TryComponent(c1, OklabAxisRange, allowNone: true, out a) || !TryComponent(c2, OklabAxisRange, allowNone: true, out b))
        {
            return CssValueStatus.Invalid;
        }

        OklabToXyzD65(l, a, b, out double x, out double y, out double z);
        color = new CssColor(FromXyzD65(x, y, z), alpha, false);
        return CssValueStatus.Valid;
    }

    // color(<space> c1 c2 c3[ / alpha]) (section 10): three numbers or percentages (100% is 1) in a predefined space.
    private static CssValueStatus FromColorFunction(List<CssToken> parts, out CssColor color)
    {
        color = default;
        if (parts.Count == 0 || parts[0].Kind != CssTokenKind.Ident)
        {
            return CssValueStatus.Invalid;
        }

        string spaceName = parts[0].Value;
        if (!s_spaces.TryGetValue(spaceName, out Space space))
        {
            // A dashed identifier names a color profile of an @color-profile rule, which the importer does not read.
            return spaceName.StartsWith("--", StringComparison.Ordinal) ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
        }

        parts.RemoveAt(0);
        if (!Split(parts, allowLegacy: false, out _, out CssToken c0, out CssToken c1, out CssToken c2, out bool hasAlpha, out CssToken alphaToken)
            || !TryComponent(c0, 1.0, allowNone: true, out double v0) || !TryComponent(c1, 1.0, allowNone: true, out double v1) || !TryComponent(c2, 1.0, allowNone: true, out double v2)
            || !TryAlpha(hasAlpha, alphaToken, allowNone: true, out double alpha))
        {
            return CssValueStatus.Invalid;
        }

        double r;
        double g;
        double b;
        switch (space)
        {
            case Space.Srgb:
                r = v0;
                g = v1;
                b = v2;
                color = new CssColor(new Rgb24(ToByte(r), ToByte(g), ToByte(b)), alpha, false);
                return CssValueStatus.Valid;
            case Space.SrgbLinear:
                color = new CssColor(FromLinearSrgb(v0, v1, v2), alpha, false);
                return CssValueStatus.Valid;
            case Space.DisplayP3:
            case Space.DisplayP3Linear:
                if (space == Space.DisplayP3)
                {
                    v0 = DecodeSrgbTransfer(v0);
                    v1 = DecodeSrgbTransfer(v1);
                    v2 = DecodeSrgbTransfer(v2);
                }

                Multiply(s_p3ToXyz, v0, v1, v2, out r, out g, out b);
                color = new CssColor(FromXyzD65(r, g, b), alpha, false);
                return CssValueStatus.Valid;
            case Space.A98Rgb:
                Multiply(s_a98ToXyz, DecodeGamma(v0, 563.0 / 256.0), DecodeGamma(v1, 563.0 / 256.0), DecodeGamma(v2, 563.0 / 256.0), out r, out g, out b);
                color = new CssColor(FromXyzD65(r, g, b), alpha, false);
                return CssValueStatus.Valid;
            case Space.Rec2020:
                Multiply(s_rec2020ToXyz, DecodeRec2020(v0), DecodeRec2020(v1), DecodeRec2020(v2), out r, out g, out b);
                color = new CssColor(FromXyzD65(r, g, b), alpha, false);
                return CssValueStatus.Valid;
            case Space.ProPhotoRgb:
                Multiply(s_proPhotoToXyz, DecodeProPhoto(v0), DecodeProPhoto(v1), DecodeProPhoto(v2), out r, out g, out b);
                XyzD50ToXyzD65(r, g, b, out r, out g, out b);
                color = new CssColor(FromXyzD65(r, g, b), alpha, false);
                return CssValueStatus.Valid;
            case Space.XyzD50:
                XyzD50ToXyzD65(v0, v1, v2, out r, out g, out b);
                color = new CssColor(FromXyzD65(r, g, b), alpha, false);
                return CssValueStatus.Valid;
            default:
                color = new CssColor(FromXyzD65(v0, v1, v2), alpha, false);
                return CssValueStatus.Valid;
        }
    }

    // ---- Conversions (CSS Color Level 4 section 17, "Sample code for Color Conversions") ----

    // The linear-light matrices to CIE XYZ, rows X, Y and Z, from the primaries and white points of each space.
    private static readonly double[] s_p3ToXyz =
    [
        608311.0 / 1250200.0, 189793.0 / 714400.0, 198249.0 / 1000160.0,
        35783.0 / 156275.0, 247089.0 / 357200.0, 198249.0 / 2500400.0,
        0.0, 32229.0 / 714400.0, 5220557.0 / 5000800.0,
    ];

    private static readonly double[] s_a98ToXyz =
    [
        573536.0 / 994567.0, 263643.0 / 1420810.0, 187206.0 / 994567.0,
        591459.0 / 1989134.0, 6239551.0 / 9945670.0, 374412.0 / 4972835.0,
        53769.0 / 1989134.0, 351524.0 / 4972835.0, 4929758.0 / 4972835.0,
    ];

    private static readonly double[] s_rec2020ToXyz =
    [
        63426534.0 / 99577255.0, 20160776.0 / 139408157.0, 47086771.0 / 278816314.0,
        26158966.0 / 99577255.0, 472592308.0 / 697040785.0, 8267143.0 / 139408157.0,
        0.0, 19567812.0 / 697040785.0, 295819943.0 / 278816314.0,
    ];

    // ProPhoto RGB is relative to D50.
    private static readonly double[] s_proPhotoToXyz =
    [
        0.79776664490064230, 0.13518129740053308, 0.03134773412839220,
        0.28807482881940130, 0.71183523424187300, 0.00008993693872564,
        0.0, 0.0, 0.82510460251046020,
    ];

    // XYZ (D65) to linear sRGB.
    private static readonly double[] s_xyzToSrgb =
    [
        12831.0 / 3959.0, -329.0 / 214.0, -1974.0 / 3959.0,
        -851781.0 / 878810.0, 1648619.0 / 878810.0, 36519.0 / 878810.0,
        705.0 / 12673.0, -2585.0 / 12673.0, 705.0 / 667.0,
    ];

    // Bradford chromatic adaptation from D50 to D65.
    private static readonly double[] s_d50ToD65 =
    [
        0.955473421488075, -0.02309845494876471, 0.06325924320057072,
        -0.0283697093338637, 1.0099953980813041, 0.021041441191917323,
        0.012314014864481998, -0.020507649298898964, 1.330365926242124,
    ];

    // The Oklab matrices of Björn Ottosson as CSS Color Level 4 gives them for the XYZ D65 route: Oklab to LMS' (cube roots) and LMS to XYZ.
    private static readonly double[] s_oklabToLms =
    [
        1.0, 0.3963377773761749, 0.2158037573099136,
        1.0, -0.1055613458156586, -0.0638541728258133,
        1.0, -0.0894841775298119, -1.2914855480194092,
    ];

    private static readonly double[] s_lmsToXyz =
    [
        1.2268798758459243, -0.5578149944602171, 0.2813910456659647,
        -0.0405757452148008, 1.1122868032803170, -0.0717110580655164,
        -0.0763729366746601, -0.4214933324022432, 1.5869240198367816,
    ];

    // The D50 white as XYZ for Y = 1, from the chromaticity (0.3457, 0.3585).
    private const double D50X = 0.3457 / 0.3585;
    private const double D50Z = (1.0 - 0.3457 - 0.3585) / 0.3585;

    private const double LabEpsilon = 216.0 / 24389.0;
    private const double LabKappa = 24389.0 / 27.0;

    private static void Multiply(double[] m, double a, double b, double c, out double x, out double y, out double z)
    {
        x = (m[0] * a) + (m[1] * b) + (m[2] * c);
        y = (m[3] * a) + (m[4] * b) + (m[5] * c);
        z = (m[6] * a) + (m[7] * b) + (m[8] * c);
    }

    private static void PolarToAxes(double chroma, double hueDegrees, out double a, out double b)
    {
        double radians = hueDegrees * (Math.PI / 180.0);
        a = chroma * DeterministicMath.Cos(radians);
        b = chroma * DeterministicMath.Sin(radians);
    }

    private static void LabToXyzD50(double l, double a, double b, out double x, out double y, out double z)
    {
        double f1 = (l + 16.0) / 116.0;
        double f0 = (a / 500.0) + f1;
        double f2 = f1 - (b / 200.0);
        x = (Cube(f0) > LabEpsilon ? Cube(f0) : ((116.0 * f0) - 16.0) / LabKappa) * D50X;
        y = l > LabKappa * LabEpsilon ? Cube(f1) : l / LabKappa;
        z = (Cube(f2) > LabEpsilon ? Cube(f2) : ((116.0 * f2) - 16.0) / LabKappa) * D50Z;
    }

    private static void XyzD50ToXyzD65(double x, double y, double z, out double ox, out double oy, out double oz)
    {
        Multiply(s_d50ToD65, x, y, z, out ox, out oy, out oz);
    }

    private static void OklabToXyzD65(double l, double a, double b, out double x, out double y, out double z)
    {
        Multiply(s_oklabToLms, l, a, b, out double lp, out double mp, out double sp);
        Multiply(s_lmsToXyz, Cube(lp), Cube(mp), Cube(sp), out x, out y, out z);
    }

    private static Rgb24 FromXyzD65(double x, double y, double z)
    {
        Multiply(s_xyzToSrgb, x, y, z, out double r, out double g, out double b);
        return FromLinearSrgb(r, g, b);
    }

    // Gamut clipping: a linear component outside [0, 1] is clipped, then the transfer function of sRGB is applied (monotonic, so the order does not matter) and the result rounded.
    private static Rgb24 FromLinearSrgb(double r, double g, double b)
    {
        return new Rgb24(ToByte(SrgbTransfer.Encode(Clamp01(r))), ToByte(SrgbTransfer.Encode(Clamp01(g))), ToByte(SrgbTransfer.Encode(Clamp01(b))));
    }

    private static double Cube(double value)
    {
        return value * value * value;
    }

    // The transfer functions keep the sign of their argument (section 10.x "extended" range): a color just outside a wide gamut can fall inside sRGB's after the matrix.
    private static double DecodeSrgbTransfer(double encoded)
    {
        double magnitude = Math.Abs(encoded);
        double linear = magnitude <= 0.04045 ? magnitude / 12.92 : DeterministicMath.Pow((magnitude + 0.055) / 1.055, 2.4);
        return encoded < 0 ? -linear : linear;
    }

    private static double DecodeGamma(double encoded, double gamma)
    {
        double linear = DeterministicMath.Pow(Math.Abs(encoded), gamma);
        return encoded < 0 ? -linear : linear;
    }

    private static double DecodeRec2020(double encoded)
    {
        const double Alpha = 1.09929682680944;
        const double Beta = 0.018053968510807;
        double magnitude = Math.Abs(encoded);
        double linear = magnitude < Beta * 4.5 ? magnitude / 4.5 : DeterministicMath.Pow((magnitude + Alpha - 1.0) / Alpha, 1.0 / 0.45);
        return encoded < 0 ? -linear : linear;
    }

    private static double DecodeProPhoto(double encoded)
    {
        double magnitude = Math.Abs(encoded);
        double linear = magnitude <= 16.0 / 512.0 ? magnitude / 16.0 : DeterministicMath.Pow(magnitude, 1.8);
        return encoded < 0 ? -linear : linear;
    }

    private static double Bound(double value)
    {
        return Math.Clamp(value, -MaxMagnitude, MaxMagnitude);
    }

    private static double Clamp01(double value)
    {
        return !(value > 0.0) ? 0.0 : value > 1.0 ? 1.0 : value;
    }

    private static byte ToByte(double unit)
    {
        return (byte)Math.Floor((Clamp01(unit) * 255.0) + 0.5);
    }
}
