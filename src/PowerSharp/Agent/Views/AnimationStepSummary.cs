// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Animation;

namespace PowerSharp.AgentInterface.Views;

/// <summary>At which click step an animated shape shows and hides (spec 20 section 12.1, FR-ANI-905); 0 is before the first click.</summary>
/// <param name="AppearsAt">The step of its first entrance, or 0 when it shows from the start.</param>
/// <param name="HiddenAt">The step from which it stays hidden, or <see langword="null"/>.</param>
internal readonly record struct AnimationSteps(int AppearsAt, int? HiddenAt);

/// <summary>Derives the steps from the main sequence alone, without the timeline engine. Effects of interactive sequences have no step.</summary>
internal static class AnimationStepSummary
{
    /// <summary>The steps of each shape that the main sequence animates, by shape ID.</summary>
    public static Dictionary<uint, AnimationSteps> Of(SlideTiming? timing)
    {
        var steps = new Dictionary<uint, AnimationSteps>();
        if (timing is null)
        {
            return steps;
        }

        var entered = new HashSet<uint>();
        var exited = new HashSet<uint>();
        int step = 0;
        foreach (AnimationEffect effect in timing.MainSequence.Effects)
        {
            if (effect.Trigger == EffectTrigger.OnClick)
            {
                step++;
            }

            // An effect on some of the text leaves the shape itself as it is.
            if (effect.Target is not ShapeTarget { ShapeId: var id, Sub: not (ParagraphRangeSubTarget or CharacterRangeSubTarget) })
            {
                continue;
            }

            if (!steps.TryGetValue(id, out AnimationSteps now))
            {
                now = new AnimationSteps(0, null);
            }

            EffectClass kind = effect.Preset.Class;
            if (kind == EffectClass.Entrance)
            {
                // An entrance that no exit came before means that the shape was not there until now.
                if (!exited.Contains(id) && entered.Add(id))
                {
                    now = now with { AppearsAt = step };
                }

                now = now with { HiddenAt = null };
            }
            else if (kind == EffectClass.Exit)
            {
                _ = exited.Add(id);
                now = now with { HiddenAt = step };
            }

            now = effect.AfterAnimation.Kind switch
            {
                AfterAnimationKind.HideAfterAnimation => now with { HiddenAt = step },
                AfterAnimationKind.HideOnNextClick => now with { HiddenAt = step + 1 },
                _ => now,
            };
            steps[id] = now;
        }

        return steps;
    }
}
