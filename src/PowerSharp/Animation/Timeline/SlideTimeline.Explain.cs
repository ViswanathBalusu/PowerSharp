// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <content>The explanation of a state.</content>
public sealed partial class SlideTimeline
{
    /// <summary>Says why a shape looks as it does at a moment: what holds before anything ran, and every behavior that takes part, in the order in which they are put on top of each other (FR-ANI-428).</summary>
    /// <param name="shapeId">The ID of the shape. A shape that no effect animates gives an explanation without behaviors.</param>
    /// <param name="position">The moment.</param>
    /// <param name="input">What the viewer does, or <see langword="null"/>.</param>
    /// <returns>The explanation.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The step is not one of the slide, or the offset is negative.</exception>
    /// <exception cref="InvalidOperationException">The presentation was changed.</exception>
    public AnimationExplanation Explain(uint shapeId, TimelinePosition position, TimelineInput? input = null)
    {
        Check(position.Step);
        ArgumentOutOfRangeException.ThrowIfLessThan(position.Offset, TimeSpan.Zero, nameof(position));
        TimelineSchedule schedule = ScheduleOf(input, position.Step, position.Offset);
        List<InitialStateExplanation> initial = [];
        foreach (Slot slot in _graph.Slots)
        {
            if (slot.ShapeId == shapeId)
            {
                TimeGraphNode? node = slot.InitialNode < 0 ? null : _graph.Nodes[slot.InitialNode];
                InitialVisibilityRule rule = node is null ? InitialVisibilityRule.NotChanged : slot.IsInitiallyVisible ? InitialVisibilityRule.VisibleBeforeExit : InitialVisibilityRule.HiddenBeforeEntrance;
                initial.Add(new InitialStateExplanation(PartOf(slot), StartOf(slot), LengthOf(slot), slot.IsInitiallyVisible, rule, node?.Id, node is null ? null : EffectOf(node)));
            }
        }

        List<BehaviorExplanation> behaviors = [];
        SlideAnimationState state = EvaluateAt(schedule, position, (index, contribution, before, after) =>
        {
            Slot slot = _graph.Slots[index];
            if (slot.ShapeId != shapeId)
            {
                return;
            }

            TimeGraphNode node = _graph.Nodes[contribution.Node];
            TimelineRun run = schedule.Runs[contribution.Order];
            double end = schedule.EndOf(contribution.Order, position.Step);
            behaviors.Add(new BehaviorExplanation(
                behaviors.Count,
                PartOf(slot),
                StartOf(slot),
                LengthOf(slot),
                node.Id,
                EffectOf(node),
                run.BeginStep,
                TimelineTime.ToTimeSpan(run.Begin),
                double.IsInfinity(end) ? null : TimelineTime.ToTimeSpan(end),
                !contribution.IsEnded,
                node.Fill,
                contribution.Progress,
                ChangesOf(slot, in before, in after)));
        });
        bool isAnimated = state.Shapes.TryGetValue(shapeId, out TargetAnimationState? shape);
        return new AnimationExplanation(shapeId, position.Step, position.Offset, isAnimated, shape?.IsVisible ?? true, initial.AsReadOnly(), behaviors.AsReadOnly());
    }

    private static AnimatedPart PartOf(Slot slot)
    {
        return (AnimatedPart)slot.Kind;
    }

    private static int? StartOf(Slot slot)
    {
        return slot.Kind == SlotKind.Text ? slot.Start : null;
    }

    private static int? LengthOf(Slot slot)
    {
        return slot.Kind == SlotKind.Text ? slot.Length : null;
    }

    private static string? TextOf(ColorF? color)
    {
        if (color is not { } value)
        {
            return null;
        }

        var rgba = Quantization.ToRgba32(value);
        return FormattableString.Invariant($"#{rgba.R:X2}{rgba.G:X2}{rgba.B:X2}{rgba.A:X2}");
    }

    private static string TextOf(FilterState filter)
    {
        return FormattableString.Invariant($"{filter.Kind} {(filter.IsOut ? "out" : "in")} {filter.Progress:R}");
    }

    private static string TextOf(double first, double second)
    {
        return FormattableString.Invariant($"{first:R}, {second:R}");
    }

    private static List<AnimatedValueChange> ChangesOf(Slot slot, in SlotValues before, in SlotValues after)
    {
        List<AnimatedValueChange> changes = [];
        Add("visible", before.IsVisible ? "true" : "false", after.IsVisible ? "true" : "false");
        Add("offset", TextOf(Clean(before.Place.X - slot.Declared.X), Clean(before.Place.Y - slot.Declared.Y)), TextOf(Clean(after.Place.X - slot.Declared.X), Clean(after.Place.Y - slot.Declared.Y)));
        Add("scale", ScaleText(slot, in before), ScaleText(slot, in after));
        Add("rotation", (before.Rotation + before.StyleRotation).ToString("R", CultureInfo.InvariantCulture), (after.Rotation + after.StyleRotation).ToString("R", CultureInfo.InvariantCulture));
        Add("opacity", before.Opacity.ToString("R", CultureInfo.InvariantCulture), after.Opacity.ToString("R", CultureInfo.InvariantCulture));
        Add("fillColor", TextOf(before.FillColor), TextOf(after.FillColor));
        Add("lineColor", TextOf(before.LineColor), TextOf(after.LineColor));
        Add("textColor", TextOf(before.TextColor), TextOf(after.TextColor));
        Add("dimColor", TextOf(before.DimColor), TextOf(after.DimColor));
        Add("filter", before.Filter is null ? null : TextOf(before.Filter), after.Filter is null ? null : TextOf(after.Filter));
        foreach ((string name, AnimatedValue value) in after.Others ?? [])
        {
            AnimatedValue old = default;
            _ = before.Others?.TryGetValue(name, out old);
            Add(name, TextOf(old), TextOf(value));
        }

        return changes;

        void Add(string property, string? from, string? to)
        {
            if (from != to)
            {
                changes.Add(new AnimatedValueChange(property, from, to));
            }
        }
    }

    private static string? TextOf(AnimatedValue value)
    {
        return value.Text ?? value.Number?.ToString("R", CultureInfo.InvariantCulture) ?? (value.Color is { } color ? TextOf(Quantization.ToColorF(color)) : null);
    }

    private static string ScaleText(Slot slot, in SlotValues values)
    {
        return TextOf(ScaleOf(values.ScaleX, values.Place.W, slot.Declared.W), ScaleOf(values.ScaleY, values.Place.H, slot.Declared.H));
    }

    private AgentInterface.ElementRef? EffectOf(TimeGraphNode node)
    {
        return node.Effect < 0 ? null : _graph.Effects[node.Effect].Reference;
    }
}
