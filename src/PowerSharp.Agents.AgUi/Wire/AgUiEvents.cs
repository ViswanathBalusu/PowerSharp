// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Agents.AgUi;

/// <summary>An event of AG-UI 1.0. There is a type for each that the adapter sends, and a member without a value is left out.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RunStartedEvent), "RUN_STARTED")]
[JsonDerivedType(typeof(RunFinishedEvent), "RUN_FINISHED")]
[JsonDerivedType(typeof(RunErrorEvent), "RUN_ERROR")]
[JsonDerivedType(typeof(StepStartedEvent), "STEP_STARTED")]
[JsonDerivedType(typeof(StepFinishedEvent), "STEP_FINISHED")]
[JsonDerivedType(typeof(TextMessageStartEvent), "TEXT_MESSAGE_START")]
[JsonDerivedType(typeof(TextMessageContentEvent), "TEXT_MESSAGE_CONTENT")]
[JsonDerivedType(typeof(TextMessageEndEvent), "TEXT_MESSAGE_END")]
[JsonDerivedType(typeof(ReasoningStartEvent), "REASONING_START")]
[JsonDerivedType(typeof(ReasoningMessageStartEvent), "REASONING_MESSAGE_START")]
[JsonDerivedType(typeof(ReasoningMessageContentEvent), "REASONING_MESSAGE_CONTENT")]
[JsonDerivedType(typeof(ReasoningMessageEndEvent), "REASONING_MESSAGE_END")]
[JsonDerivedType(typeof(ReasoningEndEvent), "REASONING_END")]
[JsonDerivedType(typeof(ToolCallStartEvent), "TOOL_CALL_START")]
[JsonDerivedType(typeof(ToolCallArgsEvent), "TOOL_CALL_ARGS")]
[JsonDerivedType(typeof(ToolCallEndEvent), "TOOL_CALL_END")]
[JsonDerivedType(typeof(ToolCallResultEvent), "TOOL_CALL_RESULT")]
[JsonDerivedType(typeof(StateSnapshotEvent), "STATE_SNAPSHOT")]
[JsonDerivedType(typeof(StateDeltaEvent), "STATE_DELTA")]
[JsonDerivedType(typeof(MessagesSnapshotEvent), "MESSAGES_SNAPSHOT")]
[JsonDerivedType(typeof(ActivitySnapshotEvent), "ACTIVITY_SNAPSHOT")]
[JsonDerivedType(typeof(CustomEvent), "CUSTOM")]
internal abstract record AgUiEvent;

internal sealed record RunStartedEvent(string ThreadId, string RunId, string ProtocolVersion) : AgUiEvent;

internal sealed record RunFinishedEvent(string ThreadId, string RunId, RunOutcomeValue Outcome, IReadOnlyList<TokenUsage>? Usage) : AgUiEvent;

internal sealed record RunErrorEvent(string Message, string Code, IReadOnlyList<TokenUsage>? Usage, EventMetadata? Metadata) : AgUiEvent;

internal sealed record StepStartedEvent(string StepName) : AgUiEvent;

internal sealed record StepFinishedEvent(string StepName) : AgUiEvent;

internal sealed record TextMessageStartEvent(string MessageId, string Role) : AgUiEvent;

internal sealed record TextMessageContentEvent(string MessageId, string Delta) : AgUiEvent;

internal sealed record TextMessageEndEvent(string MessageId) : AgUiEvent;

internal sealed record ReasoningStartEvent(string MessageId) : AgUiEvent;

internal sealed record ReasoningMessageStartEvent(string MessageId, string Role) : AgUiEvent;

internal sealed record ReasoningMessageContentEvent(string MessageId, string Delta) : AgUiEvent;

internal sealed record ReasoningMessageEndEvent(string MessageId) : AgUiEvent;

internal sealed record ReasoningEndEvent(string MessageId) : AgUiEvent;

internal sealed record ToolCallStartEvent(string ToolCallId, string ToolCallName, string ParentMessageId) : AgUiEvent;

internal sealed record ToolCallArgsEvent(string ToolCallId, string Delta) : AgUiEvent;

internal sealed record ToolCallEndEvent(string ToolCallId) : AgUiEvent;

internal sealed record ToolCallResultEvent(string MessageId, string ToolCallId, string Content, string Role, EventMetadata? Metadata) : AgUiEvent;

internal sealed record StateSnapshotEvent(RawJson Snapshot) : AgUiEvent;

internal sealed record StateDeltaEvent(RawJson Delta) : AgUiEvent;

internal sealed record MessagesSnapshotEvent(IReadOnlyList<SnapshotMessage> Messages) : AgUiEvent;

internal sealed record ActivitySnapshotEvent(string MessageId, string ActivityType, bool Replace, SurfaceContent Content) : AgUiEvent;

/// <summary>An A2UI surface in an activity (spec 41 section 6.6).</summary>
/// <param name="SurfaceId">The ID of the surface.</param>
/// <param name="InteractionId">The interrupt that it answers, or <see langword="null"/> for a report.</param>
/// <param name="Text">What it says, as plain text (FR-AGT-304).</param>
/// <param name="Messages">The A2UI messages.</param>
internal sealed record SurfaceContent(
    string SurfaceId, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? InteractionId, string Text, JsonElement Messages);

internal sealed record CustomEvent(string Name, ArtifactSummary Value) : AgUiEvent;

/// <summary>How a segment ended.</summary>
/// <param name="Type">One of <c>success</c>, <c>interrupt</c> and <c>cancelled</c>.</param>
/// <param name="Interrupts">The open questions of an interrupt.</param>
/// <param name="PendingToolCallIds">The calls of tools of the client that wait for a result, in the order in which the model made them, or <see langword="null"/> for none.</param>
internal sealed record RunOutcomeValue(string Type, IReadOnlyList<Interrupt>? Interrupts = null, IReadOnlyList<string>? PendingToolCallIds = null);

/// <summary>What the models of a segment used.</summary>
internal sealed record TokenUsage(long InputTokens, long OutputTokens, long TotalTokens);

/// <summary>What the protocol has no member for. It is under the name of PowerSharp, so that it is in nobody's way.</summary>
internal sealed record EventMetadata(EventDetails Powersharp);

/// <summary>The details of an event.</summary>
internal sealed record EventDetails
{
    /// <summary>Gets what to do about a failure.</summary>
    public string? Hint { get; init; }

    /// <summary>Gets whether a tool did not do what it was asked.</summary>
    public bool? IsError { get; init; }
}

/// <summary>A question to the person.</summary>
internal sealed record Interrupt(string Id, string Reason, string Message, string? ToolCallId, RawJson ResponseSchema, RawJson ExpiresAt, InterruptMetadata Metadata);

/// <summary>What an interrupt has beyond the protocol.</summary>
internal sealed record InterruptMetadata(
    [property: JsonPropertyName("ag-ui:tool-execution")] string? ToolExecution,
    InterruptDetails Powersharp);

/// <summary>The interaction of the host behind an interrupt.</summary>
internal sealed record InterruptDetails(RawJson Kind, string Title, RawJson Payload);

/// <summary>A message of the thread.</summary>
internal sealed record SnapshotMessage(string Id, string Role)
{
    /// <summary>Gets what was said.</summary>
    public MessageContent? Content { get; init; }

    /// <summary>Gets the calls of an answer of the model.</summary>
    public IReadOnlyList<SnapshotToolCall>? ToolCalls { get; init; }

    /// <summary>Gets the call that a result answers.</summary>
    public string? ToolCallId { get; init; }

    /// <summary>Gets why a tool failed.</summary>
    public string? Error { get; init; }
}

/// <summary>The content of a message: a text, or a text and files that belong to it.</summary>
[JsonConverter(typeof(MessageContentConverter))]
internal sealed record MessageContent(string Text, IReadOnlyList<string> Uploads);

/// <summary>A call of a tool in a message.</summary>
internal sealed record SnapshotToolCall(string Id, string Type, SnapshotFunction Function);

/// <summary>What was called.</summary>
internal sealed record SnapshotFunction(string Name, string Arguments);

/// <summary>JSON that the host has written, which goes into an event as it is.</summary>
[JsonConverter(typeof(RawJsonConverter))]
internal readonly record struct RawJson(ReadOnlyMemory<byte> Utf8)
{
    internal static RawJson Of(string json)
    {
        return new RawJson(Encoding.UTF8.GetBytes(json));
    }
}
