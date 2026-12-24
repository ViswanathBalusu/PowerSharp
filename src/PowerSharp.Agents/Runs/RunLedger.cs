// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PowerSharp.Agents;

/// <summary>
/// The runs of each principal that the host remembers. A workspace knows only its last run, and lets go of it when it leaves the memory; a client that asks later how its run ended
/// finds it here. It is in memory only and bounded: the oldest runs that have ended are forgotten first, and those that go on never are.
/// </summary>
/// <param name="maxPerPrincipal">How many runs of a principal are remembered.</param>
/// <param name="maxRuns">How many runs of all principals are remembered.</param>
internal sealed class RunLedger(int maxPerPrincipal = RunLedger.MaxPerPrincipal, int maxRuns = RunLedger.MaxRuns)
{
    /// <summary>How many runs of a principal are remembered.</summary>
    internal const int MaxPerPrincipal = 1_000;

    /// <summary>How many runs of all principals are remembered.</summary>
    internal const int MaxRuns = 10_000;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, List<Entry>> _owners = new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> _all = new();

    /// <summary>Remembers a run that begins.</summary>
    internal void Begin(AgentRun run)
    {
        string owner = run.Context.Principal.Id;
        var entry = new Entry(owner, run.Id, run.Context.WorkspaceId) { Run = run };
        lock (_lock)
        {
            if (!_owners.TryGetValue(owner, out List<Entry>? runs))
            {
                _owners.Add(owner, runs = []);
            }

            if (runs.Count >= maxPerPrincipal && runs.Find(static item => item.Record is not null) is { } oldest)
            {
                _ = runs.Remove(oldest);
                _all.Remove(oldest.Node!);
            }

            runs.Add(entry);
            entry.Node = _all.AddLast(entry);
            if (_all.Count > maxRuns && _all.FirstOrDefault(static item => item.Record is not null) is { } first)
            {
                Remove(first);
            }
        }
    }

    /// <summary>Keeps how a run ended, and lets go of the run and its events.</summary>
    internal void End(AgentRun run)
    {
        RunRecord record = run.ToRecord();
        lock (_lock)
        {
            if (Find(run.Context.Principal, run.Id) is { } entry)
            {
                entry.Record = record;
                entry.Run = null;
            }
        }
    }

    /// <summary>Finds a run of a principal, or gives <see langword="null"/>: nobody learns whether the run of somebody else exists.</summary>
    internal RunRecord? FindRecord(Principal principal, string runId)
    {
        lock (_lock)
        {
            return Find(principal, runId)?.ToRecord();
        }
    }

    /// <summary>Gets the runs of a principal, the oldest first.</summary>
    internal IReadOnlyList<RunRecord> List(Principal principal)
    {
        lock (_lock)
        {
            return _owners.TryGetValue(principal.Id, out List<Entry>? runs) ? [.. runs.Select(static entry => entry.ToRecord())] : [];
        }
    }

    /// <summary>Forgets the runs of a workspace that is deleted: the names of its files go with it.</summary>
    internal void Drop(Principal principal, string workspaceId)
    {
        lock (_lock)
        {
            if (_owners.TryGetValue(principal.Id, out List<Entry>? runs))
            {
                foreach (Entry entry in runs.Where(entry => entry.WorkspaceId == workspaceId).ToArray())
                {
                    Remove(entry);
                }
            }
        }
    }

    private Entry? Find(Principal principal, string runId)
    {
        return _owners.TryGetValue(principal.Id, out List<Entry>? runs) ? runs.Find(entry => entry.RunId == runId) : null;
    }

    private void Remove(Entry entry)
    {
        List<Entry> runs = _owners[entry.Owner];
        _ = runs.Remove(entry);
        if (runs.Count == 0)
        {
            _ = _owners.Remove(entry.Owner);
        }

        _all.Remove(entry.Node!);
    }

    private sealed class Entry(string owner, string runId, string workspaceId)
    {
        internal string Owner { get; } = owner;

        internal string RunId { get; } = runId;

        internal string WorkspaceId { get; } = workspaceId;

        internal LinkedListNode<Entry>? Node { get; set; }

        /// <summary>Gets or sets the run, until its end is kept.</summary>
        internal AgentRun? Run { get; set; }

        /// <summary>Gets or sets how the run ended.</summary>
        internal RunRecord? Record { get; set; }

        internal RunRecord ToRecord()
        {
            return Record ?? Run!.ToRecord();
        }
    }
}
