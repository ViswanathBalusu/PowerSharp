// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>
/// Plays a scope of the time graph and records when its nodes run (FR-ANI-401 to FR-ANI-407, FR-ANI-410). Containers that run in the time of their own container are played with their children; a container whose passes have a time of
/// their own counts as one node, whose pass was played before. The work is bounded, so that nodes of a damaged or hostile file that start each other for ever are cut off.
/// </summary>
internal sealed partial class ContainerScheduler
{
    private const long BaseWork = 200_000;
    private const long WorkPerNode = 50;

    private readonly TimeGraph _graph;
    private readonly int _root;
    private readonly int _end;
    private readonly NodeState[] _states;
    private readonly List<TimelineRun> _runs = [];
    private readonly PriorityQueue<Happening, (double Time, long Order)> _queue = new();
    private readonly List<int> _waitingForClick = [];
    private readonly List<int> _endless = [];
    private long _order;
    private long _work;
    private int _step;
    private double _settled;

    /// <summary>Initializes a scheduler.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="root">The container that is the scope.</param>
    public ContainerScheduler(TimeGraph graph, int root)
    {
        _graph = graph;
        _root = root;
        _end = graph.Nodes[root].End;
        _states = new NodeState[_end - root];
        _states.AsSpan().Fill(new NodeState { Run = -1, Current = -1 });
        _work = BaseWork + (WorkPerNode * _states.Length);
    }

    /// <summary>Plays one pass of a container whose passes have a time of their own.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="root">The index of the container.</param>
    /// <returns>The schedule.</returns>
    public static TimelineSchedule PlayPass(TimeGraph graph, int root)
    {
        var scheduler = new ContainerScheduler(graph, root);
        scheduler.Begin(root, 0, isForced: true);
        scheduler.Drain(double.PositiveInfinity);
        return scheduler.ToSchedule([]);
    }

    /// <summary>Plays a slide, clicking on whenever a step has settled or lasted as long as the input says.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="input">What the viewer does.</param>
    /// <param name="cap">How long something without an end runs before the next click, in milliseconds.</param>
    /// <param name="lastStep">The number of clicks after which the viewer stops, or <see langword="null"/> to click on to the end.</param>
    /// <returns>The schedule.</returns>
    public static TimelineSchedule Play(TimeGraph graph, TimelineInput? input, double cap, int? lastStep = null)
    {
        if (graph.Nodes.Length == 0)
        {
            return new TimelineSchedule([], [], 0, [new TimelineStep(0, 0, -1)], wasCut: false);
        }

        var scheduler = new ContainerScheduler(graph, 0);
        List<SimulatedTrigger> triggers = input is null ? [] : [.. input.Triggers];
        triggers.Sort(static (left, right) => (left.Step, left.Offset).CompareTo((right.Step, right.Offset)));
        scheduler._work += triggers.Count * (1000L + graph.Nodes.Length);
        var steps = new List<TimelineStep>();
        double start = 0;
        int next = 0;
        scheduler.Begin(0, 0, isForced: true);
        while (true)
        {
            scheduler._settled = start;
            scheduler._endless.RemoveAll(run => scheduler._runs[run].BeginStep < scheduler._step);
            for (; next < triggers.Count && triggers[next].Step <= scheduler._step; next++)
            {
                double time = start + TimelineTime.Snap(Math.Max(0, triggers[next].Offset.TotalMilliseconds));
                scheduler.Drain(time);
                scheduler._settled = Math.Max(scheduler._settled, time);
                scheduler.Fire(triggers[next].TriggerShapeId, triggers[next].BookmarkName, time);
            }

            double? given = input is not null && scheduler._step < input.StepDurations.Count ? TimelineTime.Snap(Math.Max(0, input.StepDurations[scheduler._step].TotalMilliseconds)) : null;
            scheduler.Drain(given is { } length && lastStep != scheduler._step ? start + length : double.PositiveInfinity);
            double endless = scheduler.LastEndless();
            double settled = scheduler._settled;
            steps.Add(new TimelineStep(start, settled, endless));
            if (scheduler._step == lastStep || !scheduler.CanAdvance())
            {
                break;
            }

            start = given is { } declared ? start + declared : Math.Max(settled, endless < 0 ? 0 : endless + cap);
            scheduler.Click(start);
        }

        return scheduler.ToSchedule([.. steps]);
    }

    private TimeGraphNode Node(int index)
    {
        return _graph.Nodes[index];
    }

    private ref NodeState State(int index)
    {
        return ref _states[index - _root];
    }

    private TimelineSchedule ToSchedule(TimelineStep[] steps)
    {
        int[] last = new int[_states.Length];
        for (int i = 0; i < last.Length; i++)
        {
            last[i] = _states[i].Run;
        }

        return new TimelineSchedule([.. _runs], last, _root, steps, _work < 0);
    }

    // When the last thing without an end started that shows a change all the time and still runs.
    private double LastEndless()
    {
        double last = -1;
        foreach (int run in _endless)
        {
            if (double.IsInfinity(_runs[run].End))
            {
                last = Math.Max(last, _runs[run].Begin);
            }
        }

        return last;
    }

    private void Drain(double until)
    {
        while (_queue.TryPeek(out _, out (double Time, long Order) at) && at.Time <= until)
        {
            Handle(_queue.Dequeue(), at.Time);
            if (--_work < 0)
            {
                _queue.Clear();
            }
        }
    }

    private void Handle(Happening happening, double time)
    {
        ref NodeState state = ref State(happening.Node);
        if (happening.IsEnd)
        {
            if (state.IsActive && state.Run == happening.Token)
            {
                End(happening.Node, time);
            }
        }
        else if (state.Token == happening.Token)
        {
            state.Pending--;
            Begin(happening.Node, time, isForced: false);
            UpdateBusy(happening.Node);
            if (InnerParent(happening.Node) is >= 0 and var parent)
            {
                CheckEnd(parent, time);
            }
        }
    }

    // The container that a node counts for: not that of a sub node, which lives beside its master.
    private int InnerParent(int index)
    {
        return index == _root || Node(index).IsSubNode ? -1 : Node(index).Parent;
    }

    private void Enqueue(int index, double from, double delay, bool isEnd, int token)
    {
        bool isSought = _seek is not null && index >= _seekFirst && index < _seekEnd;
        double time = (_seek is not null && !isSought ? Math.Min(from, _seekTime) : from) + TimelineTime.Snap(delay);
        if (double.IsInfinity(time))
        {
            return;
        }

        if (!isEnd)
        {
            State(index).Pending++;
            UpdateBusy(index);
        }

        (isSought ? _seek! : _queue).Enqueue(new Happening(index, isEnd, token), (time, _order++));
    }

    private void EnqueueBegin(int index, double from, double delay)
    {
        Enqueue(index, from, delay, isEnd: false, State(index).Token);
    }

    private void CancelBegins(int index)
    {
        ref NodeState state = ref State(index);
        state.Token++;
        state.Pending = 0;
        UpdateBusy(index);
    }

    private void UpdateBusy(int index)
    {
        ref NodeState state = ref State(index);
        bool isBusy = state.IsActive || state.Pending > 0;
        if (isBusy != state.IsBusy)
        {
            state.IsBusy = isBusy;
            if (InnerParent(index) is >= 0 and var parent)
            {
                State(parent).Busy += isBusy ? 1 : -1;
            }
        }
    }

    private void Begin(int index, double time, bool isForced)
    {
        TimeGraphNode node = Node(index);
        ref NodeState state = ref State(index);
        int parent = InnerParent(index);
        if (index != _root && (node.IsSubNode ? State(node.Parent).Run < 0 : !State(parent).IsActive))
        {
            return;
        }

        if (!isForced && !RestartPolicy.Allows(node.Restart, state.HasRun, state.IsActive))
        {
            return;
        }

        if (parent >= 0)
        {
            ref NodeState container = ref State(parent);
            int current = container.Current;
            if (Node(parent).Kind == TimeGraphKind.Sequence && !isForced && node.Ordinal != current && (node.Ordinal != current + 1 || (current >= 0 && State(Node(parent).Children[current]).IsActive)))
            {
                return;
            }

            container.Holds++;
            if (Node(parent).Kind == TimeGraphKind.Exclusive && current >= 0 && current != node.Ordinal)
            {
                End(Node(parent).Children[current], time);
            }

            container.Current = node.Ordinal;
        }

        if (state.IsActive)
        {
            End(index, time, isRestart: true);
        }

        CancelBegins(index);
        bool hasOwnTime = !node.IsContainer || (node.HasOwnTime && index != _root);
        double active = hasOwnTime ? DurationResolver.Active(node, DurationResolver.Simple(node)) : double.IsNaN(node.Duration) ? double.PositiveInfinity : node.Duration;
        state.Run = Record(index, state.Run, time, active);
        state.HasRun = true;
        state.IsActive = true;
        state.BeginTime = time;
        UpdateBusy(index);
        Note(time, node);
        if (hasOwnTime && double.IsInfinity(active) && !node.IsStill)
        {
            _endless.Add(state.Run);
        }

        Enqueue(index, time, active, isEnd: true, state.Run);

        // The conditions and the sub nodes of the scope itself belong to the time outside it.
        if (index != _root)
        {
            ResetSubNodes(node, time);
            foreach (TimeGraphCondition condition in node.EndConditions)
            {
                if (condition.Event == TimeGraphEvent.Offset)
                {
                    Enqueue(index, Math.Max(time, State(node.Parent).BeginTime + condition.Delay), 0, isEnd: true, state.Run);
                }
            }
        }

        Notify(index, TimeGraphEvent.Begin, time);
        if (node.Event?.Kind == TimelineEventKind.StopSounds)
        {
            StopSounds(time);
        }

        if (!hasOwnTime)
        {
            StartChildren(node, time);
        }

        if (node.IsAfterEffect && index != _root)
        {
            StartWaitingBefore(index, time);
        }

        foreach (int sub in index == _root ? [] : node.SubNodes)
        {
            StartSubNode(sub, time);
        }

        if (parent >= 0)
        {
            State(parent).Holds--;
        }

        CheckEnd(index, time);
    }

    private void StartChildren(TimeGraphNode node, double time)
    {
        ref NodeState state = ref State(node.Index);
        state.Current = -1;
        state.Ended = 0;
        _work -= node.Children.Length;
        foreach (int child in node.Children)
        {
            ref NodeState inner = ref State(child);
            inner.HasRun = false;
            inner.HasEnded = false;
        }

        if (node.Kind == TimeGraphKind.Sequence)
        {
            ScheduleNext(node, time);
            return;
        }

        foreach (int child in node.Children)
        {
            Schedule(child, time);
        }
    }

    private void ScheduleNext(TimeGraphNode sequence, double time)
    {
        int next = State(sequence.Index).Current + 1;
        if (next < sequence.Children.Length)
        {
            Schedule(sequence.Children[next], time);
        }
    }

    // Enqueues the first start that is known now. Whatever happens later lets the node know itself (Notify).
    private void Schedule(int index, double from)
    {
        TimeGraphNode node = Node(index);
        double first = BeginResolver.Earliest(node.Begin, from) - from;
        foreach (TimeGraphCondition condition in node.Begin)
        {
            if (condition.Node < _root || condition.Node >= _end || condition.Node == index)
            {
                continue;
            }

            ref NodeState other = ref State(condition.Node);
            if (other.Run >= 0 && (condition.Event == TimeGraphEvent.Begin || !other.IsActive))
            {
                first = Math.Min(first, Math.Max(0, (condition.Event == TimeGraphEvent.Begin ? other.BeginTime : other.EndTime) + condition.Delay - from));
            }
        }

        EnqueueBegin(index, from, first);
    }

    private void StartSubNode(int index, double time)
    {
        TimeGraphNode node = Node(index);
        if (node.Begin.Length > 0)
        {
            Schedule(index, time);
        }
        else if (node.MasterRelation == MasterRelation.NextClick)
        {
            _waitingForClick.Add(index);
        }
        else
        {
            EnqueueBegin(index, time, 0);
        }
    }

    // What came after an earlier run of the master goes when the master starts again.
    private void ResetSubNodes(TimeGraphNode master, double time)
    {
        foreach (int sub in master.SubNodes)
        {
            CancelBegins(sub);
            _ = _waitingForClick.Remove(sub);
            ref NodeState state = ref State(sub);
            if (state.Run < 0)
            {
                continue;
            }

            if (state.IsActive)
            {
                End(sub, time);
            }

            TimelineRun run = _runs[state.Run];
            run.Cleared = Recorded(time);
            run.ClearedStep = _step;
            _runs[state.Run] = run;
            state.HasRun = false;
        }
    }

    private void End(int index, double time, bool isRestart = false)
    {
        ref NodeState state = ref State(index);
        if (!state.IsActive)
        {
            return;
        }

        TimeGraphNode node = Node(index);
        state.IsActive = false;
        state.EndTime = time;
        TimelineRun run = _runs[state.Run];
        run.End = Recorded(time);
        run.EndStep = _step;
        run.Elapsed = time - state.BeginTime;
        _runs[state.Run] = run;
        Note(time, node);
        if (node.IsContainer && (!node.HasOwnTime || index == _root))
        {
            state.Holds++;
            _work -= node.Children.Length;
            foreach (int child in node.Children)
            {
                CancelBegins(child);
                End(child, time);
            }

            state.Holds--;
        }

        Notify(index, TimeGraphEvent.End, time);
        if (isRestart)
        {
            return;
        }

        UpdateBusy(index);
        if (InnerParent(index) is not (>= 0 and var parent))
        {
            return;
        }

        ref NodeState container = ref State(parent);
        if (!state.HasEnded)
        {
            state.HasEnded = true;
            container.Ended++;
        }

        if (container.IsActive && container.Current == node.Ordinal && Node(parent).Kind == TimeGraphKind.Sequence && container.Holds == 0)
        {
            ScheduleNext(Node(parent), time);
        }

        CheckEnd(parent, time, hasChildEnded: true);
    }

    // Ends a container that has no duration when its children are over (FR-ANI-406).
    private void CheckEnd(int index, double time, bool hasChildEnded = false)
    {
        TimeGraphNode node = Node(index);
        ref NodeState state = ref State(index);
        if (!state.IsActive || state.Holds > 0 || !node.IsContainer || (node.HasOwnTime && index != _root) || !double.IsNaN(node.Duration) || node.EndSyncNode >= 0)
        {
            return;
        }

        bool isOver = node.EndSync switch
        {
            RuntimeNode.First => hasChildEnded || node.Children.Length == 0,
            RuntimeNode.All => state.Busy == 0 && state.Ended == node.Children.Length,
            _ => state.Busy == 0 && (node.Kind != TimeGraphKind.Sequence || state.Current == node.Children.Length - 1),
        };
        if (isOver)
        {
            End(index, time);
        }
    }

    private void Notify(int index, TimeGraphEvent happened, double time)
    {
        foreach (TimeGraphListener listener in happened == TimeGraphEvent.Begin ? _graph.BeginListeners(index) : _graph.EndListeners(index))
        {
            _work--;
            if (listener.Node >= _root && listener.Node < _end)
            {
                Tell(listener, time);
            }
        }
    }

    private void Tell(TimeGraphListener listener, double time)
    {
        ref NodeState state = ref State(listener.Node);
        if (listener.IsEnd)
        {
            if (state.IsActive && (listener.IsSync || listener.Node != _root))
            {
                Enqueue(listener.Node, time, listener.Delay, isEnd: true, state.Run);
            }

            return;
        }

        TimeGraphNode node = Node(listener.Node);
        if (listener.Node == _root || (node.IsSubNode ? State(node.Parent).Run < 0 : !State(node.Parent).IsActive))
        {
            return;
        }

        EnqueueBegin(listener.Node, time, listener.Delay);
    }

    private void StopSounds(double time)
    {
        foreach (TimeGraphListener listener in _graph.SoundListeners)
        {
            if (listener.Node >= _root && listener.Node < _end)
            {
                Tell(listener, time);
            }
        }
    }

    private int Record(int index, int previous, double time, double active)
    {
        double begin = Recorded(time);
        _runs.Add(new TimelineRun
        {
            Node = index,
            Begin = begin,
            PlannedEnd = Recorded(time + TimelineTime.Snap(active)),
            End = double.PositiveInfinity,
            BeginStep = _step,
            EndStep = int.MaxValue,
            Cleared = double.PositiveInfinity,
            ClearedStep = int.MaxValue,
            Previous = previous,
        });
        return _runs.Count - 1;
    }

    private double Recorded(double time)
    {
        return _seek is null || double.IsInfinity(time) ? time : Math.Min(time, _seekTime);
    }

    // Sounds and videos go on by themselves; a step has settled without them.
    private void Note(double time, TimeGraphNode node)
    {
        if (node.Kind != TimeGraphKind.Media)
        {
            _settled = Math.Max(_settled, Recorded(time));
        }
    }

    private struct NodeState
    {
        public bool IsActive;
        public bool HasRun;
        public bool HasEnded;
        public bool IsBusy;
        public int Run;
        public int Token;
        public int Pending;
        public int Busy;
        public int Ended;
        public int Current;
        public int Holds;
        public double BeginTime;
        public double EndTime;
    }

    private readonly record struct Happening(int Node, bool IsEnd, int Token);
}
