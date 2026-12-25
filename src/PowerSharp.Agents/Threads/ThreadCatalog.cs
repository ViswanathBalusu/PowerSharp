// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// The threads of a host. Each call holds the lock of the workspace as a reader, so that a workspace is not deleted in between and no thread is left without one.
/// A change also has the gate of the principal, because an ID is unique among all threads of the principal.
/// </summary>
internal sealed partial class ThreadCatalog(AgentHostOptions options, WorkspaceCatalog workspaces) : IThreadCatalog
{
    public async ValueTask<ThreadInfo> CreateAsync(Principal principal, string workspaceId, string? threadId = null, CancellationToken cancellationToken = default)
    {
        if (threadId is not null && !HostText.IsName(threadId))
        {
            throw HostErrors.Rejected("The ID of a thread has 1 to 128 letters, digits, '-', '_' and '.'.", "/threadId");
        }

        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        SemaphoreSlim gate = access.Workspace.Owner.ThreadGate;
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string id = threadId ?? EntityId.New(options.IdSource, EntityKind.Thread);
            if (await RunAsync(() => options.ThreadStore.FindWorkspaceAsync(principal, id, cancellationToken), cancellationToken).ConfigureAwait(false) is not null)
            {
                throw HostErrors.Rejected("You have a thread with this ID already.", "/threadId");
            }

            IReadOnlyList<ThreadInfo> present = await RunAsync(
                () => options.ThreadStore.ListAsync(principal, workspaceId, cancellationToken), cancellationToken).ConfigureAwait(false);
            if (present.Count >= options.Limits.MaxThreadsPerWorkspace)
            {
                throw HostErrors.Rejected("The workspace has as many threads as the host allows.");
            }

            DateTimeOffset now = options.TimeProvider.GetUtcNow();
            var info = new ThreadInfo(id, workspaceId, now, now, 0);
            await StoreCall.RunAsync(() => options.ThreadStore.SaveAsync(principal, new AgentThread(info, []), cancellationToken), cancellationToken).ConfigureAwait(false);
            return info;
        }
        finally
        {
            _ = gate.Release();
        }
    }

    public async ValueTask<IReadOnlyList<ThreadInfo>> ListAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ThreadInfo> threads = await RunAsync(
            () => options.ThreadStore.ListAsync(principal, workspaceId, cancellationToken), cancellationToken).ConfigureAwait(false);
        return [.. threads.OrderBy(thread => thread.CreatedAt).ThenBy(thread => thread.Id, StringComparer.Ordinal)];
    }

    public ValueTask<string?> FindWorkspaceAsync(Principal principal, string threadId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(threadId);
        return HostText.IsName(threadId)
            ? RunAsync(() => options.ThreadStore.FindWorkspaceAsync(principal, threadId, cancellationToken), cancellationToken)
            : ValueTask.FromResult<string?>(null);
    }

    public async ValueTask<AgentThread> GetAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(threadId);
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        return await ReadAsync(principal, workspaceId, threadId, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DeleteAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(threadId);

        // A run starts with the workspace alone, so none does while this has it as a reader.
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        RequireNoRun(access.Workspace, threadId);
        SemaphoreSlim gate = access.Workspace.Owner.ThreadGate;
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!HostText.IsName(threadId)
                || !await RunAsync(() => options.ThreadStore.DeleteAsync(principal, workspaceId, threadId, cancellationToken), cancellationToken).ConfigureAwait(false))
            {
                throw HostErrors.NotFound();
            }
        }
        finally
        {
            _ = gate.Release();
        }
    }

    /// <summary>Adds messages to a thread, all of them or none.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="messages">Makes the messages from the source of IDs and the time. A client may have chosen the ID of a message.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The thread with the messages.</returns>
    /// <exception cref="AgentHostException">The thread would have too many messages, or an ID is not valid or used twice (<c>PSA4110</c>).</exception>
    internal async ValueTask<AgentThread> AppendAsync(
        Principal principal, string workspaceId, string threadId, Func<Func<string>, DateTimeOffset, IReadOnlyList<ThreadMessage>> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(threadId);
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        return await AppendAsync(access, threadId, messages, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Adds messages to a thread of a workspace whose lock the caller has.</summary>
    internal ValueTask<AgentThread> AppendAsync(
        WorkspaceAccess access, string threadId, Func<Func<string>, DateTimeOffset, IReadOnlyList<ThreadMessage>> messages, CancellationToken cancellationToken)
    {
        return ChangeAsync(access, threadId, null, (_, _, newId, now) => messages(newId, now), cancellationToken);
    }

    /// <summary>Goes back to a position, if there is one, and adds messages, all in one step.</summary>
    /// <param name="access">The workspace, whose lock the caller has.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="position">Where to go back to, or <see langword="null"/> to go on at the end.</param>
    /// <param name="messages">Makes the messages from the IDs that the thread has, its messages after going back, the source of new ones and the time.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    internal async ValueTask<AgentThread> ChangeAsync(
        WorkspaceAccess access,
        string threadId,
        ThreadPosition? position,
        Func<IReadOnlySet<string>, IReadOnlyList<ThreadMessage>, Func<string>, DateTimeOffset, IReadOnlyList<ThreadMessage>> messages,
        CancellationToken cancellationToken)
    {
        Principal principal = access.Workspace.Owner.Principal;
        string workspaceId = access.Workspace.Id;
        SemaphoreSlim gate = access.Workspace.Owner.ThreadGate;
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            AgentThread thread = await ReadAsync(principal, workspaceId, threadId, cancellationToken).ConfigureAwait(false);
            DateTimeOffset now = options.TimeProvider.GetUtcNow();
            IReadOnlyList<ThreadMessage> present = position is null ? thread.Messages : Detach(thread.Messages, position);
            var ids = new HashSet<string>(thread.Messages.Select(message => message.Id), StringComparer.Ordinal);
            IReadOnlyList<ThreadMessage> added = messages(ids, present, () => EntityId.New(options.IdSource, EntityKind.Message), now);
            if (added.Count > options.Limits.MaxMessagesPerThread - thread.Messages.Count)
            {
                throw HostErrors.Rejected("The thread would have more messages than the host allows. Start another thread.");
            }

            if (!added.All(message => HostText.IsName(message.Id) && ids.Add(message.Id)))
            {
                throw HostErrors.Rejected("The ID of a message has 1 to 128 letters, digits, '-', '_' and '.', and is unique in its thread.");
            }

            var changed = new AgentThread(
                thread.Info with { UpdatedAt = now, MessageCount = thread.Messages.Count + added.Count }, Array.AsReadOnly<ThreadMessage>([.. present, .. added]));
            await StoreCall.RunAsync(() => options.ThreadStore.SaveAsync(principal, changed, cancellationToken), cancellationToken).ConfigureAwait(false);
            return changed;
        }
        finally
        {
            _ = gate.Release();
        }
    }

    private static ValueTask<TResult> RunAsync<TResult>(Func<ValueTask<TResult>> call, CancellationToken cancellationToken)
    {
        return StoreCall.RunAsync(call, cancellationToken);
    }

    private ValueTask<WorkspaceAccess> AcquireAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.Record);
    }

    private async ValueTask<AgentThread> ReadAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken)
    {
        return HostText.IsName(threadId)
            ? await RunAsync(() => options.ThreadStore.GetAsync(principal, workspaceId, threadId, cancellationToken), cancellationToken).ConfigureAwait(false)
                ?? throw HostErrors.NotFound()
            : throw HostErrors.NotFound();
    }
}
