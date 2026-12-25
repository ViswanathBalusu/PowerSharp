// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Makes AG-UI events of the events of the host, as the first table of spec 41 section 5.3 says, for one segment of a run. It remembers what is open, so that nothing is when
/// the segment ends, however it ends (FR-AGT-202).
/// </summary>
/// <param name="threadId">The thread.</param>
/// <param name="runId">The label that the client gave the segment.</param>
/// <param name="state">Makes the state events.</param>
/// <param name="before">What the run had used before this segment, or <see langword="null"/>. The host counts for the whole run, and AG-UI for the segment.</param>
internal sealed class EventMapper(string threadId, string runId, StateEvents state, RunUsage? before = null)
{
    private const string ToolFailed = "The tool did not do what it was asked. The content says why.";

    private readonly List<string> _texts = [];
    private readonly List<string> _calls = [];
    private readonly List<string> _steps = [];

    /// <summary>Maps an event that is not the end of the segment.</summary>
    /// <returns>The event, or <see langword="null"/> when AG-UI learns of it in another way: a question comes with the end, and the state says that it is closed.</returns>
    internal AgUiEvent? Map(AgentEvent item)
    {
        switch (item)
        {
            case RunStarted:
                return new RunStartedEvent(threadId, runId, RunAgentInputReader.ProtocolVersion);
            case TextStarted text:
                _texts.Add(text.MessageId);
                return new TextMessageStartEvent(text.MessageId, "assistant");
            case TextDelta { Text.Length: > 0 } text:
                return new TextMessageContentEvent(text.MessageId, text.Text);
            case TextEnded text when _texts.Remove(text.MessageId):
                return new TextMessageEndEvent(text.MessageId);
            case ToolCallStarted call:
                _calls.Add(call.ToolCallId);
                return new ToolCallStartEvent(call.ToolCallId, call.ToolName, call.MessageId);
            case ToolCallArgs { Delta.Length: > 0 } call:
                return new ToolCallArgsEvent(call.ToolCallId, call.Delta);
            case ToolCallEnded call when _calls.Remove(call.ToolCallId):
                return new ToolCallEndEvent(call.ToolCallId);
            case ToolCallResult result:
                return Map(result);
            case StepStarted step when !_steps.Contains(step.Name):
                _steps.Add(step.Name);
                return new StepStartedEvent(step.Name);
            case StepFinished step when _steps.Remove(step.Name):
                return new StepFinishedEvent(step.Name);
            case StateSnapshot snapshot:
                return state.Snapshot(snapshot.State);
            case StateDelta delta:
                return StateEvents.Delta(delta.Patch);
            case MessagesSnapshot messages:
                return Map(messages.Messages);
            case ArtifactCreated artifact:
                return new CustomEvent("powersharp.artifact", artifact.Artifact);
            default:
                return null;
        }
    }

    /// <summary>Makes the ends of what is still open.</summary>
    internal IReadOnlyList<AgUiEvent> Close()
    {
        AgUiEvent[] ends =
        [
            .. _texts.Select(id => new TextMessageEndEvent(id)),
            .. _calls.Select(id => new ToolCallEndEvent(id)),
            .. Enumerable.Reverse(_steps).Select(name => new StepFinishedEvent(name)),
        ];
        _texts.Clear();
        _calls.Clear();
        _steps.Clear();
        return ends;
    }

    /// <summary>Makes the last event of a segment that ended without a failure.</summary>
    internal RunFinishedEvent Finish(RunFinished end)
    {
        RunOutcomeValue outcome = end.Outcome switch
        {
            RunOutcome.Waiting => new RunOutcomeValue("interrupt", [.. end.Interactions.Select(InterruptMapper.Map)]),
            RunOutcome.Cancelled => new RunOutcomeValue("cancelled"),
            _ => new RunOutcomeValue("success", PendingToolCallIds: end.PendingToolCallIds is { Count: > 0 } calls ? calls : null),
        };
        return new RunFinishedEvent(threadId, runId, outcome, UsageOf(end.Usage));
    }

    /// <summary>Makes the last event of a run that failed.</summary>
    internal RunErrorEvent Finish(RunFailed end)
    {
        return new RunErrorEvent(end.Message, end.Code, UsageOf(end.Usage), Hint(end.Hint));
    }

    /// <summary>Makes the last event of a stream for a failure of a request or of the adapter.</summary>
    internal static RunErrorEvent Fail(AgentHostException exception)
    {
        return new RunErrorEvent(exception.Message, exception.Code.ToString(), null, Hint(exception.Hint));
    }

    /// <summary>
    /// Makes the messages that a client may see of a thread: neither what the person has gone back behind, nor the questions of the host, which AG-UI has no message for.
    /// </summary>
    internal static MessagesSnapshotEvent Map(IEnumerable<ThreadMessage> messages)
    {
        return new MessagesSnapshotEvent([.. ThreadReconciler.Visible(messages).Select(Map)]);
    }

    private static SnapshotMessage Map(ThreadMessage message)
    {
        return message switch
        {
            UserMessage user => new SnapshotMessage(user.Id, "user") { Content = new MessageContent(user.Text, user.Uploads) },
            AssistantMessage answer => new SnapshotMessage(answer.Id, "assistant")
            {
                Content = answer.Text.Length == 0 ? null : new MessageContent(answer.Text, []),
                ToolCalls = answer.ToolCalls.Count == 0
                    ? null
                    : [.. answer.ToolCalls.Select(call => new SnapshotToolCall(call.Id, "function", new SnapshotFunction(call.Name, call.Arguments)))],
            },
            ToolResultMessage result => new SnapshotMessage(result.Id, "tool")
            {
                Content = new MessageContent(result.Result, []),
                ToolCallId = result.ToolCallId,
                Error = result.IsError ? ToolFailed : null,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(message)),
        };
    }

    // The JSON of a tool of PowerSharp names the slide, the version and the size of an image that it drew. The image itself is not part of the event of the host (FR-AGT-213).
    private static ToolCallResultEvent Map(ToolCallResult result)
    {
        return new ToolCallResultEvent(
            result.MessageId, result.ToolCallId, result.Result, "tool", result.IsError ? new EventMetadata(new EventDetails { IsError = true }) : null);
    }

    private static EventMetadata? Hint(string? hint)
    {
        return string.IsNullOrEmpty(hint) ? null : new EventMetadata(new EventDetails { Hint = hint });
    }

    // A count of zero would say that the model used nothing. When nobody counted, there is nothing to say.
    private TokenUsage[]? UsageOf(RunUsage total)
    {
        long input = Math.Max(0, total.InputTokens - (before?.InputTokens ?? 0));
        long output = Math.Max(0, total.OutputTokens - (before?.OutputTokens ?? 0));
        return input + output == 0 ? null : [new TokenUsage(input, output, input + output)];
    }
}
