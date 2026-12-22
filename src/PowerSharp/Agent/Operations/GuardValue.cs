// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The value of an <c>expectValue</c> guard (spec 38 section 6.4, FR-AIX-033): a JSON number, string, boolean or <c>null</c>, where <c>null</c>
/// expects that the element holds no value, such as an empty chart point.
/// </summary>
/// <remarks>
/// <para>
/// <b>Use it as the type of the guard member</b>: <c>public GuardValue? ExpectValue { get; init; }</c>. A request without the member leaves it
/// <see langword="null"/>, which means no guard; a request with <c>"expectValue": null</c> gives <see cref="Null"/>, which is a guard. An
/// <see cref="OperationRegistry"/> writes an operation without the guard without the member. The schema export writes the shared definition <c>guardValue</c> for it; an area whose
/// elements only hold numbers narrows it with a constraint of its own.
/// </para>
/// <para>
/// The validator passes it to <see cref="PositionalGuards.CheckExpectValue"/> with the actual value, made by <see cref="FromNumber"/>,
/// <see cref="FromText"/> or <see cref="FromBoolean"/>. The type is immutable.
/// </para>
/// </remarks>
[JsonConverter(typeof(GuardValueJsonConverter))]
public sealed record GuardValue
{
    // Numbers that differ by less than this share of the larger one are equal: an agent may send a number back with fewer digits than it read.
    private const double RelativeTolerance = 1e-9;

    private readonly double _number;
    private readonly string? _text;

    private GuardValue(JsonValueKind kind, double number, string? text)
    {
        Kind = kind;
        _number = number;
        _text = text;
    }

    /// <summary>Gets the value that says that there is none, JSON <c>null</c>.</summary>
    public static GuardValue Null { get; } = new(JsonValueKind.Null, 0, null);

    /// <summary>Gets the JSON kind: <see cref="JsonValueKind.Null"/>, <see cref="JsonValueKind.Number"/>, <see cref="JsonValueKind.String"/>, <see cref="JsonValueKind.True"/> or <see cref="JsonValueKind.False"/>.</summary>
    public JsonValueKind Kind { get; }

    /// <summary>Gets the number, or <see langword="null"/> when the value is not a number.</summary>
    public double? Number => Kind == JsonValueKind.Number ? _number : null;

    /// <summary>Gets the text, or <see langword="null"/> when the value is not a string.</summary>
    public string? Text => _text;

    /// <summary>Makes a number.</summary>
    /// <param name="value">The number, or <see langword="null"/> for <see cref="Null"/>.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite, which JSON cannot hold.</exception>
    public static GuardValue FromNumber(double? value)
    {
        if (value is not { } number)
        {
            return Null;
        }

        if (!double.IsFinite(number))
        {
            throw new ArgumentOutOfRangeException(nameof(value), number, "A guard value must be a finite number.");
        }

        return new GuardValue(JsonValueKind.Number, number, null);
    }

    /// <summary>Makes a text.</summary>
    /// <param name="value">The text, or <see langword="null"/> for <see cref="Null"/>.</param>
    /// <returns>The value.</returns>
    public static GuardValue FromText(string? value)
    {
        return value is null ? Null : new GuardValue(JsonValueKind.String, 0, value);
    }

    /// <summary>Makes a boolean.</summary>
    /// <param name="value">The boolean, or <see langword="null"/> for <see cref="Null"/>.</param>
    /// <returns>The value.</returns>
    public static GuardValue FromBoolean(bool? value)
    {
        return value is not { } flag ? Null : new GuardValue(flag ? JsonValueKind.True : JsonValueKind.False, 0, null);
    }

    /// <summary>Returns the number in its shortest form, the text as it is, <c>true</c>, <c>false</c> or <c>null</c>, independent of the current culture.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Kind switch
        {
            JsonValueKind.Number => _number.ToString("R", CultureInfo.InvariantCulture),
            JsonValueKind.String => _text!,
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => "null",
        };
    }

    /// <summary>Tells whether this guard accepts an actual value: the same kind, and the same text (ordinal) or the same number within rounding.</summary>
    /// <param name="actual">The actual value.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool Accepts(GuardValue actual)
    {
        if (Kind != actual.Kind)
        {
            return false;
        }

        return Kind switch
        {
            JsonValueKind.Number => _number == actual._number
                || Math.Abs(_number - actual._number) <= RelativeTolerance * Math.Max(Math.Abs(_number), Math.Abs(actual._number)),
            JsonValueKind.String => string.Equals(_text, actual._text, StringComparison.Ordinal),
            _ => true,
        };
    }
}

/// <summary>
/// Reads and writes a <see cref="GuardValue"/> as the JSON value itself (NFR-AIX-003). <see cref="GuardValue"/> names this converter, so
/// source-generated contexts use it without reflection.
/// </summary>
public sealed class GuardValueJsonConverter : JsonConverter<GuardValue>
{
    /// <summary>Gets a value indicating that JSON <c>null</c> is read by this converter: it is a guard, not a missing one.</summary>
    public override bool HandleNull => true;

    /// <inheritdoc/>
    public override GuardValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return GuardValue.Null;
            case JsonTokenType.True:
                return GuardValue.FromBoolean(true);
            case JsonTokenType.False:
                return GuardValue.FromBoolean(false);
            case JsonTokenType.String:
                return GuardValue.FromText(reader.GetString());
            case JsonTokenType.Number when reader.TryGetDouble(out double number) && double.IsFinite(number):
                return GuardValue.FromNumber(number);
            default:
                throw Invalid(reader.TokenType);
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, GuardValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        switch (value?.Kind)
        {
            case JsonValueKind.Number:
                writer.WriteNumberValue(value.Number!.Value);
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(value.Text);
                break;
            case JsonValueKind.True or JsonValueKind.False:
                writer.WriteBooleanValue(value.Kind == JsonValueKind.True);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }

    private static ValueLiteralException Invalid(JsonTokenType token)
    {
        string found = token switch
        {
            JsonTokenType.StartObject => "object",
            JsonTokenType.StartArray => "array",
            _ => "a number outside the range of a 64-bit floating-point number",
        };
        return new ValueLiteralException(
            new ValueFailure(
                PsaCodes.SchemaViolation,
                "An expected value is a number, a string, a boolean or null, not " + (token == JsonTokenType.Number ? found : "an " + found) + ".",
                ["a finite number", "a string", "true or false", "null"],
                found,
                "Write the value as the deck view shows it."));
    }
}
