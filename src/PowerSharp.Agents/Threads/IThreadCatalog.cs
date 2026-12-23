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
}
