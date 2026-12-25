// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Agents;

/// <summary>Brings decks to the store (FR-AGT-027): some time after the last change by itself, and at the other save points when it is called.</summary>
internal sealed class WorkspaceSaver(IWorkspaceStore store, TimeProvider clock, AgentHostLimits limits, BackgroundTasks tasks)
{
    private static readonly TimeSpan s_longestDelay = TimeSpan.FromMinutes(5);

    private readonly OperationLogBinding _log = new(store, limits.MaxOperationLogBytes);

    /// <summary>Starts the time to the save anew after a change.</summary>
    internal void Schedule(Workspace workspace)
    {
        // After failures the time doubles, up to five minutes, so that a store that is down is not asked every few seconds.
        double factor = DeterministicMath.Pow(2, Math.Min(workspace.FailedSaves, 16));
        TimeSpan delay = limits.SaveDelay;
        TimeSpan wait = delay >= s_longestDelay ? delay : TimeSpan.FromTicks((long)Math.Min(delay.Ticks * factor, s_longestDelay.Ticks));
        workspace.StartSaveTimer(clock, wait, due => tasks.Start(() => SaveLaterAsync(due)));
    }

    /// <summary>Saves the deck if it has changes that are not stored. The caller has the lock of the workspace alone.</summary>
    /// <exception cref="AgentHostException">The deck was not saved. It stays in memory, and the next try is scheduled.</exception>
    internal async ValueTask SaveAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        if (workspace.Record is not { } record)
        {
            return;
        }

        if (workspace.Deck is not { } deck || !workspace.HasUnsavedChanges)
        {
            await SaveRunAsync(workspace, cancellationToken).ConfigureAwait(false);
            return;
        }

        // Counted before the deck is written: a change that comes in meanwhile past the lock is saved again rather than forgotten.
        long changes = workspace.Changes;
        Principal principal = workspace.Owner.Principal;
        try
        {
            AgentHostException? failure = await TrySaveLogAsync(workspace, cancellationToken).ConfigureAwait(false);
            (long present, int slides) = await workspace.Owner.Session.ReadAsync(
                deck.Handle, presentation => (presentation.Version, presentation.Slides.Count), cancellationToken).ConfigureAwait(false);
            record = record with { UpdatedAt = clock.GetUtcNow(), DeckVersion = present, SlideCount = slides, Run = StoredRunOf(workspace) };
            await UpdateAsync(
                principal,
                record,
                (stream, token) => workspace.Owner.Session.SaveAsync(deck.Handle, stream, DocumentFormat.Pptx, cancellationToken: token),
                cancellationToken).ConfigureAwait(false);
            workspace.Record = record;

            // Saving can fit text, which gives the deck another version.
            long version = await VersionAsync(workspace, deck, cancellationToken).ConfigureAwait(false);
            if (version != record.DeckVersion)
            {
                record = record with { DeckVersion = version };
                await UpdateAsync(principal, record, null, cancellationToken).ConfigureAwait(false);
                workspace.Record = record;
            }

            if (failure is not null)
            {
                throw HostErrors.Store("The deck was saved, and the log of its changes was not.", failure);
            }

            workspace.MarkSaved(changes);
        }
        catch (AgentHostException)
        {
            workspace.MarkSaveFailed();
            Schedule(workspace);
            throw;
        }
    }

    // The log comes first: when the process ends between the two, it has a change too many rather than one too few. A log that cannot be written does not keep the deck from
    // being saved.
    private async ValueTask<AgentHostException?> TrySaveLogAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        try
        {
            await _log.SaveAsync(workspace, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (AgentHostException exception)
        {
            return exception;
        }
    }

    /// <summary>Notes in the store which run is active, if that is not there yet. The deck is left as it is. The caller has the lock of the workspace alone.</summary>
    /// <exception cref="AgentHostException">The store failed. The next try is scheduled.</exception>
    internal async ValueTask SaveRunAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        StoredRun? run = StoredRunOf(workspace);
        if (workspace.Record is not { } record || record.Run == run)
        {
            return;
        }

        try
        {
            record = record with { Run = run };
            await UpdateAsync(workspace.Owner.Principal, record, null, cancellationToken).ConfigureAwait(false);
            workspace.Record = record;
            if (workspace.FailedSaves > 0 && !workspace.HasUnsavedChanges)
            {
                workspace.MarkSaved(workspace.Changes);
            }
        }
        catch (AgentHostException)
        {
            workspace.MarkSaveFailed();
            Schedule(workspace);
            throw;
        }
    }

    private static StoredRun? StoredRunOf(Workspace workspace)
    {
        return workspace.Run is { IsActive: true } run ? run.Stored : null;
    }

    private static ValueTask<long> VersionAsync(Workspace workspace, Workspace.OpenHandle deck, CancellationToken cancellationToken)
    {
        return workspace.Owner.Session.ReadAsync(deck.Handle, presentation => presentation.Version, cancellationToken);
    }

    private async ValueTask UpdateAsync(
        Principal principal, WorkspaceRecord record, Func<System.IO.Stream, CancellationToken, ValueTask>? writeDeck, CancellationToken cancellationToken)
    {
        if (!await StoreCall.RunAsync(() => store.UpdateAsync(principal, record, writeDeck, cancellationToken), cancellationToken).ConfigureAwait(false))
        {
            throw HostErrors.Store("The workspace is not in the store any more.");
        }
    }

    private async Task SaveLaterAsync(Workspace workspace)
    {
        using WorkspaceLock.Holder holder = await workspace.Lock.EnterAsync(exclusive: true, CancellationToken.None).ConfigureAwait(false);
        if (workspace.IsRetired)
        {
            return;
        }

        try
        {
            await SaveAsync(workspace, CancellationToken.None).ConfigureAwait(false);
        }
        catch (AgentHostException)
        {
            // The information about the workspace has the code, and the next try is scheduled.
        }
    }
}
