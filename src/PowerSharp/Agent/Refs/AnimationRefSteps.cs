// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The steps of animations and transitions (spec 20 section 12.2, FR-ANI-910, FR-ANI-911): <c>main</c> and <c>interactive:n</c> under
/// <c>timing</c>, <c>effect:n</c> under a sequence and <c>transition</c> under a slide, layout or master. Effect steps are positions.
/// </summary>
internal static class AnimationRefSteps
{
    internal static IRefStepResolver[] All { get; } = [new MainStep(), new InteractiveStep(), new EffectStep(), new TransitionStep()];

    /// <summary>The ref of a sequence of a page.</summary>
    public static ElementRef Of(AnimationSequence sequence, SlideTiming timing)
    {
        var root = ElementRef.Of(timing);
        if (sequence is MainSequence)
        {
            return root.Append(RefStep.Create(RefStepKind.MainSequence));
        }

        int index = IndexOf(timing, (InteractiveSequence)sequence);
        return root.Append(RefStep.WithIndex(RefStepKind.InteractiveSequence, index));
    }

    /// <summary>The ref of the effect at a place of a sequence.</summary>
    public static ElementRef Of(AnimationSequence sequence, SlideTiming timing, int index)
    {
        return Of(sequence, timing).Append(RefStep.WithIndex(RefStepKind.Effect, index));
    }

    /// <summary>The ref of an effect that is in a sequence.</summary>
    public static ElementRef Of(AnimationEffect effect, SlideTiming timing)
    {
        AnimationSequence sequence = effect.Sequence;
        IReadOnlyList<AnimationEffect> effects = sequence.Effects;
        for (int i = 0; i < effects.Count; i++)
        {
            if (ReferenceEquals(effects[i].Node, effect.Node))
            {
                return Of(sequence, timing, i);
            }
        }

        throw new InvalidOperationException("The effect is not in its sequence.");
    }

    private static int IndexOf(SlideTiming timing, InteractiveSequence sequence)
    {
        IReadOnlyList<InteractiveSequence> sequences = timing.InteractiveSequences;
        for (int i = 0; i < sequences.Count; i++)
        {
            if (ReferenceEquals(sequences[i].Node, sequence.Node))
            {
                return i;
            }
        }

        throw new InvalidOperationException("The sequence is not in its timing.");
    }

    private static string Has(int count, string what)
    {
        return count == 0 ? "no " + what + "." : count.ToString(CultureInfo.InvariantCulture) + " " + what + ", numbered from 0.";
    }

    private sealed class MainStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.MainSequence;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not SlideTiming timing)
            {
                return RefStepResult.NotApplicable;
            }

            MainSequence main = timing.MainSequence;
            return main.Node is not null ? RefStepResult.Found(main) : RefStepResult.Failed(RefErrorReason.NotFound, "The timing has no main sequence.");
        }
    }

    private sealed class InteractiveStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.InteractiveSequence;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not SlideTiming timing)
            {
                return RefStepResult.NotApplicable;
            }

            IReadOnlyList<InteractiveSequence> sequences = timing.InteractiveSequences;
            return refStep.Index < sequences.Count
                ? RefStepResult.Found(sequences[refStep.Index])
                : RefStepResult.Failed(RefErrorReason.NotFound, "The timing has " + Has(sequences.Count, "interactive sequences"));
        }
    }

    private sealed class EffectStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Effect;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not AnimationSequence sequence)
            {
                return RefStepResult.NotApplicable;
            }

            IReadOnlyList<AnimationEffect> effects = sequence.Effects;
            return refStep.Index < effects.Count
                ? RefStepResult.Found(effects[refStep.Index])
                : RefStepResult.Failed(RefErrorReason.NotFound, "The sequence has " + Has(effects.Count, "effects"));
        }
    }

    private sealed class TransitionStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Transition;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            (bool applies, SlideTransition? transition) = Of(parent);
            if (!applies)
            {
                return RefStepResult.NotApplicable;
            }

            return transition is not null ? RefStepResult.Found(transition) : RefStepResult.Failed(RefErrorReason.NotFound, "The page has no transition.");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (Of(parent).Transition is { } transition && ReferenceEquals(transition, node))
            {
                refStep = RefStep.Create(RefStepKind.Transition);
                return true;
            }

            refStep = default;
            return false;
        }

        private static (bool Applies, SlideTransition? Transition) Of(object parent)
        {
            return parent switch
            {
                Slide slide => (true, slide.Transition),
                SlideLayout layout => (true, layout.Transition),
                SlideMaster master => (true, master.Transition),
                _ => (false, null),
            };
        }
    }
}
