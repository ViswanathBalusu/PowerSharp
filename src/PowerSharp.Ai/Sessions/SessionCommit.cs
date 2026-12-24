// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.AgentInterface;

namespace PowerSharp.Ai;

/// <summary>What changed a deck of a session.</summary>
public enum SessionCommitKind
{
    /// <summary>A batch of operations was applied, whole or in part.</summary>
    Apply,

    /// <summary>A deck was built from an outline.</summary>
    Build,

    /// <summary>The newest change was taken back.</summary>
    Undo,

    /// <summary>A change that was taken back was made again.</summary>
    Redo,

    /// <summary>The deck was saved.</summary>
    Save,

    /// <summary>The deck was closed.</summary>
    Close,
}

/// <summary>
/// The notification that a <see cref="PresentationSession"/> publishes after each committed change of a deck (FR-AIS-107). It is a copy of facts about
/// something that has happened: whoever gets it can neither stop nor alter the change.
/// </summary>
public sealed record SessionCommit
{
    internal SessionCommit(DeckHandle deck, SessionCommitKind kind, long versionBefore, long versionAfter, CommitRefs refs, string? origin)
    {
        Deck = deck;
        Kind = kind;
        VersionBefore = versionBefore;
        VersionAfter = versionAfter;
        Created = refs.Created;
        Changed = refs.Changed;
        Deleted = refs.Deleted;
        Origin = origin;
    }

    /// <summary>Gets the number of the notification in its session, from 1 without gaps: the order in which the changes were committed.</summary>
    public long Sequence { get; internal init; }

    /// <summary>Gets the handle of the deck.</summary>
    public DeckHandle Deck { get; }

    /// <summary>Gets what changed the deck.</summary>
    public SessionCommitKind Kind { get; }

    /// <summary>Gets the version of the deck before the change; 0 for a deck that was built. A save and a close leave the version as it is.</summary>
    public long VersionBefore { get; }

    /// <summary>Gets the version of the deck after the change.</summary>
    public long VersionAfter { get; }

    /// <summary>Gets the refs of the elements that the change created.</summary>
    public IReadOnlyList<ElementRef> Created { get; }

    /// <summary>Gets the refs of the elements that the change altered. It is the deck itself when an undo or a redo concerns a change that was not made through the session.</summary>
    public IReadOnlyList<ElementRef> Changed { get; }

    /// <summary>Gets the refs of the elements that the change deleted; they no longer resolve.</summary>
    public IReadOnlyList<ElementRef> Deleted { get; }

    /// <summary>Gets the origin tag that the caller gave, or <see langword="null"/>.</summary>
    public string? Origin { get; }
}

/// <summary>The refs that a change touched, each once and in the order of the change. The lists are read-only.</summary>
internal sealed record CommitRefs(IReadOnlyList<ElementRef> Created, IReadOnlyList<ElementRef> Changed, IReadOnlyList<ElementRef> Deleted)
{
    internal static CommitRefs None { get; } = new([], [], []);

    internal static CommitRefs WholeDeck { get; } = new([], Array.AsReadOnly([ElementRef.Deck]), []);

    /// <summary>Gets the refs of the change that takes this one back.</summary>
    internal CommitRefs Reversed => new(Deleted, Changed, Created);

    internal static CommitRefs Of(AgentInterface.Operations.ApplyResult result)
    {
        return Of(result.Operations);
    }

    internal static CommitRefs Of(IReadOnlyList<AgentInterface.Operations.OperationResult> operations)
    {
        var created = new OrderedSet();
        var changed = new OrderedSet();
        var deleted = new OrderedSet();
        foreach (AgentInterface.Operations.OperationResult operation in operations)
        {
            foreach (ElementRef item in operation.Created)
            {
                // An element that a batch deletes and puts back is a changed one.
                (deleted.Remove(item) ? changed : created).Add(item);
            }

            foreach (ElementRef item in operation.Changed)
            {
                if (!created.Contains(item))
                {
                    changed.Add(item);
                }
            }

            foreach (ElementRef item in operation.Deleted)
            {
                _ = changed.Remove(item);
                if (!created.Remove(item))
                {
                    deleted.Add(item);
                }
            }
        }

        return new CommitRefs(created.ToList(), changed.ToList(), deleted.ToList());
    }

    internal static CommitRefs OfCreated(IEnumerable<ElementRef> refs)
    {
        var created = new OrderedSet();
        foreach (ElementRef item in refs)
        {
            created.Add(item);
        }

        return new CommitRefs(created.ToList(), [], []);
    }

    private sealed class OrderedSet
    {
        private readonly OrderedDictionary<ElementRef, bool> _items = [];

        internal void Add(ElementRef item)
        {
            _ = _items.TryAdd(item, true);
        }

        internal bool Contains(ElementRef item)
        {
            return _items.ContainsKey(item);
        }

        internal bool Remove(ElementRef item)
        {
            return _items.Remove(item);
        }

        internal ReadOnlyCollection<ElementRef> ToList()
        {
            return Array.AsReadOnly<ElementRef>([.. _items.Keys]);
        }
    }
}
