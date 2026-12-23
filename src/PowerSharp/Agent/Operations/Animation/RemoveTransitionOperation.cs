// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Removes the transition of slides (spec 20 section 12.3).</summary>
public sealed record RemoveTransitionOperation() : DeckOperation("removeTransition")
{
    /// <summary>Gets the slides: a list of refs or <c>all</c>.</summary>
    public required JsonElement Slides { get; init; }
}

internal static class RemoveTransitionOperations
{
    public static void Validate(RemoveTransitionOperation operation, ValidationContext context)
    {
        _ = TransitionOperationSupport.Slides(context, operation.Slides);
    }

    public static void Apply(RemoveTransitionOperation operation, ApplyContext context)
    {
        foreach (Slide slide in TransitionOperationSupport.Slides(context, operation.Slides))
        {
            if (slide.Transition is not null)
            {
                context.ReportDeleted(ElementRef.Of(slide).Append(RefStep.Create(RefStepKind.Transition)));
                slide.SetTransition(null);
            }
        }
    }
}
