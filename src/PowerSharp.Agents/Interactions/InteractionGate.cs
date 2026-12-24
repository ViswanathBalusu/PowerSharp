// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>Ends a run from the inside of a tool: the host itself failed, which is nothing that the model could do anything about.</summary>
internal sealed class RunBrokenException(AgentHostException failure) : ToolInterruptedException(failure.Message)
{
    internal AgentHostException Failure { get; } = failure;
}

/// <summary>
/// Puts a question to the person and lets the run wait for the answer (FR-AGT-131). While it waits the run holds no lock, so others can work on the deck, and its time does not
/// run.
/// </summary>
internal sealed class InteractionGate(
    AgentHostOptions options, WorkspaceCatalog workspaces, ThreadCatalog threads, AgentRun run, RunTranscript transcript, InteractionRecorder recorder)
{
    /// <summary>Asks, and waits for the answer.</summary>
    /// <returns>The question as it was asked, and an answer that matches its schema.</returns>
    /// <exception cref="OperationCanceledException">The run was cancelled, or the time for the answer is over.</exception>
    /// <exception cref="RunBrokenException">The conversation could not be saved, or the thread has no room for the question.</exception>
    internal async ValueTask<(Interaction Interaction, InteractionResponse Response)> AskAsync(Question question, string toolCallId, CancellationToken cancellationToken)
    {
        Interaction interaction;
        Task<InteractionResponse> answer;
        run.Cancellation.Checkpoint("ask");
        using (WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: true, cancellationToken).ConfigureAwait(false))
        {
            await SaveAsync(access).ConfigureAwait(false);

            InteractionPayload payload = question.Payload;
            ApprovalPreviews? previews = null;
            if (question.Preview is { } preview && await preview(access, cancellationToken).ConfigureAwait(false) is { } drawn)
            {
                previews = drawn;
                payload = drawn.AddTo((ApprovalPayload)payload);
            }

            // The end of the run needs the lock too, so nothing has closed the questions yet.
            run.Cancellation.Checkpoint("wait");
            TimeSpan timeout = options.Limits.InteractionTimeout;
            DateTimeOffset now = options.TimeProvider.GetUtcNow();
            interaction = new Interaction(
                EntityId.New(options.IdSource, EntityKind.Interaction),
                question.Kind,
                question.Title,
                question.Message,
                question.ResponseSchema,
                timeout == Timeout.InfiniteTimeSpan || timeout > DateTimeOffset.MaxValue - now ? DateTimeOffset.MaxValue : now + timeout,
                payload,
                toolCallId);
            answer = run.Interactions.Open(interaction, question, previews, timeout);
            run.Wait(access, interaction);
        }

        InteractionResponse response = await answer.WaitAsync(cancellationToken).ConfigureAwait(false);
        recorder.Record(interaction, response);
        run.Cancellation.Checkpoint("answered");
        return (interaction, response);
    }

    // What the person sees while the run waits has to be there after a restart too.
    private async ValueTask SaveAsync(WorkspaceAccess access)
    {
        try
        {
            ConversationTurn turn = transcript.Turns[^1];
            int open = turn.Assistant!.ToolCalls.Count(call => turn.ResultOf(call.Id) is null);
            if (!transcript.HasRoom(open + 1))
            {
                throw HostErrors.ThreadFull();
            }

            if (transcript.GetUnsaved() is { Count: > 0 } messages)
            {
                _ = await threads.AppendAsync(access, run.Context.ThreadId, (_, _) => messages, CancellationToken.None).ConfigureAwait(false);
                transcript.MarkSaved();
            }

            await workspaces.SaveAsync(access).ConfigureAwait(false);
        }
        catch (AgentHostException exception)
        {
            throw new RunBrokenException(exception);
        }
    }
}
