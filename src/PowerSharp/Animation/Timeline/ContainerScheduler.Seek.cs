// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <content>Clicks: what a click moves on, and how it takes what still runs to its end (FR-ANI-404).</content>
internal sealed partial class ContainerScheduler
{
    // While a node is taken to its end: what is still to come in it, and the time at which all of that happens.
    private PriorityQueue<Happening, (double Time, long Order)>? _seek;
    private double _seekTime;
    private int _seekFirst;
    private int _seekEnd;

    private bool CanAdvance()
    {
        foreach (int index in _graph.ClickSequences)
        {
            if (CanAdvance(index))
            {
                return true;
            }
        }

        return false;
    }

    private bool CanAdvance(int index)
    {
        ref NodeState state = ref State(index);
        return state.IsActive && state.Current + 1 < Node(index).Children.Length;
    }

    private void Click(double time)
    {
        _step++;
        foreach (TimeGraphListener listener in _graph.ClickListeners)
        {
            if (listener.IsEnd && listener.Delay == 0)
            {
                End(listener.Node, time);
            }
            else
            {
                Tell(listener, time);
            }
        }

        List<int> moving = [];
        foreach (int index in _graph.ClickSequences)
        {
            if (CanAdvance(index))
            {
                moving.Add(index);
                Leave(index, time);
            }
        }

        StartWaiting(time, _root, _end);
        foreach (int index in moving)
        {
            Enter(index, time);
        }
    }

    private void Fire(uint shapeId, string? bookmark, double time)
    {
        List<int> moving = [];
        foreach (int index in _graph.TriggerSequences)
        {
            if (State(index).IsActive && System.Array.Exists(Node(index).Next, condition => condition.Matches(shapeId, bookmark)))
            {
                moving.Add(index);
            }
        }

        foreach (TimeGraphTrigger trigger in _graph.Triggers)
        {
            // One click either starts a sequence or moves it on.
            if (trigger.Condition.Matches(shapeId, bookmark) && !moving.Contains(trigger.Listener.Node))
            {
                Tell(trigger.Listener, time);
            }
        }

        foreach (int index in moving)
        {
            bool isLast = !CanAdvance(index);
            Leave(index, time);
            StartWaiting(time, index, Node(index).End);
            if (!isLast)
            {
                Enter(index, time);
            }
        }
    }

    // Ends the running child of a sequence before the next one starts.
    private void Leave(int index, double time)
    {
        TimeGraphNode sequence = Node(index);
        ref NodeState state = ref State(index);
        if (state.Current < 0)
        {
            return;
        }

        // The next child waits for the caller.
        int child = sequence.Children[state.Current];
        state.Holds += state.Current + 1 < sequence.Children.Length ? 1 : 0;
        if (State(child).IsActive && sequence.SeeksOnNext)
        {
            Seek(child, time);
        }

        if (!sequence.IsConcurrent)
        {
            End(child, time);
        }
    }

    private void Enter(int index, double time)
    {
        ref NodeState state = ref State(index);
        state.Holds = 0;
        if (state.IsActive)
        {
            int next = Node(index).Children[state.Current + 1];
            CancelBegins(next);
            Begin(next, time, isForced: true);
        }
    }

    private void StartWaiting(double time, int first, int end)
    {
        for (int i = 0; i < _waitingForClick.Count;)
        {
            int index = _waitingForClick[i];
            if (index < first || index >= end)
            {
                i++;
                continue;
            }

            _waitingForClick.RemoveAt(i);
            Begin(index, time, isForced: false);
        }
    }

    // In PowerPoint an effect that starts after the previous one does what a click does for "on next click": it dims or hides what was animated before it in its sequence. An effect that starts with the previous one does not.
    private void StartWaitingBefore(int index, double time)
    {
        if (_waitingForClick.Count == 0)
        {
            return;
        }

        int sequence = Node(index).Parent;
        while (sequence > _root && Node(sequence).Kind != TimeGraphKind.Sequence)
        {
            sequence = Node(sequence).Parent;
        }

        _work -= _waitingForClick.Count;
        StartWaiting(time, sequence, Node(sequence).End);
    }

    // Lets everything that is still to come in a node and has an end happen now. What has no end starts now and goes on.
    private void Seek(int index, double time)
    {
        _seek = new PriorityQueue<Happening, (double Time, long Order)>();
        _seekTime = time;
        _seekFirst = index;
        _seekEnd = Node(index).End;
        List<(Happening Happening, (double Time, long Order) At)> others = [];
        while (_queue.TryDequeue(out Happening happening, out (double Time, long Order) at))
        {
            _work--;
            if (happening.Node >= index && happening.Node < _seekEnd)
            {
                _seek.Enqueue(happening, at);
            }
            else
            {
                others.Add((happening, at));
            }
        }

        foreach ((Happening happening, (double Time, long Order) at) in others)
        {
            _queue.Enqueue(happening, at);
        }

        while (_work >= 0 && _seek.TryDequeue(out Happening happening, out (double Time, long Order) at))
        {
            _work--;
            Handle(happening, at.Time);
        }

        _seek = null;
    }
}
