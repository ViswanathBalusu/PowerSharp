// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Finds the tasks of a principal. They are the runs that the host remembers and that came through A2A. A request that the host refused has no run, but A2A gives it a task that
/// ends at once, so the last of these are kept here. Every look-up names the principal, and what belongs to somebody else is not there (FR-AGT-262).
/// </summary>
internal sealed class TaskCatalog(AgentHost host)
{
    /// <summary>How many refused requests of a principal are kept.</summary>
    internal const int MaxRefusedPerPrincipal = 100;

    /// <summary>How many refused requests are kept in all.</summary>
    internal const int MaxRefused = 1_000;

    private readonly Lock _lock = new();
    private readonly Queue<(string Owner, A2ATask Task)> _refused = new();

    /// <summary>Finds a task.</summary>
    /// <exception cref="A2AException">The principal has no such task.</exception>
    internal A2ATask Get(Principal principal, string id)
    {
        return Find(principal, id) ?? throw A2AError.TaskNotFound.Because();
    }

    internal A2ATask? Find(Principal principal, string id)
    {
        return host.FindRun(principal, id) is { Channel: ChangeChannel.A2A } run ? Of(run) : GetRefused(principal).FirstOrDefault(task => task.Id == id);
    }

    /// <summary>Gets all tasks of a principal, the one that changed last first.</summary>
    internal IReadOnlyList<A2ATask> List(Principal principal)
    {
        return
        [
            .. host.GetRuns(principal).Where(run => run.Channel == ChangeChannel.A2A).Select(Of).Concat(GetRefused(principal))
                .OrderByDescending(task => task.ChangedAt).ThenByDescending(task => task.Id, StringComparer.Ordinal),
        ];
    }

    /// <summary>Makes the task of a request that the host refused.</summary>
    /// <param name="principal">Who asked.</param>
    /// <param name="contextId">The thread, or <see langword="null"/> when there is none.</param>
    /// <param name="state">How the task ends.</param>
    /// <param name="refusal">Why.</param>
    internal A2ATask Refuse(Principal principal, string? contextId, string state, AgentHostException refusal)
    {
        AgentHostOptions options = host.Options;
        var task = new A2ATask(NewId(options, EntityKind.Run), contextId ?? NewId(options, EntityKind.Thread), state, options.TimeProvider.GetUtcNow()) { Refusal = refusal };
        lock (_lock)
        {
            if (_refused.Count(item => item.Owner == principal.Id) >= MaxRefusedPerPrincipal)
            {
                // The oldest of the same principal goes, so that nobody can push out the others.
                (string Owner, A2ATask Task)[] kept = [.. _refused];
                int oldest = Array.FindIndex(kept, item => item.Owner == principal.Id);
                _refused.Clear();
                foreach ((string Owner, A2ATask Task) item in kept.Where((_, index) => index != oldest))
                {
                    _refused.Enqueue(item);
                }
            }

            if (_refused.Count >= MaxRefused)
            {
                _ = _refused.Dequeue();
            }

            _refused.Enqueue((principal.Id, task));
        }

        return task;
    }

    /// <summary>Makes an ID that nothing else has.</summary>
    internal static string NewId(AgentHostOptions options, EntityKind kind)
    {
        char letter = kind switch { EntityKind.Run => 'r', EntityKind.Thread => 't', _ => 'm' };
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{letter}_{options.IdSource.NextValue(kind):x32}");
    }

    /// <summary>Says where a run is in the words of A2A (SR-AGT-020). The state for a missing sign-in is never used: that is asked before there is a task.</summary>
    internal static string StateOf(RunState state)
    {
        return state switch
        {
            RunState.Running => TaskStates.Working,
            RunState.Waiting => TaskStates.InputRequired,
            RunState.Completed => TaskStates.Completed,
            RunState.Failed => TaskStates.Failed,
            RunState.Cancelled => TaskStates.Canceled,
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };
    }

    private static A2ATask Of(RunRecord run)
    {
        return new A2ATask(run.Id, run.ThreadId, StateOf(run.State), run.ChangedAt) { Run = run };
    }

    private A2ATask[] GetRefused(Principal principal)
    {
        lock (_lock)
        {
            return [.. _refused.Where(item => item.Owner == principal.Id).Select(item => item.Task)];
        }
    }
}
