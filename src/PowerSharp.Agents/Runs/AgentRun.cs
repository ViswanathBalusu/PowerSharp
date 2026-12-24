// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// A run: who asked for it and where, its state, its events and what it has seen and changed of the deck (spec 41 section 6.1). The host makes its ID; nothing here comes
/// from a model.
/// </summary>
internal sealed class AgentRun : IStateObserver
{
    private readonly Lock _lock = new();
    private readonly List<long> _versions = [];
    private readonly TaskCompletionSource _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WorkspaceState? _followed;
    private int _state = (int)RunState.Running;

    internal AgentRun(RunContext context, AgentHostOptions options, Action<string>? hook)
    {
        Context = context;
        StartedAt = options.TimeProvider.GetUtcNow();
        Events = new RunEventLog(context.RunId, options.Limits, options.TimeProvider);
        Cancellation = new RunCancellation(hook);
        Budget = new RunBudgetTracker(options.Budget, options.TimeProvider, () => Cancellation.Stop(RunStop.OutOfTime));
    }

    internal string Id => Context.RunId;

    internal RunContext Context { get; }

    internal DateTimeOffset StartedAt { get; }

    internal RunEventLog Events { get; }

    internal RunCancellation Cancellation { get; }

    internal RunBudgetTracker Budget { get; }

    internal ObservedVersion Observed { get; } = new();

    internal RunUndoGuard UndoGuard { get; } = new();

    /// <summary>Gets the state. It changes under the lock of the workspace, which who starts another run needs too.</summary>
    internal RunState State
    {
        get => (RunState)Volatile.Read(ref _state);
        set => Volatile.Write(ref _state, (int)value);
    }

    internal bool IsActive => State is RunState.Running or RunState.Waiting;

    /// <summary>Gets what ends when the run has ended and has let go of its workspace.</summary>
    internal Task End => _end.Task;

    /// <summary>Cancels the run, if it goes on, and waits for its end.</summary>
    internal Task CancelAsync(CancellationToken cancellationToken)
    {
        Cancellation.Stop(RunStop.Cancelled);
        return End.WaitAsync(cancellationToken);
    }

    /// <summary>Notes a change or a save of the deck of the workspace, whoever caused it. It comes from the session, before anybody else hears of it.</summary>
    internal void OnCommit(SessionCommit commit)
    {
        if (!IsActive)
        {
            return;
        }

        if (commit.Kind == SessionCommitKind.Save)
        {
            Observed.OnSaved(commit.VersionBefore, commit.VersionAfter);
        }
        else if (ChangeFeed.IsChange(commit))
        {
            bool isOwn = OriginScope.Parse(commit.Origin).RunId == Id;
            UndoGuard.OnCommit(commit, isOwn);
            if (isOwn)
            {
                lock (_lock)
                {
                    _versions.Add(commit.VersionAfter);
                }
            }
        }
    }

    /// <summary>Puts an update of the shared state into the events of the run, in the order in which the workspace has them.</summary>
    public void OnState(WorkspaceUpdate? update, AgentUiState state)
    {
        Events.Add(update?.Patch is { } patch ? new StateDelta(patch) : new StateSnapshot(state), state);
    }

    /// <summary>
    /// Brings the run into the shared state of its workspace and follows that. A state that could not be kept up is replaced by another, which the run then follows, beginning
    /// with a snapshot.
    /// </summary>
    internal void Report(WorkspaceAccess access, RunUsage usage)
    {
        WorkspaceState state = access.State;
        state.Update(current => current with { Run = Summarize(current.Run, usage) });
        if (!ReferenceEquals(state, _followed) && state.Attach(this))
        {
            _followed = state;
        }
    }

    /// <summary>Ends the events with the last one.</summary>
    internal void Finish(AgentEvent last)
    {
        _followed?.Detach(this);
        _followed = null;
        Events.End(last);
    }

    /// <summary>Tells who waits for the end that it is there.</summary>
    internal void Release()
    {
        Budget.Dispose();
        Cancellation.Dispose();
        _ = _end.TrySetResult();
    }

    private RunSummary Summarize(RunSummary? present, RunUsage usage)
    {
        if (present?.Id == Id)
        {
            return present with { State = State, Usage = usage };
        }

        lock (_lock)
        {
            return new RunSummary(Id, Context.ThreadId, State, Context.Channel, StartedAt, usage, Array.AsReadOnly<long>([.. _versions]));
        }
    }
}
