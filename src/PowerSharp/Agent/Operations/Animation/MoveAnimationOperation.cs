// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.Animation;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Moves an effect within its sequence or to another sequence of the slide (spec 20 section 12.3, FR-ANI-923).</summary>
public sealed record MoveAnimationOperation() : DeckOperation("moveAnimation")
{
    /// <summary>Gets the ref of the effect.</summary>
    public required string Effect { get; init; }

    /// <summary>Gets the new index, 0 to the number of effects of the destination.</summary>
    public int? ToIndex { get; init; }

    /// <summary>Gets the effect that the moved one goes before.</summary>
    public string? Before { get; init; }

    /// <summary>Gets the effect that the moved one goes after.</summary>
    public string? After { get; init; }

    /// <summary>Gets the destination: <c>main</c> or <c>interactive:n</c>; <see langword="null"/> keeps the sequence.</summary>
    public string? ToSequence { get; init; }

    /// <summary>Gets the new trigger: <c>onClick</c>, <c>withPrevious</c> or <c>afterPrevious</c>.</summary>
    public string? Trigger { get; init; }
}

internal static class MoveAnimationOperations
{
    public static void Validate(MoveAnimationOperation operation, ValidationContext context)
    {
        if (!TryEffect(context, operation.Effect, "/effect", out AnimationEffect? effect) || !CheckEditable(context, effect.Sequence.Timing, "/effect"))
        {
            return;
        }

        if (operation.Trigger is { } trigger && !TryEnum(trigger, out EffectTrigger _))
        {
            context.Report(PsaCodes.SchemaViolation, "/trigger", "The trigger is not known.", null, ["onClick", "withPrevious", "afterPrevious"], trigger);
        }

        int given = (operation.ToIndex is null ? 0 : 1) + (operation.Before is null ? 0 : 1) + (operation.After is null ? 0 : 1);
        if (given > 1 || (given == 0 && operation.ToSequence is null && operation.Trigger is null))
        {
            Report(context, InvalidDestination, "/toIndex", "Give one of toIndex, before and after.", ["toIndex", "before", "after"]);
            return;
        }

        if (operation.ToSequence is not null && Destination(effect, operation.ToSequence) is null)
        {
            Report(context, InvalidDestination, "/toSequence", "The slide has no such sequence.", ["main", "interactive:n"], operation.ToSequence);
            return;
        }

        AnimationSequence destination = operation.ToSequence is null ? effect.Sequence : Destination(effect, operation.ToSequence)!;
        foreach ((string? other, string pointer) in new[] { (operation.Before, "/before"), (operation.After, "/after") })
        {
            if (other is not null && TryEffect(context, other, pointer, out AnimationEffect? anchor)
                && (!anchor.Sequence.Equals(destination) && operation.ToSequence is not null || anchor.Equals(effect)))
            {
                Report(context, InvalidDestination, pointer, "The effect is not another effect of the destination.", null, other);
            }
        }

        int limit = destination.Equals(effect.Sequence) ? destination.Effects.Count - 1 : destination.Effects.Count;
        if (operation.ToIndex is { } index && (index < 0 || index > limit))
        {
            Report(context, InvalidDestination, "/toIndex", "The index is outside the sequence.", ["0 to " + Say(limit)], Say(index));
        }
    }

    public static void Apply(MoveAnimationOperation operation, ApplyContext context)
    {
        var effect = (AnimationEffect)context.Resolver.Resolve(context.Presentation, ElementRef.Parse(operation.Effect)).Node!;
        AnimationEffect? anchor = (operation.Before ?? operation.After) is { } other
            ? (AnimationEffect)context.Resolver.Resolve(context.Presentation, ElementRef.Parse(other)).Node!
            : null;
        AnimationSequence destination = operation.ToSequence is not null ? Destination(effect, operation.ToSequence)! : anchor?.Sequence ?? effect.Sequence;
        context.ReportDeleted(RefOf(effect));
        bool same = destination.Equals(effect.Sequence);
        if (!same)
        {
            effect.MoveTo(destination, destination.Effects.Count);
        }

        int index = operation.ToIndex ?? -1;
        if (anchor is not null)
        {
            var others = destination.Effects.Where(one => !one.Equals(effect)).ToList();
            index = others.FindIndex(one => one.Equals(anchor)) + (operation.After is null ? 0 : 1);
        }

        if (index >= 0)
        {
            destination.MoveEffect(effect, Math.Min(index, destination.Effects.Count - 1));
        }

        if (operation.Trigger is { } trigger && TryEnum(trigger, out EffectTrigger named))
        {
            effect.Trigger = named;
        }

        context.ReportCreated(RefOf(effect));
    }

    private static AnimationSequence? Destination(AnimationEffect effect, string name)
    {
        SlideTiming timing = effect.Sequence.Timing;
        if (name == "main")
        {
            return timing.MainSequence;
        }

        return name.StartsWith("interactive:", StringComparison.Ordinal) && int.TryParse(name.AsSpan(12), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index)
            && index < timing.InteractiveSequences.Count
            ? timing.InteractiveSequences[index]
            : null;
    }
}
