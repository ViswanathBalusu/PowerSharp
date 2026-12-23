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

    private PresentationSession Session => Workspace.Owner.Session;

    private DeckHandle Deck => Workspace.Deck?.Handle ?? throw new InvalidOperationException("The deck was not asked for.");

    /// <summary>Runs a function that reads the deck. The session runs the functions on one deck one after another.</summary>
    internal ValueTask<TResult> ReadAsync<TResult>(Func<Presentation, TResult> read, CancellationToken cancellationToken)
    {
        return Session.ReadAsync(Deck, read, cancellationToken);
    }

    internal ValueTask<ApplyResult> ApplyAsync(ApplyRequest request, string? origin, CancellationToken cancellationToken)
    {
        RequireExclusive();
        return Session.ApplyAsync(Deck, request, origin, cancellationToken);
    }

    internal ValueTask<ChangeSet?> UndoAsync(string? origin, CancellationToken cancellationToken)
    {
        RequireExclusive();
        return Session.UndoAsync(Deck, origin, cancellationToken);
    }

    internal ValueTask<ChangeSet?> RedoAsync(string? origin, CancellationToken cancellationToken)
    {
        RequireExclusive();
        return Session.RedoAsync(Deck, origin, cancellationToken);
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
