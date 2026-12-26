// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PowerSharp.Agents.AgUi;

/// <summary>The JSON contracts of what the adapter writes: camelCase, and no member that is null.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(AgUiEvent))]
[JsonSerializable(typeof(ClientState))]
[JsonSerializable(typeof(ProblemDocument))]
[JsonSerializable(typeof(CapabilitiesDocument))]
internal sealed partial class AgUiJsonContext : JsonSerializerContext;

/// <summary>Writes events and problem documents.</summary>
internal static class AgUiJson
{
    // The arguments of a tool are in a question as the model wrote them, and can nest deeper than the default allows.
    private const int MaxDepth = 1_024;

    private static readonly Lazy<JsonSerializerOptions> s_options = new(CreateOptions);

    private static JsonTypeInfo<AgUiEvent> Event => (JsonTypeInfo<AgUiEvent>)s_options.Value.GetTypeInfo(typeof(AgUiEvent));

    private static JsonTypeInfo<ClientState> Client => (JsonTypeInfo<ClientState>)s_options.Value.GetTypeInfo(typeof(ClientState));

    private static JsonTypeInfo<ProblemDocument> Problem => (JsonTypeInfo<ProblemDocument>)s_options.Value.GetTypeInfo(typeof(ProblemDocument));

    private static JsonTypeInfo<CapabilitiesDocument> Capabilities => (JsonTypeInfo<CapabilitiesDocument>)s_options.Value.GetTypeInfo(typeof(CapabilitiesDocument));

    internal static byte[] Write(AgUiEvent item)
    {
        return JsonSerializer.SerializeToUtf8Bytes(item, Event);
    }

    internal static byte[] Write(ClientState client)
    {
        return JsonSerializer.SerializeToUtf8Bytes(client, Client);
    }

    internal static byte[] Write(ProblemDocument problem)
    {
        return JsonSerializer.SerializeToUtf8Bytes(problem, Problem);
    }

    internal static byte[] Write(CapabilitiesDocument document)
    {
        return JsonSerializer.SerializeToUtf8Bytes(document, Capabilities);
    }

    // Nothing here is put into HTML, so the letters of every script stay as they are. Line ends are escaped in any case, which the event stream depends on.
    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(AgUiJsonContext.Default.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, MaxDepth = MaxDepth };
        options.MakeReadOnly();
        return options;
    }
}

/// <summary>Writes JSON of the host.</summary>
internal sealed class RawJsonConverter : JsonConverter<RawJson>
{
    public override RawJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new NotSupportedException("The adapter only writes this.");
    }

    public override void Write(Utf8JsonWriter writer, RawJson value, JsonSerializerOptions options)
    {
        writer.WriteRawValue(value.Utf8.Span, skipInputValidation: true);
    }
}

/// <summary>Writes the content of a message. With files it is an array of parts, and each file is named by its ID in the workspace.</summary>
internal sealed class MessageContentConverter : JsonConverter<MessageContent>
{
    public override MessageContent Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new NotSupportedException("The adapter only writes this.");
    }

    public override void Write(Utf8JsonWriter writer, MessageContent value, JsonSerializerOptions options)
    {
        if (value.Uploads.Count == 0)
        {
            writer.WriteStringValue(value.Text);
            return;
        }

        writer.WriteStartArray();
        if (value.Text.Length > 0)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "text"u8);
            writer.WriteString("text"u8, value.Text);
            writer.WriteEndObject();
        }

        foreach (string upload in value.Uploads)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "document"u8);
            writer.WriteStartObject("source"u8);
            writer.WriteString("type"u8, "file"u8);
            writer.WriteString("value"u8, upload);
            writer.WriteString("provider"u8, RunAgentInputReader.PowerSharp);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}
