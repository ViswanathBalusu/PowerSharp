// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PowerSharp.Agents;

/// <summary>The JSON contracts of the questions to a person (FR-AGT-003): camelCase, times in ISO 8601 with <c>Z</c>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    Converters =
    [
        typeof(UtcTimeConverter), typeof(StateNameConverter<InteractionKind>), typeof(StateNameConverter<SlideChangeKind>), typeof(StateNameConverter<InputFieldType>),
    ])]
[JsonSerializable(typeof(Interaction))]
internal sealed partial class InteractionJsonContext : JsonSerializerContext;

/// <summary>Writes the questions to a person.</summary>
internal static class InteractionJson
{
    /// <summary>How deep the JSON may nest: an outline and the arguments of a tool are in it as the model wrote them, which can be deeper than the default allows.</summary>
    internal const int MaxDepth = 1_000;

    private static readonly Lazy<JsonTypeInfo<Interaction>> s_contract = new(static () => Create(false));

    /// <summary>Gets the contract for the export of its schema, which says what every question has. Nothing is written with it.</summary>
    internal static JsonTypeInfo<Interaction> SchemaContract => Create(true);

    internal static string ToJson(Interaction interaction)
    {
        return Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(interaction, s_contract.Value));
    }

    private static JsonTypeInfo<Interaction> Create(bool isForSchema)
    {
        // The words of an agent are escaped as text of a deck is in the shared state.
        var options = new JsonSerializerOptions(InteractionJsonContext.Default.Options) { Encoder = AgentUiStateJson.Encoder, MaxDepth = MaxDepth };
        if (isForSchema)
        {
            options.RespectNullableAnnotations = true;
            options.RespectRequiredConstructorParameters = true;
        }

        options.MakeReadOnly();
        return (JsonTypeInfo<Interaction>)options.GetTypeInfo(typeof(Interaction));
    }
}
