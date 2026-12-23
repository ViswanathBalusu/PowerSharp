// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Gives every slide the transition of one (spec 20 section 12.3).</summary>
public sealed record ApplyTransitionToAllOperation() : DeckOperation("applyTransitionToAll")
{
    /// <summary>Gets the ref of the slide whose transition the others get.</summary>
    public required string From { get; init; }
}

internal static class ApplyTransitionToAllOperations
{
    public static void Validate(ApplyTransitionToAllOperation operation, ValidationContext context)
    {
        if (context.TryResolveTarget(operation.From, "/from", out Slide? slide) && slide.Transition is null)
        {
            Report(context, NoTransition, "/from", "The slide has no transition.", null, operation.From, "Set one with setTransition first.", operation.From);
        }
    }

    public static void Apply(ApplyTransitionToAllOperation operation, ApplyContext context)
    {
        Slide source = context.ResolveTarget<Slide>(operation.From);
        context.Presentation.ApplyTransitionToAll(source.Transition!);
        foreach (Slide slide in context.Presentation.Slides)
        {
            if (slide != source)
            {
                context.ReportChanged(ElementRef.Of(slide).Append(RefStep.Create(RefStepKind.Transition)));
            }
        }
    }
}
