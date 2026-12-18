// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// A named mark in the history of a presentation (spec 38 section 6.5, FR-AIX-151): the state of the presentation after one change set, which
/// <see cref="PresentationHistory.UndoTo"/> goes back to. Create one with <see cref="PresentationHistory.Checkpoint"/>; list them with
/// <see cref="PresentationHistory.Checkpoints"/>.
/// </summary>
/// <remarks>
/// <para>
/// A checkpoint is read-only. It stays in the list as long as undo can reach its state: it goes when the change sets before it are discarded
/// for <see cref="HistoryOptions.MaxBytes"/> and when a new change set ends the change sets that were undone after it, and the list is
/// emptied when the history is cleared after a failed undo or redo.
/// </para>
/// </remarks>
public sealed class HistoryCheckpoint
{
    internal HistoryCheckpoint(string name, long changeSetId, long version)
    {
        Name = name;
        ChangeSetId = changeSetId;
        Version = version;
    }

    /// <summary>Gets the name the checkpoint was made with; names are compared ordinally.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the number (<see cref="ChangeSet.Id"/>) of the change set that was the newest when the checkpoint was made, the last one that
    /// belongs to the marked state. When the history held no change set then, it is the number of the last change set that was discarded for
    /// <see cref="HistoryOptions.MaxBytes"/>, or 0 when none was.
    /// </summary>
    public long ChangeSetId { get; }

    /// <summary>Gets the <c>Presentation.Version</c> at the time the checkpoint was made.</summary>
    public long Version { get; }
}

/// <summary>The checkpoints of one history, in the order they were made; a checkpoint made again under a name moves to the end.</summary>
internal sealed class CheckpointList
{
    private readonly List<HistoryCheckpoint> _items = [];

    internal CheckpointList()
    {
        Items = _items.AsReadOnly();
    }

    /// <summary>Gets the checkpoints, live.</summary>
    internal IReadOnlyList<HistoryCheckpoint> Items { get; }

    /// <summary>Makes a checkpoint, replacing the one of the same name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="changeSetId">The newest change set at the time.</param>
    /// <param name="version">The presentation version at the time.</param>
    /// <returns>The checkpoint.</returns>
    internal HistoryCheckpoint Set(string name, long changeSetId, long version)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Name, name, StringComparison.Ordinal))
            {
                _items.RemoveAt(i);
                break;
            }
        }

        var checkpoint = new HistoryCheckpoint(name, changeSetId, version);
        _items.Add(checkpoint);
        return checkpoint;
    }

    /// <summary>Finds a checkpoint by name.</summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <returns>The checkpoint, or <see langword="null"/>.</returns>
    internal HistoryCheckpoint? Find(string name)
    {
        foreach (HistoryCheckpoint item in _items)
        {
            if (string.Equals(item.Name, name, StringComparison.Ordinal))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Removes the checkpoints that mark a state before the change set <paramref name="floorId"/> ended: the oldest sets were discarded.</summary>
    /// <param name="floorId">The number of the newest set that was discarded.</param>
    internal void RemoveBefore(long floorId)
    {
        _items.RemoveAll(item => item.ChangeSetId < floorId);
    }

    /// <summary>Removes the checkpoints that mark the state after one of the change sets that can no longer be made again.</summary>
    /// <param name="ended">The change sets that were undone and are now discarded.</param>
    internal void RemoveAfter(IReadOnlyList<ChangeSet> ended)
    {
        if (_items.Count == 0 || ended.Count == 0)
        {
            return;
        }

        _items.RemoveAll(item =>
        {
            foreach (ChangeSet set in ended)
            {
                if (set.Id == item.ChangeSetId)
                {
                    return true;
                }
            }

            return false;
        });
    }

    /// <summary>Removes every checkpoint.</summary>
    internal void Clear()
    {
        _items.Clear();
    }
}
