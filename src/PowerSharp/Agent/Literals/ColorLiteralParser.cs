// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Reads a color string of an operation with <see cref="ColorText.TryParse"/> (spec 04 section 6.13, FR-CORE-325) and reports a failure
/// with the shared literal codes: <c>PSA0404</c> for an invalid color, <c>PSA0405</c> for an unknown name with the nearest names,
/// <c>PSA0407</c> for a value out of range, <c>PSA0409</c> for an invalid transform call and <c>PSA0410</c> for a string that is too long.
/// </summary>
internal static class ColorLiteralParser
{
    private const string SystemPrefix = "sys:";

    internal const string FormsHint =
        "Write #RRGGBB (or #RGB, #RRGGBBAA), rgb(68 114 196), hsl(210deg 50% 40%), a theme slot (accent1 to accent6, dk1, lt1, dk2, lt2, tx1, tx2, bg1, bg2, hlink, folHlink), "
        + "a preset color name such as steelBlue or sys:windowText, optionally followed by transforms such as lumMod(75%) or lighter(40%), or an object such as {\"theme\": \"accent1\", \"lumMod\": 0.75}.";

    internal static readonly string[] StringForms =
    [
        "#RGB, #RRGGBB or #RRGGBBAA",
        "rgb(r g b), hsl(h s% l%) or scrgb(r% g% b%), each with an optional alpha",
        "a theme slot: accent1-accent6, dk1, lt1, dk2, lt2, tx1, tx2, bg1, bg2, hlink, folHlink, phClr",
        "a preset color name such as steelBlue",
        "sys: and a system color name such as sys:windowText",
        "optionally followed by transforms such as lumMod(75%), alpha(50%), lighter(40%) or darker(25%)",
        "an object with one of theme, rgb, system or hsl",
    ];

    private static readonly Tables s_names = Tables.Create();

    /// <summary>Gets the theme slot names and aliases, as the schema lists them.</summary>
    internal static IReadOnlyList<string> ThemeNames => s_names.Slots;

    /// <summary>Gets the preset color names of the schema, in the order of the enumeration.</summary>
    internal static IReadOnlyList<string> PresetNames => s_names.Presets;

    /// <summary>Gets the system color names without the prefix, in the order of the enumeration.</summary>
    internal static IReadOnlyList<string> SystemNames => s_names.Systems;

    /// <summary>Parses a color string.</summary>
    /// <param name="text">The text.</param>
    /// <param name="color">The color.</param>
    /// <param name="failure">The failure.</param>
    /// <returns><see langword="true"/> when the text is a color.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, [NotNullWhen(true)] out ColorSpec? color, [NotNullWhen(false)] out ValueFailure? failure)
    {
        if (ColorText.TryParse(text, out color, out ColorLiteralError error))
        {
            failure = null;
            return true;
        }

        failure = Describe(text, error);
        return false;
    }

    /// <summary>Makes the failure of a JSON value that is neither a string nor an object.</summary>
    /// <param name="kind">The JSON type.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure WrongType(string kind)
    {
        return new ValueFailure(LiteralErrors.InvalidColor, "A color is a string or an object, not " + (kind is "array" or "object" ? "an " : "a ") + kind + ".", StringForms, kind, FormsHint);
    }

    /// <summary>Makes the failure of a string that is longer than the limit.</summary>
    /// <param name="length">The number of characters or bytes.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure TooLong(int length)
    {
        return LiteralErrors.LongerThanAllowed("color", length);
    }

    private static ValueFailure Describe(ReadOnlySpan<char> text, ColorLiteralError error)
    {
        if (error.Failure == ColorLiteralFailure.TooLong)
        {
            return TooLong(text.Length);
        }

        string found = MessageText.Sanitize(text.Trim(" \t\r\n"));
        string part = error.Position < text.Length ? MessageText.Sanitize(text.Slice(error.Position, Math.Min(error.Length, text.Length - error.Position))) : string.Empty;
        string at = " (at position " + error.Position.ToString(CultureInfo.InvariantCulture) + ").";
        switch (error.Failure)
        {
            case ColorLiteralFailure.Empty:
                return new ValueFailure(LiteralErrors.InvalidColor, "The color text is empty.", StringForms, found, FormsHint);
            case ColorLiteralFailure.InvalidHex:
                return new ValueFailure(
                    LiteralErrors.InvalidColor,
                    "'" + found + "' is not a hex color: " + (error.Length == 1 ? "'" + part + "' is not a hexadecimal digit" : "a hex color has 3, 6 or 8 digits") + at,
                    StringForms,
                    found,
                    FormsHint);
            case ColorLiteralFailure.UnknownName:
            case ColorLiteralFailure.UnknownSystemName:
                ReadOnlySpan<char> name = text.Slice(error.Position, error.Length);
                bool system = error.Failure == ColorLiteralFailure.UnknownSystemName;
                return UnknownName("'" + part + (system ? "' is not a system color" : "' is not a color"), found, name, system ? "system" : string.Empty);
            case ColorLiteralFailure.ComponentOutOfRange:
            case ColorLiteralFailure.TransformOutOfRange:
                return new ValueFailure(
                    LiteralErrors.OutOfRange,
                    "'" + part + "' is out of range" + at,
                    [error.Failure == ColorLiteralFailure.ComponentOutOfRange ? "rgb channels 0 to 255 or 0% to 100%, saturation and lightness 0% to 100%, alpha 0 to 1" : "the range of the transform: tint, shade, alpha, lighter and darker take 0% to 100%"],
                    found,
                    "Use a value inside the range.");
            case ColorLiteralFailure.UnknownTransform:
                var suggestions = new NameSuggestions();
                for (ColorTransformKind kind = ColorTransformKind.Tint; kind <= ColorTransformKind.InverseGamma; kind++)
                {
                    suggestions.Offer(new ColorTransform(kind, 0).ElementName, part);
                }

                suggestions.Offer("lighter", part);
                suggestions.Offer("darker", part);
                string[] nearest = suggestions.ToArray();
                return new ValueFailure(
                    LiteralErrors.InvalidCall,
                    "'" + part + "' is not a color transform or function" + at,
                    nearest,
                    found,
                    nearest.Length > 0 ? "Write " + nearest[0] + "(...)." : "Transforms are lumMod, lumOff, tint, shade, satMod, alpha, lighter, darker and the other DrawingML names.");
            case ColorLiteralFailure.InvalidTransformCall:
                return new ValueFailure(
                    LiteralErrors.InvalidCall,
                    "'" + part + "' is not a complete transform call" + at,
                    ["name(value), such as lumMod(75%), hueOff(30deg) or gray()"],
                    found,
                    "Separate the calls with a space and give each its value in parentheses, such as accent1 lumMod(75%) lumOff(10%).");
            default:
                return new ValueFailure(LiteralErrors.InvalidColor, "'" + found + "' is not a color" + at, StringForms, found, FormsHint);
        }
    }

    // A name that is not a slot, a preset or a system color: the nearest names of all three, closest first.
    internal static ValueFailure UnknownName(string what, string found, ReadOnlySpan<char> requested, string only, string pointer = "")
    {
        var suggestions = new NameSuggestions();
        ReadOnlySpan<char> lookedUp = requested.Trim();
        ReadOnlySpan<char> systemRequest = only == "system" && lookedUp.StartsWith(SystemPrefix, StringComparison.OrdinalIgnoreCase) ? lookedUp[SystemPrefix.Length..] : lookedUp;
        if (only.Length == 0 || only == "slot")
        {
            foreach (string candidate in s_names.Slots)
            {
                suggestions.Offer(candidate, lookedUp);
            }
        }

        if (only.Length == 0)
        {
            foreach (string candidate in s_names.Presets)
            {
                suggestions.Offer(candidate, lookedUp);
            }
        }

        if (only.Length == 0 || only == "system")
        {
            foreach (string candidate in s_names.Systems)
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
            LiteralErrors.UnknownName,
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

    private sealed record Tables(string[] Slots, string[] Presets, string[] Systems)
    {
        public static Tables Create()
        {
            var presets = new List<string>();
            foreach (PresetColor color in Enum.GetValues<PresetColor>())
            {
                if (color != PresetColor.Unknown)
                {
                    presets.Add(PresetColors.GetToken(color));
                }
            }

            var systems = new List<string>();
            foreach (SystemColor color in Enum.GetValues<SystemColor>())
            {
                if (color != SystemColor.Unknown)
                {
                    systems.Add(ColorTokens.GetSystemToken(color));
                }
            }

            var slots = new List<string>();
            foreach (string name in ColorText.SchemeNames)
            {
                slots.Add(name);
            }

            return new Tables([.. slots], [.. presets], [.. systems]);
        }
    }
}
