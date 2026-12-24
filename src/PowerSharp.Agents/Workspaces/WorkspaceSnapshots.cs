// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// Keeps the last decks of a workspace that were saved at the start of a run and at a named checkpoint, and brings one back (FR-AGT-030). Undo ends when a workspace leaves the
/// memory; this is the way back after that.
/// </summary>
internal sealed class WorkspaceSnapshots(AgentHostOptions options, WorkspaceSaver saver)
{
    private const string HandlePrefix = "snapshot:";

    private readonly IWorkspaceStore _store = options.WorkspaceStore;

    /// <summary>Gets the handle under which the operation log names a snapshot as the source of slides.</summary>
    internal static string HandleOf(int number)
    {
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{HandlePrefix}{number}");
    }

    /// <summary>Reads the number of the snapshot from <see cref="HandleOf"/>, or <see langword="null"/> when it is another handle.</summary>
    internal static int? NumberOf(string? handle)
    {
        return handle?.StartsWith(HandlePrefix, StringComparison.Ordinal) == true
            && int.TryParse(handle.AsSpan(HandlePrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number)
            ? number
            : null;
    }

    /// <summary>Saves the deck, keeps a copy of what was saved, and lets the oldest snapshots go. The caller has the workspace alone.</summary>
    /// <returns>The snapshot, or <see langword="null"/> when the host keeps none.</returns>
    /// <exception cref="AgentHostException">The store failed. There is no new snapshot, and the deck is as it was.</exception>
    internal async ValueTask<WorkspaceSnapshot?> TakeAsync(
        WorkspaceAccess access, SnapshotReason reason, string? name, string? runId, CancellationToken cancellationToken)
    {
        int most = options.Limits.MaxSnapshotsPerWorkspace;
        if (most == 0)
        {
            return null;
        }

        Workspace workspace = access.Workspace;
        Principal principal = workspace.Owner.Principal;
        await saver.SaveAsync(workspace, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WorkspaceSnapshot> present = await ListAsync(principal, workspace.Id, cancellationToken).ConfigureAwait(false);

        // The last snapshot is never deleted to make room, so a number is not used twice.
        int number = present.Count == 0 ? 1 : present[^1].Number + 1;
        var snapshot = new WorkspaceSnapshot(number, options.TimeProvider.GetUtcNow(), reason, access.Record.SlideCount) { Name = name, RunId = runId };
        bool isStored = await StoreCall.RunAsync(
            () => _store.WriteSnapshotAsync(principal, workspace.Id, snapshot, (target, token) => CopyDeckAsync(principal, workspace.Id, target, token), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        if (!isStored)
        {
            throw HostErrors.Store("The workspace is not in the store any more.");
        }

        // From here on the snapshot is there. One that is too many after a failure goes with the next.
        foreach (WorkspaceSnapshot old in present.Take(Math.Max(0, present.Count + 1 - most)))
        {
            _ = await StoreCall.RunAsync(() => _store.DeleteSnapshotAsync(principal, workspace.Id, old.Number, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
        }

        return snapshot;
    }

    /// <summary>Lists the snapshots, the oldest first. The caller knows that the principal has the workspace.</summary>
    internal ValueTask<IReadOnlyList<WorkspaceSnapshot>> ListAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return StoreCall.RunAsync(() => _store.ListSnapshotsAsync(principal, workspaceId, cancellationToken), cancellationToken);
    }

    /// <summary>Loads the deck of a snapshot for reading.</summary>
    /// <exception cref="AgentHostException">There is no such snapshot (<c>PSA4110</c>), or it cannot be loaded (<c>PSA4114</c>).</exception>
    internal async ValueTask<Presentation> LoadAsync(Workspace workspace, int number, string pointer, CancellationToken cancellationToken)
    {
        Principal principal = workspace.Owner.Principal;
        Stream? stream = await StoreCall.RunAsync(() => _store.OpenSnapshotAsync(principal, workspace.Id, number, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (stream is null)
        {
            throw HostErrors.Rejected("The workspace has no such snapshot. The oldest ones go when there are too many.", pointer);
        }

        await using (stream.ConfigureAwait(false))
        {
            BlobStoreOptions blobs = new LoadOptions().Blobs;
            var load = new LoadOptions
            {
                TimeProvider = options.TimeProvider,
                Limits = options.Session.Limits,
                SourceAccess = blobs.AllowTemporaryFiles ? SourceAccess.CopyToTemp : SourceAccess.LoadIntoMemory,
            };
            try
            {
                return await Presentation.LoadAsync(stream, load, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is PowerSharpException and not AgentHostException or IOException)
            {
                throw HostErrors.Store("The snapshot cannot be loaded.", exception);
            }
        }
    }

    /// <summary>
    /// Puts the deck of a snapshot in the place of the present one, as one batch of operations that an undo takes back. The caller has the workspace alone and has checked the version.
    /// </summary>
    internal async ValueTask<ApplyResult> RestoreAsync(WorkspaceAccess access, int number, long version, OriginScope origin, CancellationToken cancellationToken)
    {
        using Presentation snapshot = await LoadAsync(access.Workspace, number, "/number", cancellationToken).ConfigureAwait(false);
        string handle = HandleOf(number);
        var sources = new Dictionary<string, Presentation>(StringComparer.Ordinal) { [handle] = snapshot };
        SnapshotRestorePlan plan = await access.ReadAsync(deck => SnapshotRestorePlan.Create(deck, snapshot, handle), cancellationToken).ConfigureAwait(false);

        // The checks of the changed slides would delay the answer, and the state has the findings anyway.
        ApplyOptions apply = ApplyOptions.Default with { IfMatchVersion = version, Lint = false };
        IReadOnlyList<DeckOperation> operations = plan.Operations;
        if (plan.NeedsRefs)
        {
            // Sections and custom shows name slides by their refs, which the copies get only now. A dry run gives the same refs as the batch after it (FR-AIX-034).
            ApplyResult dry = await access.ApplyAsync(new ApplyRequest(operations, apply with { DryRun = true }), origin, cancellationToken, sources).ConfigureAwait(false);
            if (!dry.Succeeded)
            {
                return dry;
            }

            operations = plan.Complete([.. dry.Operations.SelectMany(static operation => operation.Created)]);
        }

        return await access.ApplyAsync(new ApplyRequest(operations, apply), origin, cancellationToken, sources).ConfigureAwait(false);
    }

    private async ValueTask CopyDeckAsync(Principal principal, string workspaceId, Stream target, CancellationToken cancellationToken)
    {
        Stream deck = await _store.OpenDeckAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false) ?? throw HostErrors.Store("The stored deck is missing.");
        await using (deck.ConfigureAwait(false))
        {
            await deck.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
        }
    }
}
