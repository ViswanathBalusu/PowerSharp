// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// The threads of the workspaces of an <see cref="AgentHost"/> (FR-AGT-024). Runs add the messages; nothing else can. A thread goes when its workspace is deleted.
/// </summary>
/// <remarks>What <see cref="IWorkspaceCatalog"/> says about principals and errors holds here too. A thread that does not exist is <c>PSA4101</c>.</remarks>
public interface IThreadCatalog
{
    /// <summary>Creates a thread without messages.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="threadId">An ID that the client chose, 1 to 128 letters, digits, <c>-</c>, <c>_</c> and <c>.</c>, or <see langword="null"/> for one of the host.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The thread.</returns>
    /// <exception cref="AgentHostException">
    /// The ID is not valid or the principal has a thread of that ID already, or the workspace has <see cref="AgentHostLimits.MaxThreadsPerWorkspace"/> threads (<c>PSA4110</c>).
    /// </exception>
    ValueTask<ThreadInfo> CreateAsync(Principal principal, string workspaceId, string? threadId = null, CancellationToken cancellationToken = default);

    /// <summary>Lists the threads of a workspace.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The threads, the oldest first.</returns>
    ValueTask<IReadOnlyList<ThreadInfo>> ListAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Reads a thread with its messages.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The thread.</returns>
    ValueTask<AgentThread> GetAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken = default);

    /// <summary>Finds the workspace that a thread belongs to, for a door whose clients name only the thread.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The ID of the workspace, or <see langword="null"/> when the principal has no such thread, whether or not somebody else has.</returns>
    ValueTask<string?> FindWorkspaceAsync(Principal principal, string threadId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Goes back in a thread: the messages after a position stay for the record, and the model does not see them any more (FR-AGT-206). The deck does not change. A run can
    /// do the same in one step with its start (<see cref="RunRequest.Position"/>).
    /// </summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="position">The position.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The thread, with the messages that were left behind.</returns>
    /// <exception cref="AgentHostException">
    /// The thread has no such message, or it was left behind before (<c>PSA4110</c>), or a run of the thread goes on (<c>PSA4102</c>) or waits for a person (<c>PSA4103</c>).
    /// </exception>
    ValueTask<AgentThread> RewindAsync(
        Principal principal, string workspaceId, string threadId, ThreadPosition position, CancellationToken cancellationToken = default);

    /// <summary>Deletes a thread with its messages. The deck stays as it is, also what runs of the thread changed.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="threadId">The ID of the thread.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the thread is gone.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such thread (<c>PSA4101</c>), or a run of the thread goes on (<c>PSA4102</c>) or waits for a person (<c>PSA4103</c>).
    /// </exception>
    ValueTask DeleteAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken = default);
}
