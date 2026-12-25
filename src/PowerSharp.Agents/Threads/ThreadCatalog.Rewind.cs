// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <content>Going back in a thread (FR-AGT-206).</content>
internal sealed partial class ThreadCatalog
{
    public async ValueTask<AgentThread> RewindAsync(
        Principal principal, string workspaceId, string threadId, ThreadPosition position, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(threadId);
        ArgumentNullException.ThrowIfNull(position);

        // A run starts with the workspace alone, so none does while this has it as a reader.
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        RequireNoRun(access.Workspace, threadId);
        return await ChangeAsync(access, threadId, position, (_, _, _, _) => [], cancellationToken).ConfigureAwait(false);
    }

    private static void RequireNoRun(Workspace workspace, string threadId)
    {
        if (workspace.Run is { IsActive: true } run && run.Context.ThreadId == threadId)
        {
            throw run.State == RunState.Waiting ? HostErrors.InteractionPending() : HostErrors.RunInProgress();
        }
    }

    /// <summary>Marks what comes after a position. Messages that are detached already keep their place and count for nothing.</summary>
    /// <exception cref="AgentHostException">The thread has no such message (<c>PSA4110</c>).</exception>
    private static List<ThreadMessage> Detach(IReadOnlyList<ThreadMessage> messages, ThreadPosition position)
    {
        var changed = new List<ThreadMessage>(messages.Count);
        bool isAfter = position.LastMessageId is null;
        foreach (ThreadMessage message in messages)
        {
            changed.Add(isAfter && !message.IsDetached ? message with { IsDetached = true } : message);
            isAfter = isAfter || (!message.IsDetached && message.Id == position.LastMessageId);
        }

        return isAfter ? changed : throw HostErrors.Rejected("The conversation has no such message to go back to.");
    }
}
