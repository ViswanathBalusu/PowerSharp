// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>Reads the members of a formatting value and reports what is wrong with them, with the JSON Pointer of the member.</summary>
internal sealed class SpecReader(ValidationContext context)
{
    public ValidationContext Context { get; } = context;

    public void Error(string code, string pointer, string detail, IReadOnlyList<string>? expected, string? found, string hint)
    {
        Context.Report(code, pointer, PsaCodes.Format(code, detail), null, expected, found is null ? null : MessageText.Sanitize(found), hint);
    }

    public void Violation(string pointer, string detail, IReadOnlyList<string> expected, string? found, string hint)
    {
        Error(PsaCodes.SchemaViolation, pointer, detail, expected, found, hint);
    }

    /// <summary>Checks that the value is an object with only the allowed members.</summary>
    public bool Object(JsonElement value, string pointer, params string[] allowed)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            Violation(pointer, "The value is not an object.", ["an object with " + string.Join(", ", allowed)], value.ValueKind.ToString(), "Give an object.");
            return false;
        }

        bool valid = true;
        foreach (JsonProperty member in value.EnumerateObject())
        {
            if (!allowed.Contains(member.Name, StringComparer.Ordinal))
            {
                Violation(pointer + "/" + Escape(member.Name), "The object has no such member.", allowed, member.Name, "Use the members that expected lists.");
                valid = false;
            }
        }

        return valid;
    }

    public string? Text(JsonElement owner, string name, string pointer)
    {
        if (!owner.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        Violation(pointer + "/" + name, "The value is not a string.", ["a string"], value.ValueKind.ToString(), "Give a string.");
        return null;
    }

    public bool? Flag(JsonElement owner, string name, string pointer)
    {
        if (!owner.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        Violation(pointer + "/" + name, "The value is not true or false.", ["true", "false"], value.ValueKind.ToString(), "Give true or false.");
        return null;
    }

    public double? Number(JsonElement owner, string name, string pointer, double minimum, double maximum, string code)
    {
        return owner.TryGetProperty(name, out JsonElement value) ? NumberOf(value, pointer + "/" + name, minimum, maximum, code) : null;
    }

    public double? NumberOf(JsonElement value, string pointer, double minimum, double maximum, string code)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number) && number >= minimum && number <= maximum)
        {
            return number;
        }

        string range = string.Create(CultureInfo.InvariantCulture, $"{minimum} to {maximum}");
        Error(code, pointer, "The number is outside " + range + ".", [range], value.GetRawText(), "Give a number from " + range + ".");
        return null;
    }

    /// <summary>A ratio from a number, where 1 is 100%.</summary>
    public Ratio? Fraction(JsonElement owner, string name, string pointer, double minimum, double maximum, string code)
    {
        return Number(owner, name, pointer, minimum, maximum, code) is { } number
            ? new Ratio((int)Math.Round(number * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero))
            : null;
    }

    /// <summary>A direction in degrees clockwise, any number, brought into 0 to under 360.</summary>
    public Angle? Degrees(JsonElement owner, string name, string pointer)
    {
        if (Number(owner, name, pointer, -36_000, 36_000, "PSA1007") is not { } degrees)
        {
            return null;
        }

        double turned = degrees % 360;
        var angle = Angle.FromDegrees(turned < 0 ? turned + 360 : turned);
        return angle.Units >= Angle.FullCircleUnits ? Angle.Zero : angle;
    }

    public Length? Length(JsonElement owner, string name, string pointer, long minimum, long maximum, string code)
    {
        if (!owner.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        string at = pointer + "/" + name;
        LengthJson? parsed = null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long emu))
        {
            parsed = LengthJson.FromEmu(emu);
        }
        else if (value.ValueKind == JsonValueKind.String)
        {
            _ = LengthJson.TryParse(value.GetString(), out parsed);
        }

        if (parsed is null)
        {
            Error("PSA0401", at, "The value is not a length.", ["an integer of EMU", "a number with a unit such as 2pt"], value.GetRawText(), "Write a length such as 2pt, 0.1in or 25400.");
            return null;
        }

        if (!parsed.TryResolve(Context, at, null, out Length length))
        {
            return null;
        }

        if (length.Emu >= minimum && length.Emu <= maximum)
        {
            return length;
        }

        string range = string.Create(CultureInfo.InvariantCulture, $"{minimum / (double)Primitives.Length.EmuPerPoint} to {maximum / (double)Primitives.Length.EmuPerPoint} pt");
        Error(code, at, "The length is outside " + range + ".", [range], value.GetRawText(), "Give a length from " + range + ".");
        return null;
    }

    public ColorSpec? Color(JsonElement owner, string name, string pointer)
    {
        return owner.TryGetProperty(name, out JsonElement value) ? ColorOf(value, pointer + "/" + name) : null;
    }

    public ColorSpec? ColorOf(JsonElement value, string pointer)
    {
        ColorSpec? color = null;
        ValueFailure? failure = null;
        if (value.ValueKind == JsonValueKind.String)
        {
            string text = value.GetString()!;
            _ = text.Length > 1024 ? (failure = ColorLiteralParser.TooLong(text.Length)) is null : ColorLiteralParser.TryParse(text, out color, out failure);
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            _ = ColorLiteralJson.TryParse(value, out color, out failure);
        }
        else
        {
            failure = ColorLiteralParser.WrongType(value.ValueKind.ToString());
        }

        if (failure is not null)
        {
            Context.Report(failure.Code, pointer + failure.MemberPointer, PsaCodes.Format(failure.Code, failure.Text), null, failure.Expected, failure.Found, failure.Hint ?? PsaCodes.DefaultHint(failure.Code));
        }

        return color;
    }

    /// <summary>Reads one of a fixed set of tokens; an unknown one is reported with the nearest ones.</summary>
    public T? Token<T>(JsonElement owner, string name, string pointer, IReadOnlyDictionary<string, T> tokens, string code)
        where T : struct
    {
        return Text(owner, name, pointer) is { } text ? TokenOf(text, pointer + "/" + name, tokens, code) : null;
    }

    public T? TokenOf<T>(string text, string pointer, IReadOnlyDictionary<string, T> tokens, string code)
        where T : struct
    {
        if (tokens.TryGetValue(text, out T value))
        {
            return value;
        }

        var near = new NameSuggestions();
        foreach (string token in tokens.Keys.Order(StringComparer.Ordinal))
        {
            near.Offer(token, text);
        }

        string[] names = near.ToArray();
        Error(code, pointer, "The name is not known.", names, text, "Use one of " + string.Join(", ", tokens.Keys.Order(StringComparer.Ordinal).Take(60)) + ".");
        return null;
    }

    private static string Escape(string name)
    {
        return name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }
}
