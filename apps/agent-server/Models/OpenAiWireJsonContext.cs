// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentServer.Models;

internal sealed record WireRequest(string Model, IReadOnlyList<WireMessage> Messages)
{
    public bool Stream { get; init; } = true;

    public WireStreamOptions StreamOptions { get; init; } = new(IncludeUsage: true);

    public IReadOnlyList<WireTool>? Tools { get; init; }

    public string? ToolChoice { get; init; }

    public float? Temperature { get; init; }

    public float? TopP { get; init; }

    public int? MaxTokens { get; init; }

    public IReadOnlyList<string>? Stop { get; init; }
}

internal sealed record WireStreamOptions(bool IncludeUsage);

/// <param name="Role">Who speaks.</param>
/// <param name="Content">A text, or a list of parts.</param>
internal sealed record WireMessage(string Role, JsonElement? Content)
{
    public IReadOnlyList<WireToolCall>? ToolCalls { get; init; }

    public string? ToolCallId { get; init; }
}

internal sealed record WirePart(string Type)
{
    public string? Text { get; init; }

    public WireImage? ImageUrl { get; init; }
}

internal sealed record WireImage(string Url);

internal sealed record WireTool(WireFunction Function)
{
    public string Type { get; init; } = "function";
}

internal sealed record WireFunction(string Name, string? Description, JsonElement Parameters);

internal sealed record WireToolCall(string Id, WireCalledFunction Function)
{
    public string Type { get; init; } = "function";
}

internal sealed record WireCalledFunction(string Name, string Arguments);

/// <summary>A piece of the answer. Services leave out what they do not have, or say null.</summary>
internal sealed record WireChunk
{
    public string? Id { get; init; }

    public string? Model { get; init; }

    public IReadOnlyList<WireChoice?>? Choices { get; init; }

    public WireUsage? Usage { get; init; }

    public JsonElement? Error { get; init; }
}

internal sealed record WireChoice
{
    public int Index { get; init; }

    public WireDelta? Delta { get; init; }

    public string? FinishReason { get; init; }
}

internal sealed record WireDelta
{
    public string? Content { get; init; }

    public IReadOnlyList<WireToolCallDelta?>? ToolCalls { get; init; }
}

internal sealed record WireToolCallDelta
{
    public int? Index { get; init; }

    public string? Id { get; init; }

    public WireFunctionDelta? Function { get; init; }
}

internal sealed record WireFunctionDelta
{
    public string? Name { get; init; }

    public string? Arguments { get; init; }
}

internal sealed record WireUsage
{
    public long? PromptTokens { get; init; }

    public long? CompletionTokens { get; init; }

    public long? TotalTokens { get; init; }
}

/// <summary>The OpenAI-compatible chat-completions format, as far as the agent needs it.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WireRequest))]
[JsonSerializable(typeof(WireChunk))]
[JsonSerializable(typeof(IReadOnlyList<WirePart>))]
[JsonSerializable(typeof(string))]
internal sealed partial class OpenAiWireJsonContext : JsonSerializerContext;
