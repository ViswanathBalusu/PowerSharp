// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agents;

/// <content>
/// What a person changes without an agent (FR-AGT-163). Every change goes through the operations or the history of the deck, at the version that the person saw or not at all,
/// and reaches the change feed and the state like those of an agent.
/// </content>
public sealed partial class AgentHost
{
    /// <summary>The most changes that one undo or redo covers.</summary>
    public const int MaxHistorySteps = 100;

    /// <summary>The most checkpoints of a deck.</summary>
    public const int MaxCheckpoints = 100;

    /// <summary>Applies a batch of operations for a person: all of it, or none when it is atomic.</summary>
    /// <param name="edit">The batch.</param>
    /// <param name="cancellationToken">Cancels the call. A batch that is cancelled leaves the deck as it was.</param>
    /// <returns>The result. A batch that the deck does not take, or that was made for another version of it, is rejected in the result and changes nothing.</returns>
    /// <exception cref="AgentHostException">The principal has no such workspace (<c>PSA4101</c>), or the version is missing (<c>PSA4110</c>).</exception>
    public async ValueTask<UserEditResult> ApplyUserEditAsync(UserEdit edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(edit.Request);
        RequireVersion(edit.Request.Options.IfMatchVersion);
        OriginScope origin = OriginOf(edit.Channel);
        using WorkspaceAccess access = await _workspaces.AcquireAsync(edit.Principal, edit.WorkspaceId, exclusive: true, cancellationToken).ConfigureAwait(false);
        ApplyResult result = await access.ApplyAsync(edit.Request, origin, cancellationToken).ConfigureAwait(false);
        return new UserEditResult(result.VersionBefore, result.VersionAfter)
        {
            Apply = result,
            ErrorCode = result.Status == ApplyStatus.Rejected && result.Errors.Count > 0 ? result.Errors[0].Code : null,
        };
    }

    /// <summary>Takes back the newest changes of a deck, whoever made them.</summary>
    /// <param name="edit">The deck, and the version that the person saw.</param>
    /// <param name="steps">How many changes, from 1 to <see cref="MaxHistorySteps"/>. When there are fewer, all are taken back.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What was done. The version of the deck grows with each change that is taken back.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>); or the version is missing, the number of steps is out of range, or one of the changes cannot be taken back
    /// (<c>PSA4110</c>). Nothing is changed then.
    /// </exception>
    public ValueTask<UserEditResult> UndoAsync(UserHistoryEdit edit, int steps = 1, CancellationToken cancellationToken = default)
    {
        return ReplayAsync(edit, isUndo: true, _ => CheckSteps(steps), cancellationToken);
    }

    /// <summary>Makes the changes again that were taken back last.</summary>
    /// <param name="edit">The deck, and the version that the person saw.</param>
    /// <param name="steps">How many changes, from 1 to <see cref="MaxHistorySteps"/>. When there are fewer, all are made again.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="AgentHostException">As for <see cref="UndoAsync"/>.</exception>
    public ValueTask<UserEditResult> RedoAsync(UserHistoryEdit edit, int steps = 1, CancellationToken cancellationToken = default)
    {
        return ReplayAsync(edit, isUndo: false, _ => CheckSteps(steps), cancellationToken);
    }

    /// <summary>
    /// Gives the present state of a deck a name, to go back to with <see cref="UndoToCheckpointAsync"/>. A name that is in use already moves to the present state. The deck is saved
    /// as well and kept as a snapshot, which <see cref="RestoreSnapshotAsync"/> brings back also after the workspace has left the memory.
    /// </summary>
    /// <param name="edit">The deck, and the version that the person saw.</param>
    /// <param name="name">The name, from 1 to 200 characters.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The checkpoint, or <see langword="null"/> when the deck has another version by now; there is no new checkpoint then.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>); or the version is missing, the name is not one, or the deck has <see cref="MaxCheckpoints"/> already (<c>PSA4110</c>); or the
    /// snapshot could not be stored (<c>PSA4114</c>), and the checkpoint is there only for undo.
    /// </exception>
    public async ValueTask<WorkspaceCheckpoint?> CreateCheckpointAsync(UserHistoryEdit edit, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(name);
        RequireVersion(edit.IfMatchVersion);
        _ = OriginOf(edit.Channel);
        string clean = HostText.RequireTitle(name, "/name");
        using WorkspaceAccess access = await _workspaces.AcquireAsync(edit.Principal, edit.WorkspaceId, exclusive: true, cancellationToken).ConfigureAwait(false);
        WorkspaceCheckpoint? made = await access.UseAsync(
            open =>
            {
                PresentationHistory history = open.History;
                if (open.Presentation.Version != edit.IfMatchVersion)
                {
                    return null;
                }

                if (history.Checkpoints.Count >= MaxCheckpoints && !history.Checkpoints.Any(checkpoint => checkpoint.Name == clean))
                {
                    throw HostErrors.Rejected("The deck has as many checkpoints as the host allows.", "/name");
                }

                return ToCheckpoint(history.Checkpoint(clean));
            },
            cancellationToken).ConfigureAwait(false);
        if (made is not null)
        {
            _ = await _workspaces.Snapshots.TakeAsync(access, SnapshotReason.Checkpoint, clean, null, cancellationToken).ConfigureAwait(false);
        }

        return made;
    }

    /// <summary>Lists the checkpoints of a deck in the order in which they were made.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The checkpoints that the history still reaches.</returns>
    /// <exception cref="AgentHostException">The principal has no such workspace (<c>PSA4101</c>).</exception>
    public async ValueTask<IReadOnlyList<WorkspaceCheckpoint>> GetCheckpointsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await _workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken).ConfigureAwait(false);
        return await access.ReadAsync(deck => Array.AsReadOnly<WorkspaceCheckpoint>([.. deck.History!.Checkpoints.Select(ToCheckpoint)]), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes back every change since a checkpoint, whoever made it. <see cref="RedoAsync"/> can make them again.</summary>
    /// <param name="edit">The deck, and the version that the person saw.</param>
    /// <param name="name">The name of the checkpoint.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>); or the version is missing, there is no such checkpoint, its state is ahead of the present one, or a change since then
    /// cannot be taken back (<c>PSA4110</c>). Nothing is changed then.
    /// </exception>
    public ValueTask<UserEditResult> UndoToCheckpointAsync(UserHistoryEdit edit, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        return ReplayAsync(
            edit,
            isUndo: true,
            history =>
            {
                HistoryCheckpoint checkpoint = history.Checkpoints.FirstOrDefault(item => item.Name == name)
                    ?? throw HostErrors.Rejected("The deck has no such checkpoint.", "/name");
                return history.UndoneChangeSets.Any(set => set.Id == checkpoint.ChangeSetId)
                    ? throw HostErrors.Rejected("The checkpoint is ahead of the deck: redo the changes that were taken back.", "/name")
                    : history.ChangeSets.Count(set => set.Id > checkpoint.ChangeSetId);
            },
            cancellationToken);
    }

    private static WorkspaceCheckpoint ToCheckpoint(HistoryCheckpoint checkpoint)
    {
        return new WorkspaceCheckpoint(checkpoint.Name, checkpoint.Version);
    }

    private static int CheckSteps(int steps)
    {
        return steps is >= 1 and <= MaxHistorySteps ? steps : throw HostErrors.Rejected("One call covers 1 to 100 changes.", "/steps");
    }

    private static void RequireVersion(long? version)
    {
        if (version is null)
        {
            throw HostErrors.Rejected("An edit names the version of the deck that it was made for.", "/ifMatchVersion");
        }
    }

    private static OriginScope OriginOf(ChangeChannel channel)
    {
        return Enum.IsDefined(channel) ? OriginScope.User(channel) : throw new ArgumentOutOfRangeException(nameof(channel), channel, "The channel is not defined.");
    }

    private async ValueTask<UserEditResult> ReplayAsync(UserHistoryEdit edit, bool isUndo, Func<PresentationHistory, int> countSteps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(edit);
        RequireVersion(edit.IfMatchVersion);
        OriginScope origin = OriginOf(edit.Channel);
        using WorkspaceAccess access = await _workspaces.AcquireAsync(edit.Principal, edit.WorkspaceId, exclusive: true, cancellationToken).ConfigureAwait(false);
        (long version, int steps) = await access.UseAsync(
            open =>
            {
                long present = open.Presentation.Version;
                return (present, present == edit.IfMatchVersion ? CountSteps(open.History) : 0);
            },
            cancellationToken).ConfigureAwait(false);
        if (version != edit.IfMatchVersion)
        {
            return new UserEditResult(version, version) { ErrorCode = PsaCodes.StaleRead };
        }

        (int done, long after) = steps == 0 ? (0, version) : await access.ReplayAsync(isUndo, steps, version, origin, cancellationToken).ConfigureAwait(false);
        return new UserEditResult(version, after) { Steps = done };

        int CountSteps(PresentationHistory history)
        {
            int count = countSteps(history);
            return !isUndo || history.ChangeSets.TakeLast(count).All(static set => set.IsReversible)
                ? count
                : throw HostErrors.Rejected("One of the changes cannot be taken back.");
        }
    }
}
