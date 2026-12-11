// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Ai.TestKit;

// The JSON shape of a chat recording (tests/PowerSharp.Ai.TestKit/Recordings/RecordingFormat.md, T39.16.04). The classes are the
// deserialization targets of RecordingJsonContext; RecordingReader validates them and turns them into a ChatScript. Property
// names are camelCase in the file, unknown properties are rejected so that a typo in a recording fails loudly.
internal sealed class RecordingDocument
{
    public string? Format { get; set; }

    public int? Version { get; set; }

    public string? Name { get; set; }

    public string? Description { get; set; }

    public RecordingModel? Model { get; set; }

    public List<RecordingTurn>? Turns { get; set; }
}

internal sealed class RecordingModel
{
    public string? Provider { get; set; }

    public string? Id { get; set; }

    public string? RecordedAt { get; set; }
}

internal sealed class RecordingTurn
{
    public string? Name { get; set; }

    public RecordingRequest? Request { get; set; }

    public RecordingResponse? Response { get; set; }

    public RecordingFailure? Failure { get; set; }
}

internal sealed class RecordingRequest
{
    public bool? Streaming { get; set; }

    public int? MessageCount { get; set; }

    public List<string>? Roles { get; set; }

    public RecordingMessageCheck? LastMessage { get; set; }

    public string? LastMessageContains { get; set; }

    public List<string>? Tools { get; set; }

    public List<string>? ToolsInclude { get; set; }

    public bool? NoTools { get; set; }

    public string? ResponseFormat { get; set; }

    public string? SchemaName { get; set; }

    public string? ModelId { get; set; }
}

internal sealed class RecordingMessageCheck
{
    public string? Role { get; set; }

    public string? Text { get; set; }
}

internal sealed class RecordingResponse
{
    public string? Text { get; set; }

    public List<RecordingMessage>? Messages { get; set; }

    public List<string>? Chunks { get; set; }

    public string? FinishReason { get; set; }

    public RecordingUsage? Usage { get; set; }
}

internal sealed class RecordingMessage
{
    public string? Role { get; set; }

    public string? Text { get; set; }

    public List<RecordingContent>? Contents { get; set; }
}

internal sealed class RecordingContent
{
    public string? Type { get; set; }

    public string? Text { get; set; }

    public string? CallId { get; set; }

    public string? Name { get; set; }

    public Dictionary<string, JsonElement>? Arguments { get; set; }
}

internal sealed class RecordingUsage
{
    public long? InputTokens { get; set; }

    public long? OutputTokens { get; set; }

    public long? TotalTokens { get; set; }
}

internal sealed class RecordingFailure
{
    public string? Kind { get; set; }

    public string? Message { get; set; }

    public int? AfterChunks { get; set; }
}
