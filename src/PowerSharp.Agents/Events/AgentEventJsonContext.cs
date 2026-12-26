// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// The JSON contracts of the events of a run (IR-AGT-003): <c>type</c> first, then the number, the run and the time, then the members of the event in camelCase. They
/// are written only; no client sends an event.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    Converters =
    [
        typeof(UtcTimeConverter), typeof(StatePatchConverter), typeof(StateNameConverter<RunState>), typeof(StateNameConverter<RunOutcome>),
        typeof(StateNameConverter<ChangeChannel>), typeof(StateNameConverter<InteractionKind>), typeof(StateNameConverter<InteractionStatus>),
        typeof(StateNameConverter<SlideChangeKind>), typeof(StateNameConverter<InputFieldType>),
        typeof(StateNameConverter<PlanStepStatus>), typeof(StateNameConverter<DiagnosticSeverity>),
    ])]
[JsonSerializable(typeof(AgentEvent))]
internal sealed partial class AgentEventJsonContext : JsonSerializerContext
{
    /// <summary>Writes a patch as the array that it is.</summary>
    internal sealed class StatePatchConverter : JsonConverter<StatePatch>
    {
        public override StatePatch Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotSupportedException("The events of a run are not read.");
        }

        public override void Write(Utf8JsonWriter writer, StatePatch value, JsonSerializerOptions options)
        {
            writer.WriteRawValue(value.Utf8Json.Span, skipInputValidation: true);
        }
    }
}

/// <summary>Writes the events of a run.</summary>
internal static class AgentEventJson
{
    private static readonly Lazy<JsonTypeInfo<AgentEvent>> s_event = new(CreateOutput);

    internal static string ToJson(AgentEvent item)
    {
        return Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(item, s_event.Value));
    }

    private static JsonTypeInfo<AgentEvent> CreateOutput()
    {
        // The state and its patches are written as they are for the subscribers of a workspace.
        var options = new JsonSerializerOptions(AgentEventJsonContext.Default.Options) { Encoder = AgentUiStateJson.Encoder, MaxDepth = InteractionJson.MaxDepth };
        options.MakeReadOnly();
        return (JsonTypeInfo<AgentEvent>)options.GetTypeInfo(typeof(AgentEvent));
    }
}
