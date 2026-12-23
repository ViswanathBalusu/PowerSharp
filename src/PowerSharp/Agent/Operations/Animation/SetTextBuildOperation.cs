// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Animation;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationOperationSupport;

#pragma warning disable PSR003 // Percentages, fractions and degrees are written as the agent writes them (spec 20 section 12.3).
namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Changes how the text of an animated shape builds up (spec 20 section 12.3, FR-ANI-924).</summary>
public sealed record SetTextBuildOperation() : DeckOperation("setTextBuild")
{
    /// <summary>Gets the ref of an effect on a text shape.</summary>
    public required string Effect { get; init; }

    /// <summary>Gets <c>whole</c>, <c>allParagraphs</c> or <c>byLevel</c>.</summary>
    public string? Build { get; init; }

    /// <summary>Gets the level of <c>byLevel</c>, 1 to 5.</summary>
    public int? Level { get; init; }

    /// <summary>Gets <c>element</c>, <c>word</c> or <c>letter</c>.</summary>
    public string? Unit { get; init; }

    /// <summary>Gets the pause between two units as a percentage of the duration.</summary>
    public double? TextIntervalPercent { get; init; }

    /// <summary>Gets the pause between two units in milliseconds.</summary>
    public long? TextIntervalMs { get; init; }

    /// <summary>Gets whether the paragraphs build in reverse order.</summary>
    public bool? Reverse { get; init; }

    /// <summary>Gets whether the background of the shape animates too.</summary>
    public bool? AnimateBackground { get; init; }
}

internal static class SetTextBuildOperations
{
    public static void Validate(SetTextBuildOperation operation, ValidationContext context)
    {
        if (!TryEffect(context, operation.Effect, "/effect", out AnimationEffect? effect) || !CheckEditable(context, effect.Sequence.Timing, "/effect"))
        {
            return;
        }

        if (effect.TextBuild is null)
        {
            Report(context, TargetCannotTake, "/effect", "The effect is not on a shape with text.", null, operation.Effect);
        }

        if (operation.Build is not (null or "whole" or "allParagraphs" or "byLevel"))
        {
            context.Report(PsaCodes.SchemaViolation, "/build", "build is whole, allParagraphs or byLevel.", null, ["whole", "allParagraphs", "byLevel"], operation.Build);
        }

        if (operation.Unit is { } unit && !TryEnum(unit, out IterationUnit _))
        {
            context.Report(PsaCodes.SchemaViolation, "/unit", "unit is element, word or letter.", null, ["element", "word", "letter"], unit);
        }
    }

    public static void Apply(SetTextBuildOperation operation, ApplyContext context)
    {
        var effect = (AnimationEffect)context.Resolver.Resolve(context.Presentation, ElementRef.Parse(operation.Effect)).Node!;
        ShapeTextBuild build = effect.TextBuild!;
        SlideTiming timing = effect.Sequence.Timing;
        int before = AllEffectRefs(timing).Count;
        System.Collections.Generic.List<ElementRef> old = [.. build.Effects.Select(RefOf)];
        bool rebuilt = false;
        switch (operation.Build)
        {
            case "whole":
                build.ShowAsOneObject();
                rebuilt = true;
                break;
            case "allParagraphs":
                build.ShowAllParagraphsAtOnce();
                rebuilt = true;
                break;
            case "byLevel":
                build.ShowByLevel(operation.Level ?? 1);
                rebuilt = true;
                break;
            default:
                if (operation.Level is { } level && build.Kind == TextBuildKind.ByLevel)
                {
                    build.ShowByLevel(level);
                    rebuilt = true;
                }

                break;
        }

        if (operation.Reverse is { } reverse)
        {
            build.Reverse = reverse;
        }

        if (operation.AnimateBackground is { } background)
        {
            build.AnimateBackground = background;
        }

        if (SetAnimationOperations.IterationOf(operation.Unit, operation.TextIntervalPercent, operation.TextIntervalMs) is { } iteration)
        {
            foreach (AnimationEffect one in build.Effects)
            {
                one.TextIteration = iteration;
            }
        }

        if (rebuilt || AllEffectRefs(timing).Count != before)
        {
            foreach (ElementRef reference in old)
            {
                context.ReportDeleted(reference);
            }

            foreach (AnimationEffect one in build.Effects)
            {
                context.ReportCreated(RefOf(one));
            }
        }
        else
        {
            foreach (AnimationEffect one in build.Effects)
            {
                context.ReportChanged(RefOf(one));
            }
        }
    }
}
