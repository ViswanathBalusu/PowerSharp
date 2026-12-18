// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>The line style of an ODF underline, <c>style:text-underline-style</c> (ODF 1.4 Part 3 section 20.377).</summary>
internal enum OdfUnderlineStyle
{
    /// <summary><c>none</c>: no underline.</summary>
    None = 0,

    /// <summary><c>solid</c>.</summary>
    Solid,

    /// <summary><c>dotted</c>.</summary>
    Dotted,

    /// <summary><c>dash</c>.</summary>
    Dash,

    /// <summary><c>long-dash</c>.</summary>
    LongDash,

    /// <summary><c>dot-dash</c>.</summary>
    DotDash,

    /// <summary><c>dot-dot-dash</c>.</summary>
    DotDotDash,

    /// <summary><c>wave</c>.</summary>
    Wave,
}

/// <summary>The number of lines of an ODF underline, <c>style:text-underline-type</c>.</summary>
internal enum OdfUnderlineType
{
    /// <summary><c>none</c>.</summary>
    None = 0,

    /// <summary><c>single</c>.</summary>
    Single,

    /// <summary><c>double</c>.</summary>
    Double,
}

/// <summary>The weight of an ODF underline, <c>style:text-underline-width</c>, reduced to the two weights the model has.</summary>
internal enum OdfUnderlineWidth
{
    /// <summary><c>auto</c>, <c>normal</c>, <c>thin</c>, <c>medium</c>, <c>dash</c> and every width that is a number, percentage or length.</summary>
    Normal = 0,

    /// <summary><c>bold</c> and <c>thick</c>.</summary>
    Bold,
}

/// <summary>An ODF underline as table 5.7 of spec 23 sees it.</summary>
/// <param name="Style">The line style.</param>
/// <param name="Type">The number of lines.</param>
/// <param name="Width">The weight.</param>
/// <param name="WordsOnly">Whether <c>style:text-underline-mode</c> is <c>skip-white-space</c>: the underline stops at spaces.</param>
internal readonly record struct OdfUnderline(OdfUnderlineStyle Style, OdfUnderlineType Type, OdfUnderlineWidth Width, bool WordsOnly = false);

/// <summary>
/// The underline table of spec 23 section 5.7 (FR-ODP-196, SR-ODP-030): the style, type, width and mode of an ODF underline and the 18 underline
/// values of the model, with a forward and a reverse lookup that are built from one list of rows, so that the reverse lookup is the left inverse of
/// the forward lookup on the values the forward lookup produces.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rows.</b> <c>solid</c> single is <see cref="TextUnderline.Single"/>, <c>solid</c> double is <see cref="TextUnderline.Double"/>, <c>solid</c> bold is
/// <see cref="TextUnderline.Heavy"/>; <c>dotted</c>, <c>dash</c>, <c>long-dash</c>, <c>dot-dash</c> and <c>dot-dot-dash</c> are the values of the same
/// name, and the heavy value of the same name when the width is bold; <c>wave</c> is <see cref="TextUnderline.Wavy"/>, heavy when bold and
/// <see cref="TextUnderline.WavyDouble"/> when double. <c>style:text-underline-mode</c> <c>skip-white-space</c> on a solid single line is
/// <see cref="TextUnderline.Words"/>, the underline of words only. A style of <c>none</c>, or a type of <c>none</c>, is no underline.
/// </para>
/// <para>
/// <b>Approximations.</b> The model has no double line for the dotted and dashed styles, no bold double line and no words-only line other than the
/// solid one: the lookup picks the single or normal value of the same style and tells the caller that the value was approximated.
/// A style without a type is a single line, a type without a style a solid one (the ODF defaults).
/// </para>
/// </remarks>
internal static class UnderlineMap
{
    private static readonly Row[] s_rows =
    [
        new(TextUnderline.None, OdfUnderlineStyle.None, OdfUnderlineType.None, OdfUnderlineWidth.Normal, false, "none"),
        new(TextUnderline.Words, OdfUnderlineStyle.Solid, OdfUnderlineType.Single, OdfUnderlineWidth.Normal, true, "words"),
        new(TextUnderline.Single, OdfUnderlineStyle.Solid, OdfUnderlineType.Single, OdfUnderlineWidth.Normal, false, "sng"),
        new(TextUnderline.Double, OdfUnderlineStyle.Solid, OdfUnderlineType.Double, OdfUnderlineWidth.Normal, false, "dbl"),
        new(TextUnderline.Heavy, OdfUnderlineStyle.Solid, OdfUnderlineType.Single, OdfUnderlineWidth.Bold, false, "heavy"),
        new(TextUnderline.Dotted, OdfUnderlineStyle.Dotted, OdfUnderlineType.Single, OdfUnderlineWidth.Normal, false, "dotted"),
        new(TextUnderline.DottedHeavy, OdfUnderlineStyle.Dotted, OdfUnderlineType.Single, OdfUnderlineWidth.Bold, false, "dottedHeavy"),
        new(TextUnderline.Dash, OdfUnderlineStyle.Dash, OdfUnderlineType.Single, OdfUnderlineWidth.Normal, false, "dash"),
        new(TextUnderline.DashHeavy, OdfUnderlineStyle.Dash, OdfUnderlineType.Single, OdfUnderlineWidth.Bold, false, "dashHeavy"),
        new(TextUnderline.DashLong, OdfUnderlineStyle.LongDash, OdfUnderlineType.Single, OdfUnderlineWidth.Normal, false, "dashLong"),
        new(TextUnderline.DashLongHeavy, OdfUnderlineStyle.LongDash, OdfUnderlineType.Single, OdfUnderlineWidth.Bold, false, "dashLongHeavy"),
        new(TextUnderline.DotDash, OdfUnderlineStyle.DotDash, OdfUnderlineType.Single, OdfUnderlineWidth.Normal, false, "dotDash"),
        new(TextUnderline.DotDashHeavy, OdfUnderlineStyle.DotDash, OdfUnderlineType.Single, OdfUnderlineWidth.Bold, false, "dotDashHeavy"),
        new(TextUnderline.DotDotDash, OdfUnderlineStyle.DotDotDash, OdfUnderlineType.Single, OdfUnderlineWidth.Normal, false, "dotDotDash"),
        new(TextUnderline.DotDotDashHeavy, OdfUnderlineStyle.DotDotDash, OdfUnderlineType.Single, OdfUnderlineWidth.Bold, false, "dotDotDashHeavy"),
        new(TextUnderline.Wavy, OdfUnderlineStyle.Wave, OdfUnderlineType.Single, OdfUnderlineWidth.Normal, false, "wavy"),
        new(TextUnderline.WavyHeavy, OdfUnderlineStyle.Wave, OdfUnderlineType.Single, OdfUnderlineWidth.Bold, false, "wavyHeavy"),
        new(TextUnderline.WavyDouble, OdfUnderlineStyle.Wave, OdfUnderlineType.Double, OdfUnderlineWidth.Normal, false, "wavyDbl"),
    ];

    private static readonly FrozenDictionary<(OdfUnderlineStyle, OdfUnderlineType, OdfUnderlineWidth), TextUnderline> s_forward = BuildForward();
    private static readonly FrozenDictionary<TextUnderline, OdfUnderline> s_reverse = BuildReverse();

    private static readonly FrozenDictionary<string, OdfUnderlineStyle> s_styleTokens = new Dictionary<string, OdfUnderlineStyle>(StringComparer.Ordinal)
    {
        ["none"] = OdfUnderlineStyle.None,
        ["solid"] = OdfUnderlineStyle.Solid,
        ["dotted"] = OdfUnderlineStyle.Dotted,
        ["dash"] = OdfUnderlineStyle.Dash,
        ["long-dash"] = OdfUnderlineStyle.LongDash,
        ["dot-dash"] = OdfUnderlineStyle.DotDash,
        ["dot-dot-dash"] = OdfUnderlineStyle.DotDotDash,
        ["wave"] = OdfUnderlineStyle.Wave,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, OdfUnderlineType> s_typeTokens = new Dictionary<string, OdfUnderlineType>(StringComparer.Ordinal)
    {
        ["none"] = OdfUnderlineType.None,
        ["single"] = OdfUnderlineType.Single,
        ["double"] = OdfUnderlineType.Double,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Gets the underline values of the table, in the order of the table: one for each member of <see cref="TextUnderline"/> except <see cref="TextUnderline.Unknown"/>.</summary>
    public static IReadOnlyList<TextUnderline> Values { get; } = [.. Array.ConvertAll(s_rows, static row => row.Value)];

    /// <summary>Parses the value of <c>style:text-underline-style</c>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="style">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for one of the eight ODF values.</returns>
    public static bool TryParseStyle(string? token, out OdfUnderlineStyle style)
    {
        style = OdfUnderlineStyle.None;
        return token is not null && s_styleTokens.TryGetValue(token.Trim(), out style);
    }

    /// <summary>Parses the value of <c>style:text-underline-type</c>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="type">The type, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for <c>none</c>, <c>single</c> and <c>double</c>.</returns>
    public static bool TryParseType(string? token, out OdfUnderlineType type)
    {
        type = OdfUnderlineType.None;
        return token is not null && s_typeTokens.TryGetValue(token.Trim(), out type);
    }

    /// <summary>Reduces the value of <c>style:text-underline-width</c> to a weight: <c>bold</c> and <c>thick</c> are bold, every other width is normal.</summary>
    /// <param name="token">The attribute value, or <see langword="null"/> when there is none.</param>
    /// <returns>The weight.</returns>
    public static OdfUnderlineWidth ParseWidth(string? token)
    {
        string? trimmed = token?.Trim();
        return string.Equals(trimmed, "bold", StringComparison.Ordinal) || string.Equals(trimmed, "thick", StringComparison.Ordinal)
            ? OdfUnderlineWidth.Bold
            : OdfUnderlineWidth.Normal;
    }

    /// <summary>Gets the ODF value of a style.</summary>
    /// <param name="style">The style.</param>
    /// <returns>The value of <c>style:text-underline-style</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not a member of the enumeration.</exception>
    public static string StyleToken(OdfUnderlineStyle style)
    {
        foreach (KeyValuePair<string, OdfUnderlineStyle> pair in s_styleTokens)
        {
            if (pair.Value == style)
            {
                return pair.Key;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(style));
    }

    /// <summary>Gets the ODF value of a type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The value of <c>style:text-underline-type</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a member of the enumeration.</exception>
    public static string TypeToken(OdfUnderlineType type)
    {
        foreach (KeyValuePair<string, OdfUnderlineType> pair in s_typeTokens)
        {
            if (pair.Value == type)
            {
                return pair.Key;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(type));
    }

    /// <summary>Gets the ODF value of a weight for <c>style:text-underline-width</c>: <c>auto</c> for the normal weight, <c>bold</c> for the bold one.</summary>
    /// <param name="width">The weight.</param>
    /// <returns>The attribute value.</returns>
    public static string WidthToken(OdfUnderlineWidth width)
    {
        return width == OdfUnderlineWidth.Bold ? "bold" : "auto";
    }

    /// <summary>Gets the DrawingML token (<c>u</c>) of an underline value, for messages and tests.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The token of the schema.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="TextUnderline.Unknown"/> or not a member.</exception>
    public static string DrawingMlToken(TextUnderline value)
    {
        foreach (Row row in s_rows)
        {
            if (row.Value == value)
            {
                return row.Token;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>The forward lookup: an ODF underline to the model value.</summary>
    /// <param name="underline">The ODF underline.</param>
    /// <param name="approximated"><see langword="true"/> when the model has no value for exactly this underline and the nearest one was taken.</param>
    /// <returns>The value.</returns>
    public static TextUnderline ToModel(OdfUnderline underline, out bool approximated)
    {
        approximated = false;
        if (underline.Style == OdfUnderlineStyle.None || underline.Type == OdfUnderlineType.None)
        {
            return TextUnderline.None;
        }

        OdfUnderlineType type = underline.Type;
        OdfUnderlineWidth width = underline.Width;
        if (type == OdfUnderlineType.Double)
        {
            if (underline.Style is not (OdfUnderlineStyle.Solid or OdfUnderlineStyle.Wave))
            {
                // No double dotted or dashed line: the single line of the style.
                type = OdfUnderlineType.Single;
                approximated = true;
            }
            else if (width == OdfUnderlineWidth.Bold)
            {
                // No bold double line: the double line wins.
                width = OdfUnderlineWidth.Normal;
                approximated = true;
            }
        }

        TextUnderline value = s_forward[(underline.Style, type, width)];
        if (underline.WordsOnly)
        {
            if (value == TextUnderline.Single)
            {
                return TextUnderline.Words;
            }

            approximated = true;
        }

        return value;
    }

    /// <summary>The reverse lookup: the model value to the ODF underline that table 5.7 writes for it.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The ODF underline; <see cref="TextUnderline.None"/> gives style <c>none</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="TextUnderline.Unknown"/> or not a member.</exception>
    public static OdfUnderline FromModel(TextUnderline value)
    {
        return s_reverse.TryGetValue(value, out OdfUnderline underline) ? underline : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>
    /// Reads the underline of a resolved text style: the four attributes as the document wrote them.
    /// </summary>
    /// <param name="style"><c>style:text-underline-style</c>, or <see langword="null"/> when no style defines it.</param>
    /// <param name="type"><c>style:text-underline-type</c>, or <see langword="null"/>.</param>
    /// <param name="width"><c>style:text-underline-width</c>, or <see langword="null"/>.</param>
    /// <param name="mode"><c>style:text-underline-mode</c>, or <see langword="null"/>.</param>
    /// <param name="underline">The model value, when the method returns <see langword="true"/>.</param>
    /// <param name="approximated">Whether the value is the nearest one (<see cref="ToModel"/>).</param>
    /// <returns>
    /// <see langword="true"/> when the attributes say something about the underline; <see langword="false"/> when style and type are both absent
    /// (nothing is declared) or one of them is not an ODF value (the caller reports PS2308).
    /// </returns>
    public static bool TryFromAttributes(string? style, string? type, string? width, string? mode, out TextUnderline underline, out bool approximated)
    {
        underline = TextUnderline.None;
        approximated = false;
        OdfUnderlineStyle parsedStyle = OdfUnderlineStyle.Solid;
        OdfUnderlineType parsedType = OdfUnderlineType.Single;
        if (style is null && type is null)
        {
            return false;
        }

        if (style is not null && !TryParseStyle(style, out parsedStyle))
        {
            return false;
        }

        if (type is not null && !TryParseType(type, out parsedType))
        {
            return false;
        }

        bool words = string.Equals(mode?.Trim(), "skip-white-space", StringComparison.Ordinal);
        underline = ToModel(new OdfUnderline(parsedStyle, parsedType, ParseWidth(width), words), out approximated);
        return true;
    }

    private static FrozenDictionary<(OdfUnderlineStyle, OdfUnderlineType, OdfUnderlineWidth), TextUnderline> BuildForward()
    {
        var table = new Dictionary<(OdfUnderlineStyle, OdfUnderlineType, OdfUnderlineWidth), TextUnderline>();
        foreach (Row row in s_rows)
        {
            if (!row.WordsOnly)
            {
                table.Add((row.Style, row.Type, row.Width), row.Value);
            }
        }

        return table.ToFrozenDictionary();
    }

    private static FrozenDictionary<TextUnderline, OdfUnderline> BuildReverse()
    {
        var table = new Dictionary<TextUnderline, OdfUnderline>();
        foreach (Row row in s_rows)
        {
            table.Add(row.Value, new OdfUnderline(row.Style, row.Type, row.Width, row.WordsOnly));
        }

        return table.ToFrozenDictionary();
    }

    private readonly record struct Row(TextUnderline Value, OdfUnderlineStyle Style, OdfUnderlineType Type, OdfUnderlineWidth Width, bool WordsOnly, string Token);
}
