// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Agents.A2A;

/// <summary>The states of a task, as ProtoJSON writes them.</summary>
internal static class TaskStates
{
    internal const string Submitted = "TASK_STATE_SUBMITTED";
    internal const string Working = "TASK_STATE_WORKING";
    internal const string InputRequired = "TASK_STATE_INPUT_REQUIRED";
    internal const string Completed = "TASK_STATE_COMPLETED";
    internal const string Failed = "TASK_STATE_FAILED";
    internal const string Canceled = "TASK_STATE_CANCELED";
    internal const string Rejected = "TASK_STATE_REJECTED";
    internal const string AuthRequired = "TASK_STATE_AUTH_REQUIRED";
    internal const string Unspecified = "TASK_STATE_UNSPECIFIED";

    internal static bool IsKnown(string state)
    {
        return state is Submitted or Working or InputRequired or Completed or Failed or Canceled or Rejected or AuthRequired or Unspecified;
    }

    internal static bool IsTerminal(string state)
    {
        return state is Completed or Failed or Canceled or Rejected;
    }
}

/// <summary>A part of a message or an artifact. Exactly one of the first four members is there.</summary>
internal sealed record WirePart
{
    public string? Text { get; init; }

    public byte[]? Raw { get; init; }

    public string? Url { get; init; }

    public JsonElement? Data { get; init; }

    public string? Filename { get; init; }

    public string? MediaType { get; init; }

    public JsonElement? Metadata { get; init; }
}

/// <summary>A message of a person or of the agent.</summary>
internal sealed record WireMessage(string MessageId, string ContextId, string TaskId, string Role, IReadOnlyList<WirePart> Parts)
{
    internal const string User = "ROLE_USER";
    internal const string Agent = "ROLE_AGENT";

    public JsonElement? Metadata { get; init; }
}

/// <summary>Where a task is.</summary>
internal sealed record WireStatus(string State, string Timestamp)
{
    public WireMessage? Message { get; init; }
}

/// <summary>A file that a task has made.</summary>
internal sealed record WireArtifact(string ArtifactId, string Name, string Description, IReadOnlyList<WirePart> Parts);

/// <summary>A task.</summary>
internal sealed record WireTask(string Id, string ContextId, WireStatus Status)
{
    public IReadOnlyList<WireArtifact>? Artifacts { get; init; }

    public IReadOnlyList<WireMessage>? History { get; init; }

    public JsonElement? Metadata { get; init; }
}

/// <summary>The answer to a message.</summary>
internal sealed record WireSendResponse(WireTask Task);

/// <summary>A page of tasks.</summary>
internal sealed record WireTaskPage(IReadOnlyList<WireTask> Tasks, string NextPageToken, int PageSize, int TotalSize);

/// <summary>A new status of a task.</summary>
internal sealed record WireStatusUpdate(string TaskId, string ContextId, WireStatus Status);

/// <summary>A new artifact of a task.</summary>
internal sealed record WireArtifactUpdate(string TaskId, string ContextId, WireArtifact Artifact, bool Append, bool LastChunk);

/// <summary>An event of a stream. Exactly one member is there.</summary>
internal sealed record WireStreamResponse
{
    public WireTask? Task { get; init; }

    public WireStatusUpdate? StatusUpdate { get; init; }

    public WireArtifactUpdate? ArtifactUpdate { get; init; }
}

/// <summary>A detail of an error.</summary>
internal sealed record WireErrorDetail([property: JsonPropertyName("@type")] string Type)
{
    public string? Reason { get; init; }

    public string? Domain { get; init; }

    public IReadOnlyDictionary<string, string>? Metadata { get; init; }

    public IReadOnlyList<WireFieldViolation>? FieldViolations { get; init; }
}

/// <summary>What is wrong with a member of a request.</summary>
internal sealed record WireFieldViolation(string Field, string Description);

/// <summary>The body of an HTTP error.</summary>
internal sealed record WireHttpError(WireHttpStatus Error);

/// <summary>An HTTP error (A2A 1.0 section 11.6).</summary>
internal sealed record WireHttpStatus(int Code, string Status, string Message, IReadOnlyList<WireErrorDetail> Details);

/// <summary>An error of JSON-RPC.</summary>
internal sealed record WireRpcError(int Code, string Message)
{
    public IReadOnlyList<WireErrorDetail>? Data { get; init; }
}
