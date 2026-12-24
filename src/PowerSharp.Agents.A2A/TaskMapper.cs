// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.A2A;

/// <summary>Makes the A2A form of a task: its status, its files and its messages (FR-AGT-253, FR-AGT-254, SR-AGT-020).</summary>
internal static class TaskMapper
{
    /// <summary>Reads the messages of the thread of a task. When the person has deleted the thread, the task is still there and has no messages.</summary>
    internal static async ValueTask<IReadOnlyList<ThreadMessage>> ReadThreadAsync(AgentHost host, Principal principal, A2ATask task, CancellationToken cancellationToken)
    {
        if (task.Run is not { } run)
        {
            return [];
        }

        try
        {
            return (await host.Threads.GetAsync(principal, run.WorkspaceId, run.ThreadId, cancellationToken).ConfigureAwait(false)).Messages;
        }
        catch (AgentHostException exception) when (exception.Is(HostCodes.NotFound))
        {
            return [];
        }
    }

    /// <summary>Makes the task.</summary>
    /// <param name="principal">Who owns it.</param>
    /// <param name="task">The task.</param>
    /// <param name="messages">The messages of its thread.</param>
    /// <param name="historyLength">How many messages the client wants at most, or <see langword="null"/> for all.</param>
    /// <param name="artifacts">What makes the artifacts, or <see langword="null"/> to leave them out.</param>
    /// <param name="notice">What was wrong with the last answer to a question, with an ID for the message that says so, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="hasSurfaces">Whether questions come as A2UI surfaces as well.</param>
    internal static async ValueTask<WireTask> MapAsync(
        Principal principal,
        A2ATask task,
        IReadOnlyList<ThreadMessage> messages,
        int? historyLength,
        ArtifactMapper? artifacts,
        (string Id, string Text)? notice,
        CancellationToken cancellationToken,
        bool hasSurfaces = false)
    {
        WireStatus status = MapStatus(task, messages, notice, hasSurfaces);
        List<WireArtifact>? files = null;
        if (artifacts is not null && task.Run is { Artifacts.Count: > 0 } run)
        {
            files = [];
            foreach (ArtifactSummary artifact in run.Artifacts)
            {
                files.Add(await artifacts.MapAsync(principal, run.WorkspaceId, artifact, cancellationToken).ConfigureAwait(false));
            }
        }

        return new WireTask(task.Id, task.ContextId, status)
        {
            Artifacts = files,
            History = HistoryOptions.Limit(MessageMapper.MapHistory(task, messages, status.Message?.MessageId), historyLength),
            Metadata = task.Run is null ? null : NameWorkspace(task.Run.WorkspaceId),
        };
    }

    /// <summary>Makes the status, with the message that belongs to it.</summary>
    internal static WireStatus MapStatus(A2ATask task, IReadOnlyList<ThreadMessage> messages, (string Id, string Text)? notice = null, bool hasSurfaces = false)
    {
        return new WireStatus(task.State, A2AJson.Write(task.ChangedAt)) { Message = MapMessage(task, messages, notice, hasSurfaces) };
    }

    private static WireMessage? MapMessage(A2ATask task, IReadOnlyList<ThreadMessage> messages, (string Id, string Text)? notice, bool hasSurfaces)
    {
        switch (task.State)
        {
            case TaskStates.InputRequired when task.Run!.Interactions is { Count: > 0 } questions:
                return InteractionParts.Ask(task, questions, notice, hasSurfaces);
            case TaskStates.Completed when MessageMapper.FindLast(task, messages) is { } last:
                return MessageMapper.OfAgent(last.Id, task, last.Text);
            case TaskStates.Failed when task.Run?.Failure is { } failure:
                return Explain(task, failure.Code, failure.Message, failure.Hint);
            case TaskStates.Failed or TaskStates.Rejected when task.Refusal is { } refusal:
                return Explain(task, refusal.Code.ToString(), refusal.Message, refusal.Hint);
            case TaskStates.Canceled when MessageMapper.IsExpired(task, messages):
                return MessageMapper.OfAgent(task.Id, task, "Nobody answered the question in time, so the task was cancelled.");
            default:
                return null;
        }
    }

    // Such a message is in no thread. The ID of the task is as good as another one, and it is the same each time.
    private static WireMessage Explain(A2ATask task, string code, string message, string? hint)
    {
        return MessageMapper.OfAgent(task.Id, task, string.IsNullOrEmpty(hint) ? message : message + " " + hint) with
        {
            Metadata = JsonElement.Parse("{\"" + RequestReader.PowerSharp + "\":{\"code\":\"" + JsonEncodedText.Encode(code) + "\"}}"),
        };
    }

    // The workspace is what the other doors know the deck by, and what a client names to begin another conversation about it.
    private static JsonElement NameWorkspace(string id)
    {
        return JsonElement.Parse("{\"" + RequestReader.PowerSharp + "\":{\"workspaceId\":\"" + JsonEncodedText.Encode(id) + "\"}}");
    }
}
