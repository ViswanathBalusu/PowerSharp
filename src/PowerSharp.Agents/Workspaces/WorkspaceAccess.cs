// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The use of a workspace by one call: everything that reads or changes its deck goes through here, under the lock of the workspace. A reader sees one version of
/// the deck until it disposes the object, over any number of reads.
/// </summary>
internal sealed class WorkspaceAccess(WorkspaceLoader loader, Workspace workspace, WorkspaceLock.Holder holder) : IDisposable
{
    internal Workspace Workspace { get; } = workspace;

    internal WorkspaceRecord Record => Workspace.Record ?? throw new InvalidOperationException("The record was not asked for.");

    internal WorkspaceState State => Workspace.State ?? throw new InvalidOperationException("The state was not asked for.");

    private PresentationSession Session => Workspace.Owner.Session;

    private DeckHandle Deck => Workspace.Deck?.Handle ?? throw new InvalidOperationException("The deck was not asked for.");

    /// <summary>Runs a function that reads the deck. The session runs the functions on one deck one after another.</summary>
    internal ValueTask<TResult> ReadAsync<TResult>(Func<Presentation, TResult> read, CancellationToken cancellationToken)
    {
        return Session.ReadAsync(Deck, read, cancellationToken);
    }

    /// <summary>
    /// Applies a batch. When the call returns, the change is in the shared state and with the subscribers; so it is for the other changes.
    /// </summary>
    internal ValueTask<ApplyResult> ApplyAsync(ApplyRequest request, OriginScope origin, CancellationToken cancellationToken)
    {
        RequireExclusive();

        // Who a request says it comes from counts for nothing, also not for the operation log (FR-AGT-051).
        string tag = origin.ToTag();
        return Session.ApplyAsync(Deck, new ApplyRequest(request.Operations, request.Options with { Actor = tag }), tag, cancellationToken);
    }

    internal ValueTask<ChangeSet?> UndoAsync(OriginScope origin, CancellationToken cancellationToken)
    {
        RequireExclusive();
        return Session.UndoAsync(Deck, origin.ToTag(), cancellationToken);
    }

    internal ValueTask<ChangeSet?> RedoAsync(OriginScope origin, CancellationToken cancellationToken)
    {
        RequireExclusive();
        return Session.RedoAsync(Deck, origin.ToTag(), cancellationToken);
    }

    /// <summary>Begins to deliver the events of the workspace. The subscription lives longer than this object, and keeps the workspace in memory.</summary>
    internal WorkspaceState.Subscription Subscribe(long afterSequence)
    {
        return State.Subscribe(afterSequence, () => loader.Touch(Workspace));
    }

    public void Dispose()
    {
        loader.Release(Workspace, holder);
    }

    private void RequireExclusive()
    {
        if (!holder.IsExclusive)
        {
            throw new InvalidOperationException("The workspace is locked for reading.");
        }
    }
}
