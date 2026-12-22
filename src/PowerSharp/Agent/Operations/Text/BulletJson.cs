// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // A bullet size is a percent or points, as the agent writes it (spec 11 section 12.3).

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The kind of bullet of a paragraph.</summary>
public enum BulletKindJson
{
    /// <summary>No bullet.</summary>
    None,

    /// <summary>A character.</summary>
    Character,

    /// <summary>An automatic number.</summary>
    Number,

    /// <summary>A picture.</summary>
    Picture,
}

/// <summary>The bullet of a paragraph (spec 11 section 12.3, <c>setBullets</c>). A member that is left out keeps what is declared.</summary>
public sealed record BulletJson
{
    internal const string FollowText = "followText";

    /// <summary>Gets the kind.</summary>
    [JsonConverter(typeof(BulletKindConverter))]
    public required BulletKindJson Kind { get; init; }

    /// <summary>Gets the character of a character bullet, 1 to 8 UTF-16 units; <c>•</c> by default.</summary>
    [JsonPropertyName("char")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Character { get; init; }

    /// <summary>Gets the <c>ST_TextAutonumberScheme</c> token of a numbered bullet; <c>arabicPeriod</c> by default.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Scheme { get; init; }

    /// <summary>Gets the first number, 1 to 32767.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StartAt { get; init; }

    /// <summary>Gets the typeface of the bullet, or <c>followText</c> for the font of the text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Font { get; init; }

    /// <summary>Gets the color of the bullet, or <c>followText</c> for the color of the text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BulletColorJson? Color { get; init; }

    /// <summary>Gets the size of the bullet, or <c>followText</c> for the size of the text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BulletSizeJson? Size { get; init; }

    /// <summary>Gets the image of a picture bullet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImageSourceSpecJson? Image { get; init; }

    internal void Validate(ValidationContext context, string pointer)
    {
        Belongs(Character is not null, BulletKindJson.Character, "/char", "char");
        Belongs(Scheme is not null, BulletKindJson.Number, "/scheme", "scheme");
        Belongs(StartAt is not null, BulletKindJson.Number, "/startAt", "startAt");
        Belongs(Image is not null, BulletKindJson.Picture, "/image", "image");
        if (Kind == BulletKindJson.None)
        {
            Belongs(Font is not null, null, "/font", "font");
            Belongs(Color is not null, null, "/color", "color");
            Belongs(Size is not null, null, "/size", "size");
        }

        if (Character is { } value && (value.Length is 0 or > 8 || TextValueChecks.FindInvalidXmlCharacter(value) >= 0))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/char", "A bullet character is 1 to 8 UTF-16 units of XML text.", null, ["1 to 8 units"], MessageText.Sanitize(value), "Give one character, such as \u2022.");
        }

        if (Scheme is { } token && TextTokens.AutoNumber.Parse(token) == AutoNumberScheme.Unknown)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/scheme", "The scheme is not an ST_TextAutonumberScheme token.", null, ["arabicPeriod", "alphaLcPeriod", "romanUcPeriod"], MessageText.Sanitize(token), "Use a scheme token such as arabicPeriod.");
        }

        if (StartAt is { } start and (< 1 or > 32_767))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/startAt", "startAt is 1 to 32767.", null, ["1 to 32767"], TextOperationErrors.Say($"{start}"), "Use a number from 1 to 32767.");
        }

        TextFormatChecks.Typeface(context, Font, pointer + "/font");
        Size?.Validate(context, pointer + "/size");
        if (Kind == BulletKindJson.Picture)
        {
            if (Image is null)
            {
                TextOperationErrors.Bullet(context, pointer + "/image", "A picture bullet needs image.", ["image"], "Give image with one of image, dataUri, path and svg, or use the kind character.");
            }
            else
            {
                _ = ImageSourceResolver.Resolve(context, Image, pointer + "/image");
            }
        }

        void Belongs(bool given, BulletKindJson? kind, string member, string name)
        {
            if (given && Kind != kind)
            {
                string found = JsonNamingPolicy.CamelCase.ConvertName(Kind.ToString());
                string wanted = kind is null ? "a bullet that shows" : "the kind " + JsonNamingPolicy.CamelCase.ConvertName(kind.Value.ToString());
                TextOperationErrors.Bullet(
                    context, pointer + member, name + " goes with " + wanted + ", and the kind is " + found + ".", [kind is null ? "no " + name : wanted],
                    kind is null ? "Leave " + name + " out, or choose the kind character, number or picture." : "Leave " + name + " out, or set kind to " + JsonNamingPolicy.CamelCase.ConvertName(kind.Value.ToString()) + ".");
            }
        }
    }

    internal ParagraphFormatPatch ToPatch(ApplyContext? context)
    {
        return new ParagraphFormatPatch
        {
            Bullet = Kind switch
            {
                BulletKindJson.Character => new Bullet.Character(Character ?? "\u2022"),
                BulletKindJson.Number => new Bullet.AutoNumber(Scheme is { } token ? TextTokens.AutoNumber.Parse(token) : AutoNumberScheme.ArabicPeriod, StartAt ?? 1),
                BulletKindJson.Picture => new Bullet.Picture(ImageSourceResolver.Add(context!, ImageSourceResolver.Take(Image!)).Reference),
                _ => new Bullet.None(),
            },
            BulletFont = Font switch
            {
                null => null,
                FollowText => new BulletTypeface.FollowText(),
                _ => new BulletTypeface.Explicit(new TextFont(Font)),
            },
            BulletColor = Color is null ? null : Color.Color is { } color ? new BulletColor.Explicit(color.Color) : new BulletColor.FollowText(),
            BulletSize = Size switch
            {
                null => null,
                { Percent: { } percent } => new BulletSize.Percent(Ratio.FromPercent(percent)),
                { Points: { } points } => new BulletSize.Points(Length.FromPoints(points)),
                _ => new BulletSize.FollowText(),
            },
        };
    }
}

/// <summary>The color of a bullet: a color, or that of the text when <see cref="Color"/> is <see langword="null"/> (<c>followText</c>).</summary>
[JsonConverter(typeof(BulletColorJsonConverter))]
public sealed record BulletColorJson
{
    /// <summary>Gets the color, or <see langword="null"/> for the color of the text.</summary>
    public ColorValueJson? Color { get; init; }
}

/// <summary>The size of a bullet: <see cref="Percent"/>, <see cref="Points"/>, or that of the text when both are <see langword="null"/> (<c>followText</c>).</summary>
[JsonConverter(typeof(BulletSizeJsonConverter))]
public sealed record BulletSizeJson
{
    /// <summary>Gets the size in percent of the text, 25 to 400.</summary>
    public double? Percent { get; init; }

    /// <summary>Gets the size in points, 1 to 4000.</summary>
    public double? Points { get; init; }

    internal void Validate(ValidationContext context, string pointer)
    {
        if (Percent is not null && Points is not null)
        {
            TextOperationErrors.Bullet(context, pointer, "A bullet size has one of percent and points.", ["percent", "points", BulletJson.FollowText], "Leave out percent or points.");
        }
        else if (Percent is { } percent)
        {
            _ = context.CheckRange<double>(percent, 25, 400, pointer + "/percent");
        }
        else if (Points is { } points)
        {
            _ = context.CheckRange<double>(points, 1, 4000, pointer + "/points");
        }
    }
}

internal sealed class BulletKindConverter() : JsonStringEnumConverter<BulletKindJson>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class BulletColorJsonConverter : JsonConverter<BulletColorJson>
{
    private static readonly ColorValueJsonConverter s_color = new();

    public override BulletColorJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.String && reader.ValueTextEquals(BulletJson.FollowText)
            ? new BulletColorJson()
            : new BulletColorJson { Color = s_color.Read(ref reader, typeof(ColorValueJson), options) };
    }

    public override void Write(Utf8JsonWriter writer, BulletColorJson value, JsonSerializerOptions options)
    {
        if (value.Color is { } color)
        {
            s_color.Write(writer, color, options);
        }
        else
        {
            writer.WriteStringValue(BulletJson.FollowText);
        }
    }
}

internal sealed class BulletSizeJsonConverter : JsonConverter<BulletSizeJson>
{
    public override BulletSizeJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && reader.ValueTextEquals(BulletJson.FollowText))
        {
            return new BulletSizeJson();
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw Wrong();
        }

        double? percent = null;
        double? points = null;
        foreach (JsonProperty property in JsonElement.ParseValue(ref reader).EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Number)
            {
                throw Wrong();
            }

            switch (property.Name)
            {
                case "percent":
                    percent = property.Value.GetDouble();
                    break;
                case "points":
                    points = property.Value.GetDouble();
                    break;
                default:
                    throw Wrong();
            }
        }

        return percent is null && points is null ? throw Wrong() : new BulletSizeJson { Percent = percent, Points = points };
    }

    public override void Write(Utf8JsonWriter writer, BulletSizeJson value, JsonSerializerOptions options)
    {
        if (value.Percent is null && value.Points is null)
        {
            writer.WriteStringValue(BulletJson.FollowText);
            return;
        }

        writer.WriteStartObject();
        if (value.Percent is { } percent)
        {
            writer.WriteNumber("percent", percent);
        }

        if (value.Points is { } points)
        {
            writer.WriteNumber("points", points);
        }

        writer.WriteEndObject();
    }

    private static JsonException Wrong()
    {
        return new JsonException("A bullet size is followText, or an object with percent or points as a number.");
    }
}
