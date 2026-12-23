// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Removes the effects of a slide (spec 20 section 12.3, FR-ANI-923).</summary>
public sealed record ClearAnimationsOperation() : DeckOperation("clearAnimations")
{
    /// <summary>Gets the ref of the slide.</summary>
    public required string Slide { get; init; }

    /// <summary>Gets <c>all</c>, <c>main</c> or <c>interactive</c>; <see langword="null"/> is <c>all</c>.</summary>
    public string? Scope { get; init; }
}

internal static class ClearAnimationsOperations
{
    public static void Validate(ClearAnimationsOperation operation, ValidationContext context)
    {
        if (context.TryResolveTarget(operation.Slide, "/slide", out Slide? slide))
        {
            _ = CheckEditable(context, slide.Timing, "/slide");
        }

        if (operation.Scope is not (null or "all" or "main" or "interactive"))
        {
            context.Report(PsaCodes.SchemaViolation, "/scope", "The scope is not known.", null, ["all", "main", "interactive"], operation.Scope);
        }
    }

    public static void Apply(ClearAnimationsOperation operation, ApplyContext context)
    {
        Slide slide = context.ResolveTarget<Slide>(operation.Slide);
        if (slide.Timing is not { } timing)
        {
            return;
        }

        bool main = operation.Scope is not "interactive";
        bool interactive = operation.Scope is not "main";
        List<AnimationSequence> sequences = [.. timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence).Where(one => one is MainSequence ? main : interactive)];
        foreach (AnimationSequence sequence in sequences)
        {
            for (int i = 0; i < sequence.Effects.Count; i++)
            {
                context.ReportDeleted(AnimationRefSteps.Of(sequence, timing, i));
            }
        }

        for (int i = sequences.Count - 1; i >= 0; i--)
        {
            sequences[i].Clear();
        }
    }
}
