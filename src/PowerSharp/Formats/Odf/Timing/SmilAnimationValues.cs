// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Odf.Timing;

/// <summary>Converts the values of animations between ODF and the model (spec 23 table 5.11, FR-ODP-294, FR-ODP-296).</summary>
internal static class SmilAnimationValues
{
    private const string Solid = "solid";
    private const string None = "none";
    private const string True = "true";
    private const string False = "false";

    /// <summary>Converts a value of ODF to the text of the model.</summary>
    /// <param name="text">The value.</param>
    /// <param name="row">The attribute.</param>
    /// <returns>The text.</returns>
    public static string ToModel(string text, AnimatedAttributeRow row)
    {
        text = text.Trim();
        switch (row.Kind)
        {
            case OdfAnimatedValueKind.Expression:
                return ConvertNames(text, isToModel: true);
            case OdfAnimatedValueKind.Switch:
                return text == None ? False : True;
            case OdfAnimatedValueKind.Percentage:
                return text.EndsWith('%') && OdfNumber.TryParseDouble(text.AsSpan(0, text.Length - 1), out double percent) ? OdfNumber.Format(percent / 100) : text;
            default:
                // LibreOffice writes nothing for the true of PowerPoint.
                return text.Length == 0 && row.Name == "FillOn" ? True : text;
        }
    }

    /// <summary>Converts the text of the model to a value of ODF.</summary>
    /// <param name="text">The text.</param>
    /// <param name="row">The attribute.</param>
    /// <returns>The value.</returns>
    public static string ToOdf(string text, AnimatedAttributeRow row)
    {
        return row.Kind switch
        {
            OdfAnimatedValueKind.Expression => ConvertNames(text, isToModel: false),
            OdfAnimatedValueKind.Switch => text is False or "0" ? None : Solid,
            OdfAnimatedValueKind.Percentage => OdfNumber.TryParseDouble(text, out double factor) ? OdfNumber.Format(Math.Round(factor * 100, 5)) + "%" : text,
            _ => text,
        };
    }

    /// <summary>Converts the variables of an expression: <c>x</c>, <c>y</c>, <c>width</c> and <c>height</c> of ODF are <c>#ppt_x</c>, <c>#ppt_y</c>, <c>#ppt_w</c> and <c>#ppt_h</c>.</summary>
    /// <param name="text">The expression.</param>
    /// <param name="isToModel">Whether it is one of ODF.</param>
    /// <returns>The expression with the other names. Everything else in it stays.</returns>
    public static string ConvertNames(string text, bool isToModel)
    {
        StringBuilder? builder = null;
        int copied = 0;
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsAsciiDigit(c) || c == '.')
            {
                i = SkipNumber(text, i);
                continue;
            }

            if (!char.IsAsciiLetter(c) && c != '_')
            {
                i++;
                continue;
            }

            int end = i;
            while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '_'))
            {
                end++;
            }

            if (NameOf(text.AsSpan(i, end - i), isToModel) is { } name)
            {
                int start = !isToModel && i > 0 && text[i - 1] == '#' ? i - 1 : i;
                builder ??= new StringBuilder(text.Length + 16);
                _ = builder.Append(text, copied, start - copied).Append(name);
                copied = end;
            }

            i = end;
        }

        return builder is null ? text : builder.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>Reads a color or an offset of a color: <c>#rrggbb</c>, or <c>hsl(degrees,percent,percent)</c>.</summary>
    /// <param name="text">The value.</param>
    /// <param name="color">The color, when it is one.</param>
    /// <param name="hue">The degrees of an HSL value.</param>
    /// <param name="saturation">Its saturation.</param>
    /// <param name="luminance">Its luminance.</param>
    /// <returns>1 for a color, 2 for an HSL value, 0 for neither.</returns>
    public static int ReadColor(string text, out Rgb24 color, out double hue, out double saturation, out double luminance)
    {
        hue = saturation = luminance = 0;
        if (OdfColor.TryParse(text, out color))
        {
            return 1;
        }

        ReadOnlySpan<char> rest = text.AsSpan().Trim();
        if (!rest.StartsWith("hsl(", StringComparison.Ordinal) || rest[^1] != ')')
        {
            return 0;
        }

        rest = rest[4..^1];
        Span<Range> parts = stackalloc Range[4];
        return rest.Split(parts, ',') == 3 && OdfNumber.TryParseDouble(rest[parts[0]], out hue) && ReadFraction(rest[parts[1]], out saturation) && ReadFraction(rest[parts[2]], out luminance) ? 2 : 0;
    }

    private static bool ReadFraction(ReadOnlySpan<char> text, out double fraction)
    {
        text = text.Trim();
        bool isPercent = text.EndsWith("%");
        if (!OdfNumber.TryParseDouble(isPercent ? text[..^1] : text, out fraction))
        {
            return false;
        }

        fraction = isPercent ? fraction / 100 : fraction;
        return Math.Abs(fraction) <= 1000;
    }

    private static int SkipNumber(string text, int start)
    {
        int i = start;
        while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] == '.'))
        {
            i++;
        }

        // An exponent belongs to the number.
        if (i < text.Length && text[i] is 'e' or 'E')
        {
            int digits = i + 1 < text.Length && text[i + 1] is '+' or '-' ? i + 2 : i + 1;
            if (digits < text.Length && char.IsAsciiDigit(text[digits]))
            {
                i = digits;
                while (i < text.Length && char.IsAsciiDigit(text[i]))
                {
                    i++;
                }
            }
        }

        return i;
    }

    private static string? NameOf(ReadOnlySpan<char> name, bool isToModel)
    {
        return isToModel
            ? name switch
            {
                "x" => "#ppt_x",
                "y" => "#ppt_y",
                "width" => "#ppt_w",
                "height" => "#ppt_h",
                _ => null,
            }
            : name switch
            {
                "ppt_x" => "x",
                "ppt_y" => "y",
                "ppt_w" => "width",
                "ppt_h" => "height",
                _ => null,
            };
    }
}
