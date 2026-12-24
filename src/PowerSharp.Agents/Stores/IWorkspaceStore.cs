// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Keeps the workspaces of each principal: a record, the deck as a PPTX file and the operation log (spec 41 section 4.2, IR-AGT-005). The host is given one in
/// <see cref="AgentHostOptions.WorkspaceStore"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every member names the principal, by whose <see cref="Principal.Id"/> alone the store finds a workspace. An ID that belongs to another principal, or that is
/// not an ID at all, is answered like one that does not exist, and is never used as a part of a path.
/// </para>
/// <para>
/// The members are called concurrently, but the host never changes one workspace from two calls at once. A change is complete or did not happen, also when the
/// process ends in the middle of it. A store reports a failure as <c>PSA4114</c> or as an exception of its own, which the host reports as <c>PSA4114</c>.
/// </para>
/// </remarks>
public interface IWorkspaceStore
{
    /// <summary>Lists the workspaces of a principal.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The IDs, in any order, also of workspaces whose record cannot be read.</returns>
    ValueTask<IReadOnlyList<string>> ListAsync(Principal principal, CancellationToken cancellationToken);

    /// <summary>Reads the record of a workspace.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The record, or <see langword="null"/> when the principal has no such workspace.</returns>
    ValueTask<WorkspaceRecord?> GetAsync(Principal principal, string workspaceId, CancellationToken cancellationToken);

    /// <summary>Opens the deck of a workspace, also when its record cannot be read.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The deck as it was last saved, which the caller disposes, or <see langword="null"/> when the principal has no such workspace.</returns>
    ValueTask<Stream?> OpenDeckAsync(Principal principal, string workspaceId, CancellationToken cancellationToken);

    /// <summary>Stores a new workspace.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspace">The record.</param>
    /// <param name="writeDeck">Writes the deck to a stream, which it does not close.</param>
    /// <param name="cancellationToken">Cancels the call, after which there is no such workspace.</param>
    /// <returns>A task that ends when the workspace is stored.</returns>
    ValueTask CreateAsync(Principal principal, WorkspaceRecord workspace, Func<Stream, CancellationToken, ValueTask> writeDeck, CancellationToken cancellationToken);

    /// <summary>Replaces the record of a workspace, and its deck when one is given.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspace">The record.</param>
    /// <param name="writeDeck">Writes the deck to a stream, which it does not close, or <see langword="null"/> to keep the stored one.</param>
    /// <param name="cancellationToken">Cancels the call, which leaves the stored deck as it was.</param>
    /// <returns>Whether the principal has such a workspace. The call never brings back one that was deleted.</returns>
    ValueTask<bool> UpdateAsync(Principal principal, WorkspaceRecord workspace, Func<Stream, CancellationToken, ValueTask>? writeDeck, CancellationToken cancellationToken);

    /// <summary>Opens the operation log of a workspace: JSON Lines, one entry for each batch of operations, the oldest first (FR-AGT-054).</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The log as it was last written, which the caller disposes, or <see langword="null"/> when the principal has no such workspace or the workspace has no log yet.</returns>
    ValueTask<Stream?> OpenLogAsync(Principal principal, string workspaceId, CancellationToken cancellationToken);

    /// <summary>Replaces the operation log of a workspace.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="writeLog">Writes the log to a stream, which it does not close. It can read the present log with <see cref="OpenLogAsync"/> meanwhile.</param>
    /// <param name="cancellationToken">Cancels the call, which leaves the stored log as it was.</param>
    /// <returns>Whether the principal has such a workspace.</returns>
    ValueTask<bool> WriteLogAsync(Principal principal, string workspaceId, Func<Stream, CancellationToken, ValueTask> writeLog, CancellationToken cancellationToken);

    /// <summary>Lists the snapshots of a workspace (FR-AGT-030).</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The snapshots, ordered by their numbers; none when the principal has no such workspace.</returns>
    ValueTask<IReadOnlyList<WorkspaceSnapshot>> ListSnapshotsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken);

    /// <summary>Opens the deck of a snapshot.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="number">The number of the snapshot.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The deck, which the caller disposes, or <see langword="null"/> when the principal has no such workspace or the workspace no such snapshot.</returns>
    ValueTask<Stream?> OpenSnapshotAsync(Principal principal, string workspaceId, int number, CancellationToken cancellationToken);

    /// <summary>Stores a snapshot. It is listed when all of it is stored, and not before.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="snapshot">The snapshot, with a number that the workspace has not used yet.</param>
    /// <param name="writeDeck">Writes the deck to a stream, which it does not close. It can read the stored deck with <see cref="OpenDeckAsync"/> meanwhile.</param>
    /// <param name="cancellationToken">Cancels the call, after which there is no such snapshot.</param>
    /// <returns>Whether the principal has such a workspace.</returns>
    ValueTask<bool> WriteSnapshotAsync(
        Principal principal, string workspaceId, WorkspaceSnapshot snapshot, Func<Stream, CancellationToken, ValueTask> writeDeck, CancellationToken cancellationToken);

    /// <summary>Deletes a snapshot.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="number">The number of the snapshot.</param>
    /// <param name="cancellationToken">Cancels the call before anything is deleted.</param>
    /// <returns>Whether there was such a snapshot.</returns>
    ValueTask<bool> DeleteSnapshotAsync(Principal principal, string workspaceId, int number, CancellationToken cancellationToken);

    /// <summary>Deletes a workspace with its snapshots. A store that keeps threads and files with it deletes those as well.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="workspaceId">The ID.</param>
    /// <param name="cancellationToken">Cancels the call before anything is deleted.</param>
    /// <returns>Whether the principal had such a workspace.</returns>
    ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, CancellationToken cancellationToken);
}
