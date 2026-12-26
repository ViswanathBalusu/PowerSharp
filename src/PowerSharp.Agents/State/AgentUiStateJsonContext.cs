// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// The JSON contracts of the shared state (SR-AGT-010): camelCase in the order of the types, refs in canonical form, times in UTC. A member without a value is written
/// as null, but left out in the items of a list.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    RespectNullableAnnotations = true,
    Converters =
    [
        typeof(UtcTimeConverter), typeof(StateNameConverter<RunState>), typeof(StateNameConverter<ChangeChannel>), typeof(StateNameConverter<InteractionKind>),
        typeof(StateNameConverter<PlanStepStatus>), typeof(StateNameConverter<DiagnosticSeverity>),
    ])]
[JsonSerializable(typeof(AgentUiState))]
[JsonSerializable(typeof(ClientState))]
internal sealed partial class AgentUiStateJsonContext : JsonSerializerContext;

/// <summary>Writes the shared state, and says what its schemas have beyond the types.</summary>
internal static class AgentUiStateJson
{
    /// <summary>The names of the published schemas.</summary>
    internal const string StateSchemaName = "agent-ui-state";

    internal const string ClientSchemaName = "agent-client-state";

    /// <summary>
    /// Gets the encoder of the state and its patches. The letters of every script stay as they are, which keeps the document small; what is special in HTML, control
    /// characters and the marks that turn the direction of text are escaped.
    /// </summary>
    internal static JavaScriptEncoder Encoder { get; } = CreateEncoder();

    // After the encoder, which it uses.
    private static Lazy<JsonTypeInfo<AgentUiState>> State { get; } = new(CreateOutput);

    internal static byte[] ToUtf8Json(AgentUiState state)
    {
        return JsonSerializer.SerializeToUtf8Bytes(state, State.Value);
    }

    internal static string ToJson(AgentUiState state)
    {
        return Encoding.UTF8.GetString(ToUtf8Json(state));
    }

    /// <summary>Adds what the schemas say beyond the types.</summary>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        const string Count = """{ "minimum": 0 }""";
        const string Time = """{ "type": "string", "format": "date-time" }""";
        const string Nullable = """{ "type": [ "string", "null" ], "description": "PSA4114 when the deck could not be saved." }""";
        SchemaConstraint[] added =
        [
            new(typeof(AgentUiState), null, """{ "required": [ "schemaVersion", "seq", "workspace", "slides", "run", "interactions", "lint", "artifacts", "plan", "focus" ] }"""),
            new(typeof(WorkspaceSummary), null, """{ "required": [ "id", "title", "version", "etag", "slideSize", "canUndo", "canRedo", "saved", "error" ] }"""),
            new(typeof(SlideDimensions), null, """{ "required": [ "widthEmu", "heightEmu" ] }"""),
            new(typeof(SlideSummary), null, """{ "required": [ "ref", "index", "hidden", "rev", "lint" ] }"""),
            new(typeof(LintCounts), null, """{ "required": [ "error", "warning", "info" ] }"""),
            new(typeof(LintSummary), null, """{ "required": [ "counts", "truncated", "top" ] }"""),
            new(typeof(LintEntry), null, """{ "required": [ "code", "severity", "ref", "message" ] }"""),
            new(typeof(RunSummary), null, """{ "required": [ "id", "threadId", "state", "channel", "startedAt", "usage", "versions" ] }"""),
            new(typeof(RunUsage), null, """{ "required": [ "modelCalls", "toolCalls", "inputTokens", "outputTokens" ] }"""),
            new(typeof(InteractionSummary), null, """{ "required": [ "id", "kind", "title", "expiresAt" ] }"""),
            new(typeof(ArtifactSummary), null, """{ "required": [ "id", "name", "mediaType", "size" ] }"""),
            new(typeof(PlanSummary), null, """{ "required": [ "steps" ] }"""),
            new(typeof(PlanStep), null, """{ "required": [ "text", "status" ] }"""),
            new(typeof(StateFocus), null, """{ "required": [ "slide", "refs" ] }"""),
            new(typeof(AgentUiState), "schemaVersion", """{ "const": 1 }"""),
            new(typeof(AgentUiState), "seq", """{ "minimum": 0, "description": "The number of the state. It increases by one with every update." }"""),
            new(typeof(WorkspaceSummary), "error", Nullable),
            new(typeof(WorkspaceSummary), "version", Count),
            new(typeof(SlideDimensions), "widthEmu", """{ "minimum": 1 }"""),
            new(typeof(SlideDimensions), "heightEmu", """{ "minimum": 1 }"""),
            new(typeof(SlideSummary), "index", """{ "minimum": 1, "description": "The place of the slide in the deck, from 1." }"""),
            new(typeof(SlideSummary), "title", """{ "type": "string", "description": "Text of the deck. It is missing when the slide has no title." }"""),
            new(typeof(SlideSummary), "layout", """{ "type": "string" }"""),
            new(typeof(SlideSummary), "rev", """{ "minimum": 0, "description": "The version of the deck at the last change that affected the slide." }"""),
            new(typeof(LintCounts), "error", Count),
            new(typeof(LintCounts), "warning", Count),
            new(typeof(LintCounts), "info", Count),
            new(typeof(LintEntry), "code", """{ "pattern": "^PSL[0-9]{4}$" }"""),
            new(typeof(RunSummary), "startedAt", Time),
            new(typeof(RunUsage), "modelCalls", Count),
            new(typeof(RunUsage), "toolCalls", Count),
            new(typeof(RunUsage), "inputTokens", Count),
            new(typeof(RunUsage), "outputTokens", Count),
            new(typeof(RunUsage), "durationMs", """{ "type": "integer", "minimum": 0, "description": "How long the run took, without the time in which it waited for a person. It is missing while the run is not over." }"""),
            new(typeof(InteractionSummary), "expiresAt", Time),
            new(typeof(InteractionSummary), "toolCallId", """{ "type": "string" }"""),
            new(typeof(ArtifactSummary), "size", Count),
            new(typeof(ArtifactSummary), "version", """{ "type": "integer", "minimum": 0 }"""),
            new(typeof(PlanSummary), "steps", """{ "maxItems": 12 }"""),
            new(typeof(StateFocus), "refs", """{ "maxItems": 20 }"""),
            new(typeof(ClientState), "selection", """{ "maxItems": 100 }"""),
            new(typeof(ClientView), "zoom", """{ "exclusiveMinimum": 0, "maximum": 100 }"""),
        ];
        return constraints.Combine(SchemaConstraints.Create(null, added));
    }

    private static JsonTypeInfo<AgentUiState> CreateOutput()
    {
        var options = new JsonSerializerOptions(AgentUiStateJsonContext.Default.Options) { Encoder = Encoder };
        options.MakeReadOnly();
        return (JsonTypeInfo<AgentUiState>)options.GetTypeInfo(typeof(AgentUiState));
    }

    private static JavaScriptEncoder CreateEncoder()
    {
        var settings = new TextEncoderSettings(UnicodeRanges.All);
        settings.ForbidCharacters('\u061C', '\u200E', '\u200F');
        settings.ForbidRange(new UnicodeRange(0x202A, 5));
        settings.ForbidRange(new UnicodeRange(0x2066, 4));
        return JavaScriptEncoder.Create(settings);
    }
}

/// <summary>The names of enumeration values in the state and in origin tags: camelCase, except that a channel is in lowercase letters, as in <c>agui</c>.</summary>
internal static class StateNames
{
    internal static string Of<T>(T value)
        where T : struct, Enum
    {
        string name = value.ToString();
        return typeof(T) == typeof(ChangeChannel) ? name.ToLowerInvariant() : JsonNamingPolicy.CamelCase.ConvertName(name);
    }
}

/// <summary>Writes and reads the names of <see cref="StateNames"/>.</summary>
internal sealed class StateNameConverter<T>() : JsonStringEnumConverter<T>(typeof(T) == typeof(ChangeChannel) ? LowerCase.Instance : JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    where T : struct, Enum
{
    private sealed class LowerCase : JsonNamingPolicy
    {
        internal static LowerCase Instance { get; } = new();

        public override string ConvertName(string name)
        {
            return name.ToLowerInvariant();
        }
    }
}
