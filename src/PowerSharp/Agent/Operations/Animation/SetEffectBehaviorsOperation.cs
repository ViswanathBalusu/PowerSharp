// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Animation.Formulas;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

#pragma warning disable PSR003 // Percentages, fractions and degrees are written as the agent writes them (spec 20 section 12.3).
namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>A keyframe of a behavior.</summary>
public sealed record KeyframeJson
{
    /// <summary>Gets the time, 0 to 1.</summary>
    public required double Time { get; init; }

    /// <summary>Gets the value: a number or a string.</summary>
    public string? Value { get; init; }

    /// <summary>Gets the formula.</summary>
    public string? Formula { get; init; }
}

/// <summary>One behavior of an effect (spec 20 section 3.5).</summary>
public sealed record BehaviorJson
{
    /// <summary>Gets <c>animate</c>, <c>color</c>, <c>effect</c>, <c>motion</c>, <c>rotation</c>, <c>scale</c>, <c>set</c> or <c>command</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the animated attributes, such as <c>ppt_x</c>.</summary>
    public IReadOnlyList<string>? Attributes { get; init; }

    /// <summary>Gets the start value.</summary>
    public string? From { get; init; }

    /// <summary>Gets the end value.</summary>
    public string? To { get; init; }

    /// <summary>Gets the change.</summary>
    public string? By { get; init; }

    /// <summary>Gets the keyframes, in the order of their times.</summary>
    public IReadOnlyList<KeyframeJson>? Keyframes { get; init; }

    /// <summary>Gets the duration in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the delay in milliseconds.</summary>
    public long? DelayMs { get; init; }

    /// <summary>Gets the filter of an <c>effect</c> behavior, such as <c>fade</c>.</summary>
    public string? Filter { get; init; }

    /// <summary>Gets <c>in</c>, <c>out</c> or <c>none</c> for an <c>effect</c> behavior.</summary>
    public string? Transition { get; init; }

    /// <summary>Gets the path of a <c>motion</c> behavior.</summary>
    public string? Path { get; init; }

    /// <summary>Gets <c>call</c>, <c>event</c> or <c>verb</c> for a <c>command</c> behavior.</summary>
    public string? CommandType { get; init; }

    /// <summary>Gets the command.</summary>
    public string? Command { get; init; }
}

/// <summary>Replaces the behaviors of an effect, which makes it a custom one (spec 20 section 12.3, FR-ANI-926).</summary>
public sealed record SetEffectBehaviorsOperation() : DeckOperation("setEffectBehaviors")
{
    /// <summary>Gets the ref of the effect.</summary>
    public required string Effect { get; init; }

    /// <summary>Gets the behaviors, 1 to 100.</summary>
    public required IReadOnlyList<BehaviorJson> Behaviors { get; init; }
}

internal static class SetEffectBehaviorsOperations
{
    private const int MaxBehaviors = 100;
    private const int MaxKeyframes = 1000;
    private static readonly string[] s_kinds = ["animate", "color", "effect", "motion", "rotation", "scale", "set", "command"];

    public static void Validate(SetEffectBehaviorsOperation operation, ValidationContext context)
    {
        _ = TryEffect(context, operation.Effect, "/effect", out _);
        if (operation.Behaviors.Count is 0 or > MaxBehaviors)
        {
            Report(context, InvalidBehavior, "/behaviors", "An effect has 1 to 100 behaviors here.", ["1 to 100"], Say(operation.Behaviors.Count));
            return;
        }

        for (int i = 0; i < operation.Behaviors.Count; i++)
        {
            Check(context, operation.Behaviors[i], "/behaviors/" + Say(i));
        }
    }

    public static void Apply(SetEffectBehaviorsOperation operation, ApplyContext context)
    {
        var effect = (AnimationEffect)context.Resolver.Resolve(context.Presentation, ElementRef.Parse(operation.Effect)).Node!;
        BehaviorList behaviors = effect.Behaviors;
        AnimationTarget? target = behaviors.GetEffectiveTarget();
        foreach (BehaviorNode old in behaviors.ToList())
        {
            _ = effect.Node.Timing.Children.Remove(old);
        }

        foreach (BehaviorJson one in operation.Behaviors)
        {
            Add(effect.Behaviors, one, target);
        }

        context.ReportChanged(RefOf(effect));
    }

    private static void Check(ValidationContext context, BehaviorJson behavior, string pointer)
    {
        if (!s_kinds.Contains(behavior.Kind))
        {
            Report(context, InvalidBehavior, pointer + "/kind", "The kind of behavior is not known.", s_kinds, behavior.Kind);
            return;
        }

        if (behavior.Kind is "animate" or "color" or "set" && behavior.Attributes is not { Count: > 0 })
        {
            Report(context, InvalidBehavior, pointer + "/attributes", "The behavior names at least one attribute.", ["ppt_x", "ppt_y", "style.visibility"]);
        }

        for (int i = 0; i < (behavior.Attributes?.Count ?? 0); i++)
        {
            if (string.IsNullOrWhiteSpace(behavior.Attributes![i]))
            {
                Report(context, InvalidBehavior, pointer + "/attributes/" + Say(i), "An attribute name is not empty.");
            }
        }

        if (behavior.Keyframes is { } keyframes)
        {
            double last = 0;
            for (int i = 0; i < keyframes.Count && i < MaxKeyframes; i++)
            {
                if (keyframes[i].Time is < 0 or > 1 || keyframes[i].Time < last)
                {
                    Report(context, InvalidBehavior, pointer + "/keyframes/" + Say(i) + "/time", "Keyframe times go from 0 to 1 in order.");
                    break;
                }

                last = keyframes[i].Time;
                if (keyframes[i].Formula is { } formula && !FormulaParser.TryParse(formula, 64, out _, out _, out _))
                {
                    Report(context, InvalidBehavior, pointer + "/keyframes/" + Say(i) + "/formula", "The formula does not parse.", null, formula);
                }
            }

            if (keyframes.Count > MaxKeyframes)
            {
                Report(context, InvalidBehavior, pointer + "/keyframes", "A behavior has at most 1000 keyframes here.");
            }
        }

        if (behavior.Filter is { } filter && !FilterSpec.TryParse(filter, out _))
        {
            Report(context, InvalidBehavior, pointer + "/filter", "The filter does not parse.", null, filter);
        }

        if (behavior.Path is { } path && !MotionPath.TryParse(path, out _))
        {
            Report(context, InvalidBehavior, pointer + "/path", "The motion path does not parse.", null, path);
        }

        if (behavior.Transition is { } way && !TryEnum(way, out FilterTransition _))
        {
            Report(context, InvalidBehavior, pointer + "/transition", "The transition of a filter is not known.", ["in", "out", "none"], way);
        }

        if (behavior.CommandType is { } kind && !TryEnum(kind, out CommandKind _))
        {
            Report(context, InvalidBehavior, pointer + "/commandType", "The command kind is not known.", ["call", "event", "verb"], kind);
        }

        if (behavior.Kind == "command" && (behavior.CommandType is null || behavior.Command is null))
        {
            Report(context, InvalidBehavior, pointer + "/command", "A command behavior has commandType and command.");
        }

        if (behavior.DurationMs is < 1 or > 86_400_000 || behavior.DelayMs is < 0 or > 86_400_000)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/durationMs", "Times are up to 86400000 milliseconds.", null, ["1 to 86400000"], null);
        }
    }

    private static void Add(BehaviorList behaviors, BehaviorJson one, AnimationTarget? target)
    {
        BehaviorNode node;
        switch (one.Kind)
        {
            case "animate":
                AnimateBehavior animate = behaviors.AddAnimate(target);
                foreach (KeyframeJson keyframe in one.Keyframes ?? [])
                {
                    animate.Keyframes.Add(new AnimationKeyframe(KeyTime.FromFraction(keyframe.Time), keyframe.Value is { } value ? new StringVariant(value) : null, keyframe.Formula));
                }

                node = animate;
                break;
            case "color":
                node = behaviors.AddColor(target);
                break;
            case "effect":
                AnimateEffectBehavior filtered = behaviors.AddEffect(target);
                filtered.Filter = one.Filter is null ? null : FilterSpec.Parse(one.Filter);
                if (TryEnum(one.Transition, out FilterTransition way))
                {
                    filtered.Transition = way;
                }

                node = filtered;
                break;
            case "motion":
                AnimateMotionBehavior motion = behaviors.AddMotion(target);
                motion.Path = one.Path is null ? null : MotionPath.Parse(one.Path);
                node = motion;
                break;
            case "rotation":
                node = behaviors.AddRotation(target);
                break;
            case "scale":
                node = behaviors.AddScale(target);
                break;
            case "set":
                SetBehavior set = behaviors.AddSet(target);
                if (one.To is { } to)
                {
                    set.ToValue = new StringVariant(to);
                }

                node = set;
                break;
            default:
                CommandBehavior command = behaviors.AddCommand(target);
                _ = TryEnum(one.CommandType, out CommandKind kind);
                command.Kind = kind;
                command.Command = one.Command;
                node = command;
                break;
        }

        foreach (string attribute in one.Attributes ?? [])
        {
            node.AttributeNames.Add(new AnimatedAttribute(attribute));
        }

        if (one.Kind is not "set")
        {
            node.From = one.From ?? node.From;
            node.To = one.To ?? node.To;
            node.By = one.By ?? node.By;
        }

        if (one.DurationMs is { } duration)
        {
            node.Timing.Duration = TimeValue.FromMilliseconds((uint)duration);
        }

        if (one.DelayMs is { } delay)
        {
            node.Timing.StartConditions.Add(new TimeCondition(delay: TimeValue.FromMilliseconds((uint)delay)));
        }
    }
}
