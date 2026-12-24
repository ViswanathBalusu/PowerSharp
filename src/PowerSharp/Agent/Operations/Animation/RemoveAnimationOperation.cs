// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Removes an effect, or all effects of a shape or paragraph (spec 20 section 12.3, FR-ANI-923).</summary>
public sealed record RemoveAnimationOperation() : DeckOperation("removeAnimation")
{
    /// <summary>Gets the ref of an effect, a shape or a paragraph.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the preset that the effect must have.</summary>
    public string? ExpectPreset { get; init; }

    /// <summary>Gets the ref that the target of the effect must have.</summary>
    public string? ExpectTarget { get; init; }
}

internal static class RemoveAnimationOperations
{
    public static void Validate(RemoveAnimationOperation operation, ValidationContext context)
    {
        if (!TryCanonical(context, operation.Target, "/target", out ElementRef? reference))
        {
            return;
        }

        object? node = reference is null ? null : context.Resolver.Resolve(context.Presentation, reference).Node;
        if (node is AnimationEffect effect)
        {
            if (!CheckEditable(context, effect.Sequence.Timing, "/target"))
            {
                return;
            }

            if (operation.ExpectPreset is { } preset && effect.PresetInfo?.Name != preset)
            {
                context.Report("PSA3802", "/expectPreset", PsaCodes.Format("PSA3802", "The effect is not of this preset."), operation.Target, [preset], effect.PresetInfo?.Name);
            }

            if (operation.ExpectTarget is { } target && TryCanonical(context, target, "/expectTarget", out ElementRef? expected) && TargetRef(effect) != (expected?.ToString() ?? target))
            {
                context.Report("PSA3802", "/expectTarget", PsaCodes.Format("PSA3802", "The effect has another target."), operation.Target, [target], TargetRef(effect));
            }

            return;
        }

        if (node is Shape or Paragraph)
        {
            Slide? slide = node is Shape shape ? shape.FindAncestor<SlideBase>() as Slide : SlideOfRef(context.Resolver, context.Presentation, reference!);
            if (slide?.Timing is { } timing && CheckEditable(context, timing, "/target") && EffectsOf(timing, node).Count > 0)
            {
                return;
            }
        }

        Report(context, EffectNotFound, "/target", "The ref names no effect, and no shape or paragraph with effects.", null, operation.Target, "Take refs from a full DeckView.", operation.Target);
    }

    public static void Apply(RemoveAnimationOperation operation, ApplyContext context)
    {
        ElementRef reference = Text.TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, operation.Target)!;
        object? node = context.Resolver.Resolve(context.Presentation, reference).Node;
        if (node is AnimationEffect effect)
        {
            context.ReportDeleted(RefOf(effect));
            effect.Sequence.RemoveEffect(effect);
            return;
        }

        Slide slide = node is Shape shape ? (Slide)shape.FindAncestor<SlideBase>()! : SlideOfRef(context.Resolver, context.Presentation, reference)!;
        List<AnimationEffect> effects = EffectsOf(slide.Timing!, node!);
        foreach (AnimationEffect one in effects)
        {
            context.ReportDeleted(RefOf(one));
        }

        for (int i = effects.Count - 1; i >= 0; i--)
        {
            effects[i].Sequence.RemoveEffect(effects[i]);
        }
    }

    private static Slide? SlideOfRef(RefResolver resolver, Presentation presentation, ElementRef reference)
    {
        for (ElementRef? up = reference.Parent; up is not null; up = up.Parent)
        {
            if (resolver.Resolve(presentation, up).Node is Slide slide)
            {
                return slide;
            }
        }

        return null;
    }

    private static List<AnimationEffect> EffectsOf(SlideTiming timing, object node)
    {
        return [.. timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence)
            .SelectMany(sequence => node is Paragraph paragraph ? sequence.GetEffects(paragraph) : sequence.GetEffects((Shape)node))];
    }

    private static string? TargetRef(AnimationEffect effect)
    {
        return effect.Target is ShapeTarget { ShapeId: var id } && SlideOf(effect).Shapes.FindById(id) is { } shape ? ElementRef.Of(shape).ToString() : null;
    }
}
