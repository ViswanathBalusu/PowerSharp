// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Primitives;

/// <summary>
/// Reads a <see cref="Length"/> from the length literal of spec 04 section 6.13, a JSON integer (EMU) or a string with a unit such as
/// <c>72pt</c>, and writes the canonical form, an integer number of EMU (IR-CORE-005).
/// </summary>
/// <remarks>
/// <see cref="Length"/> names this converter, so a source-generated <see cref="JsonSerializerContext"/> uses it without reflection. A percent
/// is rejected, because a length alone has no reference dimension; every value that is not a length fails with a <see cref="JsonException"/>.
/// </remarks>
public sealed class LengthLiteralJsonConverter : JsonConverter<Length>
{
    /// <inheritdoc/>
    public override Length Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                return reader.TryGetInt64(out long emu)
                    ? new Length(emu)
                    : throw new JsonException("A length as a number is a whole number of EMU that fits in 64 bits; write a fraction with its unit, as in \"12.5pt\".");
            case JsonTokenType.String:
                string text = JsonLiterals.ReadText(ref reader, "length");
                return UnitParsing.TryParseLength(text, out Length length, out UnitParseError error)
                    ? length
                    : throw new JsonException(UnitParsing.CreateException(text, nameof(Length), error).Message);
            default:
                throw JsonLiterals.WrongType("length", "a whole number of EMU or a string with a unit", reader.TokenType);
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Length value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(value.Emu);
    }
}

/// <summary>
/// Reads an <see cref="Angle"/> from the angle literal of spec 04 section 6.13, a JSON number of degrees or a string such as <c>45deg</c>,
/// <c>1.5rad</c> or <c>0.25turn</c>, and writes the canonical form, a number of degrees (IR-CORE-005).
/// </summary>
/// <remarks>
/// The number has up to five decimals, enough to tell each 1/60,000 degree from the next, so an angle that is written and read again is the
/// same. <see cref="Angle"/> names this converter, so a source-generated context uses it without reflection. A value that is not an angle fails
/// with a <see cref="JsonException"/>.
/// </remarks>
public sealed class AngleLiteralJsonConverter : JsonConverter<Angle>
{
    private const int Decimals = 5;

    /// <inheritdoc/>
    public override Angle Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadValue(ref reader);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Angle value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        WriteValue(writer, value);
    }

    internal static Angle ReadValue(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                return reader.TryGetDouble(out double degrees) && JsonLiterals.TryScale(degrees, Angle.UnitsPerDegree, out int units)
                    ? new Angle(units)
                    : throw new JsonException("An angle is between -35791 and 35791 degrees.");
            case JsonTokenType.String:
                string text = JsonLiterals.ReadText(ref reader, "angle");
                return UnitParsing.TryParseAngle(text, out Angle angle, out UnitParseError error)
                    ? angle
                    : throw new JsonException(UnitParsing.CreateException(text, nameof(Angle), error).Message);
            default:
                throw JsonLiterals.WrongType("angle", "a number of degrees or a string with a unit", reader.TokenType);
        }
    }

    internal static void WriteValue(Utf8JsonWriter writer, Angle value)
    {
        writer.WriteNumberValue(Math.Round(value.Units / (decimal)Angle.UnitsPerDegree, Decimals, MidpointRounding.AwayFromZero));
    }
}

/// <summary>
/// Reads a <see cref="Ratio"/> from the ratio literal of spec 04 section 6.13, a JSON number that is a fraction (0.75) or a string ending in
/// <c>%</c> (<c>"75%"</c>), and writes the canonical form, the string (IR-CORE-005).
/// </summary>
/// <remarks>
/// <see cref="Ratio"/> names this converter, so a source-generated context uses it without reflection. A string without <c>%</c> is rejected,
/// because <c>"75"</c> could mean either; a value that is not a ratio fails with a <see cref="JsonException"/>. The range that a member allows
/// is for the reader of the member to check.
/// </remarks>
public sealed class RatioLiteralJsonConverter : JsonConverter<Ratio>
{
    /// <inheritdoc/>
    public override Ratio Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadValue(ref reader);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Ratio value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }

    internal static Ratio ReadValue(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                return reader.TryGetDouble(out double fraction) && JsonLiterals.TryScale(fraction, Ratio.UnitsPerWhole, out int units)
                    ? new Ratio(units)
                    : throw new JsonException("A ratio is a fraction between -21474.83648 and 21474.83647, such as 0.75 for 75%.");
            case JsonTokenType.String:
                string text = JsonLiterals.ReadText(ref reader, "ratio");
                if (!text.AsSpan().TrimEnd(" \t\r\n").EndsWith("%", StringComparison.Ordinal))
                {
                    throw new JsonException("A ratio as a string ends in %, such as \"75%\"; write a fraction as a number, such as 0.75.");
                }

                return UnitParsing.TryParseRatio(text, out Ratio ratio, out UnitParseError error)
                    ? ratio
                    : throw new JsonException(UnitParsing.CreateException(text, nameof(Ratio), error).Message);
            default:
                throw JsonLiterals.WrongType("ratio", "a fraction as a number or a string ending in %", reader.TokenType);
        }
    }
}
