// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The literals of lengths, angles, ratios and colors that an agent writes (spec 04 section 6.13; T04.13.02, TR-CORE-008, FR-CORE-320 to
/// FR-CORE-328, FR-CORE-340, FR-CORE-341), as text and as JSON.
/// </summary>
/// <remarks>
/// <para>
/// <b>Input.</b> The text is given to each parser as it is. When it is also JSON, the value goes to the parsers of the operations and to the
/// converters of the types; a color object is thereby read by both.
/// </para>
/// <para>
/// <b>What is judged.</b> No parser throws, except a converter a <see cref="JsonException"/>. A rejected literal has a reason that is not
/// <c>None</c> with a position in the text, and for an operation a code from PSA0401 to PSA0410 or PSA1001; more than 1,024 characters are always rejected. An accepted one has a
/// canonical form that is read as the same value and is its own canonical form. What a converter accepts, the operations accept as the same value. Time is judged by the engine.
/// </para>
/// </remarks>
internal sealed class LiteralTarget : IFuzzTarget
{
    private static readonly LengthLiteralJsonConverter s_length = new();
    private static readonly AngleLiteralJsonConverter s_angle = new();
    private static readonly RatioLiteralJsonConverter s_ratio = new();
    private static readonly ColorSpecJsonConverter s_color = new();

    private delegate bool UnitParser<T>(ReadOnlySpan<char> text, out T value, out UnitParseError error);

    /// <inheritdoc />
    public string Name => "literals";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "72pt",
        "-2.54 cm",
        "914400",
        "0.25turn",
        "+1.5rad",
        "75%",
        "#4472C4",
        "#4472c480",
        "accent1 lumMod(75%) lumOff(25%)",
        "rgb(68 114 196 / 50%)",
        "rgba(68, 114, 196, 0.5) hueOff(30deg) gray()",
        "hsl(210deg 100% 50%) comp() inv() alpha(40%)",
        "scrgb(10% -20% 130%) gamma() invGamma()",
        "sys:windowText darker(20%) lighter(5%)",
        "cornflowerBlue tint(50%)",
        "\"accent1 shade(50%)\"",
        "\"\\u0037\\u0032pt\"",
        "0.75",
        "{\"scheme\":\"accent1\",\"transforms\":[{\"lumMod\":\"75%\"},{\"hueOff\":30},{\"gray\":null}]}",
        "{\"hex\":\"#2F5597\",\"transforms\":[{\"alpha\":0.5}]}",
        "{\"system\":\"windowText\",\"lastColor\":\"#010203\"}",
        "{\"preset\":\"red\",\"preset\":\"\\ud800\"}",
        "{\"theme\":\"accent1\",\"lumMod\":0.75,\"alpha\":1}",
        "{\"hsl\":[210,1,0.5],\"alpha\":0.5}",
        "{\"rgb\":\"112233\"}");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "pt", "emu", "in", "cm", "mm", "pc", "px", "deg", "rad", "turn", "%", "#", "rgb(", "rgba(", "hsl(", "scrgb(", "sys:", ")", ",", " / ", "accent1", "dk1", "phClr", "red", "windowText",
        "lumMod(", "lumOff(", "alpha(", "hueOff(", "tint(", "shade(", "lighter(", "darker(", "gray()", "gamma()", "\"scheme\":", "\"hex\":", "\"preset\":", "\"system\":", "\"lastColor\":", "\"transforms\":[", "\"theme\":",
        "{", "}", "null", "\\ud800", "\\u0000", "1e308", "-0", "9223372036854775807", "2147483648", "0.00001", " ", "\"",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string text = TextInput.Decode(input);
        var digest = new StringBuilder();
        int accepted = 0;
        accepted += JudgeUnit<Length>(text, "length", UnitParsing.TryParseLength, static value => value.Emu.ToString(CultureInfo.InvariantCulture), digest);
        accepted += JudgeUnit<Angle>(text, "angle", UnitParsing.TryParseAngle, static value => value.ToString(), digest);
        accepted += JudgeUnit<Ratio>(text, "ratio", UnitParsing.TryParseRatio, static value => value.ToString(), digest);
        accepted += JudgeColor(text, digest);
        if (TryParseJson(input, out JsonDocument? document))
        {
            using (document)
            {
                accepted += JudgeJson(document.RootElement, input, digest);
            }
        }

        string result = digest.ToString();
        return new FuzzRunResult(accepted, accepted > 0 ? TextInput.Ok : result, ZipFuzz.HashOf(result));
    }

    private static int JudgeUnit<T>(string text, string name, UnitParser<T> parser, Func<T, string> format, StringBuilder digest)
        where T : struct, IEquatable<T>
    {
        if (!parser(text, out T value, out UnitParseError error))
        {
            if (error.Failure == UnitParseFailure.None || error.Position < 0 || error.Position > text.Length)
            {
                throw new LiteralInvariantException($"A rejected {name} has the reason {error.Failure} at {error.Position.ToString(CultureInfo.InvariantCulture)}.");
            }

            _ = digest.Append(name).Append(' ').Append(error.Failure).Append(' ');
            return 0;
        }

        string canonical = format(value);
        if (text.Trim().Length > ColorText.MaxLiteralLength || !parser(canonical, out T again, out _) || !again.Equals(value) || !string.Equals(format(again), canonical, StringComparison.Ordinal))
        {
            throw new LiteralInvariantException($"The canonical {name} '{canonical}' is not read as the same value (FR-CORE-328).");
        }

        _ = digest.Append(name).Append('=').Append(canonical).Append(' ');
        return 1;
    }

    private static int JudgeColor(string text, StringBuilder digest)
    {
        if (!ColorText.TryParse(text, out ColorSpec? color, out ColorLiteralError error))
        {
            if (error.Failure == ColorLiteralFailure.None || error.Position < 0 || error.Length < 0 || error.Position + error.Length > text.Length)
            {
                throw new LiteralInvariantException($"A rejected color has the reason {error.Failure} at {error.Position.ToString(CultureInfo.InvariantCulture)}, {error.Length.ToString(CultureInfo.InvariantCulture)} characters.");
            }

            _ = digest.Append("color ").Append(error.Failure).Append(' ');
            return 0;
        }

        if (text.Length > ColorText.MaxLiteralLength)
        {
            throw new LiteralInvariantException("A color of more than 1,024 characters is accepted (FR-CORE-341).");
        }

        _ = digest.Append("color=").Append(JudgeCanonical(color)).Append(' ');
        return 1;
    }

    // What an agent is told about a color, it can paste into the next operation.
    private static string JudgeCanonical(ColorSpec color)
    {
        string canonical = ColorText.Describe(color);

        // A last color is not in the text, and the object form has room for more transforms than the text.
        if (canonical.Length <= ColorText.MaxLiteralLength && color.LastColor is null
            && (!ColorText.TryParse(canonical, out ColorSpec? again, out _) || !again.Equals(color) || !string.Equals(ColorText.Describe(again), canonical, StringComparison.Ordinal)))
        {
            throw new LiteralInvariantException($"The canonical color '{canonical}' is not read as the same color (FR-CORE-328).");
        }

        return canonical;
    }

    private static int JudgeJson(JsonElement value, ReadOnlySpan<byte> json, StringBuilder digest)
    {
        int accepted = 0;
        bool read = UnitLiterals.TryReadLength(value, ReferenceDimension.None, out Length length, out ValueFailure? failure);
        accepted += JudgeRead(read, length, failure, s_length, json, "length", digest);
        read = UnitLiterals.TryReadAngle(value, out Angle angle, out failure);
        accepted += JudgeRead(read, angle, failure, s_angle, json, "angle", digest);
        read = UnitLiterals.TryReadRatio(value, "the value", double.MinValue, double.MaxValue, out Ratio ratio, out failure);
        accepted += JudgeRead(read, ratio, failure, s_ratio, json, "ratio", digest);
        ColorSpec? color = null;
        read = value.ValueKind switch
        {
            JsonValueKind.Object => ColorLiteralJson.TryParse(value, out color, out failure),
            JsonValueKind.String when Text(value) is { } text => ColorLiteralParser.TryParse(text, out color, out failure),
            _ => Rejected(value, out failure),
        };
        accepted += JudgeRead(read, color, failure, s_color, json, "color", digest);
        if (color is not null)
        {
            _ = digest.Append(JudgeCanonical(color)).Append(' ');
        }

        return accepted;
    }

    // The operations and the converter of the type: a failure has a code, and what the converter takes is what the operations take.
    private static int JudgeRead<T>(bool accepted, T? value, ValueFailure? failure, JsonConverter<T> converter, ReadOnlySpan<byte> json, string name, StringBuilder digest)
    {
        if (accepted == (failure is not null) || (failure is not null && !failure.Code.StartsWith("PSA04", StringComparison.Ordinal) && failure.Code != ColorLiteralJson.Code))
        {
            throw new LiteralInvariantException($"The JSON {name} is {(accepted ? "accepted" : "rejected")} with the code '{failure?.Code}' (FR-CORE-326).");
        }

        if (TryConvert(converter, json, out T? converted) && (!accepted || !EqualityComparer<T>.Default.Equals(converted, value)))
        {
            throw new LiteralInvariantException($"The converter reads the {name} {converted} where the operations read {(accepted ? value?.ToString() : failure!.Code)}.");
        }

        if (converted is not null && accepted)
        {
            JudgeWritten(converter, converted, name);
        }

        _ = digest.Append(name).Append(accepted ? "=ok " : " " + failure!.Code + " ");
        return accepted ? 1 : 0;
    }

    private static void JudgeWritten<T>(JsonConverter<T> converter, T value, string name)
    {
        var written = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(written))
        {
            converter.Write(writer, value, JsonSerializerOptions.Default);
        }

        if (!TryConvert(converter, written.WrittenSpan, out T? again) || !EqualityComparer<T>.Default.Equals(again, value))
        {
            throw new LiteralInvariantException($"The converter does not read back the {name} {Encoding.UTF8.GetString(written.WrittenSpan)} that it wrote (IR-CORE-005).");
        }
    }

    private static bool TryConvert<T>(JsonConverter<T> converter, ReadOnlySpan<byte> json, out T? value)
    {
        value = default;
        var reader = new Utf8JsonReader(json);
        try
        {
            _ = reader.Read();
            value = converter.Read(ref reader, typeof(T), JsonSerializerOptions.Default);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool Rejected(JsonElement value, out ValueFailure? failure)
    {
        failure = ColorLiteralParser.WrongType(LiteralErrors.KindName(value.ValueKind));
        return false;
    }

    private static string? Text(JsonElement value)
    {
        return LiteralErrors.TextOf(value);
    }

    private static bool TryParseJson(ReadOnlySpan<byte> input, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out JsonDocument? document)
    {
        try
        {
            document = JsonDocument.Parse(input.ToArray());
            return true;
        }
        catch (JsonException)
        {
            document = null;
            return false;
        }
    }

    private sealed class LiteralInvariantException(string message) : InvalidOperationException(message);
}
