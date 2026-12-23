// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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
    private ITimer? _saveTimer;
    private long _changes;
    private long _savedChanges;
    private long _lastUsed;

    internal WorkspaceOwner Owner { get; } = owner;

    internal string Id { get; } = id;

    internal WorkspaceLock Lock { get; } = new();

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
