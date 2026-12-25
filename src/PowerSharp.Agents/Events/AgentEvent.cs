// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace PowerSharp.Agents;

/// <summary>
/// Something that a run did (spec 41 section 5.1). The events of a run are in one order, and a door derives everything that it sends from them and from the shared
/// state (FR-AGT-092).
/// </summary>
/// <remarks>
/// Only the host makes events. Text of a <see cref="TextDelta"/>, the arguments of a call and the results of tools come from a model or a deck: a front end shows them
/// as data. <see cref="ToJson"/> has the form that a host with a transport of its own can send.
/// </remarks>
[ModelHierarchy]
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RunStarted), "runStarted")]
[JsonDerivedType(typeof(TextStarted), "textStarted")]
[JsonDerivedType(typeof(TextDelta), "textDelta")]
[JsonDerivedType(typeof(TextEnded), "textEnded")]
[JsonDerivedType(typeof(ReasoningStarted), "reasoningStarted")]
[JsonDerivedType(typeof(ReasoningDelta), "reasoningDelta")]
[JsonDerivedType(typeof(ReasoningEnded), "reasoningEnded")]
[JsonDerivedType(typeof(ToolCallStarted), "toolCallStarted")]
[JsonDerivedType(typeof(ToolCallArgs), "toolCallArgs")]
[JsonDerivedType(typeof(ToolCallEnded), "toolCallEnded")]
[JsonDerivedType(typeof(ToolCallResult), "toolCallResult")]
[JsonDerivedType(typeof(StepStarted), "stepStarted")]
[JsonDerivedType(typeof(StepFinished), "stepFinished")]
[JsonDerivedType(typeof(StateSnapshot), "stateSnapshot")]
[JsonDerivedType(typeof(StateDelta), "stateDelta")]
[JsonDerivedType(typeof(MessagesSnapshot), "messagesSnapshot")]
[JsonDerivedType(typeof(InteractionRequested), "interactionRequested")]
[JsonDerivedType(typeof(InteractionResolved), "interactionResolved")]
[JsonDerivedType(typeof(ArtifactCreated), "artifactCreated")]
[JsonDerivedType(typeof(RunFinished), "runFinished")]
[JsonDerivedType(typeof(RunFailed), "runFailed")]
public abstract record AgentEvent
{
    // About what the type, the numbers, the time and the IDs of an event take.
    private protected const int Overhead = 160;

    private protected AgentEvent()
    {
    }

    /// <summary>
    /// Gets the number of the event in its run, from 1 without gaps. Whoever comes back gives the last one that it has. It has nothing to do with
    /// <see cref="AgentUiState.Seq"/>.
    /// </summary>
    [JsonPropertyOrder(-3)]
    public long Sequence { get; internal init; }

    /// <summary>Gets the ID of the run.</summary>
    [JsonPropertyOrder(-2)]
    public string RunId { get; internal init; } = string.Empty;

    /// <summary>Gets when the event was made.</summary>
    [JsonPropertyOrder(-1)]
    public DateTimeOffset Time { get; internal init; }

    /// <summary>Gets about how many bytes the event takes when it is sent, for the bounds of queues.</summary>
    [JsonIgnore]
    internal virtual int Size => Overhead;

    /// <summary>Gets whether nothing follows in this segment of the run.</summary>
    [JsonIgnore]
    internal virtual bool IsLast => false;

    /// <summary>Returns the event as compact JSON. The same event always gives the same text, whatever the culture and the platform.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return AgentEventJson.ToJson(this);
    }
}

/// <summary>A segment of the run began.</summary>
public sealed record RunStarted : AgentEvent
{
    internal RunStarted(string threadId, ChangeChannel channel, bool isResumed)
    {
        ThreadId = threadId;
        Channel = channel;
        IsResumed = isResumed;
    }

    /// <summary>Gets the thread of the run.</summary>
    public string ThreadId { get; }

    /// <summary>Gets the door through which the run was started.</summary>
    public ChangeChannel Channel { get; }

    /// <summary>Gets a value indicating whether the run goes on after it waited for a person.</summary>
    public bool IsResumed { get; }
}

/// <summary>The model began to say something.</summary>
public sealed record TextStarted : AgentEvent
{
    internal TextStarted(string messageId)
    {
        MessageId = messageId;
    }

    /// <summary>Gets the ID that the message has in the thread.</summary>
    public string MessageId { get; }
}

/// <summary>The next piece of a message of the model.</summary>
public sealed record TextDelta : AgentEvent
{
    internal TextDelta(string messageId, string text)
    {
        MessageId = messageId;
        Text = text;
    }

    /// <summary>Gets the ID of the message.</summary>
    public string MessageId { get; }

    /// <summary>Gets the piece, which is never empty.</summary>
    public string Text { get; }

    internal override int Size => Overhead + (3 * Text.Length);
}

/// <summary>A message of the model is complete, or ended where the run did.</summary>
public sealed record TextEnded : AgentEvent
{
    internal TextEnded(string messageId)
    {
        MessageId = messageId;
    }

    /// <summary>Gets the ID of the message.</summary>
    public string MessageId { get; }
}

/// <summary>The model began to reason. It is told only when the host allows it (<see cref="AgentHostOptions.Reasoning"/>).</summary>
public sealed record ReasoningStarted : AgentEvent
{
    internal ReasoningStarted(string messageId)
    {
        MessageId = messageId;
    }

    /// <summary>Gets the ID of this piece of reasoning. The thread has no message with it.</summary>
    public string MessageId { get; }
}

/// <summary>The next piece of the reasoning of the model.</summary>
public sealed record ReasoningDelta : AgentEvent
{
    internal ReasoningDelta(string messageId, string text)
    {
        MessageId = messageId;
        Text = text;
    }

    /// <summary>Gets the ID of this piece of reasoning.</summary>
    public string MessageId { get; }

    /// <summary>Gets the piece, which is never empty.</summary>
    public string Text { get; }

    internal override int Size => Overhead + (3 * Text.Length);
}

/// <summary>The model went on to its answer, or the run ended.</summary>
public sealed record ReasoningEnded : AgentEvent
{
    internal ReasoningEnded(string messageId)
    {
        MessageId = messageId;
    }

    /// <summary>Gets the ID of this piece of reasoning. The thread has no message with it.</summary>
    public string MessageId { get; }
}

/// <summary>The model wants to call a tool.</summary>
public sealed record ToolCallStarted : AgentEvent
{
    internal ToolCallStarted(string toolCallId, string toolName, string messageId)
    {
        ToolCallId = toolCallId;
        ToolName = toolName;
        MessageId = messageId;
    }

    /// <summary>Gets the ID of the call, unique in the thread.</summary>
    public string ToolCallId { get; }

    /// <summary>Gets the name that the model gave. The run may not offer such a tool; the result says so then.</summary>
    public string ToolName { get; }

    /// <summary>Gets the ID of the message that the call belongs to.</summary>
    public string MessageId { get; }
}

/// <summary>A piece of the arguments of a call.</summary>
public sealed record ToolCallArgs : AgentEvent
{
    internal ToolCallArgs(string toolCallId, string delta)
    {
        ToolCallId = toolCallId;
        Delta = delta;
    }

    /// <summary>Gets the ID of the call.</summary>
    public string ToolCallId { get; }

    /// <summary>Gets the piece. The pieces of a call together are JSON.</summary>
    public string Delta { get; }

    internal override int Size => Overhead + (2 * Delta.Length);
}

/// <summary>The arguments of a call are complete. The host goes on to execute it.</summary>
public sealed record ToolCallEnded : AgentEvent
{
    internal ToolCallEnded(string toolCallId)
    {
        ToolCallId = toolCallId;
    }

    /// <summary>Gets the ID of the call.</summary>
    public string ToolCallId { get; }
}

/// <summary>A tool answered. The state that has the change of the call came before (FR-AGT-074).</summary>
public sealed record ToolCallResult : AgentEvent
{
    internal ToolCallResult(string messageId, string toolCallId, string toolName, string result, bool isError)
    {
        MessageId = messageId;
        ToolCallId = toolCallId;
        ToolName = toolName;
        Result = result;
        IsError = isError;
    }

    /// <summary>Gets the ID that the result has as a message of the thread.</summary>
    public string MessageId { get; }

    /// <summary>Gets the ID of the call.</summary>
    public string ToolCallId { get; }

    /// <summary>Gets the name of the tool.</summary>
    public string ToolName { get; }

    /// <summary>Gets the compact JSON of the result, without its images.</summary>
    public string Result { get; }

    /// <summary>Gets a value indicating whether the tool did not do what it was asked.</summary>
    public bool IsError { get; }

    internal override int Size => Overhead + (2 * Result.Length);
}

/// <summary>A part of the work that takes a while began.</summary>
public sealed record StepStarted : AgentEvent
{
    internal StepStarted(string name)
    {
        Name = name;
    }

    /// <summary>Gets the name of the step, for example <c>render</c>.</summary>
    public string Name { get; }
}

/// <summary>A part of the work ended.</summary>
public sealed record StepFinished : AgentEvent
{
    internal StepFinished(string name)
    {
        Name = name;
    }

    /// <summary>Gets the name of the step.</summary>
    public string Name { get; }
}

/// <summary>The whole shared state. Patches that follow build on it.</summary>
public sealed record StateSnapshot : AgentEvent
{
    internal StateSnapshot(AgentUiState state)
    {
        State = state;
    }

    /// <summary>Gets the state.</summary>
    public AgentUiState State { get; }

    internal override int Size => Overhead + 1024 + (300 * State.Slides.Count) + (250 * State.Lint.Top.Count);
}

/// <summary>An update of the shared state, whoever caused it.</summary>
public sealed record StateDelta : AgentEvent
{
    internal StateDelta(StatePatch patch)
    {
        Patch = patch;
    }

    /// <summary>Gets the patch from the state before.</summary>
    public StatePatch Patch { get; }

    internal override int Size => Overhead + Patch.Utf8Json.Length;
}

/// <summary>The thread as the host has it.</summary>
public sealed record MessagesSnapshot : AgentEvent
{
    internal MessagesSnapshot(IReadOnlyList<ThreadMessage> messages)
    {
        Messages = messages;
    }

    /// <summary>Gets the messages.</summary>
    public IReadOnlyList<ThreadMessage> Messages { get; }

    internal override int Size => Overhead + (1024 * Messages.Count);
}

/// <summary>The host asks a person.</summary>
public sealed record InteractionRequested : AgentEvent
{
    internal InteractionRequested(Interaction interaction)
    {
        Interaction = interaction;
    }

    /// <summary>Gets the question.</summary>
    public Interaction Interaction { get; }

    internal override int Size => Overhead + (2 * Interaction.Size);
}

/// <summary>A question to a person is closed.</summary>
public sealed record InteractionResolved : AgentEvent
{
    internal InteractionResolved(string interactionId, InteractionStatus status)
    {
        InteractionId = interactionId;
        Status = status;
    }

    /// <summary>Gets the ID of the interaction.</summary>
    public string InteractionId { get; }

    /// <summary>Gets how it ended.</summary>
    public InteractionStatus Status { get; }
}

/// <summary>A file was made from the deck and can be downloaded.</summary>
public sealed record ArtifactCreated : AgentEvent
{
    internal ArtifactCreated(ArtifactSummary artifact)
    {
        Artifact = artifact;
    }

    /// <summary>Gets the file.</summary>
    public ArtifactSummary Artifact { get; }
}

/// <summary>The run, or a segment of it, ended without an error. It is the last event of the segment.</summary>
public sealed record RunFinished : AgentEvent
{
    internal RunFinished(RunOutcome outcome, IReadOnlyList<Interaction> interactions, RunUsage usage)
    {
        Outcome = outcome;
        Interactions = interactions;
        Usage = usage;
    }

    /// <summary>Gets how it ended.</summary>
    public RunOutcome Outcome { get; }

    /// <summary>Gets the open questions when the run waits.</summary>
    public IReadOnlyList<Interaction> Interactions { get; }

    /// <summary>Gets what the run has used so far.</summary>
    public RunUsage Usage { get; }

    /// <summary>
    /// Gets the calls that the client has to execute (FR-AGT-107); there are none unless the request had <see cref="RunRequest.ClientTools"/>. The conversation goes on with
    /// <see cref="RunRequest.ClientToolResults"/> or with a new message.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? PendingToolCallIds { get; internal init; }

    internal override int Size => Overhead + (2 * Interactions.Sum(item => item.Size)) + (2 * (PendingToolCallIds?.Sum(id => id.Length) ?? 0));

    internal override bool IsLast => true;
}

/// <summary>The run ended with an error. What it changed before stays. It is the last event of the run.</summary>
public sealed record RunFailed : AgentEvent
{
    internal RunFailed(string code, string message, string? hint, RunUsage usage)
    {
        Code = code;
        Message = message;
        Hint = hint;
        Usage = usage;
    }

    /// <summary>Gets the code, for example <c>PSA4108</c>.</summary>
    public string Code { get; }

    /// <summary>Gets what happened, in the words of the host. It has no text of a model, a deck or an exception.</summary>
    public string Message { get; }

    /// <summary>Gets what to do about it, or <see langword="null"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hint { get; }

    /// <summary>Gets what the run has used.</summary>
    public RunUsage Usage { get; }

    internal override bool IsLast => true;
}
