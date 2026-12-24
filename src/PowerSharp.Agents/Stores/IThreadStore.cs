// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Keeps the threads of the workspaces (FR-AGT-024). The rules of <see cref="IWorkspaceStore"/> hold for it as well.</summary>
/// <remarks>A client may have chosen the ID of a thread: a store never makes a path of it, and finds it only among the threads of the principal that asks.</remarks>
public interface IThreadStore
{
    /// <summary>Lists the threads of a workspace.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The threads without their messages, in any order; none when the principal has no such workspace.</returns>
    ValueTask<IReadOnlyList<ThreadInfo>> ListAsync(Principal principal, string workspaceId, CancellationToken cancellationToken);

    /// <summary>Finds the workspace that a thread belongs to.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The ID of the workspace, or <see langword="null"/> when the principal has no such thread.</returns>
    ValueTask<string?> FindWorkspaceAsync(Principal principal, string threadId, CancellationToken cancellationToken);

    /// <summary>Reads a thread.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The thread, or <see langword="null"/> when the workspace of the principal has no such thread.</returns>
    ValueTask<AgentThread?> GetAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken);

    /// <summary>Stores a thread, or replaces it.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="thread">The thread.</param>
    /// <param name="cancellationToken">Cancels the call, which leaves the stored thread as it was.</param>
    /// <returns>A task that ends when the thread is stored.</returns>
    ValueTask SaveAsync(Principal principal, AgentThread thread, CancellationToken cancellationToken);

    /// <summary>Deletes a thread.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether the workspace of the principal had such a thread.</returns>
    ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken);

    /// <summary>Deletes the threads of a workspace that was deleted, if there are any left.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the threads are gone.</returns>
    ValueTask DeleteWorkspaceAsync(Principal principal, string workspaceId, CancellationToken cancellationToken);
}
