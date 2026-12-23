// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Animation.Formulas;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <content>The state at a moment.</content>
public sealed partial class SlideTimeline
{
    /// <summary>Gets how the animated shapes look at a moment (FR-ANI-423). Everything of the steps before has run to its end, or as long as the input says.</summary>
    /// <param name="position">The moment. A time after the end of the step gives the settled state.</param>
    /// <param name="input">Clicks on trigger shapes, bookmarks and early clicks, or <see langword="null"/> for a viewer who only clicks on.</param>
    /// <returns>The state.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The step is not one of the slide, or the offset is negative.</exception>
    /// <exception cref="InvalidOperationException">The presentation was changed.</exception>
    public SlideAnimationState Evaluate(TimelinePosition position, TimelineInput? input = null)
    {
        Check(position.Step);
        ArgumentOutOfRangeException.ThrowIfLessThan(position.Offset, TimeSpan.Zero, nameof(position));
        return EvaluateAt(ScheduleOf(input, position.Step, position.Offset), position, null);
    }

    private static AnimatedColors? ColorsOf(in SlotValues values)
    {
        return values.FillColor is null && values.LineColor is null && values.TextColor is null && values.DimColor is null
            ? null
            : new AnimatedColors(Quantized(values.FillColor), Quantized(values.LineColor), Quantized(values.TextColor), Quantized(values.DimColor));

        static Rgba32? Quantized(ColorF? color)
        {
            return color is { } value ? Quantization.ToRgba32(value) : null;
        }
    }

    // The rest of a sum such as 0.3 - 0.1 - 0.2 is not a movement.
    private static double Clean(double value)
    {
        return Math.Abs(value) < 1e-12 ? 0 : value;
    }

    private static double ScaleOf(double scale, double size, double declared)
    {
        return declared == size || declared <= 0 ? scale : scale * (size / declared);
    }

    private static Angle RotationOf(double degrees)
    {
        // An angle holds about 99 turns; what is beyond looks the same without the full turns.
        return Angle.FromDegrees(Math.Abs(degrees) < 35_000 ? degrees : degrees % 360);
    }

    private static T Fill<T>(T state, in SlotValues values, Slot slot)
        where T : AnimatedState
    {
        ShapeVariables declared = slot.Declared;
        return state with
        {
            IsVisible = values.IsVisible,
            Offset = new SlidePoint(Clean(values.Place.X - declared.X), Clean(values.Place.Y - declared.Y)),
            ScaleX = ScaleOf(values.ScaleX, values.Place.W, declared.W),
            ScaleY = ScaleOf(values.ScaleY, values.Place.H, declared.H),
            Rotation = RotationOf(Clean(values.Rotation + values.StyleRotation)),
            Opacity = Math.Clamp(values.Opacity, 0, 1),
            Colors = ColorsOf(in values),
            Filter = values.Filter,
            ZoomContents = values.ZoomContents,
            OtherAttributes = values.Others is { } others ? others.AsReadOnly() : state.OtherAttributes,
        };
    }

    private SlideAnimationState EvaluateAt(TimelineSchedule schedule, TimelinePosition position, Action<int, Contribution, SlotValues, SlotValues>? trace)
    {
        Workspace workspace = Interlocked.Exchange(ref _workspace, null) ?? new Workspace(_graph.Slots.Length);
        try
        {
            int step = Math.Min(position.Step, schedule.Steps.Length - 1);
            double time = schedule.Steps[step].Start + TimelineTime.Snap(position.Offset.TotalMilliseconds);
            new TimelineWalker(_graph, workspace.Contributions, workspace.Running).Walk(schedule, step, time);
            Slot[] slots = _graph.Slots;
            for (int i = 0; i < slots.Length; i++)
            {
                workspace.Values[i] = slots[i].Start0();
            }

            foreach (Contribution contribution in workspace.Contributions)
            {
                Apply(in contribution, workspace.Values, trace);
            }

            return new SlideAnimationState(position, StatesOf(workspace.Values), RunningOf(workspace.Running));
        }
        finally
        {
            workspace.Contributions.Clear();
            workspace.Running.Clear();
            Array.Clear(workspace.Values);
            Volatile.Write(ref _workspace, workspace);
        }
    }

    private void Apply(in Contribution contribution, SlotValues[] values, Action<int, Contribution, SlotValues, SlotValues>? trace)
    {
        TimeGraphNode node = _graph.Nodes[contribution.Node];
        TargetSlots target = node.Slots;
        if (_graph.PlanOf(node) is { } plan)
        {
            if (contribution.Part < 0)
            {
                return;
            }

            target = plan.Parts[contribution.Part];
        }
        else if (contribution.Part > 0)
        {
            // Something else than the iterated text changes once.
            return;
        }

        uint id = node.Id != 0 || node.Effect < 0 ? node.Id : _graph.Nodes[_graph.Effects[node.Effect].Node].Id;
        SeededRandom random = AnimationRandom.Of(_graph.SlideId, id, contribution.Pass, contribution.Part);
        var moment = new BehaviorMoment(contribution.Progress, contribution.Iteration, random);
        for (int i = target.Background >= 0 ? -1 : 0; i < target.Count; i++)
        {
            int slot = i < 0 ? target.Background : target.First + i;
            SlotValues before = trace is null ? default : Copy(in values[slot]);
            node.Program!.Apply(ref values[slot], _graph.Slots[slot], in moment);
            trace?.Invoke(slot, contribution, before, values[slot]);
        }
    }

    private static SlotValues Copy(in SlotValues values)
    {
        return values with { Others = values.Others is null ? null : new SortedDictionary<string, AnimatedValue>(values.Others, StringComparer.Ordinal) };
    }

    private Dictionary<uint, TargetAnimationState> StatesOf(SlotValues[] values)
    {
        Slot[] slots = _graph.Slots;
        var shapes = new Dictionary<uint, TargetAnimationState>();
        for (int i = 0; i < slots.Length;)
        {
            TargetAnimationState shape = Fill(new TargetAnimationState(), in values[i], slots[i]);
            uint id = slots[i].ShapeId;
            List<TextRangeState>? ranges = null;
            List<ElementAnimationState>? elements = null;
            for (i++; i < slots.Length && slots[i].ShapeId == id; i++)
            {
                switch (slots[i].Kind)
                {
                    case SlotKind.Background:
                        shape = shape with { Background = Fill(new BackgroundAnimationState(), in values[i], slots[i]) };
                        break;
                    case SlotKind.Text:
                        (ranges ??= []).Add(Fill(new TextRangeState(slots[i].Start, slots[i].Length), in values[i], slots[i]));
                        break;
                    default:
                        (elements ??= []).Add(Fill(new ElementAnimationState(slots[i].Element!), in values[i], slots[i]));
                        break;
                }
            }

            if (ranges is not null)
            {
                shape = shape with { TextRanges = ranges.AsReadOnly() };
            }

            if (elements is not null)
            {
                shape = shape with { Elements = elements.AsReadOnly() };
            }

            shapes.Add(id, shape);
        }

        return shapes;
    }

    private RunningEffect[] RunningOf(List<int> running)
    {
        return running.Count == 0 ? [] : [.. running.Select(index => _graph.Effects[index]).Select(effect => new RunningEffect(_graph.Nodes[effect.Node].Id, effect.ShapeId, effect.Class, effect.PresetId, effect.Reference))];
    }
}
