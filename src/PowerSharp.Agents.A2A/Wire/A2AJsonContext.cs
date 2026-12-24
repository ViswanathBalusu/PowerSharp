// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PowerSharp.Agents.A2A;

/// <summary>The JSON contracts of what the door writes: camelCase, and no member that is null.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(WireSendResponse))]
[JsonSerializable(typeof(WireTask))]
[JsonSerializable(typeof(WireTaskPage))]
[JsonSerializable(typeof(WireStreamResponse))]
[JsonSerializable(typeof(WireHttpError))]
[JsonSerializable(typeof(WireRpcError))]
[JsonSerializable(typeof(WireAgentCard))]
internal sealed partial class A2AJsonContext : JsonSerializerContext;

/// <summary>Writes the answers of the door.</summary>
internal static class A2AJson
{
    // The arguments of a tool are in a question as the model wrote them, and can nest deeper than the default allows.
    private const int MaxDepth = 1_024;

    // Nothing here is put into HTML, so the letters of every script stay as they are. Line ends are escaped in any case, which the event stream depends on.
    private static readonly JavaScriptEncoder s_encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
    private static readonly JsonSerializerOptions s_options = CreateOptions();
    private static readonly JsonWriterOptions s_writer = new() { Encoder = s_encoder, MaxDepth = MaxDepth, SkipValidation = true };

    /// <summary>Writes a value that <see cref="A2AJsonContext"/> knows.</summary>
    internal static byte[] Write<T>(T value)
    {
        return JsonSerializer.SerializeToUtf8Bytes(value, (JsonTypeInfo<T>)s_options.GetTypeInfo(typeof(T)));
    }

    /// <summary>Puts an answer into the envelope of JSON-RPC.</summary>
    /// <param name="id">The ID of the request, or <see langword="null"/> when it could not be read.</param>
    /// <param name="member"><c>result</c> or <c>error</c>.</param>
    /// <param name="json">The answer.</param>
    internal static byte[] Envelop(JsonElement? id, string member, ReadOnlySpan<byte> json)
    {
        var buffer = new ArrayBufferWriter<byte>(json.Length + 64);
        using var writer = new Utf8JsonWriter(buffer, s_writer);
        writer.WriteStartObject();
        writer.WriteString("jsonrpc"u8, "2.0"u8);
        writer.WritePropertyName("id"u8);
        if (id is { } known)
        {
            known.WriteTo(writer);
        }
        else
        {
            writer.WriteNullValue();
        }

        writer.WritePropertyName(member);
        writer.WriteRawValue(json, skipInputValidation: true);
        writer.WriteEndObject();
        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Writes a time as ProtoJSON does, in UTC with milliseconds.</summary>
    internal static string Write(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(A2AJsonContext.Default.Options) { Encoder = s_encoder, MaxDepth = MaxDepth };
        options.MakeReadOnly();
        return options;
    }
}
