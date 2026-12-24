// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PowerSharp.Agents.A2A;

/// <summary>What a part of a message is.</summary>
internal enum PartKind
{
    Text,
    Raw,
    Url,
    Data,
}

/// <summary>A part of a message of a client.</summary>
/// <param name="Kind">Which member it has.</param>
/// <param name="Value">The value of that member.</param>
/// <param name="Field">Where it is in the request.</param>
/// <param name="MediaType">What the client says it is, or <see langword="null"/>.</param>
/// <param name="Filename">Its name, or <see langword="null"/>.</param>
internal sealed record InputPart(PartKind Kind, JsonElement Value, string Field, string? MediaType, string? Filename);

/// <summary>A message of a client. Of its metadata only the workspace counts; the rest is data that nobody has checked.</summary>
internal sealed record InputMessage(string MessageId, string? ContextId, string? TaskId, IReadOnlyList<InputPart> Parts, IReadOnlyList<string> ReferenceTaskIds, string? WorkspaceId);

/// <summary>The request of <c>SendMessage</c> and <c>SendStreamingMessage</c>.</summary>
/// <param name="Message">The message.</param>
/// <param name="AcceptedOutputModes">The media types that the client takes, or an empty list for all.</param>
/// <param name="HistoryLength">How many messages the answer has at most, or <see langword="null"/>.</param>
/// <param name="ReturnImmediately">Whether the answer does not wait for the task.</param>
internal sealed record SendMessageRequest(InputMessage Message, IReadOnlyList<string> AcceptedOutputModes, int? HistoryLength, bool ReturnImmediately);

/// <summary>The request of an operation on one task.</summary>
internal sealed record TaskRequest(string Id, int? HistoryLength);

/// <summary>The request of <c>ListTasks</c>.</summary>
internal sealed record ListTasksRequest
{
    internal const int DefaultPageSize = 50;
    internal const int MaxPageSize = 100;

    internal string? ContextId { get; init; }

    internal string? State { get; init; }

    internal int PageSize { get; init; } = DefaultPageSize;

    internal string? PageToken { get; init; }

    internal int? HistoryLength { get; init; }

    internal DateTimeOffset? ChangedSince { get; init; }

    internal bool IncludeArtifacts { get; init; }
}
