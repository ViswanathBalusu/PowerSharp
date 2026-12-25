// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Makes the calls that change something (FR-AGT-135, FR-AGT-137): it lets a person approve them where the policy says so, makes exactly the approved change on the deck that it
/// was tried on, or none, and answers the calls that follow a declined one in the same answer of the model.
/// </summary>
internal sealed class ApprovalExecutor(ApprovalDecider decider, InteractionGate gate, AgentRun run, RunDecks decks, RunTranscript transcript, ApprovalPreviewRenderer previews, BroughtTargets brought)
{
    /// <summary>The most characters that a person is shown of what the model said.</summary>
    internal const int MaxExplanationLength = 2_000;

    private string? _declinedIn;
    private string? _comment;

    /// <summary>Gets the answer to a call that must not be made any more, because the person declined one before it in the same answer of the model.</summary>
    internal ToolOutcome? GetDecline()
    {
        return _declinedIn is not null && _declinedIn == transcript.Turns[^1].Assistant!.Id ? HostResults.DeclinedBefore(_comment) : null;
    }

    /// <summary>Calls a tool of PowerSharp that changes the deck.</summary>
    internal async ValueTask<ToolOutcome> CallAsync(PowerSharpToolFunction tool, ModelToolCall call, CancellationToken cancellationToken)
    {
        var approval = new HostApprovalHandler(decider, gate, run, decks, tool, call.Id, Explain(), previews, brought);
        try
        {
            ToolOutcome outcome = await tool.CallAsync(call.Arguments, new ToolCallContext { Approval = approval }, cancellationToken).ConfigureAwait(false);
            if (approval.Impact is { } impact && !approval.IsDeclined && !outcome.IsError)
            {
                decider.Run.Note(impact, approval.IsApproved);
            }

            return approval.IsDeclined ? Decline(approval.Comment)
                : approval.IsApproved && outcome.ErrorCode == PsaCodes.StaleRead ? ToolOutcome.Failure(ToolError.Of(AgentHostCodes.ApprovalStale))
                : outcome;
        }
        finally
        {
            decks.ApprovedBy = null;
        }
    }

    /// <summary>Calls a tool of the application.</summary>
    internal async ValueTask<ToolOutcome> CallAsync(ExtraToolAdapter tool, ModelToolCall call, CancellationToken cancellationToken)
    {
        if (decider.NeedsApproval(tool))
        {
            long version = run.Observed.Value ?? 0;
            (_, InteractionResponse response) = await gate.AskAsync(tool.Ask(call, version, Explain()), call.Id, cancellationToken).ConfigureAwait(false);
            (bool isApproved, string? comment) = HostApprovalHandler.ReadDecision(response);
            if (!isApproved)
            {
                return Decline(comment);
            }
        }

        return await tool.CallAsync(call, cancellationToken).ConfigureAwait(false);
    }

    private ToolOutcome Decline(string? comment)
    {
        _declinedIn = transcript.Turns[^1].Assistant!.Id;
        _comment = comment;
        return HostResults.Declined(comment);
    }

    private string? Explain()
    {
        return HostText.ToPlainText(transcript.Turns[^1].Assistant!.Text, MaxExplanationLength);
    }
}
