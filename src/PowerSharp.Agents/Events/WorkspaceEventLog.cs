// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Agents;

/// <summary>
/// The last events of a workspace, for subscribers that come back (FR-AGT-052). It keeps so many events and so many bytes; the oldest go first, and who needs one of
/// them gets the whole state instead. The caller lets one thread at a time in.
/// </summary>
internal sealed class WorkspaceEventLog(long start, int maxEvents, long maxBytes)
{
    private readonly Queue<WorkspaceUpdate> _events = new();
    private long _last = start;
    private long _bytes;

    /// <summary>Gets the number of events that are kept.</summary>
    internal int Count => _events.Count;

    /// <summary>Gets about how many bytes the events take.</summary>
    internal long Bytes => _bytes;

    internal void Add(WorkspaceUpdate item)
    {
        if (item.Sequence != _last + 1)
        {
            throw new ArgumentException("The numbers of the events have a gap.", nameof(item));
        }

        _last = item.Sequence;
        _events.Enqueue(item);
        _bytes += item.Size;
        while (_events.Count > maxEvents || _bytes > maxBytes)
        {
            _bytes -= _events.Dequeue().Size;
        }
    }

    /// <summary>Gets the events after a number, or <see langword="null"/> when some of them are gone or the number was never reached.</summary>
    internal WorkspaceUpdate[]? After(long sequence)
    {
        long first = _last - _events.Count;
        if (sequence < first || sequence > _last)
        {
            return null;
        }

        WorkspaceUpdate[] all = [.. _events];
        return all[(int)(sequence - first)..];
    }
}
