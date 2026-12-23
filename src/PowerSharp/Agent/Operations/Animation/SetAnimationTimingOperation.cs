// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

#pragma warning disable PSR003 // Percentages, fractions and degrees are written as the agent writes them (spec 20 section 12.3).
namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Changes the timing of an effect (spec 20 section 12.3, FR-ANI-924).</summary>
public sealed record SetAnimationTimingOperation() : DeckOperation("setAnimationTiming")
{
    /// <summary>Gets the ref of the effect.</summary>
    public required string Effect { get; init; }

    /// <summary>Gets <c>onClick</c>, <c>withPrevious</c> or <c>afterPrevious</c>.</summary>
    public string? Trigger { get; init; }

    /// <summary>Gets the delay in milliseconds.</summary>
    public long? DelayMs { get; init; }

    /// <summary>Gets the duration in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the repetition: a number, <c>untilNextClick</c>, <c>untilEndOfSlide</c> or <c>none</c>.</summary>
    public JsonElement? Repeat { get; init; }

    /// <summary>Gets whether the effect plays back after it played.</summary>
    public bool? AutoReverse { get; init; }

    /// <summary>Gets whether the target goes back to how it was.</summary>
    public bool? Rewind { get; init; }

    /// <summary>Gets <c>always</c>, <c>whenNotActive</c> or <c>never</c>.</summary>
    public string? Restart { get; init; }

    /// <summary>Gets the speed in percent, 1 to 1000.</summary>
    public double? SpeedPercent { get; init; }

    /// <summary>Gets the share of the duration that speeds up, 0 to 1.</summary>
    public double? Accelerate { get; init; }

    /// <summary>Gets the share of the duration that slows down, 0 to 1.</summary>
    public double? Decelerate { get; init; }
}

internal static class SetAnimationTimingOperations
{
    public static void Validate(SetAnimationTimingOperation operation, ValidationContext context)
    {
        if (!TryEffect(context, operation.Effect, "/effect", out AnimationEffect? effect) || !CheckEditable(context, effect.Sequence.Timing, "/effect"))
        {
            return;
        }

        if (operation.Trigger is { } trigger && !TryEnum(trigger, out EffectTrigger _))
        {
            context.Report(PsaCodes.SchemaViolation, "/trigger", "The trigger is not known.", null, ["onClick", "withPrevious", "afterPrevious"], trigger);
        }

        if (operation.Restart is { } restart && !TryEnum(restart, out TimeNodeRestart _))
        {
            context.Report(PsaCodes.SchemaViolation, "/restart", "restart is not known.", null, ["always", "whenNotActive", "never"], restart);
        }

        if (operation.Repeat is { } repeat && RepeatOf(repeat) is null)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/repeat", "The repeat is a number from 0.001 to 9999 or a word.", null,
                ["0.001 to 9999", "untilNextClick", "untilEndOfSlide", "none"], repeat.GetRawText());
        }

        double accelerate = operation.Accelerate ?? effect.Timing.Accelerate.Units / (double)Ratio.UnitsPerWhole;
        double decelerate = operation.Decelerate ?? effect.Timing.Decelerate.Units / (double)Ratio.UnitsPerWhole;
        if (accelerate + decelerate > 1.0000001)
        {
            Report(context, InconsistentTiming, "/accelerate", "accelerate and decelerate together are above 1.", ["a sum of at most 1"], (accelerate + decelerate).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public static void Apply(SetAnimationTimingOperation operation, ApplyContext context)
    {
        var effect = (AnimationEffect)context.Resolver.Resolve(context.Presentation, ElementRef.Parse(operation.Effect)).Node!;
        EffectTiming timing = effect.Timing;
        if (operation.DelayMs is { } delay)
        {
            timing.Delay = TimeSpan.FromMilliseconds(delay);
        }

        if (operation.DurationMs is { } duration)
        {
            timing.Duration = TimeSpan.FromMilliseconds(duration);
        }

        if (operation.Repeat is { } repeat)
        {
            timing.Repeat = RepeatOf(repeat)!.Value;
        }

        if (operation.AutoReverse is { } autoReverse)
        {
            timing.AutoReverse = autoReverse;
        }

        if (operation.Rewind is { } rewind)
        {
            timing.Rewind = rewind;
        }

        if (operation.Restart is { } restart && TryEnum(restart, out TimeNodeRestart named))
        {
            timing.Restart = named;
        }

        if (operation.SpeedPercent is { } speed)
        {
            timing.Speed = Ratio.FromPercent(speed);
        }

        // The one that shrinks is set first, so that the sum never passes 1 in between.
        if (operation.Decelerate is { } first && first < timing.Decelerate.Units / (double)Ratio.UnitsPerWhole)
        {
            timing.Decelerate = Ratio.FromPercent(first * 100);
        }

        if (operation.Accelerate is { } accelerate)
        {
            timing.Accelerate = Ratio.FromPercent(accelerate * 100);
        }

        if (operation.Decelerate is { } decelerate)
        {
            timing.Decelerate = Ratio.FromPercent(decelerate * 100);
        }

        if (operation.Trigger is { } trigger && TryEnum(trigger, out EffectTrigger when))
        {
            effect.Trigger = when;
        }

        context.ReportChanged(RefOf(effect));
    }

    private static EffectRepeat? RepeatOf(JsonElement repeat)
    {
        return repeat.ValueKind == JsonValueKind.String && repeat.GetString() == "none" ? EffectRepeat.Count(1) : SetAnimationOperations.RepeatOf(repeat);
    }
}
