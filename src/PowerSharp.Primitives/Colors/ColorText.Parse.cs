// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace PowerSharp.Primitives.Colors;

// The color literal grammar of spec 04 section 6.13 (FR-CORE-325), the one parser of a color string:
//
//   color-literal = color-base *( 1*SP transform-call )
//   color-base    = "#" hex / rgb() / rgba() / hsl() / hsla() / scrgb() / scheme name / preset name / "sys:" system name
//
// Names are ASCII, matched without regard to case, and spaces, hyphens and underscores inside a name are ignored. The text
// is read once from left to right without backtracking and without regular expressions (FR-CORE-340); apart from the
// result nothing is allocated.

/// <summary>Text forms of colors (spec 04 section 3.4).</summary>
public static partial class ColorText
{
    /// <summary>The most characters of a color literal: 1,024 (FR-CORE-341).</summary>
    public const int MaxLiteralLength = 1024;

    private const int MaxNameLength = 64;

    private static readonly (string Name, SchemeColor Color)[] s_schemes = Schemes();

    /// <summary>
    /// Reads a color literal such as <c>#4472C4</c>, <c>accent1 lumMod(75%) lumOff(10%)</c>, <c>rgb(68 114 196 / 50%)</c>,
    /// <c>hsl(210deg 50% 40%)</c>, <c>steelBlue lighter(40%)</c> or <c>sys:windowText</c>.
    /// </summary>
    /// <param name="literal">The text; leading and trailing whitespace is ignored.</param>
    /// <param name="spec">The color, or <see langword="null"/> when the text is not a color literal.</param>
    /// <param name="error">The failure and its position, or <c>default</c> on success.</param>
    /// <returns><see langword="true"/> when the text is a color literal.</returns>
    public static bool TryParse(ReadOnlySpan<char> literal, [NotNullWhen(true)] out ColorSpec? spec, out ColorLiteralError error)
    {
        spec = null;
        if (literal.Length > MaxLiteralLength)
        {
            error = new ColorLiteralError(ColorLiteralFailure.TooLong, MaxLiteralLength, literal.Length - MaxLiteralLength);
            return false;
        }

        int start = 0;
        int end = literal.Length;
        while (start < end && IsSpace(literal[start]))
        {
            start++;
        }

        while (end > start && IsSpace(literal[end - 1]))
        {
            end--;
        }

        if (start == end)
        {
            error = new ColorLiteralError(ColorLiteralFailure.Empty, 0, 0);
            return false;
        }

        ReadOnlySpan<char> text = literal[..end];
        int open = text[start..].IndexOf('(');
        int position;
        ColorSpec? baseColor;
        Ratio alpha = Ratio.One;
        if (open < 0)
        {
            if (!TryParseName(text, start, end, out baseColor, ref alpha, out error))
            {
                error = BareTransform(text, start, end) ?? error;
                return false;
            }

            position = end;
        }
        else
        {
            open += start;
            int nameEnd = open;
            while (nameEnd > start && text[nameEnd - 1] == ' ')
            {
                nameEnd--;
            }

            int nameStart = nameEnd;
            while (nameStart > start && text[nameStart - 1] != ' ' && text[nameStart - 1] != ')')
            {
                nameStart--;
            }

            ReadOnlySpan<char> call = text[nameStart..nameEnd];
            if (nameStart == start && IsColorFunction(call))
            {
                if (!TryParseFunction(text, nameStart, open, call, out baseColor, ref alpha, out position, out error))
                {
                    return false;
                }
            }
            else if (nameStart == start)
            {
                bool transform = TryGetTransform(call, out _, out _);
                error = new ColorLiteralError(
                    transform || call.IsEmpty ? ColorLiteralFailure.InvalidColor : ColorLiteralFailure.UnknownTransform,
                    nameStart,
                    Math.Max(call.Length, 1));
                return false;
            }
            else
            {
                int baseEnd = nameStart;
                while (baseEnd > start && text[baseEnd - 1] == ' ')
                {
                    baseEnd--;
                }

                if (!TryParseName(text, start, baseEnd, out baseColor, ref alpha, out error))
                {
                    return false;
                }

                position = baseEnd;
            }
        }

        // At most one transform per four characters, and the alpha of the base.
        Span<ColorTransform> transforms = stackalloc ColorTransform[(MaxLiteralLength / 4) + 1];
        int count = 0;
        if (alpha != Ratio.One)
        {
            transforms[count++] = ColorTransform.Alpha(alpha);
        }

        if (!TryParseTransforms(text, position, transforms, ref count, out error))
        {
            return false;
        }

        spec = count == 0 ? baseColor : baseColor.WithTransforms(transforms[..count].ToArray());
        error = default;
        return true;
    }

    // A transform name after the color with no parentheses, as in "accent1 lumMod 75%": the call is wrong, not the name.
    private static ColorLiteralError? BareTransform(ReadOnlySpan<char> text, int start, int end)
    {
        for (int i = start + 1; i < end; i++)
        {
            if (IsSpace(text[i - 1]) && !IsSpace(text[i]))
            {
                int wordEnd = i;
                while (wordEnd < end && !IsSpace(text[wordEnd]))
                {
                    wordEnd++;
                }

                if (TryGetTransform(text[i..wordEnd], out _, out _))
                {
                    return new ColorLiteralError(ColorLiteralFailure.InvalidTransformCall, i, end - i);
                }
            }
        }

        return null;
    }

    private static bool IsSpace(char c)
    {
        return c is ' ' or '\t' or '\r' or '\n';
    }

    private static bool IsColorFunction(ReadOnlySpan<char> name)
    {
        return name.Equals("rgb", StringComparison.OrdinalIgnoreCase)
            || name.Equals("rgba", StringComparison.OrdinalIgnoreCase)
            || name.Equals("hsl", StringComparison.OrdinalIgnoreCase)
            || name.Equals("hsla", StringComparison.OrdinalIgnoreCase)
            || name.Equals("scrgb", StringComparison.OrdinalIgnoreCase);
    }

    // A hex color, "sys:" and a system color name, a theme slot or a preset name: text[start..end].
    private static bool TryParseName(ReadOnlySpan<char> text, int start, int end, [NotNullWhen(true)] out ColorSpec? color, ref Ratio alpha, out ColorLiteralError error)
    {
        color = null;
        error = default;
        ReadOnlySpan<char> name = text[start..end];
        if (name.IsEmpty)
        {
            error = new ColorLiteralError(ColorLiteralFailure.InvalidColor, start, 0);
            return false;
        }

        if (name[0] == '#')
        {
            return TryParseHexLiteral(name, start, out color, ref alpha, out error);
        }

        Span<char> buffer = stackalloc char[MaxNameLength];
        if (name.StartsWith("sys:", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNormalize(name[4..], buffer, out int length) && LiteralNames.Systems.TryGetValue(buffer[..length], out SystemColor system))
            {
                color = ColorSpec.FromSystem(system);
                return true;
            }

            error = new ColorLiteralError(ColorLiteralFailure.UnknownSystemName, start, name.Length);
            return false;
        }

        if (TryNormalize(name, buffer, out int count))
        {
            if (LiteralNames.Slots.TryGetValue(buffer[..count], out SchemeColor slot))
            {
                color = ColorSpec.FromScheme(slot);
                return true;
            }

            if (LiteralNames.Presets.TryGetValue(buffer[..count], out PresetColor preset))
            {
                color = ColorSpec.FromPreset(preset);
                return true;
            }
        }

        error = new ColorLiteralError(ColorLiteralFailure.UnknownName, start, name.Length);
        return false;
    }

    private static bool TryNormalize(ReadOnlySpan<char> name, Span<char> buffer, out int length)
    {
        length = 0;
        foreach (char c in name)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                if (length == buffer.Length)
                {
                    return false;
                }

                buffer[length++] = c;
            }
            else if (c is not (' ' or '-' or '_'))
            {
                return false;
            }
        }

        return length > 0;
    }

    private static bool TryParseHexLiteral(ReadOnlySpan<char> name, int start, [NotNullWhen(true)] out ColorSpec? color, ref Ratio alpha, out ColorLiteralError error)
    {
        color = null;
        ReadOnlySpan<char> digits = name[1..];
        for (int i = 0; i < digits.Length; i++)
        {
            if (!char.IsAsciiHexDigit(digits[i]))
            {
                error = new ColorLiteralError(ColorLiteralFailure.InvalidHex, start + 1 + i, 1);
                return false;
            }
        }

        if (digits.Length is not (3 or 6 or 8))
        {
            error = new ColorLiteralError(ColorLiteralFailure.InvalidHex, start, name.Length);
            return false;
        }

        Span<char> six = stackalloc char[6];
        if (digits.Length == 3)
        {
            for (int i = 0; i < 3; i++)
            {
                six[2 * i] = digits[i];
                six[(2 * i) + 1] = digits[i];
            }
        }
        else
        {
            digits[..6].CopyTo(six);
        }

        _ = Rgb24.TryParseHex(six, out Rgb24 rgb);
        if (digits.Length == 8)
        {
            int value = (HexDigit(digits[6]) << 4) | HexDigit(digits[7]);
            alpha = new Ratio((int)(((value * (long)Ratio.UnitsPerWhole) + 127) / 255));
        }

        color = ColorSpec.FromSrgb(rgb);
        error = default;
        return true;
    }

    private static int HexDigit(char c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }

    // rgb(r g b [/ a]), hsl(h s% l% [/ a]) and scrgb(r% g% b%); components are separated by spaces or commas.
    private static bool TryParseFunction(
        ReadOnlySpan<char> text,
        int start,
        int open,
        ReadOnlySpan<char> name,
        [NotNullWhen(true)] out ColorSpec? color,
        ref Ratio alpha,
        out int end,
        out ColorLiteralError error)
    {
        color = null;
        end = 0;
        int close = text[open..].IndexOf(')');
        if (close < 0)
        {
            error = new ColorLiteralError(ColorLiteralFailure.InvalidColor, text.Length, 0);
            return false;
        }

        close += open;
        end = close + 1;
        bool hsl = name.StartsWith("hsl", StringComparison.OrdinalIgnoreCase);
        bool linear = name.StartsWith("scrgb", StringComparison.OrdinalIgnoreCase);
        Span<Range> parts = stackalloc Range[4];
        int count = 0;
        int index = open + 1;
        while (true)
        {
            while (index < close && IsSpace(text[index]))
            {
                index++;
            }

            if (count > 0 && index < close && (text[index] == ',' || (text[index] == '/' && count == 3)))
            {
                index++;
                while (index < close && IsSpace(text[index]))
                {
                    index++;
                }

                if (index == close)
                {
                    error = new ColorLiteralError(ColorLiteralFailure.InvalidColor, index, 0);
                    return false;
                }
            }

            if (index >= close)
            {
                break;
            }

            int tokenStart = index;
            while (index < close && !IsSpace(text[index]) && text[index] is not (',' or '/'))
            {
                index++;
            }

            if (index == tokenStart || count == (linear ? 3 : 4))
            {
                error = new ColorLiteralError(ColorLiteralFailure.InvalidColor, tokenStart, Math.Max(index - tokenStart, 1));
                return false;
            }

            parts[count++] = tokenStart..index;
        }

        if (count < 3)
        {
            error = new ColorLiteralError(ColorLiteralFailure.InvalidColor, close, 1);
            return false;
        }

        if (count == 4 && !TryReadComponent(text, parts[3], 0, Ratio.UnitsPerWhole, percentRequired: false, out alpha, out error))
        {
            return false;
        }

        if (linear)
        {
            if (!TryReadComponent(text, parts[0], int.MinValue, int.MaxValue, true, out Ratio r, out error)
                || !TryReadComponent(text, parts[1], int.MinValue, int.MaxValue, true, out Ratio g, out error)
                || !TryReadComponent(text, parts[2], int.MinValue, int.MaxValue, true, out Ratio b, out error))
            {
                return false;
            }

            color = ColorSpec.FromScRgb(r, g, b);
        }
        else if (hsl)
        {
            ReadOnlySpan<char> hueText = text[parts[0]];
            if (!UnitParsing.TryParseAngle(hueText, out Angle hue, out _))
            {
                error = new ColorLiteralError(ColorLiteralFailure.InvalidColor, parts[0].Start.Value, hueText.Length);
                return false;
            }

            if (!TryReadComponent(text, parts[1], 0, Ratio.UnitsPerWhole, true, out Ratio saturation, out error)
                || !TryReadComponent(text, parts[2], 0, Ratio.UnitsPerWhole, true, out Ratio lightness, out error))
            {
                return false;
            }

            int units = hue.Units % Angle.FullCircleUnits;
            color = ColorSpec.FromHsl(new Angle(units < 0 ? units + Angle.FullCircleUnits : units), saturation, lightness);
        }
        else
        {
            Span<byte> channels = stackalloc byte[3];
            for (int i = 0; i < 3; i++)
            {
                ReadOnlySpan<char> part = text[parts[i]];
                bool percent = part[^1] == '%';

                // A bare channel is 0 to 255, which the ratio parser reads as that many wholes.
                if (!TryReadComponent(text, parts[i], 0, percent ? Ratio.UnitsPerWhole : 255 * Ratio.UnitsPerWhole, false, out Ratio channel, out error))
                {
                    return false;
                }

                long units = percent ? channel.Units * 255L : channel.Units;
                channels[i] = (byte)((units + (Ratio.UnitsPerWhole / 2)) / Ratio.UnitsPerWhole);
            }

            color = ColorSpec.FromSrgb(channels[0], channels[1], channels[2]);
        }

        error = default;
        return true;
    }

    private static bool TryReadComponent(ReadOnlySpan<char> text, Range range, int minimum, int maximum, bool percentRequired, out Ratio value, out ColorLiteralError error)
    {
        ReadOnlySpan<char> part = text[range];
        if ((percentRequired && part[^1] != '%') || !UnitParsing.TryParseRatio(part, out value, out _))
        {
            value = default;
            error = new ColorLiteralError(ColorLiteralFailure.InvalidColor, range.Start.Value, part.Length);
            return false;
        }

        if (value.Units < minimum || value.Units > maximum)
        {
            error = new ColorLiteralError(ColorLiteralFailure.ComponentOutOfRange, range.Start.Value, part.Length);
            return false;
        }

        error = default;
        return true;
    }

    private static bool TryGetTransform(ReadOnlySpan<char> name, out ColorTransformKind kind, out int shorthand)
    {
        shorthand = name.Equals("lighter", StringComparison.OrdinalIgnoreCase) ? 1 : name.Equals("darker", StringComparison.OrdinalIgnoreCase) ? -1 : 0;
        kind = default;
        if (shorthand != 0)
        {
            return true;
        }

        for (ColorTransformKind candidate = ColorTransformKind.Tint; candidate <= ColorTransformKind.InverseGamma; candidate++)
        {
            if (name.Equals(new ColorTransform(candidate, 0).ElementName, StringComparison.OrdinalIgnoreCase))
            {
                kind = candidate;
                return true;
            }
        }

        return false;
    }

    private static bool TryParseTransforms(ReadOnlySpan<char> text, int position, Span<ColorTransform> transforms, ref int count, out ColorLiteralError error)
    {
        while (position < text.Length)
        {
            int start = position;
            while (start < text.Length && IsSpace(text[start]))
            {
                start++;
            }

            int open = start;
            while (open < text.Length && text[open] != '(' && !IsSpace(text[open]))
            {
                open++;
            }

            int nameEnd = open;
            while (open < text.Length && IsSpace(text[open]))
            {
                open++;
            }

            ReadOnlySpan<char> name = text[start..nameEnd];
            if (start == position || open >= text.Length || text[open] != '(')
            {
                error = new ColorLiteralError(ColorLiteralFailure.InvalidTransformCall, start, Math.Max(nameEnd - start, 1));
                return false;
            }

            if (!TryGetTransform(name, out ColorTransformKind kind, out int shorthand))
            {
                error = new ColorLiteralError(ColorLiteralFailure.UnknownTransform, start, name.Length);
                return false;
            }

            int close = text[open..].IndexOf(')');
            if (close < 0)
            {
                error = new ColorLiteralError(ColorLiteralFailure.InvalidTransformCall, start, text.Length - start);
                return false;
            }

            close += open;
            position = close + 1;
            ReadOnlySpan<char> argument = text[(open + 1)..close].Trim(" \t\r\n");
            var badCall = new ColorLiteralError(ColorLiteralFailure.InvalidTransformCall, start, position - start);
            var outOfRange = new ColorLiteralError(ColorLiteralFailure.TransformOutOfRange, start, position - start);
            if (shorthand != 0)
            {
                if (!UnitParsing.TryParseRatio(argument, out Ratio amount, out _))
                {
                    error = badCall;
                    return false;
                }

                if (amount.Units < 0 || amount.Units > Ratio.UnitsPerWhole)
                {
                    error = outOfRange;
                    return false;
                }

                transforms[count++] = ColorTransform.LuminanceModulation(Ratio.One - amount);
                if (shorthand > 0)
                {
                    transforms[count++] = ColorTransform.LuminanceOffset(amount);
                }

                continue;
            }

            int value = 0;
            var probe = new ColorTransform(kind, 0);
            if (!probe.HasValue)
            {
                if (!argument.IsEmpty)
                {
                    error = badCall;
                    return false;
                }
            }
            else if (kind is ColorTransformKind.Hue or ColorTransformKind.HueOffset)
            {
                if (!UnitParsing.TryParseAngle(argument, out Angle angle, out _))
                {
                    error = badCall;
                    return false;
                }

                value = angle.Units;
            }
            else
            {
                if (!UnitParsing.TryParseRatio(argument, out Ratio ratio, out _))
                {
                    error = badCall;
                    return false;
                }

                value = ratio.Units;
            }

            var transform = new ColorTransform(kind, value);
            if (!transform.IsInSchemaRange)
            {
                error = outOfRange;
                return false;
            }

            transforms[count++] = transform;
        }

        error = default;
        return true;
    }

    // The lookup tables, built on first use; the keys are the names without separators.
    private static class LiteralNames
    {
        private static readonly FrozenDictionary<string, SchemeColor> s_slots = CreateSlots();
        private static readonly FrozenDictionary<string, PresetColor> s_presets = CreatePresets();
        private static readonly FrozenDictionary<string, SystemColor> s_systems = CreateSystems();

        public static readonly FrozenDictionary<string, SchemeColor>.AlternateLookup<ReadOnlySpan<char>> Slots = s_slots.GetAlternateLookup<ReadOnlySpan<char>>();
        public static readonly FrozenDictionary<string, PresetColor>.AlternateLookup<ReadOnlySpan<char>> Presets = s_presets.GetAlternateLookup<ReadOnlySpan<char>>();
        public static readonly FrozenDictionary<string, SystemColor>.AlternateLookup<ReadOnlySpan<char>> Systems = s_systems.GetAlternateLookup<ReadOnlySpan<char>>();

        private static FrozenDictionary<string, SchemeColor> CreateSlots()
        {
            var slots = new Dictionary<string, SchemeColor>(StringComparer.OrdinalIgnoreCase);
            foreach ((string name, SchemeColor color) in s_schemes)
            {
                slots.Add(name, color);
            }

            return slots.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }

        private static FrozenDictionary<string, PresetColor> CreatePresets()
        {
            var presets = new Dictionary<string, PresetColor>(StringComparer.OrdinalIgnoreCase);
            foreach (PresetColor color in Enum.GetValues<PresetColor>())
            {
                if (color != PresetColor.Unknown)
                {
                    presets[PresetColors.GetToken(color)] = color;
                }
            }

            return presets.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }

        private static FrozenDictionary<string, SystemColor> CreateSystems()
        {
            var systems = new Dictionary<string, SystemColor>(StringComparer.OrdinalIgnoreCase);
            foreach (SystemColor color in Enum.GetValues<SystemColor>())
            {
                if (color != SystemColor.Unknown)
                {
                    systems.Add(ColorTokens.GetSystemToken(color), color);
                }
            }

            return systems.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Gets the theme slot names and aliases that <see cref="TryParse(ReadOnlySpan{char}, out ColorSpec?, out ColorLiteralError)"/> accepts.</summary>
    public static IReadOnlyList<string> SchemeNames => [.. s_schemes.Select(static scheme => scheme.Name)];

    private static (string Name, SchemeColor Color)[] Schemes()
    {
        return
        [
            ("accent1", SchemeColor.Accent1), ("accent2", SchemeColor.Accent2), ("accent3", SchemeColor.Accent3),
            ("accent4", SchemeColor.Accent4), ("accent5", SchemeColor.Accent5), ("accent6", SchemeColor.Accent6),
            ("dk1", SchemeColor.Dark1), ("lt1", SchemeColor.Light1), ("dk2", SchemeColor.Dark2), ("lt2", SchemeColor.Light2),
            ("tx1", SchemeColor.Text1), ("tx2", SchemeColor.Text2), ("bg1", SchemeColor.Background1), ("bg2", SchemeColor.Background2),
            ("hlink", SchemeColor.Hyperlink), ("folHlink", SchemeColor.FollowedHyperlink), ("phClr", SchemeColor.PlaceholderColor),
            ("dark1", SchemeColor.Dark1), ("light1", SchemeColor.Light1), ("dark2", SchemeColor.Dark2), ("light2", SchemeColor.Light2),
            ("text1", SchemeColor.Text1), ("text2", SchemeColor.Text2), ("background1", SchemeColor.Background1), ("background2", SchemeColor.Background2),
            ("hyperlink", SchemeColor.Hyperlink), ("followedHyperlink", SchemeColor.FollowedHyperlink), ("placeholderColor", SchemeColor.PlaceholderColor),
        ];
    }
}
