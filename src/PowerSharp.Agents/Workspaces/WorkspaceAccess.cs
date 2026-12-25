// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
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

    /// <summary>Runs a function that reads the deck with what the session has made for it, such as the linter.</summary>
    internal ValueTask<TResult> ReadDeckAsync<TResult>(Func<OpenDeck, TResult> read, CancellationToken cancellationToken)
    {
        return Session.UseAsync(Deck, read, cancellationToken);
    }

    /// <summary>Runs a function that takes its time to read the deck, which stays as it is until the function has ended.</summary>
    internal ValueTask<TResult> ReadWhileAsync<TResult>(Func<Presentation, ValueTask<TResult>> read, CancellationToken cancellationToken)
    {
        return Session.UseWhileAsync(Deck, deck => read(deck.Presentation), cancellationToken);
    }

    /// <summary>Writes the deck as it is to a stream, as a file that nobody keeps. It does not count as a save, and the deck stays as it is.</summary>
    internal async ValueTask WriteAsync(Stream stream, CancellationToken cancellationToken)
    {
        _ = await ReadWhileAsync(
            async deck =>
            {
                await deck.SaveAsync(stream, DocumentFormat.Pptx, cancellationToken: cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Works with the deck and what belongs to it. Only for what leaves the deck as it is, or tells the session about its changes itself.</summary>
    internal ValueTask<TResult> UseAsync<TResult>(Func<OpenDeck, TResult> use, CancellationToken cancellationToken)
    {
        RequireExclusive();
        return Session.UseAsync(Deck, use, cancellationToken);
    }

    /// <summary>
    /// Applies a batch. When the call returns, the change is in the shared state and with the subscribers; so it is for the other changes.
    /// </summary>
    /// <param name="request">The batch.</param>
    /// <param name="origin">Where it comes from.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="sources">The decks that the batch copies slides from. They come from the host itself, never from the request.</param>
    internal ValueTask<ApplyResult> ApplyAsync(
        ApplyRequest request, OriginScope origin, CancellationToken cancellationToken, IReadOnlyDictionary<string, Presentation>? sources = null)
    {
        RequireExclusive();

        // Who a request says it comes from counts for nothing, also not for the operation log (FR-AGT-051). Without source decks of its own a batch would find the other decks of
        // the principal, and a workspace never reads another one.
        string tag = origin.ToTag();
        return Session.ApplyAsync(Deck, new ApplyRequest(request.Operations, request.Options with { Actor = tag, SourceDecks = sources ?? FrozenDictionary<string, Presentation>.Empty }), tag, cancellationToken);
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

    /// <summary>Takes changes back or makes them again, at a version of the deck that the caller has checked.</summary>
    /// <returns>How many changes there were, and the version of the deck after them.</returns>
    internal async ValueTask<(int Steps, long Version)> ReplayAsync(bool isUndo, int steps, long version, OriginScope origin, CancellationToken cancellationToken)
    {
        RequireExclusive();
        (List<ChangeSet>? sets, _, long after) = await Session.ReplayAsync(Deck, isUndo, steps, version, origin.ToTag(), cancellationToken).ConfigureAwait(false);
        return (sets?.Count ?? 0, after);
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
