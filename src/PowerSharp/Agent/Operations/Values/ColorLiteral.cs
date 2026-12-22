// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Reads and writes the JSON forms of a color value (spec 10 section 12.3, FR-FMT-401): the strings and objects that
/// <see cref="ColorValueJson"/> documents. A failure of a string has the shared literal code of spec 04 section 12.3 (<c>PSA0404</c> for an invalid
/// color, <c>PSA0405</c> for an unknown name, <c>PSA0409</c> for an unknown transform call, <c>PSA0410</c> for a string that is too long); the same
/// code is used at the pointer of the member when the string is a member of an object. A rejected object (unknown or missing member, mixed base
/// colors, an adjustment the base does not take, a member of the wrong JSON type) has <c>PSA1001</c>; a fraction that is not a ratio has
/// <c>PSA0403</c> and one that is out of range has <c>PSA0403</c> (above 1 for a fraction limited to 0 to 1) or <c>PSA0407</c>. A message names the
/// allowed forms and the closest names, and, for a color object, the member that is wrong.
/// </summary>
/// <remarks>
/// This is the only place that knows the grammar of a color in an operation, so that the full literal parser of spec 04 section 6.13 (T04.10.02)
/// can replace <see cref="TryParseString"/> without touching the converter, the schema or the operations. Names are ASCII and matched
/// without regard to case, ignoring spaces, hyphens and underscores.
/// </remarks>
internal static class ColorLiteral
{
    // A rejected color object (spec 10 FR-FMT-401).
    internal const string Code = "PSA1001";

    // The shared literal codes of spec 04 section 12.3 (FR-CORE-326).
    private const string InvalidRatioCode = "PSA0403";

    private const string InvalidColorCode = "PSA0404";

    private const string UnknownNameCode = "PSA0405";

    private const string OutOfRangeCode = "PSA0407";

    private const string InvalidCallCode = "PSA0409";

    private const string TooLongCode = "PSA0410";

    private const int MaxTextLength = 1024;

    private const string SystemPrefix = "sys:";

    private const string FormsHint =
        "Write #RRGGBB (or #RGB, #RRGGBBAA), a theme slot (accent1 to accent6, dk1, lt1, dk2, lt2, tx1, tx2, bg1, bg2, hlink, folHlink), a preset color name such as steelBlue, "
        + "sys:windowText, or an object such as {\"theme\": \"accent1\", \"lumMod\": 0.75} or {\"rgb\": \"#4472C4\", \"alpha\": 0.5}.";

    private static readonly string[] s_stringForms =
    [
        "#RGB, #RRGGBB or #RRGGBBAA",
        "a theme slot: accent1-accent6, dk1, lt1, dk2, lt2, tx1, tx2, bg1, bg2, hlink, folHlink, phClr",
        "a preset color name such as steelBlue",
        "sys: and a system color name such as sys:windowText",
        "an object with one of theme, rgb, system or hsl",
    ];

    private static readonly string[] s_baseMembers = ["theme", "rgb", "system", "hsl"];

    private static readonly string[] s_adjustMembers = ["lumMod", "lumOff", "tint", "shade", "satMod", "alpha"];

    private static readonly string[] s_alphaOnly = ["alpha"];

    private static readonly string[] s_knownCalls = ["rgb", "rgba", "hsl", "hsla", "lighter", "darker"];

    /// <summary>Parses a color string: hex, theme slot, preset name or <c>sys:</c> name.</summary>
    /// <param name="text">The text.</param>
    /// <param name="color">The color.</param>
    /// <param name="failure">The failure.</param>
    /// <returns><see langword="true"/> when the text is a color.</returns>
    internal static bool TryParseString(ReadOnlySpan<char> text, [NotNullWhen(true)] out ColorSpec? color, [NotNullWhen(false)] out ValueFailure? failure)
    {
        color = null;
        if (text.Length > MaxTextLength)
        {
            failure = new ValueFailure(
                TooLongCode,
                "The color text has " + text.Length.ToString(CultureInfo.InvariantCulture) + " characters; a color name or hex value is far shorter.",
                s_stringForms,
                text.Length.ToString(CultureInfo.InvariantCulture) + " characters",
                FormsHint);
            return false;
        }

        ReadOnlySpan<char> body = text.Trim(" \t\r\n");
        string found = MessageText.Sanitize(body);
        if (body.IsEmpty)
        {
            failure = new ValueFailure(InvalidColorCode, "The color text is empty.", s_stringForms, found, FormsHint);
            return false;
        }

        if (body[0] == '#')
        {
            return TryParseHex(body[1..], found, out color, out failure);
        }

        if (body.StartsWith(SystemPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string? key = Normalize(body[SystemPrefix.Length..]);
            if (key is not null && Names.Systems.TryGetValue(key, out SystemColor system))
            {
                color = ColorSpec.FromSystem(system);
                failure = null;
                return true;
            }

            failure = UnknownName("'" + found + "' is not a system color", found, body, string.Empty);
            return false;
        }

        if (body.Contains('(') || body.Contains(')'))
        {
            // A call of a form the shared literal grammar has (spec 04 section 6.13) is a valid color that this reader does not take yet;
            // any other call is an unknown transform call.
            int open = body.IndexOf('(');
            ReadOnlySpan<char> callName = open > 0 ? body[..open].Trim() : default;
            bool known = false;
            foreach (string call in s_knownCalls)
            {
                known |= callName.Equals(call, StringComparison.OrdinalIgnoreCase);
            }

            failure = known
                ? new ValueFailure(
                    InvalidColorCode,
                    "'" + found + "' is a color function such as rgb(...), hsl(...), lighter(...) or darker(...); those are not supported here yet.",
                    s_stringForms,
                    found,
                    FormsHint)
                : new ValueFailure(
                    InvalidCallCode,
                    "'" + found + "' is not a known color function; the functions are rgb, hsl, lighter and darker, and they are not supported here yet.",
                    s_stringForms,
                    found,
                    FormsHint);
            return false;
        }

        string? name = Normalize(body);
        if (name is not null)
        {
            if (Names.Slots.TryGetValue(name, out SchemeColor slot))
            {
                color = ColorSpec.FromScheme(slot);
                failure = null;
                return true;
            }

            if (Names.Presets.TryGetValue(name, out PresetColor preset))
            {
                color = ColorSpec.FromPreset(preset);
                failure = null;
                return true;
            }
        }

        failure = UnknownName("'" + found + "' is not a color", found, body, string.Empty);
        return false;
    }

    /// <summary>Makes the string form of a plain color, when it has one.</summary>
    /// <param name="color">The color; its transforms are not looked at.</param>
    /// <param name="text">The text, such as <c>#4472C4</c>, <c>accent1</c>, <c>steelBlue</c> or <c>sys:windowText</c>.</param>
    /// <returns><see langword="true"/> for a known sRGB, scheme, preset or system color.</returns>
    internal static bool TryFormatString(ColorSpec color, [NotNullWhen(true)] out string? text)
    {
        switch (color.Kind)
        {
            case ColorKind.Srgb:
                text = "#" + color.Srgb.ToHex();
                return true;
            case ColorKind.Scheme when color.Scheme != SchemeColor.Unknown:
                text = ColorTokens.GetSchemeToken(color.Scheme);
                return true;
            case ColorKind.Preset when color.Preset != PresetColor.Unknown:
                text = PresetColors.GetToken(color.Preset);
                return true;
            case ColorKind.System when color.System != SystemColor.Unknown:
                text = SystemPrefix + ColorTokens.GetSystemToken(color.System);
                return true;
            default:
                text = null;
                return false;
        }
    }

    /// <summary>Parses a color object.</summary>
    /// <param name="element">The JSON object.</param>
    /// <param name="color">The color.</param>
    /// <param name="failure">The failure, with the pointer of the member that is wrong.</param>
    /// <returns><see langword="true"/> when the object is a color.</returns>
    internal static bool TryParseObject(JsonElement element, [NotNullWhen(true)] out ColorSpec? color, [NotNullWhen(false)] out ValueFailure? failure)
    {
        color = null;
        var members = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string name = property.Name;
            if (Array.IndexOf(s_baseMembers, name) < 0 && Array.IndexOf(s_adjustMembers, name) < 0)
            {
                failure = UnknownMember(name);
                return false;
            }

            if (!members.TryAdd(name, property.Value))
            {
                failure = new ValueFailure(Code, "The member '" + name + "' is given twice.", [name], name, "Give each member of a color once.", "/" + name);
                return false;
            }
        }

        string? baseName = null;
        foreach (string candidate in s_baseMembers)
        {
            if (!members.ContainsKey(candidate))
            {
                continue;
            }

            if (baseName is not null)
            {
                failure = new ValueFailure(
                    Code,
                    "A color object has one base color, but this one has both '" + baseName + "' and '" + candidate + "'.",
                    s_baseMembers,
                    baseName + ", " + candidate,
                    "Keep one of theme, rgb, system or hsl.",
                    "/" + candidate);
                return false;
            }

            baseName = candidate;
        }

        if (baseName is null)
        {
            failure = new ValueFailure(
                Code,
                "A color object needs one base color: theme, rgb, system or hsl.",
                s_baseMembers,
                members.Count == 0 ? "an empty object" : "no base color",
                FormsHint);
            return false;
        }

        if (!TryParseBase(baseName, members[baseName], out ColorSpec? baseColor, out failure))
        {
            return false;
        }

        string[] allowed = baseName switch
        {
            "theme" => s_adjustMembers,
            "system" => [],
            _ => s_alphaOnly,
        };
        foreach (string adjust in s_adjustMembers)
        {
            if (members.ContainsKey(adjust) && Array.IndexOf(allowed, adjust) < 0)
            {
                failure = new ValueFailure(
                    Code,
                    "The member '" + adjust + "' cannot be used with '" + baseName + "'.",
                    allowed.Length == 0 ? ["no adjustment"] : allowed,
                    adjust,
                    baseName == "system" ? "A system color takes no adjustments; use a theme or rgb color for lumMod, lumOff, tint, shade, satMod or alpha." : "An " + baseName + " color takes only alpha; use a theme color for lumMod, lumOff, tint, shade and satMod.",
                    "/" + adjust);
                return false;
            }
        }

        // The adjustments are applied in a fixed order, whatever the order in the object.
        ColorSpec result = baseColor;
        foreach (string adjust in s_adjustMembers)
        {
            if (!members.TryGetValue(adjust, out JsonElement value))
            {
                continue;
            }

            if (!TryParseAdjustment(adjust, value, out ColorTransform transform, out failure))
            {
                return false;
            }

            result = result.AddTransform(transform);
        }

        color = result;
        failure = null;
        return true;
    }

    /// <summary>Writes a color as a string, or as an object when it has adjustments.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="color">The color.</param>
    /// <exception cref="JsonException">The color has a form that the JSON forms cannot say (an unknown token, a preset color with adjustments, an adjustment other than the six).</exception>
    internal static void Write(Utf8JsonWriter writer, ColorSpec color)
    {
        IReadOnlyList<ColorTransform> transforms = color.Transforms;
        if (transforms.Count == 0 && TryFormatString(color, out string? text))
        {
            writer.WriteStringValue(text);
            return;
        }

        bool hasAdjustments = transforms.Count > 0;
        writer.WriteStartObject();
        switch (color.Kind)
        {
            case ColorKind.Srgb:
                writer.WriteString("rgb", "#" + color.Srgb.ToHex());
                break;
            case ColorKind.Scheme when color.Scheme != SchemeColor.Unknown:
                writer.WriteString("theme", ColorTokens.GetSchemeToken(color.Scheme));
                break;
            case ColorKind.Hsl:
                writer.WriteStartArray("hsl");
                writer.WriteNumberValue(color.Hsl.Hue.Degrees);
                writer.WriteNumberValue(color.Hsl.Saturation.Units / (double)Ratio.UnitsPerWhole);
                writer.WriteNumberValue(color.Hsl.Luminance.Units / (double)Ratio.UnitsPerWhole);
                writer.WriteEndArray();
                break;
            case ColorKind.System when color.System != SystemColor.Unknown && !hasAdjustments:
                writer.WriteString("system", ColorTokens.GetSystemToken(color.System));
                break;
            default:
                throw new JsonException("This color cannot be written as an operation color value: its kind or adjustments have no JSON form.");
        }

        int last = -1;
        foreach (ColorTransform transform in transforms)
        {
            int order = OrderOf(transform.Kind, out string? member);
            if (order <= last || member is null)
            {
                throw new JsonException("This color cannot be written as an operation color value: the adjustment " + transform.ElementName + " is not one of lumMod, lumOff, tint, shade, satMod, alpha in that order.");
            }

            last = order;
            writer.WriteNumber(member, transform.Value / (double)Ratio.UnitsPerWhole);
        }

        writer.WriteEndObject();
    }

    /// <summary>Gets every name that a color string accepts, in the form the schema lists it: theme slots and aliases.</summary>
    /// <returns>The names.</returns>
    internal static IReadOnlyList<string> ThemeNames()
    {
        return Names.SlotNames;
    }

    /// <summary>Gets the preset color names of the schema, in the order of the enumeration.</summary>
    /// <returns>The names.</returns>
    internal static IReadOnlyList<string> PresetNames()
    {
        return Names.PresetTokens;
    }

    /// <summary>Gets the system color names without the prefix, in the order of the enumeration.</summary>
    /// <returns>The names.</returns>
    internal static IReadOnlyList<string> SystemNames()
    {
        return Names.SystemTokens;
    }

    /// <summary>Makes the failure of a JSON value that is neither a string nor an object.</summary>
    /// <param name="kind">The JSON type.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure WrongType(string kind)
    {
        return new ValueFailure(InvalidColorCode, "A color is a string or an object, not " + (kind == "array" || kind == "object" ? "an " : "a ") + kind + ".", s_stringForms, kind, FormsHint);
    }

    /// <summary>Makes the failure of a string that is longer than the limit before it is read.</summary>
    /// <param name="length">The number of bytes of the raw string.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure TooLong(int length)
    {
        return new ValueFailure(
            TooLongCode,
            "The color text is at least " + length.ToString(CultureInfo.InvariantCulture) + " bytes long; a color name or hex value is far shorter.",
            s_stringForms,
            length.ToString(CultureInfo.InvariantCulture) + " bytes",
            FormsHint);
    }

    private static bool TryParseHex(ReadOnlySpan<char> digits, string found, [NotNullWhen(true)] out ColorSpec? color, [NotNullWhen(false)] out ValueFailure? failure)
    {
        color = null;
        foreach (char c in digits)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                failure = new ValueFailure(
                    InvalidColorCode,
                    "'" + found + "' is not a hex color: '" + MessageText.Sanitize(c.ToString()) + "' is not a hexadecimal digit.",
                    s_stringForms,
                    found,
                    FormsHint);
                return false;
            }
        }

        string six;
        int alpha = 255;
        switch (digits.Length)
        {
            case 3:
                six = new string([digits[0], digits[0], digits[1], digits[1], digits[2], digits[2]]);
                break;
            case 6:
                six = digits.ToString();
                break;
            case 8:
                six = digits[..6].ToString();
                alpha = (HexValue(digits[6]) << 4) | HexValue(digits[7]);
                break;
            default:
                failure = new ValueFailure(
                    InvalidColorCode,
                    "'" + found + "' has " + digits.Length.ToString(CultureInfo.InvariantCulture) + " hex digits; a hex color has 3, 6 or 8.",
                    s_stringForms,
                    found,
                    FormsHint);
                return false;
        }

        if (!Rgb24.TryParseHex(six, out Rgb24 rgb))
        {
            failure = new ValueFailure(InvalidColorCode, "'" + found + "' is not a hex color.", s_stringForms, found, FormsHint);
            return false;
        }

        var spec = ColorSpec.FromSrgb(rgb);
        if (alpha != 255)
        {
            spec = spec.AddTransform(ColorTransform.Alpha(new Ratio((int)(((alpha * (long)Ratio.UnitsPerWhole) + 127) / 255))));
        }

        color = spec;
        failure = null;
        return true;
    }

    private static int HexValue(char c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }

    private static bool TryParseBase(string name, JsonElement value, [NotNullWhen(true)] out ColorSpec? color, [NotNullWhen(false)] out ValueFailure? failure)
    {
        color = null;
        string pointer = "/" + name;
        if (name == "hsl")
        {
            return TryParseHsl(value, out color, out failure);
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            failure = new ValueFailure(
                Code,
                "The member '" + name + "' is a string, not " + Article(value.ValueKind) + " " + KindName(value.ValueKind) + ".",
                [name == "rgb" ? "a string such as #4472C4" : "a name string"],
                KindName(value.ValueKind),
                FormsHint,
                pointer);
            return false;
        }

        string text = value.GetString() ?? string.Empty;
        string found = MessageText.Sanitize(text);
        switch (name)
        {
            case "theme":
                string? slotKey = Normalize(text);
                if (slotKey is not null && Names.Slots.TryGetValue(slotKey, out SchemeColor slot))
                {
                    color = ColorSpec.FromScheme(slot);
                    failure = null;
                    return true;
                }

                failure = UnknownName("'" + found + "' is not a theme slot", found, text, "slot", pointer);
                return false;
            case "rgb":
                ReadOnlySpan<char> digits = text.AsSpan().Trim();
                if (!digits.IsEmpty && digits[0] == '#')
                {
                    digits = digits[1..];
                }

                if (Rgb24.TryParseHex(digits, out Rgb24 rgb))
                {
                    color = ColorSpec.FromSrgb(rgb);
                    failure = null;
                    return true;
                }

                failure = new ValueFailure(InvalidColorCode, "'" + found + "' is not an rgb value; write six hex digits.", ["#RRGGBB"], found, "Write rgb as #RRGGBB, for example #4472C4; use alpha for transparency.", pointer);
                return false;
            default:
                ReadOnlySpan<char> token = text.AsSpan().Trim();
                if (token.StartsWith(SystemPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    token = token[SystemPrefix.Length..];
                }

                string? systemKey = Normalize(token);
                if (systemKey is not null && Names.Systems.TryGetValue(systemKey, out SystemColor system))
                {
                    color = ColorSpec.FromSystem(system);
                    failure = null;
                    return true;
                }

                failure = UnknownName("'" + found + "' is not a system color", found, text, "system", pointer);
                return false;
        }
    }

    private static bool TryParseHsl(JsonElement value, [NotNullWhen(true)] out ColorSpec? color, [NotNullWhen(false)] out ValueFailure? failure)
    {
        color = null;
        const string Shape = "[hue in degrees, saturation 0-1, lightness 0-1]";
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 3)
        {
            failure = new ValueFailure(
                Code,
                "The member 'hsl' is an array of three numbers.",
                [Shape],
                value.ValueKind == JsonValueKind.Array ? value.GetArrayLength().ToString(CultureInfo.InvariantCulture) + " items" : KindName(value.ValueKind),
                "Write hsl as [210, 0.5, 0.4]: the hue in degrees, then saturation and lightness as fractions from 0 to 1.",
                "/hsl");
            return false;
        }

        JsonElement hueElement = value[0];
        if (hueElement.ValueKind != JsonValueKind.Number || !hueElement.TryGetDouble(out double hue) || !double.IsFinite(hue) || Math.Abs(hue) > 1_000_000)
        {
            failure = new ValueFailure(Code, "The hue of 'hsl' is a number of degrees.", [Shape], KindName(hueElement.ValueKind), "Write the hue as a number from 0 to 360, such as 210.", "/hsl/0");
            return false;
        }

        if (!TryReadFraction(value[1], "/hsl/1", "the saturation of 'hsl'", 0, 1, out Ratio saturation, out failure)
            || !TryReadFraction(value[2], "/hsl/2", "the lightness of 'hsl'", 0, 1, out Ratio lightness, out failure))
        {
            return false;
        }

        double wrapped = hue - (360.0 * Math.Floor(hue / 360.0));
        color = ColorSpec.FromHsl(Angle.FromDegrees(wrapped), saturation, lightness);
        failure = null;
        return true;
    }

    private static bool TryParseAdjustment(string name, JsonElement value, out ColorTransform transform, [NotNullWhen(false)] out ValueFailure? failure)
    {
        transform = default;
        string pointer = "/" + name;
        (double minimum, double maximum) = name switch
        {
            "lumMod" or "satMod" => (0.0, 1000.0),
            "lumOff" => (-1.0, 1.0),
            _ => (0.0, 1.0),
        };
        if (!TryReadFraction(value, pointer, "the member '" + name + "'", minimum, maximum, out Ratio ratio, out failure))
        {
            return false;
        }

        transform = name switch
        {
            "lumMod" => ColorTransform.LuminanceModulation(ratio),
            "lumOff" => ColorTransform.LuminanceOffset(ratio),
            "tint" => ColorTransform.Tint(ratio),
            "shade" => ColorTransform.Shade(ratio),
            "satMod" => ColorTransform.SaturationModulation(ratio),
            _ => ColorTransform.Alpha(ratio),
        };
        return true;
    }

    private static bool TryReadFraction(JsonElement value, string pointer, string subject, double minimum, double maximum, out Ratio ratio, [NotNullWhen(false)] out ValueFailure? failure)
    {
        ratio = default;
        string range = minimum.ToString("0.###", CultureInfo.InvariantCulture) + " to " + maximum.ToString("0.###", CultureInfo.InvariantCulture);
        string[] expected = ["a number from " + range + ", or a percent string such as \"75%\""];
        double number;
        bool fromPercent = false;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out number) && double.IsFinite(number))
        {
        }
        else if (value.ValueKind == JsonValueKind.String
            && value.GetString() is { } text
            && text.Trim() is { Length: > 1 } trimmed
            && trimmed[^1] == '%'
            && double.TryParse(trimmed.AsSpan(0, trimmed.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            && double.IsFinite(number))
        {
            number /= 100.0;
            fromPercent = true;
        }
        else
        {
            string kind = value.ValueKind == JsonValueKind.String ? "the string '" + MessageText.Sanitize(value.GetString()) + "'" : KindName(value.ValueKind);
            failure = new ValueFailure(
                InvalidRatioCode,
                "The value of " + subject + " is not a fraction: found " + kind + ".",
                expected,
                value.ValueKind == JsonValueKind.String ? MessageText.Sanitize(value.GetString()) : KindName(value.ValueKind),
                "Write a fraction such as 0.75 or a percent string such as \"75%\".",
                pointer);
            return false;
        }

        if (number < minimum || number > maximum)
        {
            string shown = MessageText.Sanitize(value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText());
            bool looksLikePercent = !fromPercent && number > maximum && number <= 100 && maximum == 1;

            // FR-CORE-324: a number above 1 for a fraction limited to 0 to 1 is PSA0403 with a hint that suggests the percent form; any other value
            // outside the range of the member is PSA0407.
            failure = new ValueFailure(
                minimum == 0 && maximum == 1 && number > 1 ? InvalidRatioCode : OutOfRangeCode,
                "The value " + shown + " of " + subject + " is outside " + range + ".",
                expected,
                shown,
                looksLikePercent
                    ? "A fraction is from 0 to 1; for " + shown + " percent write \"" + shown + "%\" or " + (number / 100).ToString("0.####", CultureInfo.InvariantCulture) + "."
                    : "Use a value from " + range + ".",
                pointer);
            return false;
        }

        ratio = Ratio.FromFraction(number);
        failure = null;
        return true;
    }

    private static ValueFailure UnknownMember(string name)
    {
        var suggestions = new NameSuggestions();
        foreach (string known in s_baseMembers)
        {
            suggestions.Offer(known, name);
        }

        foreach (string known in s_adjustMembers)
        {
            suggestions.Offer(known, name);
        }

        string[] nearest = suggestions.ToArray();
        return new ValueFailure(
            Code,
            "The member '" + MessageText.Sanitize(name) + "' is not a member of a color object.",
            nearest,
            MessageText.Sanitize(name),
            "A color object has one of theme, rgb, system or hsl, and optionally lumMod, lumOff, tint, shade, satMod and alpha (theme), or alpha (rgb, hsl).",
            "/" + MessageText.Sanitize(name));
    }

    // A name that is not a slot, a preset or a system color: the nearest names of all three, closest first.
    private static ValueFailure UnknownName(string what, string found, ReadOnlySpan<char> requested, string only, string pointer = "")
    {
        var suggestions = new NameSuggestions();
        ReadOnlySpan<char> lookedUp = requested.Trim();
        ReadOnlySpan<char> systemRequest = only == "system" && lookedUp.StartsWith(SystemPrefix, StringComparison.OrdinalIgnoreCase) ? lookedUp[SystemPrefix.Length..] : lookedUp;
        if (only.Length == 0 || only == "slot")
        {
            foreach (string candidate in Names.SlotNames)
            {
                suggestions.Offer(candidate, lookedUp);
            }
        }

        if (only.Length == 0)
        {
            foreach (string candidate in Names.PresetTokens)
            {
                suggestions.Offer(candidate, lookedUp);
            }
        }

        if (only.Length == 0 || only == "system")
        {
            foreach (string candidate in Names.SystemTokens)
            {
                suggestions.Offer(only.Length == 0 ? SystemPrefix + candidate : candidate, systemRequest);
            }
        }

        string[] nearest = suggestions.ToArray();
        string hint = only switch
        {
            "slot" => "Theme slots are accent1 to accent6, dk1, lt1, dk2, lt2, tx1, tx2, bg1, bg2, hlink, folHlink and phClr.",
            "system" => "System colors are written sys:windowText, sys:window, sys:highlight and so on; see the list of system color names in the schema.",
            _ => FormsHint,
        };
        return new ValueFailure(
            UnknownNameCode,
            what + "." + (nearest.Length == 0 ? string.Empty : " The nearest names are " + QuotedList(nearest) + "."),
            nearest,
            found,
            hint,
            pointer);
    }

    private static string QuotedList(string[] names)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < names.Length; i++)
        {
            _ = builder.Append(i == 0 ? string.Empty : i == names.Length - 1 ? " and " : ", ").Append('\'').Append(names[i]).Append('\'');
        }

        return builder.ToString();
    }

    private static int OrderOf(ColorTransformKind kind, out string? member)
    {
        switch (kind)
        {
            case ColorTransformKind.LuminanceModulation:
                member = "lumMod";
                return 0;
            case ColorTransformKind.LuminanceOffset:
                member = "lumOff";
                return 1;
            case ColorTransformKind.Tint:
                member = "tint";
                return 2;
            case ColorTransformKind.Shade:
                member = "shade";
                return 3;
            case ColorTransformKind.SaturationModulation:
                member = "satMod";
                return 4;
            case ColorTransformKind.Alpha:
                member = "alpha";
                return 5;
            default:
                member = null;
                return int.MaxValue;
        }
    }

    private static string KindName(JsonValueKind kind)
    {
        return kind switch
        {
            JsonValueKind.Object => "object",
            JsonValueKind.Array => "array",
            JsonValueKind.String => "string",
            JsonValueKind.Number => "number",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            _ => "null",
        };
    }

    private static string Article(JsonValueKind kind)
    {
        return kind is JsonValueKind.Object or JsonValueKind.Array ? "an" : "a";
    }

    // Lowercase ASCII letters and digits only; spaces, hyphens and underscores are dropped; any other character makes it not a name.
    private static string? Normalize(ReadOnlySpan<char> text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (char c in text.Trim())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                _ = builder.Append(char.ToLowerInvariant(c));
            }
            else if (c is not (' ' or '-' or '_'))
            {
                return null;
            }
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    // The lookup tables, built on first use. Keys are the normalized names; the arrays keep the names as the schema lists them.
    private static class Names
    {
        public static readonly Dictionary<string, SchemeColor> Slots = new(StringComparer.Ordinal);

        public static readonly string[] SlotNames;

        public static readonly Dictionary<string, PresetColor> Presets = new(StringComparer.Ordinal);

        public static readonly string[] PresetTokens;

        public static readonly Dictionary<string, SystemColor> Systems = new(StringComparer.Ordinal);

        public static readonly string[] SystemTokens;

        static Names()
        {
            (string Name, SchemeColor Color)[] slots =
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
            SlotNames = new string[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                SlotNames[i] = slots[i].Name;
                Slots.Add(Normalize(slots[i].Name)!, slots[i].Color);
            }

            var presets = new List<string>();
            foreach (PresetColor color in Enum.GetValues<PresetColor>())
            {
                if (color != PresetColor.Unknown)
                {
                    string token = PresetColors.GetToken(color);
                    presets.Add(token);
                    Presets[Normalize(token)!] = color;
                }
            }

            PresetTokens = [.. presets];

            var systems = new List<string>();
            foreach (SystemColor color in Enum.GetValues<SystemColor>())
            {
                if (color != SystemColor.Unknown)
                {
                    string token = ColorTokens.GetSystemToken(color);
                    systems.Add(token);
                    Systems[Normalize(token)!] = color;
                }
            }

            SystemTokens = [.. systems];
        }
    }
}
