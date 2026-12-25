// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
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
    private readonly TimeProvider _clock;
    private readonly List<long> _versions = [];
    private readonly List<ArtifactSummary> _artifacts = [];
    private readonly TaskCompletionSource _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource _pause = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WorkspaceState? _followed;
    private int _state = (int)RunState.Running;
    private int _listeners = 1;
    private long _changedAt;
    private AgentEvent? _last;

    internal AgentRun(RunContext context, AgentHostOptions options, Action<string>? hook, DateTimeOffset? workUntil = null)
    {
        Context = context;
        _clock = options.TimeProvider;
        StartedAt = _clock.GetUtcNow();
        _changedAt = StartedAt.UtcTicks;
        Events = new RunEventLog(context.RunId, options.Limits, options.TimeProvider, () => Cancellation!.Stop(RunStop.Cancelled));
        Cancellation = new RunCancellation(hook);
        Interactions = new InteractionRegistry(options.TimeProvider, () => Cancellation.Stop(RunStop.Cancelled));
        Budget = new RunBudgetTracker(options.Budget, options.TimeProvider, () => Cancellation.Stop(RunStop.OutOfTime));
        Deadline = new RunDeadline(workUntil, options.TimeProvider, () => Cancellation.Stop(RunStop.SignedOut));
    }

    internal string Id => Context.RunId;

    internal RunContext Context { get; }

    internal DateTimeOffset StartedAt { get; private init; }

    internal RunEventLog Events { get; }

    internal RunCancellation Cancellation { get; }

    internal RunBudgetTracker Budget { get; }

    /// <summary>Gets how long the sign-in lasts under which the run works.</summary>
    internal RunDeadline Deadline { get; }

    /// <summary>Gets the questions to the person.</summary>
    internal InteractionRegistry Interactions { get; }

    internal ObservedVersion Observed { get; } = new();

    /// <summary>
    /// Gets or sets the version that a change was tried on which a person is asked about, or <see langword="null"/>. It follows a save like <see cref="Observed"/>, and nothing
    /// else.
    /// </summary>
    internal ObservedVersion? Proposed
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    internal RunUndoGuard UndoGuard { get; } = new();

    /// <summary>Gets the state. It changes under the lock of the workspace, which who starts another run needs too.</summary>
    internal RunState State
    {
        get => (RunState)Volatile.Read(ref _state);
        set => Volatile.Write(ref _state, (int)value);
    }

    internal bool IsActive => State is RunState.Running or RunState.Waiting;

    /// <summary>Gets what the store keeps of the run while it is active, so that a host that starts again knows of it.</summary>
    internal StoredRun Stored => new(Id, Context.ThreadId, Context.Channel, StartedAt);

    /// <summary>Gets what the run has used, with the time that it has worked.</summary>
    internal RunUsage Usage => Budget.Usage with { DurationMs = (long)Budget.Elapsed.TotalMilliseconds };

    /// <summary>Gets what ends when the run has ended and has let go of its workspace.</summary>
    internal Task End => _end.Task;

    /// <summary>Gets what ends when the run waits for a person or has ended. A run that goes on after an answer has another one.</summary>
    internal Task Pause => Volatile.Read(ref _pause).Task;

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
            Proposed?.OnSaved(commit.VersionBefore, commit.VersionAfter);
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
        InteractionSummary[] open = [.. Interactions.GetOpen().Select(interaction => interaction.Summarize())];
        state.Update(current => current with
        {
            Run = Summarize(current.Run, usage),

            // The plan of an earlier run says nothing about this one.
            Plan = current.Run?.Id == Id ? current.Plan : null,
            Interactions = open.Length == 0 && current.Interactions.Count == 0 ? current.Interactions : Array.AsReadOnly(open),
        });
        if (!ReferenceEquals(state, _followed) && state.Attach(this))
        {
            _followed = state;
        }
    }

    /// <summary>Makes a run that a restart of the host broke off. It has ended, and its only event says so (spec 41 section 6.8).</summary>
    internal static AgentRun BrokenOff(RunContext context, AgentHostOptions options, StoredRun stored, AgentHostException failure)
    {
        var run = new AgentRun(context, options, null) { State = RunState.Failed, StartedAt = stored.StartedAt };
        run.Finish(new RunFailed(failure.Code.ToString(), failure.Message, failure.Hint, new RunUsage()));
        run.Release();
        return run;
    }

    /// <summary>Lets the run wait for the answer to a question, which ends the present segment of its events. The caller has the workspace alone.</summary>
    internal void Wait(WorkspaceAccess access, Interaction interaction)
    {
        State = RunState.Waiting;
        MarkChange();
        Budget.Pause();
        Deadline.Pause();
        Report(access, Usage);
        Events.Add(new InteractionRequested(interaction));
        Unfollow();
        Events.EndSegment(new RunFinished(RunOutcome.Waiting, [interaction], Usage));
        _ = _pause.TrySetResult();
    }

    /// <summary>Lets the run go on, which begins a segment. The caller has the workspace alone.</summary>
    internal void Resume(WorkspaceAccess access, IReadOnlyList<InteractionResponse> responses)
    {
        State = RunState.Running;
        MarkChange();
        Volatile.Write(ref _pause, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        Events.BeginSegment();
        Events.Add(new RunStarted(Context.ThreadId, Context.Channel, isResumed: true));
        Report(access, Usage);
        foreach (InteractionResponse response in responses)
        {
            Events.Add(new InteractionResolved(response.InteractionId, response.Status));
        }

        Start();
    }

    /// <summary>Lets the time of the run begin, or go on.</summary>
    internal void Start()
    {
        Budget.Start();
        Deadline.Start();
    }

    /// <summary>Counts one more caller that listens to a segment of the run.</summary>
    internal void Join()
    {
        lock (_lock)
        {
            _listeners++;
        }
    }

    /// <summary>Counts a caller out. When it went away in the middle of a segment and nobody else listens to one, the run is cancelled.</summary>
    internal void Leave(bool isGone)
    {
        bool isLeft;
        lock (_lock)
        {
            isLeft = --_listeners == 0;
        }

        if (isGone && isLeft)
        {
            Cancellation.Stop(RunStop.Cancelled);
        }
    }

    /// <summary>Gets what the shared state tells of the run when it begins with a run that has ended.</summary>
    internal RunSummary Summarize()
    {
        return Summarize(null, Usage);
    }

    /// <summary>Ends the events with the last one.</summary>
    internal void Finish(AgentEvent last)
    {
        Unfollow();
        MarkChange();
        Volatile.Write(ref _last, last);
        Events.End(last);
        _ = _pause.TrySetResult();
    }

    /// <summary>Tells of a file that the run has made.</summary>
    internal void AddArtifact(ArtifactSummary artifact)
    {
        lock (_lock)
        {
            _artifacts.Add(artifact);
        }

        Events.Add(new ArtifactCreated(artifact));
    }

    /// <summary>
    /// Makes the picture of this moment. What comes after the number of the last event can be in it as well, and never the other way round. A run has ended when its last event is
    /// known: before that, the store can still make another end of it.
    /// </summary>
    internal RunRecord ToRecord()
    {
        long sequence = Events.Last;
        AgentEvent? last = Volatile.Read(ref _last);
        RunState state = State;
        state = last is not null || state == RunState.Waiting ? state : RunState.Running;
        lock (_lock)
        {
            return new RunRecord(Id, Context.WorkspaceId, Context.ThreadId, Context.Channel, state, StartedAt, new DateTimeOffset(Interlocked.Read(ref _changedAt), TimeSpan.Zero))
            {
                Sequence = sequence,
                Interactions = state == RunState.Waiting ? Array.AsReadOnly<Interaction>([.. Interactions.GetOpen()]) : [],
                Artifacts = Array.AsReadOnly<ArtifactSummary>([.. _artifacts]),
                Failure = last as RunFailed,
            };
        }
    }

    /// <summary>Tells who waits for the end that it is there.</summary>
    internal void Release()
    {
        Budget.Dispose();
        Deadline.Dispose();
        Interactions.Dispose();
        Cancellation.Dispose();
        _ = _end.TrySetResult();
    }

    private void MarkChange()
    {
        _ = Interlocked.Exchange(ref _changedAt, _clock.GetUtcNow().UtcTicks);
    }

    private void Unfollow()
    {
        _followed?.Detach(this);
        _followed = null;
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
