// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The JSON object form of a color value (spec 04 section 6.13 and spec 10 section 12.3, FR-FMT-401): one base color
/// (<c>theme</c> or <c>scheme</c>, <c>rgb</c> or <c>hex</c>, <c>preset</c>, <c>system</c> with an optional <c>lastColor</c>, or
/// <c>hsl</c>) with either the adjustments of spec 10 or a <c>transforms</c> array. A rejected object has <c>PSA1001</c>; a fraction
/// that is not a ratio has <c>PSA0403</c> and one that is out of range has <c>PSA0403</c> or <c>PSA0407</c>.
/// </summary>
internal static class ColorLiteralJson
{
    // A rejected color object (spec 10 FR-FMT-401).
    internal const string Code = "PSA1001";

    private const string SystemPrefix = "sys:";

    private static readonly string[] s_baseMembers = ["theme", "scheme", "rgb", "hex", "preset", "system", "hsl"];

    private static readonly string[] s_adjustMembers = ["lumMod", "lumOff", "tint", "shade", "satMod", "alpha"];

    private static readonly string[] s_otherMembers = ["transforms", "lastColor"];

    private static readonly string[] s_alphaOnly = ["alpha"];

    private static string FormsHint => ColorLiteralParser.FormsHint;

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
    internal static bool TryParse(JsonElement element, [NotNullWhen(true)] out ColorSpec? color, [NotNullWhen(false)] out ValueFailure? failure)
    {
        color = null;
        var members = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string name = LiteralErrors.NameOf(property);
            if (Array.IndexOf(s_baseMembers, name) < 0 && Array.IndexOf(s_adjustMembers, name) < 0 && Array.IndexOf(s_otherMembers, name) < 0)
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
                    "Keep one of theme, rgb, preset, system or hsl.",
                    "/" + candidate);
                return false;
            }

            baseName = candidate;
        }

        if (baseName is null)
        {
            failure = new ValueFailure(
                Code,
                "A color object needs one base color: theme, rgb, preset, system or hsl.",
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
            "theme" or "scheme" => s_adjustMembers,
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

        ColorSpec result = baseColor;
        if (members.TryGetValue("lastColor", out JsonElement last))
        {
            if (baseName != "system" || last.ValueKind != JsonValueKind.String || !TryParseHex(LiteralErrors.TextOf(last), out Rgb24 lastColor))
            {
                failure = new ValueFailure(Code, "The member 'lastColor' is a #RRGGBB string beside 'system'.", ["#RRGGBB"], "lastColor", "Give lastColor only with a system color, such as {\"system\": \"windowText\", \"lastColor\": \"#000000\"}.", "/lastColor");
                return false;
            }

            result = ColorSpec.FromSystem(result.System, lastColor);
        }

        if (members.TryGetValue("transforms", out JsonElement list))
        {
            foreach (string adjust in s_adjustMembers)
            {
                if (members.ContainsKey(adjust))
                {
                    failure = new ValueFailure(Code, "A color object has either 'transforms' or the member '" + adjust + "', not both.", ["transforms"], adjust, "Put '" + adjust + "' into the transforms array.", "/" + adjust);
                    return false;
                }
            }

            if (!TryParseTransforms(list, ref result, out failure))
            {
                return false;
            }
        }

        // The adjustments are applied in a fixed order, whatever the order in the object.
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

        if (!HasFlatForm(color))
        {
            if (color.Kind == ColorKind.Unknown || color.UnknownToken is not null)
            {
                throw new JsonException("This color cannot be written as an operation color value: its kind has no JSON form.");
            }

            writer.WriteStringValue(ColorText.Describe(color));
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
            default:
                writer.WriteString("system", ColorTokens.GetSystemToken(color.System));
                break;
        }

        foreach (ColorTransform transform in transforms)
        {
            _ = OrderOf(transform.Kind, out string? member);
            writer.WriteNumber(member!, transform.Value / (double)Ratio.UnitsPerWhole);
        }

        writer.WriteEndObject();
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

        string text = LiteralErrors.TextOf(value);
        if (text.Length > ColorText.MaxLiteralLength)
        {
            failure = ColorLiteralParser.TooLong(text.Length) with { MemberPointer = pointer };
            return false;
        }

        string found = MessageText.Sanitize(text);
        switch (name)
        {
            case "preset":
                if (ColorLiteralParser.TryParse(text, out color, out _) && color.Kind == ColorKind.Preset && color.Transforms.Count == 0)
                {
                    failure = null;
                    return true;
                }

                failure = ColorLiteralParser.UnknownName("'" + found + "' is not a preset color", found, text, string.Empty, pointer);
                return false;
            case "theme":
            case "scheme":
                if (ColorLiteralParser.TryParse(text, out color, out _) && color.Kind == ColorKind.Scheme && color.Transforms.Count == 0)
                {
                    failure = null;
                    return true;
                }

                failure = ColorLiteralParser.UnknownName("'" + found + "' is not a theme slot", found, text, "slot", pointer);
                return false;
            case "rgb":
            case "hex":
                if (TryParseHex(text, out Rgb24 rgb))
                {
                    color = ColorSpec.FromSrgb(rgb);
                    failure = null;
                    return true;
                }

                failure = new ValueFailure(LiteralErrors.InvalidColor, "'" + found + "' is not an rgb value; write six hex digits.", ["#RRGGBB"], found, "Write rgb as #RRGGBB, for example #4472C4; use alpha for transparency.", pointer);
                return false;
            default:
                string token = text.Trim();
                string prefixed = token.StartsWith(SystemPrefix, StringComparison.OrdinalIgnoreCase) ? token : SystemPrefix + token;
                if (ColorLiteralParser.TryParse(prefixed, out color, out _) && color.Kind == ColorKind.System && color.Transforms.Count == 0)
                {
                    failure = null;
                    return true;
                }

                failure = ColorLiteralParser.UnknownName("'" + found + "' is not a system color", found, text, "system", pointer);
                return false;
        }
    }

    // Six hex digits, with or without #.
    private static bool TryParseHex(ReadOnlySpan<char> text, out Rgb24 color)
    {
        ReadOnlySpan<char> digits = text.Trim();
        return Rgb24.TryParseHex(digits.StartsWith("#", StringComparison.Ordinal) ? digits[1..] : digits, out color);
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
        if (UnitLiterals.TryReadRatio(value, subject, minimum, maximum, out ratio, out failure))
        {
            return true;
        }

        failure = failure with { MemberPointer = pointer };
        return false;
    }

    // [{"lumMod": "75%"}, {"gray": null}]: each item names one transform and its value, a ratio or an angle literal.
    private static bool TryParseTransforms(JsonElement list, ref ColorSpec color, [NotNullWhen(false)] out ValueFailure? failure)
    {
        failure = null;
        if (list.ValueKind != JsonValueKind.Array)
        {
            failure = BadTransform("The member 'transforms' is an array.", "/transforms", LiteralErrors.KindName(list.ValueKind));
            return false;
        }

        int index = 0;
        var transforms = new List<ColorTransform>(list.GetArrayLength());
        foreach (JsonElement item in list.EnumerateArray())
        {
            string at = "/transforms/" + index.ToString(CultureInfo.InvariantCulture);
            index++;
            if (!TryGetOnlyMember(item, out JsonProperty property) || !ColorTransform.TryGetKind(LiteralErrors.NameOf(property), out ColorTransformKind kind))
            {
                failure = BadTransform("Each item of 'transforms' is an object with one transform name, such as {\"lumMod\": \"75%\"}.", at, LiteralErrors.RawOf(item));
                return false;
            }

            JsonElement value = property.Value;
            int units = 0;
            string member = at + "/" + property.Name;
            if (kind is ColorTransformKind.Hue or ColorTransformKind.HueOffset)
            {
                if (!UnitLiterals.TryReadAngle(value, out Angle angle, out failure))
                {
                    failure = failure with { MemberPointer = member };
                    return false;
                }

                units = angle.Units;
            }
            else if (new ColorTransform(kind, 0).HasValue)
            {
                if (!TryReadFraction(value, member, "the transform '" + property.Name + "'", int.MinValue / (double)Ratio.UnitsPerWhole, int.MaxValue / (double)Ratio.UnitsPerWhole, out Ratio ratio, out failure))
                {
                    return false;
                }

                units = ratio.Units;
            }
            else if (value.ValueKind != JsonValueKind.Null)
            {
                failure = BadTransform("The transform '" + property.Name + "' has no value; write null.", member, LiteralErrors.RawOf(value));
                return false;
            }

            var transform = new ColorTransform(kind, units);
            if (!transform.IsInSchemaRange)
            {
                failure = new ValueFailure(LiteralErrors.OutOfRange, "The value of the transform '" + property.Name + "' is outside its range.", ["the range of the transform"], LiteralErrors.RawOf(value), "Use a value inside the range.", member);
                return false;
            }

            transforms.Add(transform);
        }

        color = color.WithTransforms(transforms);
        return true;
    }

    private static bool TryGetOnlyMember(JsonElement item, out JsonProperty member)
    {
        member = default;
        if (item.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        JsonElement.ObjectEnumerator members = item.EnumerateObject();
        if (!members.MoveNext())
        {
            return false;
        }

        member = members.Current;
        return !members.MoveNext();
    }

    private static ValueFailure BadTransform(string detail, string pointer, string found)
    {
        return new ValueFailure(LiteralErrors.InvalidCall, detail, ["an object with one transform name and its value"], found, "Write transforms as [{\"lumMod\": \"75%\"}, {\"lumOff\": \"10%\"}].", pointer);
    }

    // The flat object of spec 10 says theme, rgb, hsl and system colors with the six adjustments in their order.
    private static bool HasFlatForm(ColorSpec color)
    {
        bool isTheme = color.Kind == ColorKind.Scheme && color.Scheme != SchemeColor.Unknown;
        if (!isTheme && color.Kind is not (ColorKind.Srgb or ColorKind.Hsl) && !(color.Kind == ColorKind.System && color.System != SystemColor.Unknown && color.Transforms.Count == 0))
        {
            return false;
        }

        int last = -1;
        foreach (ColorTransform transform in color.Transforms)
        {
            int order = OrderOf(transform.Kind, out string? member);
            if (order <= last || member is null || (!isTheme && transform.Kind != ColorTransformKind.Alpha))
            {
                return false;
            }

            last = order;
        }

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

        foreach (string known in s_otherMembers)
        {
            suggestions.Offer(known, name);
        }

        string[] nearest = suggestions.ToArray();
        return new ValueFailure(
            Code,
            "The member '" + MessageText.Sanitize(name) + "' is not a member of a color object.",
            nearest,
            MessageText.Sanitize(name),
            "A color object has one of theme, rgb, preset, system or hsl, and optionally lumMod, lumOff, tint, shade, satMod and alpha (theme), alpha (rgb, hsl) or a transforms array.",
            "/" + MessageText.Sanitize(name));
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
}
