// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Media;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>The sound of an effect or a transition.</summary>
public sealed record AnimationSoundJson
{
    /// <summary>Gets the ID of a blob of the presentation that holds the audio.</summary>
    public string? Blob { get; init; }

    /// <summary>Gets the audio as a data URI.</summary>
    public string? DataUri { get; init; }

    /// <summary>Gets the path of the audio, which the resolver of the caller reads.</summary>
    public string? Path { get; init; }

    /// <summary>Gets the name of a built-in sound, which is refused because its audio is not at hand.</summary>
    public string? BuiltInName { get; init; }

    /// <summary>Gets the name of the sound.</summary>
    public string? Name { get; init; }

    /// <summary>Gets whether a transition sound repeats until the next sound.</summary>
    public bool? Loop { get; init; }

    /// <summary>Gets whether the sound that plays stops.</summary>
    public bool? StopPrevious { get; init; }

    /// <summary>Gets whether a transition has no sound.</summary>
    public bool? None { get; init; }

    [JsonIgnore]
    internal MediaSourceSpecJson? Source { get; set; }
}

/// <summary>What happens to the target after its effect.</summary>
public sealed record AfterAnimationJson
{
    /// <summary>Gets <c>none</c>, <c>dim</c>, <c>hideAfter</c> or <c>hideOnNextClick</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the color that <c>dim</c> changes to.</summary>
    public ColorValueJson? Color { get; init; }
}

/// <summary>The <c>effect</c> of <c>setAnimation</c>: a preset name or alias, or <c>{ class, presetId, subtype }</c>.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(EffectValueJsonConverter))]
public sealed record EffectValueJson(JsonElement Value);

/// <summary>The <c>options</c> of <c>setTransition</c>: the members of the option family of the kind.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(TransitionOptionsJsonConverter))]
public sealed record TransitionOptionsJson(JsonElement Value);

internal sealed class EffectValueJsonConverter : JsonConverter<EffectValueJson>
{
    public override EffectValueJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new EffectValueJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, EffectValueJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

internal sealed class TransitionOptionsJsonConverter : JsonConverter<TransitionOptionsJson>
{
    public override TransitionOptionsJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new TransitionOptionsJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, TransitionOptionsJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}
