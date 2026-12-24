// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Agents;

/// <summary>Records in the thread what the host asked a person, who answered, when and what (FR-AGT-141). Every question is recorded once, when it is closed.</summary>
internal sealed class InteractionRecorder(AgentHostOptions options, AgentRun run, RunTranscript transcript)
{
    private readonly HashSet<string> _recorded = new(StringComparer.Ordinal);

    /// <summary>Records an answer.</summary>
    internal void Record(Interaction interaction, InteractionResponse response)
    {
        Add(interaction, response, isExpired: false);
    }

    /// <summary>Records at the end of the run what is not in the thread yet: answers that came too late to be used, and questions that nobody answered.</summary>
    internal void RecordEnd(IReadOnlyList<(Interaction Interaction, bool IsExpired)> unanswered)
    {
        foreach ((Interaction interaction, InteractionResponse response) in run.Interactions.GetAnswered())
        {
            Add(interaction, response, isExpired: false);
        }

        foreach ((Interaction interaction, bool isExpired) in unanswered)
        {
            Add(interaction, null, isExpired);
        }
    }

    private void Add(Interaction interaction, InteractionResponse? response, bool isExpired)
    {
        if (!_recorded.Add(interaction.Id))
        {
            return;
        }

        // The question belongs to the call that led to it.
        ConversationTurn turn = transcript.Turns.Last(item => item.Assistant?.ToolCalls.Any(call => call.Id == interaction.ToolCallId) == true);
        turn.Add(new InteractionMessage(
            EntityId.New(options.IdSource, EntityKind.Message),
            options.TimeProvider.GetUtcNow(),
            run.Id,
            interaction.Id,
            interaction.Kind,
            interaction.Title,
            response?.Status ?? InteractionStatus.Cancelled,
            response?.Payload?.GetRawText())
        {
            ToolCallId = interaction.ToolCallId,
            AnsweredBy = response is null ? null : run.Context.Principal.Id,
            IsExpired = isExpired,
        });
    }
}
