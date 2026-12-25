// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PowerSharp.Agents;

/// <summary>
/// A message of a thread as the server keeps it (FR-AGT-024): a <see cref="UserMessage"/>, an <see cref="AssistantMessage"/>, a <see cref="ToolResultMessage"/>
/// or an <see cref="InteractionMessage"/>. Only the host adds messages; what a client sends as history never becomes one (spec 41 section 6.2).
/// </summary>
/// <param name="Id">The ID, unique in the thread. A client may have chosen the ID of a user message.</param>
/// <param name="CreatedAt">When the message was added.</param>
/// <param name="RunId">The run that the message belongs to, or <see langword="null"/>.</param>
[ModelHierarchy]
[JsonPolymorphic(TypeDiscriminatorPropertyName = "role")]
[JsonDerivedType(typeof(UserMessage), "user")]
[JsonDerivedType(typeof(AssistantMessage), "assistant")]
[JsonDerivedType(typeof(ToolResultMessage), "tool")]
[JsonDerivedType(typeof(InteractionMessage), "interaction")]
public abstract record ThreadMessage(string Id, DateTimeOffset CreatedAt, string? RunId)
{
    /// <summary>Gets whether a person went back to a point before this message: it is kept for the record, and the model does not see it any more.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsDetached { get; init; }
}

/// <summary>What a person said.</summary>
/// <param name="Id">The ID.</param>
/// <param name="CreatedAt">When the message was added.</param>
/// <param name="RunId">The run that it started, or <see langword="null"/>.</param>
/// <param name="Text">The text.</param>
/// <param name="Uploads">The IDs of the uploaded files that belong to it.</param>
public sealed record UserMessage(string Id, DateTimeOffset CreatedAt, string? RunId, string Text, IReadOnlyList<string> Uploads)
    : ThreadMessage(Id, CreatedAt, RunId);

/// <summary>What the model said, and the tools that it called.</summary>
/// <param name="Id">The ID.</param>
/// <param name="CreatedAt">When the message was added.</param>
/// <param name="RunId">The run.</param>
/// <param name="Text">The text, which can be empty.</param>
/// <param name="ToolCalls">The calls, in the order of the model.</param>
public sealed record AssistantMessage(string Id, DateTimeOffset CreatedAt, string? RunId, string Text, IReadOnlyList<ThreadToolCall> ToolCalls)
    : ThreadMessage(Id, CreatedAt, RunId);

/// <summary>A call of a tool by the model.</summary>
/// <param name="Id">The ID of the call, which the model or its client made.</param>
/// <param name="Name">The name of the tool.</param>
/// <param name="Arguments">The arguments as JSON text.</param>
public sealed record ThreadToolCall(string Id, string Name, string Arguments)
{
    /// <summary>Gets whether the host handed the call to the client, which executes it and gives the result (FR-AGT-107).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsClientCall { get; init; }
}

/// <summary>What a tool answered.</summary>
/// <param name="Id">The ID.</param>
/// <param name="CreatedAt">When the message was added.</param>
/// <param name="RunId">The run.</param>
/// <param name="ToolCallId">The call that it answers.</param>
/// <param name="Result">The result as text, for a PowerSharp tool as compact JSON.</param>
/// <param name="IsError">Whether the call failed.</param>
public sealed record ToolResultMessage(string Id, DateTimeOffset CreatedAt, string? RunId, string ToolCallId, string Result, bool IsError = false)
    : ThreadMessage(Id, CreatedAt, RunId);

/// <summary>What the host asked a person, and how that ended.</summary>
/// <param name="Id">The ID.</param>
/// <param name="CreatedAt">When the message was added.</param>
/// <param name="RunId">The run.</param>
/// <param name="InteractionId">The ID of the interaction.</param>
/// <param name="Kind">What was asked.</param>
/// <param name="Title">The title of the question.</param>
/// <param name="Status">How it ended.</param>
/// <param name="Response">The answer as JSON text, or <see langword="null"/>.</param>
public sealed record InteractionMessage(
    string Id,
    DateTimeOffset CreatedAt,
    string? RunId,
    string InteractionId,
    InteractionKind Kind,
    string Title,
    InteractionStatus Status,
    string? Response = null)
    : ThreadMessage(Id, CreatedAt, RunId)
{
    /// <summary>Gets the call that the question was about, or <see langword="null"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolCallId { get; init; }

    /// <summary>Gets the ID of the principal who answered, or <see langword="null"/> when nobody did.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AnsweredBy { get; init; }

    /// <summary>Gets whether the question was closed because its time was over.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsExpired { get; init; }
}
