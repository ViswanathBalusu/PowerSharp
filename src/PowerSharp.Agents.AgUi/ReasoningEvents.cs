// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Sends the reasoning of the model (FR-AGT-217). The host makes the events only when <see cref="AgentHostOptions.Reasoning"/> allows it, so there is nothing here to switch on. Each piece of
/// reasoning is one span with one message, and none of it is in a snapshot of the messages, because the thread does not have it.
/// </summary>
internal sealed class ReasoningEvents
{
    private const string Role = "reasoning";

    private string? _open;

    /// <summary>Gets what a client learns of an event of the host: nothing when it is not about reasoning.</summary>
    internal IReadOnlyList<AgUiEvent> Map(AgentEvent item)
    {
        switch (item)
        {
            case ReasoningStarted start:
                IReadOnlyList<AgUiEvent> before = Close();
                _open = start.MessageId;
                return [.. before, new ReasoningStartEvent(start.MessageId), new ReasoningMessageStartEvent(start.MessageId, Role)];
            case ReasoningDelta { Text.Length: > 0 } delta when delta.MessageId == _open:
                return [new ReasoningMessageContentEvent(delta.MessageId, delta.Text)];
            case ReasoningEnded end when end.MessageId == _open:
                return Close();
            default:
                return [];
        }
    }

    /// <summary>Makes the ends of what is still open.</summary>
    internal IReadOnlyList<AgUiEvent> Close()
    {
        if (_open is not { } id)
        {
            return [];
        }

        _open = null;
        return [new ReasoningMessageEndEvent(id), new ReasoningEndEvent(id)];
    }
}
