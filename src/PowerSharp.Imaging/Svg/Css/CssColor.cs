// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging.Svg.Css;

/// <summary>
/// A colour value of CSS Color Module Level 4 as SVG uses it (FR-IMG-510): an sRGB colour with straight alpha, or the keyword
/// <c>currentColor</c>, which takes the value of the <c>color</c> property where it is used.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TryParse(string, out CssColor)"/> accepts the syntax that FR-IMG-510 lists: the 148 named colours and <c>transparent</c>
/// (ASCII case-insensitive), <c>currentColor</c>, hexadecimal notation with 3, 4, 6 or 8 digits, and <c>rgb()</c>, <c>rgba()</c>,
/// <c>hsl()</c> and <c>hsla()</c> in both the legacy comma-separated syntax and the modern space-separated syntax with <c>/ alpha</c>
/// and <c>none</c> (section 5.1, section 7.1). <c>rgba</c> and <c>hsla</c> are aliases of <c>rgb</c> and <c>hsl</c>. Channels and alpha
/// outside their range are clamped; percentages and numbers may not be mixed in the legacy <c>rgb()</c> syntax. Other colour functions
/// (<c>hwb()</c>, <c>lab()</c>, <c>color()</c> and the like) are not part of the subset and do not parse.
/// </para>
/// <para>
/// An SVG 1.1 <c>icc-color(…)</c> after an sRGB colour is accepted and ignored: the sRGB colour is the fallback that SVG 1.1 section
/// 11.2 defines, and colour-managed rendering of named ICC profiles is not supported.
/// </para>
/// </remarks>
internal readonly record struct CssColor
{
    private static readonly Dictionary<string, uint> s_named = CreateNamedColors();

    private CssColor(ColorF value, bool isCurrentColor)
    {
        Value = value;
        IsCurrentColor = isCurrentColor;
    }

    /// <summary>Gets the keyword <c>currentColor</c>.</summary>
    internal static CssColor CurrentColor { get; } = new(default, isCurrentColor: true);

    /// <summary>Gets the colour, or transparent black for <see cref="CurrentColor"/>.</summary>
    internal ColorF Value { get; }

    /// <summary>Gets a value that tells whether this is <c>currentColor</c>.</summary>
    internal bool IsCurrentColor { get; }

    /// <summary>Creates a colour from components.</summary>
    /// <param name="value">The sRGB components and straight alpha.</param>
    /// <returns>The colour.</returns>
    internal static CssColor FromColor(ColorF value)
    {
        return new CssColor(value, isCurrentColor: false);
    }

    /// <summary>Parses a colour value.</summary>
    /// <param name="text">The text, with optional surrounding whitespace and comments.</param>
    /// <param name="color">The colour when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the whole text is one colour, optionally followed by <c>icc-color(…)</c>.</returns>
    internal static bool TryParse(string text, out CssColor color)
    {
        ArgumentNullException.ThrowIfNull(text);
        var reader = new CssValueReader(text);
        return reader.TryReadColor(out color, allowIcc: true) && reader.AtEnd();
    }

    /// <summary>Looks up a named colour (CSS Color 4 section 6.1) or <c>transparent</c>, ignoring ASCII case.</summary>
    /// <param name="name">The name.</param>
    /// <param name="color">The colour when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for a known name.</returns>
    internal static bool TryGetNamed(string name, out ColorF color)
    {
        if (string.Equals(name, "transparent", StringComparison.OrdinalIgnoreCase))
        {
            color = new ColorF(0, 0, 0, 0);
            return true;
        }

        if (s_named.TryGetValue(name, out uint rgb))
        {
            color = new ColorF(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
            return true;
        }

        color = default;
        return false;
    }

    /// <summary>Gets the number of named colours, <c>transparent</c> not included.</summary>
    internal static int NamedColorCount => s_named.Count;

    /// <summary>Gets the named colours, <c>transparent</c> not included, for tests that compare the table with another source.</summary>
    internal static IEnumerable<string> NamedColorNames => s_named.Keys;

    /// <summary>Reads a colour from a hash token's name: 3, 4, 6 or 8 hexadecimal digits (section 5.2).</summary>
    /// <param name="digits">The digits without <c>#</c>.</param>
    /// <param name="color">The colour.</param>
    /// <returns><see langword="true"/> for a valid digit string.</returns>
    internal static bool TryParseHex(ReadOnlySpan<char> digits, out ColorF color)
    {
        color = default;
        if (digits.Length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        foreach (char c in digits)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        Span<int> channels = [0, 0, 0, 255];
        if (digits.Length <= 4)
        {
            for (int i = 0; i < digits.Length; i++)
            {
                channels[i] = Hex(digits[i]) * 17;
            }
        }
        else
        {
            for (int i = 0; i < digits.Length / 2; i++)
            {
                channels[i] = (Hex(digits[2 * i]) << 4) | Hex(digits[(2 * i) + 1]);
            }
        }

        color = new ColorF(channels[0] / 255f, channels[1] / 255f, channels[2] / 255f, channels[3] / 255f);
        return true;
    }

    /// <summary>Converts HSL to sRGB with the algorithm of CSS Color 4 section 7.1.</summary>
    /// <param name="hue">The hue in degrees, any value.</param>
    /// <param name="saturation">The saturation, 0 or more (1 is 100%).</param>
    /// <param name="lightness">The lightness in [0, 1].</param>
    /// <param name="alpha">The alpha in [0, 1].</param>
    /// <returns>The colour.</returns>
    internal static ColorF HslToRgb(double hue, double saturation, double lightness, double alpha)
    {
        hue %= 360;
        if (hue < 0)
        {
            hue += 360;
        }

        double a = saturation * Math.Min(lightness, 1 - lightness);
        return new ColorF((float)F(0), (float)F(8), (float)F(4), (float)alpha);

        // A saturation above 100% can leave the sRGB gamut; the channels are clamped.
        double F(int n)
        {
            double k = (n + (hue / 30)) % 12;
            return Clamp01(lightness - (a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1))));
        }
    }

    private static double Clamp01(double value)
    {
        return Math.Clamp(value, 0, 1);
    }

    private static int Hex(char c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }

    // CSS Color Module Level 4, section 6.1: the named colours.
    private static Dictionary<string, uint> CreateNamedColors()
    {
        return new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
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
        };
    }
}

/// <summary>The kinds of SVG paint (SVG 1.1 section 11.2, FR-IMG-510).</summary>
internal enum CssPaintKind
{
    /// <summary><c>none</c>: nothing is painted.</summary>
    None,

    /// <summary>A colour, which may be <c>currentColor</c>.</summary>
    Color,

    /// <summary>A reference to a paint server, <c>url(…)</c>, with an optional fallback.</summary>
    Reference,
}

/// <summary>
/// A value of the <c>fill</c> and <c>stroke</c> properties (SVG 1.1 section 11.2, FR-IMG-510): <c>none</c>, a colour (including
/// <c>currentColor</c>), or <c>url(…)</c> followed by an optional fallback of <c>none</c> or a colour.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Color">The colour of <see cref="CssPaintKind.Color"/>, or the fallback colour of a reference whose <see cref="FallbackKind"/> is <see cref="CssPaintKind.Color"/>.</param>
/// <param name="Reference">The URL of a reference as written (for example <c>#gradient</c>), or <see langword="null"/>.</param>
/// <param name="HasFallback">For a reference, whether a fallback is given.</param>
/// <param name="FallbackKind">For a reference with a fallback, <see cref="CssPaintKind.None"/> or <see cref="CssPaintKind.Color"/>.</param>
internal readonly record struct CssPaint(CssPaintKind Kind, CssColor Color, string? Reference, bool HasFallback, CssPaintKind FallbackKind)
{
    /// <summary>Gets the paint <c>none</c>.</summary>
    internal static CssPaint None => new(CssPaintKind.None, default, null, false, CssPaintKind.None);

    /// <summary>Parses a paint value.</summary>
    /// <param name="text">The text.</param>
    /// <param name="paint">The paint when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the whole text is a paint.</returns>
    internal static bool TryParse(string text, out CssPaint paint)
    {
        ArgumentNullException.ThrowIfNull(text);
        var reader = new CssValueReader(text);
        return reader.TryReadPaint(out paint) && reader.AtEnd();
    }
}

/// <summary>Reads colour and paint values from the tokens of a property value.</summary>
internal readonly struct CssValueReader
{
    private readonly CssTokenizer _tokenizer;

    /// <summary>Initializes a reader.</summary>
    /// <param name="text">The value text.</param>
    internal CssValueReader(string text)
    {
        _tokenizer = new CssTokenizer(text);
    }

    /// <summary>Tells whether only whitespace is left.</summary>
    /// <returns><see langword="true"/> at the end of the value.</returns>
    internal bool AtEnd()
    {
        return NextNonWhitespace().Type == CssTokenType.Eof;
    }

    /// <summary>Reads a paint (SVG 1.1 section 11.2).</summary>
    /// <param name="paint">The paint.</param>
    /// <returns><see langword="true"/> when a paint was read.</returns>
    internal bool TryReadPaint(out CssPaint paint)
    {
        paint = CssPaint.None;
        CssToken token = NextNonWhitespace();
        if (token.IsIdent("none"))
        {
            return true;
        }

        if (!TryReadUrl(token, out string? reference))
        {
            _tokenizer.PushBack(token);
            if (!TryReadColor(out CssColor color, allowIcc: true))
            {
                return false;
            }

            paint = new CssPaint(CssPaintKind.Color, color, null, false, CssPaintKind.None);
            return true;
        }

        CssToken next = NextNonWhitespace();
        if (next.Type == CssTokenType.Eof)
        {
            paint = new CssPaint(CssPaintKind.Reference, default, reference, false, CssPaintKind.None);
            _tokenizer.PushBack(next);
            return true;
        }

        if (next.IsIdent("none"))
        {
            paint = new CssPaint(CssPaintKind.Reference, default, reference, true, CssPaintKind.None);
            return true;
        }

        _tokenizer.PushBack(next);
        if (!TryReadColor(out CssColor fallback, allowIcc: true))
        {
            return false;
        }

        paint = new CssPaint(CssPaintKind.Reference, fallback, reference, true, CssPaintKind.Color);
        return true;
    }

    /// <summary>Reads a colour, optionally followed by <c>icc-color(…)</c>.</summary>
    /// <param name="color">The colour.</param>
    /// <param name="allowIcc">Whether an <c>icc-color(…)</c> may follow an sRGB colour.</param>
    /// <returns><see langword="true"/> when a colour was read.</returns>
    internal bool TryReadColor(out CssColor color, bool allowIcc)
    {
        color = default;
        CssToken token = NextNonWhitespace();
        switch (token.Type)
        {
            case CssTokenType.Ident:
                if (token.IsIdent("currentcolor"))
                {
                    color = CssColor.CurrentColor;
                    return true;
                }

                if (!CssColor.TryGetNamed(token.Value, out ColorF named))
                {
                    return false;
                }

                color = CssColor.FromColor(named);
                break;
            case CssTokenType.Hash:
                if (!CssColor.TryParseHex(token.Value, out ColorF hex))
                {
                    return false;
                }

                color = CssColor.FromColor(hex);
                break;
            case CssTokenType.Function:
                if (!TryReadColorFunction(token.Value, out ColorF value))
                {
                    return false;
                }

                color = CssColor.FromColor(value);
                break;
            default:
                return false;
        }

        if (allowIcc)
        {
            SkipIccColor();
        }

        return true;
    }

    private static double Clamp01(double value)
    {
        return Math.Clamp(value, 0, 1);
    }

    private static bool TryAngle(CssToken token, out double degrees)
    {
        degrees = 0;
        switch (token.Type)
        {
            case CssTokenType.Number:
                degrees = token.Number;
                return true;
            case CssTokenType.Dimension:
                double factor;
                if (string.Equals(token.Value, "deg", StringComparison.OrdinalIgnoreCase))
                {
                    factor = 1;
                }
                else if (string.Equals(token.Value, "grad", StringComparison.OrdinalIgnoreCase))
                {
                    factor = 0.9;
                }
                else if (string.Equals(token.Value, "rad", StringComparison.OrdinalIgnoreCase))
                {
                    factor = 180 / Math.PI;
                }
                else if (string.Equals(token.Value, "turn", StringComparison.OrdinalIgnoreCase))
                {
                    factor = 360;
                }
                else
                {
                    return false;
                }

                degrees = token.Number * factor;
                return !double.IsInfinity(degrees);
            default:
                return false;
        }
    }

    private static bool TryAlpha(CssToken token, out double alpha)
    {
        alpha = 0;
        switch (token.Type)
        {
            case CssTokenType.Number:
                alpha = Clamp01(token.Number);
                return true;
            case CssTokenType.Percentage:
                alpha = Clamp01(token.Number / 100);
                return true;
            default:
                return token.IsIdent("none");
        }
    }

    private CssToken NextNonWhitespace()
    {
        CssToken token = _tokenizer.Next();
        while (token.Type == CssTokenType.Whitespace)
        {
            token = _tokenizer.Next();
        }

        return token;
    }

    private bool TryReadUrl(CssToken token, out string? reference)
    {
        reference = null;
        if (token.Type == CssTokenType.Url)
        {
            reference = token.Value;
            return true;
        }

        if (token.Type != CssTokenType.Function || !string.Equals(token.Value, "url", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        CssToken argument = NextNonWhitespace();
        if (argument.Type != CssTokenType.String || NextNonWhitespace().Type != CssTokenType.RightParen)
        {
            return false;
        }

        reference = argument.Value;
        return true;
    }

    private void SkipIccColor()
    {
        CssToken token = NextNonWhitespace();
        if (token.Type != CssTokenType.Function || !string.Equals(token.Value, "icc-color", StringComparison.OrdinalIgnoreCase))
        {
            _tokenizer.PushBack(token);
            return;
        }

        // The arguments are a profile name and numbers; they are skipped up to the closing parenthesis.
        do
        {
            token = _tokenizer.Next();
        }
        while (token.Type is not (CssTokenType.RightParen or CssTokenType.Eof));
    }

    /// <summary>Reads the arguments of a colour function up to its closing parenthesis.</summary>
    private bool TryReadArguments(Span<CssToken> values, out int count, out bool legacy, out bool hasAlpha)
    {
        count = 0;
        legacy = false;
        hasAlpha = false;
        bool expectSeparator = false;
        bool sawComma = false;
        bool sawSpaceSeparated = false;
        while (true)
        {
            CssToken token = _tokenizer.Next();
            bool hadWhitespace = false;
            while (token.Type == CssTokenType.Whitespace)
            {
                hadWhitespace = true;
                token = _tokenizer.Next();
            }

            switch (token.Type)
            {
                case CssTokenType.RightParen:
                    if (!expectSeparator || (sawComma && sawSpaceSeparated))
                    {
                        return false;
                    }

                    legacy = sawComma;
                    return true;
                case CssTokenType.Comma:
                    if (!expectSeparator || hasAlpha || sawSpaceSeparated)
                    {
                        return false;
                    }

                    sawComma = true;
                    expectSeparator = false;
                    continue;
                case CssTokenType.Number or CssTokenType.Percentage or CssTokenType.Dimension or CssTokenType.Ident:
                    if (expectSeparator)
                    {
                        // Two values in a row: the modern syntax, which needs whitespace between them.
                        if (!hadWhitespace || sawComma || hasAlpha)
                        {
                            return false;
                        }

                        sawSpaceSeparated = true;
                    }

                    if (count == values.Length)
                    {
                        return false;
                    }

                    values[count++] = token;
                    expectSeparator = true;
                    continue;
                default:
                    if (token.IsDelim('/') && expectSeparator && !sawComma && !hasAlpha && count == 3)
                    {
                        hasAlpha = true;
                        expectSeparator = false;

                        // The alpha after '/' follows; it is the fourth value.
                        CssToken alpha = NextNonWhitespace();
                        if (alpha.Type is not (CssTokenType.Number or CssTokenType.Percentage or CssTokenType.Ident))
                        {
                            return false;
                        }

                        values[count++] = alpha;
                        expectSeparator = true;
                        sawSpaceSeparated = true;
                        continue;
                    }

                    return false;
            }
        }
    }

    private bool TryReadColorFunction(string name, out ColorF color)
    {
        color = default;
        bool isRgb = string.Equals(name, "rgb", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "rgba", StringComparison.OrdinalIgnoreCase);
        bool isHsl = string.Equals(name, "hsl", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "hsla", StringComparison.OrdinalIgnoreCase);
        if (!isRgb && !isHsl)
        {
            return false;
        }

        Span<CssToken> values = new CssToken[4];
        if (!TryReadArguments(values, out int count, out bool legacy, out bool hasAlpha) || count < 3 || (!legacy && count == 4 && !hasAlpha))
        {
            return false;
        }

        double alpha = 1;
        if (count == 4 && !TryAlpha(values[3], out alpha))
        {
            return false;
        }

        if (legacy && count == 4 && values[3].Type == CssTokenType.Ident)
        {
            // 'none' belongs to the modern syntax only.
            return false;
        }

        return isRgb ? TryRgb(values[..3], legacy, alpha, out color) : TryHsl(values[..3], legacy, alpha, out color);
    }

    private static bool TryRgb(ReadOnlySpan<CssToken> values, bool legacy, double alpha, out ColorF color)
    {
        color = default;
        Span<double> channels = stackalloc double[3];
        for (int i = 0; i < 3; i++)
        {
            CssToken token = values[i];
            switch (token.Type)
            {
                case CssTokenType.Number:
                    channels[i] = Clamp01(token.Number / 255);
                    break;
                case CssTokenType.Percentage:
                    channels[i] = Clamp01(token.Number / 100);
                    break;
                case CssTokenType.Ident when !legacy && token.IsIdent("none"):
                    channels[i] = 0;
                    break;
                default:
                    return false;
            }

            // Section 5.1: the legacy syntax takes three numbers or three percentages.
            if (legacy && token.Type != values[0].Type)
            {
                return false;
            }
        }

        color = new ColorF((float)channels[0], (float)channels[1], (float)channels[2], (float)alpha);
        return true;
    }

    private static bool TryHsl(ReadOnlySpan<CssToken> values, bool legacy, double alpha, out ColorF color)
    {
        color = default;
        double hue;
        if (values[0].IsIdent("none") && !legacy)
        {
            hue = 0;
        }
        else if (!TryAngle(values[0], out hue))
        {
            return false;
        }

        Span<double> parts = stackalloc double[2];
        for (int i = 0; i < 2; i++)
        {
            CssToken token = values[i + 1];
            switch (token.Type)
            {
                // Section 7.1: a negative saturation is clamped to 0%; lightness is clamped to [0%, 100%].
                case CssTokenType.Percentage:
                case CssTokenType.Number when !legacy:
                    parts[i] = i == 0 ? Math.Max(0, token.Number / 100) : Clamp01(token.Number / 100);
                    break;
                case CssTokenType.Ident when !legacy && token.IsIdent("none"):
                    parts[i] = 0;
                    break;
                default:
                    return false;
            }
        }

        color = CssColor.HslToRgb(hue, parts[0], parts[1], alpha);
        return true;
    }
}
