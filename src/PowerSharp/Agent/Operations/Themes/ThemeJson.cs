// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Operations.Themes;

/// <summary>Where a theme comes from: exactly one of a built-in theme, a blob of the deck or an open deck.</summary>
public sealed record ThemeSourceJson
{
    /// <summary>Gets the name of a built-in theme.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BuiltIn { get; init; }

    /// <summary>Gets the blob ref of a theme file, theme XML or presentation that the deck holds.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Blob { get; init; }

    /// <summary>Gets the handle of an open deck, a key of <see cref="ApplyOptions.SourceDecks"/>; its first slide master gives the theme.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Deck { get; init; }
}

/// <summary>Where a design comes from: exactly one of a blob of the deck or an open deck.</summary>
public sealed record TemplateSourceJson
{
    /// <summary>Gets the blob ref of a presentation or template that the deck holds.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Blob { get; init; }

    /// <summary>Gets the handle of an open deck, a key of <see cref="ApplyOptions.SourceDecks"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Deck { get; init; }
}

/// <summary>A color variant of a theme: its name, or its index from 0.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(ThemeVariantJsonConverter))]
public sealed record ThemeVariantJson(JsonElement Value);

/// <summary>Theme colors by slot, or <c>"inherit"</c> where an override allows it.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(ThemeColorsJsonConverter))]
public sealed record ThemeColorsJson(JsonElement Value);

/// <summary>Theme fonts (<c>major</c>, <c>minor</c>), or <c>"inherit"</c> in an override.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(ThemeOverrideFontsJsonConverter))]
public sealed record ThemeOverrideFontsJson(JsonElement Value);

/// <summary>The fonts of one theme font collection.</summary>
public sealed record ThemeFontSetJson
{
    /// <summary>Gets the typeface for Latin text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Latin { get; init; }

    /// <summary>Gets the typeface for East Asian text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EastAsian { get; init; }

    /// <summary>Gets the typeface for complex script text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ComplexScript { get; init; }

    /// <summary>Gets the typefaces by four-letter script code; a null typeface removes the entry.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public System.Collections.Generic.IReadOnlyDictionary<string, string>? Scripts { get; init; }
}

/// <summary>A theme format style: the value of <c>setThemeFormatStyle</c>, a fill, line or effect specification.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(ThemeStyleValueJsonConverter))]
public sealed record ThemeStyleValueJson(JsonElement Value);

/// <summary>A color map: <c>"default"</c>, <c>"inverted"</c>, <c>"master"</c> or all twelve names with their slots.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(ColorMapJsonConverter))]
public sealed record ColorMapJson(JsonElement Value);

/// <summary>A part of a shape style: <c>{index, color?}</c> for line, fill and effect, <c>{collection, color?}</c> for the font, or <see langword="null"/> to reset it.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(StylePartJsonConverter))]
public sealed record StylePartJson(JsonElement Value);

internal abstract class JsonValueConverter<T> : JsonConverter<T>
    where T : class
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return Wrap(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        Unwrap(value).WriteTo(writer);
    }

    protected abstract T Wrap(JsonElement value);

    protected abstract JsonElement Unwrap(T value);
}

internal sealed class ThemeVariantJsonConverter : JsonValueConverter<ThemeVariantJson>
{
    protected override ThemeVariantJson Wrap(JsonElement value)
    {
        return new ThemeVariantJson(value);
    }

    protected override JsonElement Unwrap(ThemeVariantJson value)
    {
        return value.Value;
    }
}

internal sealed class ThemeColorsJsonConverter : JsonValueConverter<ThemeColorsJson>
{
    protected override ThemeColorsJson Wrap(JsonElement value)
    {
        return new ThemeColorsJson(value);
    }

    protected override JsonElement Unwrap(ThemeColorsJson value)
    {
        return value.Value;
    }
}

internal sealed class ThemeOverrideFontsJsonConverter : JsonValueConverter<ThemeOverrideFontsJson>
{
    protected override ThemeOverrideFontsJson Wrap(JsonElement value)
    {
        return new ThemeOverrideFontsJson(value);
    }

    protected override JsonElement Unwrap(ThemeOverrideFontsJson value)
    {
        return value.Value;
    }
}

internal sealed class ThemeStyleValueJsonConverter : JsonValueConverter<ThemeStyleValueJson>
{
    protected override ThemeStyleValueJson Wrap(JsonElement value)
    {
        return new ThemeStyleValueJson(value);
    }

    protected override JsonElement Unwrap(ThemeStyleValueJson value)
    {
        return value.Value;
    }
}

internal sealed class ColorMapJsonConverter : JsonValueConverter<ColorMapJson>
{
    protected override ColorMapJson Wrap(JsonElement value)
    {
        return new ColorMapJson(value);
    }

    protected override JsonElement Unwrap(ColorMapJson value)
    {
        return value.Value;
    }
}

// A JSON null is a value of its own here (it resets the part), so the converter takes it instead of the serializer.
internal sealed class StylePartJsonConverter : JsonValueConverter<StylePartJson>
{
    public override bool HandleNull => true;

    protected override StylePartJson Wrap(JsonElement value)
    {
        return new StylePartJson(value);
    }

    protected override JsonElement Unwrap(StylePartJson value)
    {
        return value.Value;
    }
}
