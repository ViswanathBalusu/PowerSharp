// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>A volume as an operation gives it: a number from 0 to 1, or mute, low, medium or loud.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(MediaVolumeJsonConverter))]
public sealed record MediaVolumeJson(JsonElement Value);

/// <summary>A number of slides as an operation gives it: 1 or more, or the string all.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(SlideCountJsonConverter))]
public sealed record SlideCountJson(JsonElement Value);

/// <summary>A caption track as an operation names it: its index from 0, or its label.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(CaptionSelectorJsonConverter))]
public sealed record CaptionSelectorJson(JsonElement Value);

internal sealed class MediaVolumeJsonConverter : JsonConverter<MediaVolumeJson>
{
    public override MediaVolumeJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new MediaVolumeJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, MediaVolumeJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

internal sealed class SlideCountJsonConverter : JsonConverter<SlideCountJson>
{
    public override SlideCountJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new SlideCountJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, SlideCountJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

internal sealed class CaptionSelectorJsonConverter : JsonConverter<CaptionSelectorJson>
{
    public override CaptionSelectorJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new CaptionSelectorJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, CaptionSelectorJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}
