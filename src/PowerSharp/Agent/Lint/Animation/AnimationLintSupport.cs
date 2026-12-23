// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint.Animations;

/// <summary>An effect of a slide with where it is.</summary>
internal sealed record SlideEffect(AnimationSequence Sequence, int Index, AnimationEffect Effect, ElementRef Ref);

/// <summary>What the animation lint rules (spec 20 section 12.4) share.</summary>
internal static class AnimationLintSupport
{
    public static List<SlideEffect> Effects(Slide slide)
    {
        var effects = new List<SlideEffect>();
        if (slide.Timing is not { } timing)
        {
            return effects;
        }

        foreach (AnimationSequence sequence in timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence))
        {
            IReadOnlyList<AnimationEffect> own = sequence.Effects;
            for (int i = 0; i < own.Count; i++)
            {
                effects.Add(new SlideEffect(sequence, i, own[i], AnimationRefSteps.Of(sequence, timing, i)));
            }
        }

        return effects;
    }

    public static double Milliseconds(TimeSpan? time)
    {
        return time?.TotalMilliseconds ?? 0;
    }
}
