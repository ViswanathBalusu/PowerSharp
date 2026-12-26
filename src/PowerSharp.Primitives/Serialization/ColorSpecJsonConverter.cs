// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// Reads a <see cref="ColorSpec"/> from the color literal of spec 04 section 6.13, a string such as <c>accent1 lumMod(75%)</c> or the equivalent
/// object, and writes the canonical form (IR-CORE-005).
/// </summary>
/// <remarks>
/// <para>
/// The object has one of <c>scheme</c>, <c>hex</c>, <c>preset</c> and <c>system</c>, for a system color an optional <c>lastColor</c>, and
/// optional <c>transforms</c>, an array of <see cref="ColorTransform"/>. The canonical form is the string of <see cref="ColorText.Describe"/>;
/// the object is written for what the string cannot say, a last color, and for a string that would be longer than the limit of 1,024
/// characters.
/// </para>
/// <para>
/// <see cref="ColorSpec"/> names this converter, so a source-generated context uses it without reflection. JSON that is not a color, and a
/// color with an unknown token or an unknown transform, which no literal can say, fail with a <see cref="JsonException"/>. Unrecognized XML
/// that a file has inside a color is not part of a literal and is not written; a transform outside the range of its type is written as it is
/// and not read again.
/// </para>
/// </remarks>
public sealed class ColorSpecJsonConverter : JsonConverter<ColorSpec>
{
    /// <inheritdoc/>
    public override ColorSpec? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                string text = JsonLiterals.ReadText(ref reader, "color");
                return ColorText.TryParse(text, out ColorSpec? color, out ColorLiteralError error)
                    ? color
                    : throw new JsonException(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The string is not a color literal: {error.Failure} at position {error.Position}."));
            case JsonTokenType.StartObject:
                return ReadObject(ref reader);
            default:
                throw JsonLiterals.WrongType("color", "a string or an object", reader.TokenType);
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ColorSpec value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        if (value.Kind == ColorKind.Unknown || value.UnknownToken is not null)
        {
            throw new JsonException("A color with an unknown token has no literal.");
        }

        foreach (ColorTransform transform in value.Transforms)
        {
            ColorTransformJsonConverter.ThrowIfUnknown(transform);
        }

        string text = ColorText.Describe(value);
        if (value.LastColor is null && text.Length <= ColorText.MaxLiteralLength)
        {
            writer.WriteStringValue(text);
            return;
        }

        writer.WriteStartObject();
        switch (value.Kind)
        {
            case ColorKind.Srgb:
                writer.WriteString("hex", "#" + value.Srgb.ToHex());
                break;
            case ColorKind.Scheme:
                writer.WriteString("scheme", ColorTokens.GetSchemeToken(value.Scheme));
                break;
            case ColorKind.Preset:
                writer.WriteString("preset", PresetColors.GetToken(value.Preset));
                break;
            case ColorKind.System:
                writer.WriteString("system", ColorTokens.GetSystemToken(value.System));
                if (value.LastColor is { } last)
                {
                    writer.WriteString("lastColor", "#" + last.ToHex());
                }

                break;
            default:
                throw new JsonException("An hsl or scrgb color with so many transforms has no literal of at most 1,024 characters.");
        }

        if (value.Transforms.Count > 0)
        {
            writer.WriteStartArray("transforms");
            foreach (ColorTransform transform in value.Transforms)
            {
                ColorTransformJsonConverter.WriteObject(writer, transform);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    private static ColorSpec ReadObject(ref Utf8JsonReader reader)
    {
        ColorSpec? color = null;
        Rgb24? last = null;
        List<ColorTransform>? transforms = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string name = JsonLiterals.ReadText(ref reader, "color");
            _ = reader.Read();
            switch (name)
            {
                case "scheme" or "hex" or "preset" or "system" when color is null:
                    color = ReadBase(name, ReadString(ref reader, name));
                    break;
                case "scheme" or "hex" or "preset" or "system":
                    throw new JsonException("A color object has one base color: scheme, hex, preset or system.");
                case "lastColor" when last is null:
                    last = ReadHex(ReadString(ref reader, name), name);
                    break;
                case "transforms" when transforms is null:
                    transforms = ReadTransforms(ref reader);
                    break;
                case "lastColor" or "transforms":
                    throw new JsonException("The member '" + name + "' of a color object is given twice.");
                default:
                    throw new JsonException("A color object has the members scheme, hex, preset or system, and lastColor and transforms.");
            }
        }

        if (color is null)
        {
            throw new JsonException("A color object needs a base color: scheme, hex, preset or system.");
        }

        if (last is { } lastColor)
        {
            color = color.Kind == ColorKind.System
                ? ColorSpec.FromSystem(color.System, lastColor)
                : throw new JsonException("Only a system color has a 'lastColor'.");
        }

        return transforms is { Count: > 0 } ? color.WithTransforms(transforms) : color;
    }

    private static string ReadString(ref Utf8JsonReader reader, string name)
    {
        return reader.TokenType == JsonTokenType.String
            ? JsonLiterals.ReadText(ref reader, "color")
            : throw new JsonException("The member '" + name + "' of a color object is a string.");
    }

    private static ColorSpec ReadBase(string name, string text)
    {
        if (name == "hex")
        {
            return ColorSpec.FromSrgb(ReadHex(text, name));
        }

        ColorKind wanted = name switch
        {
            "scheme" => ColorKind.Scheme,
            "preset" => ColorKind.Preset,
            _ => ColorKind.System,
        };
        string literal = wanted == ColorKind.System && !text.StartsWith("sys:", StringComparison.OrdinalIgnoreCase) ? "sys:" + text : text;
        return ColorText.TryParse(literal, out ColorSpec? color, out _) && color.Kind == wanted && color.Transforms.Count == 0
            ? color
            : throw new JsonException("The member '" + name + "' of a color object is not the name of a " + name + " color.");
    }

    private static Rgb24 ReadHex(string text, string name)
    {
        return Rgb24.TryParseHex(text.StartsWith('#') ? text.AsSpan(1) : text, out Rgb24 color)
            ? color
            : throw new JsonException("The member '" + name + "' of a color object is #RRGGBB.");
    }

    private static List<ColorTransform> ReadTransforms(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw JsonLiterals.WrongType("list of transforms", "an array", reader.TokenType);
        }

        var transforms = new List<ColorTransform>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            transforms.Add(ColorTransformJsonConverter.ReadObject(ref reader));
        }

        return transforms;
    }
}

/// <summary>
/// Reads and writes a <see cref="ColorTransform"/> as an item of the <c>transforms</c> of a color object (spec 04 section 6.13): an object with the
/// element name and the value, <c>{"lumMod": "75%"}</c>, <c>{"hueOff": 30}</c> or, for a transform without a value, <c>{"gray": null}</c>
/// (IR-CORE-005).
/// </summary>
/// <remarks>
/// A value is a ratio or angle literal, as <see cref="RatioLiteralJsonConverter"/> and <see cref="AngleLiteralJsonConverter"/> read and write
/// it, and lies in the range of the type of the element. <see cref="ColorTransform"/> names this converter, so a source-generated context
/// uses it without reflection. JSON that is not a transform fails with a <see cref="JsonException"/>.
/// </remarks>
public sealed class ColorTransformJsonConverter : JsonConverter<ColorTransform>
{
    /// <inheritdoc/>
    public override ColorTransform Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadObject(ref reader);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ColorTransform value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ThrowIfUnknown(value);
        WriteObject(writer, value);
    }

    internal static void ThrowIfUnknown(ColorTransform transform)
    {
        if (transform.ElementName.Length == 0)
        {
            throw new JsonException("A transform of an undefined kind has no literal.");
        }
    }

    internal static void WriteObject(Utf8JsonWriter writer, ColorTransform transform)
    {
        writer.WriteStartObject();
        writer.WritePropertyName(transform.ElementName);
        if (!transform.HasValue)
        {
            writer.WriteNullValue();
        }
        else if (IsAngle(transform.Kind))
        {
            AngleLiteralJsonConverter.WriteValue(writer, transform.AngleValue);
        }
        else
        {
            writer.WriteStringValue(transform.RatioValue.ToString());
        }

        writer.WriteEndObject();
    }

    internal static ColorTransform ReadObject(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw JsonLiterals.WrongType("color transform", "an object with one member", reader.TokenType);
        }

        if (!reader.Read() || reader.TokenType != JsonTokenType.PropertyName || !ColorTransform.TryGetKind(JsonLiterals.ReadText(ref reader, "color transform"), out ColorTransformKind kind))
        {
            throw new JsonException("A color transform is an object with the name of a transform, such as {\"lumMod\": \"75%\"}.");
        }

        _ = reader.Read();
        int value = 0;
        if (!new ColorTransform(kind, 0).HasValue)
        {
            if (reader.TokenType != JsonTokenType.Null)
            {
                throw new JsonException("This color transform has no value; write null, as in {\"gray\": null}.");
            }
        }
        else
        {
            value = IsAngle(kind)
                ? AngleLiteralJsonConverter.ReadValue(ref reader).Units
                : RatioLiteralJsonConverter.ReadValue(ref reader).Units;
        }

        var transform = new ColorTransform(kind, value);
        if (!transform.IsInSchemaRange)
        {
            throw new JsonException("The value of the transform '" + transform.ElementName + "' is outside its range.");
        }

        return reader.Read() && reader.TokenType == JsonTokenType.EndObject ? transform : throw new JsonException("A color transform is an object with one member.");
    }

    private static bool IsAngle(ColorTransformKind kind)
    {
        return kind is ColorTransformKind.Hue or ColorTransformKind.HueOffset;
    }
}
