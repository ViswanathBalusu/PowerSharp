// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Animation;

namespace PowerSharp.AgentInterface.Lint.Animations;

/// <summary>PSL2001 (effects per slide), PSL2002 (length and click steps) and PSL2012 (very short and very long effects), spec 20 section 12.4.</summary>
internal static class AnimationVolumeRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new EffectCount(), new Length(), new Durations()]);

    private static SetAnimationTimingOperation Duration(SlideEffect effect, long milliseconds)
    {
        return new SetAnimationTimingOperation { Effect = effect.Ref.ToString(), DurationMs = milliseconds };
    }

    private sealed class EffectCount : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2001", LintRuleTarget.Slide,
            [new LintThreshold("maxEffects", 15, 0, 10_000, "The most effects on a slide that is not reported.")]);

        public void Check(LintContext context)
        {
            int count = AnimationLintSupport.Effects(context.Slide).Count;
            if (count > context.GetThreshold("maxEffects"))
            {
                context.Report(ElementRef.Of(context.Slide), "The slide has {effects} effects.", [new LintValue("effects", count)]);
            }
        }
    }

    private sealed class Length : ILintRule
    {
        private const long ShortMs = 500;

        public LintRuleDescriptor Descriptor { get; } = new("PSL2002", LintRuleTarget.Slide,
        [
            new LintThreshold("maxSeconds", 20, 0, 3600, "The longest timed animation of a slide, in seconds, that is not reported."),
            new LintThreshold("maxClickSteps", 10, 0, 10_000, "The most click steps of a slide that are not reported."),
        ]);

        public void Check(LintContext context)
        {
            List<SlideEffect> main = [.. AnimationLintSupport.Effects(context.Slide).Where(static one => one.Sequence is MainSequence)];
            double total = 0;
            double start = 0;
            double end = 0;
            int clicks = 0;
            foreach (SlideEffect one in main)
            {
                EffectTiming timing = one.Effect.Timing;
                if (one.Effect.Trigger == EffectTrigger.OnClick)
                {
                    clicks++;
                    total += end;
                    start = 0;
                    end = 0;
                }
                else if (one.Effect.Trigger == EffectTrigger.AfterPrevious)
                {
                    start = end;
                }

                double repeats = timing.Repeat.Kind == EffectRepeatKind.Count ? Math.Max(1, timing.Repeat.Times) : 1;
                double finish = start + AnimationLintSupport.Milliseconds(timing.Delay) + (AnimationLintSupport.Milliseconds(timing.Duration) * repeats * (timing.AutoReverse ? 2 : 1));
                end = Math.Max(end, finish);
            }

            double seconds = (total + end) / 1000;
            if (seconds <= context.GetThreshold("maxSeconds") && clicks <= context.GetThreshold("maxClickSteps"))
            {
                return;
            }

            context.Report(
                ElementRef.Of(context.Slide),
                "The animation takes {seconds} seconds in {clickSteps} click steps.",
                [new LintValue("seconds", Math.Round(seconds, 1)), new LintValue("clickSteps", clicks)],
                seconds <= context.GetThreshold("maxSeconds")
                    ? null
                    : [.. main.Where(static one => AnimationLintSupport.Milliseconds(one.Effect.Timing.Duration) > ShortMs).Select(static one => (DeckOperation)Duration(one, ShortMs))]);
        }
    }

    private sealed class Durations : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2012", LintRuleTarget.Slide,
        [
            new LintThreshold("minMs", 100, 0, 3_600_000, "The shortest duration of an effect, in milliseconds, that is not reported."),
            new LintThreshold("maxMs", 10_000, 0, 86_400_000, "The longest duration of an effect, in milliseconds, that is not reported."),
        ]);

        public void Check(LintContext context)
        {
            foreach (SlideEffect one in AnimationLintSupport.Effects(context.Slide))
            {
                // Effects that only switch something have a duration of 1 ms or so by design.
                if (one.Effect.Timing.Duration is not { } duration || one.Effect.PresetInfo is { Name: "appear" or "disappear" }
                    || (duration.TotalMilliseconds >= context.GetThreshold("minMs") && duration.TotalMilliseconds <= context.GetThreshold("maxMs")))
                {
                    continue;
                }

                context.Report(one.Ref, "The effect takes {durationMs} ms.", [new LintValue("durationMs", Math.Round(duration.TotalMilliseconds))], [Duration(one, 500)]);
            }
        }
    }
}
