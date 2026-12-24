// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// A workspace that is in use or in memory. There is one object for a principal and an ID at a time. What it holds is changed only by who has
/// <see cref="Lock"/> alone; the counters and the time of the last use are read by others too.
/// </summary>
internal sealed class Workspace(WorkspaceOwner owner, string id)
{
    private readonly Lock _timerLock = new();
    private readonly RunUndoGuard[] _doors = [.. Enum.GetValues<ChangeChannel>().Select(static _ => new RunUndoGuard())];
    private ITimer? _saveTimer;
    private long _changes;
    private long _savedChanges;
    private long _lastUsed;

    internal WorkspaceOwner Owner { get; } = owner;

    internal string Id { get; } = id;

    internal WorkspaceLock Lock { get; } = new();

    /// <summary>Gets what lets one call at a time add an artifact. Several can export the deck at the same time, and each has to know how much room the others have taken.</summary>
    internal SemaphoreSlim ArtifactGate { get; } = new(1, 1);

    /// <summary>Gets or sets the record, or <see langword="null"/> when it was not read yet.</summary>
    internal WorkspaceRecord? Record
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Gets or sets the deck in the session of the owner, or <see langword="null"/> when it is not in memory.</summary>
    internal OpenHandle? Deck
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Gets the handle of the deck, which is made from the ID and so stays the same when the deck is loaded again (FR-AGT-023).</summary>
    internal DeckHandle Handle { get; } = HandleOf(id);

    /// <summary>Gets or sets the shared state, or <see langword="null"/> when nobody has asked for it or changed the deck since it was loaded.</summary>
    internal WorkspaceState? State
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets or sets the run that runs or waits, or the last one that ended since the workspace came into memory. A run is started by who has <see cref="Lock"/> alone, so
    /// there is one at a time (FR-AGT-091).
    /// </summary>
    internal AgentRun? Run
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Gets whether the workspace has to stay in memory: somebody watches it, or it has a run.</summary>
    internal bool IsInUse => State?.HasSubscribers == true || Run?.IsActive == true;

    /// <summary>Gets or sets how much of the operation log is stored, or <see langword="null"/> when nothing was looked up yet. Only the saver uses it.</summary>
    internal StoredLog? Log { get; set; }

    /// <summary>Gets or sets why the stored deck cannot be loaded.</summary>
    internal Exception? DeckFailure
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Gets or sets how many times in a row the deck could not be saved.</summary>
    internal int FailedSaves
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Gets or sets whether the object is out of use. Who waited for its lock starts again with another.</summary>
    internal bool IsRetired
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Gets the number of changes since the deck was loaded. The version of the deck does not serve here: an undo and another change can lead to the same one.</summary>
    internal long Changes => Interlocked.Read(ref _changes);

    /// <summary>Makes the handle of a workspace: both have 128 random bits as their only content.</summary>
    internal static DeckHandle HandleOf(string id)
    {
        return DeckHandle.TryParse("deck-" + id[2..], out DeckHandle handle) ? handle : throw new ArgumentException("The value is not the ID of a workspace.", nameof(id));
    }

    /// <summary>Gives the ID of the workspace whose deck has a handle.</summary>
    internal static string IdOf(DeckHandle handle)
    {
        return "w_" + handle.ToString()["deck-".Length..];
    }

    /// <summary>Gets what knows which changes a door without runs may take back (FR-AGT-365).</summary>
    internal RunUndoGuard UndoGuardOf(ChangeChannel channel)
    {
        return _doors[(int)channel];
    }

    /// <summary>Notes a change of the deck for the doors without runs. It comes before anybody else hears of the change.</summary>
    internal void FollowForDoors(SessionCommit commit)
    {
        var origin = OriginScope.Parse(commit.Origin);
        for (int i = 0; i < _doors.Length; i++)
        {
            _doors[i].OnCommit(commit, origin is { Kind: ChangeOriginKind.Agent, RunId: null } && (int)origin.Channel == i);
        }
    }

    internal bool HasUnsavedChanges => Changes != Interlocked.Read(ref _savedChanges);

    internal long LastUsed
    {
        get => Interlocked.Read(ref _lastUsed);
        set => Interlocked.Exchange(ref _lastUsed, value);
    }

    internal void Change()
    {
        _ = Interlocked.Increment(ref _changes);
    }

    internal void MarkSaved(long changes)
    {
        _ = Interlocked.Exchange(ref _savedChanges, changes);
        FailedSaves = 0;
        PublishFacts();
    }

    internal void MarkSaveFailed()
    {
        FailedSaves++;
        PublishFacts();
    }

    /// <summary>Brings into the shared state what is not in the deck: the title, whether everything is saved, and the failure of a save.</summary>
    internal void PublishFacts()
    {
        State?.Update(state => state with { Workspace = Complete(state.Workspace) });
    }

    /// <summary>Puts what is not in the deck into what the shared state tells about the workspace.</summary>
    internal WorkspaceSummary Complete(WorkspaceSummary summary)
    {
        return summary with
        {
            Title = Record?.Title ?? summary.Title,
            Saved = !HasUnsavedChanges,
            Error = FailedSaves > 0 ? AgentHostCodes.StoreFailure : null,
        };
    }

    /// <summary>Starts the time until the next save anew.</summary>
    internal void StartSaveTimer(TimeProvider clock, TimeSpan delay, Action<Workspace> save)
    {
        lock (_timerLock)
        {
            if (!IsRetired)
            {
                _saveTimer ??= clock.CreateTimer(_ => save(this), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                _ = _saveTimer.Change(delay, Timeout.InfiniteTimeSpan);
            }
        }
    }

    internal void Retire()
    {
        lock (_timerLock)
        {
            IsRetired = true;
            _saveTimer?.Dispose();
        }
    }

    /// <summary>A handle as an object, so that it can be read while another thread sets it.</summary>
    internal sealed record OpenHandle(DeckHandle Handle);
}
