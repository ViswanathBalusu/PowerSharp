// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.AgentInterface.Lint.Animations;

/// <summary>PSL2005, PSL2008, PSL2009, PSL2010 and PSL2013: effects and triggers that cannot work (spec 20 section 12.4).</summary>
internal static class AnimationStructureRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new Dangling(), new Order(), new Hidden(), new Trigger(), new Endless()]);

    private static RemoveAnimationOperation Remove(SlideEffect effect)
    {
        return new RemoveAnimationOperation { Target = effect.Ref.ToString() };
    }

    private sealed class Dangling : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2005", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;

            // From the last, so that the positions of the suggested removals stay true while they apply in order.
            foreach (SlideEffect one in Enumerable.Reverse(AnimationLintSupport.Effects(slide)))
            {
                if (one.Effect.Target is ShapeTarget { ShapeId: var id } && slide.Shapes.FindById(id) is null)
                {
                    context.Report(one.Ref, "The effect targets the shape {shapeId}, which the slide does not have.", [new LintValue("shapeId", id)], [Remove(one)]);
                }
                else if (one.Sequence is InteractiveSequence { TriggerShape: null })
                {
                    context.Report(one.Ref, "The trigger shape of the sequence is not on the slide.", null, [Remove(one)]);
                }
            }
        }
    }

    private sealed class Order : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2008", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            List<SlideEffect> main = [.. AnimationLintSupport.Effects(context.Slide).Where(static one => one.Sequence is MainSequence)];
            var entered = new HashSet<uint>();
            var exits = new Dictionary<uint, SlideEffect>();
            foreach (SlideEffect one in main)
            {
                if (one.Effect.Target is not ShapeTarget { ShapeId: var id, Sub: null })
                {
                    continue;
                }

                if (one.Effect.Preset.Class == EffectClass.Exit)
                {
                    _ = exits.TryAdd(id, one);
                    _ = entered.Remove(id);
                }
                else if (one.Effect.Preset.Class == EffectClass.Entrance)
                {
                    bool left = exits.Remove(id, out SlideEffect? exit);
                    bool first = entered.Add(id);
                    if (left && !main.Take(exit!.Index).Any(other => Enters(other, id)))
                    {
                        context.Report(exit.Ref, "The shape leaves before it enters.", null,
                            [new MoveAnimationOperation { Effect = one.Ref.ToString(), Before = exit!.Ref.ToString() }]);
                    }
                    else if (!first)
                    {
                        // A later exit of the shape belongs between the two entrances; without one the second entrance has no place.
                        SlideEffect? later = main.Skip(one.Index + 1).FirstOrDefault(other => other.Effect.Preset.Class == EffectClass.Exit && other.Effect.Target is ShapeTarget { Sub: null, ShapeId: var shape } && shape == id);
                        context.Report(one.Ref, "The shape enters while it is already there.", null,
                            [later is null ? Remove(one) : new MoveAnimationOperation { Effect = later.Ref.ToString(), Before = one.Ref.ToString() }]);
                    }
                }
            }
        }

        private static bool Enters(SlideEffect effect, uint shape)
        {
            return effect.Effect.Preset.Class == EffectClass.Entrance && effect.Effect.Target is ShapeTarget { Sub: null, ShapeId: var id } && id == shape;
        }
    }

    private sealed class Hidden : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2009", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            foreach (SlideEffect one in Enumerable.Reverse(AnimationLintSupport.Effects(slide)))
            {
                if (one.Effect.Target is ShapeTarget { ShapeId: var id } && slide.Shapes.FindById(id) is { IsHidden: true })
                {
                    context.Report(one.Ref, "The shape of the effect is hidden.", null, [Remove(one)]);
                }
            }
        }
    }

    private sealed class Trigger : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2010", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach (SlideEffect one in Enumerable.Reverse(AnimationLintSupport.Effects(context.Slide)))
            {
                if (one.Sequence is InteractiveSequence { TriggerShape: { IsHidden: true } shape })
                {
                    context.Report(one.Ref, "The shape that starts the effect, {shapeId}, is hidden.", [new LintValue("shapeId", shape.Id)],
                        [new MoveAnimationOperation { Effect = one.Ref.ToString(), ToSequence = "main", Trigger = "onClick" }]);
                }
            }
        }
    }

    private sealed class Endless : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2013", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            if (slide.Transition is { Sound: StartTransitionSound { Loop: true } }
                && !context.Presentation.Slides.SkipWhile(one => one != slide).Skip(1).Any(static one => one.Transition?.Sound is StopPreviousSound or StartTransitionSound))
            {
                context.Report(ElementRef.Of(slide), "The sound of the transition loops and nothing stops it.", null,
                [
                    new SetTransitionOperation
                    {
                        Slides = JsonElement.Parse("[\"" + ElementRef.Of(slide) + "\"]"),
                        Sound = new AnimationSoundJson { None = true },
                    },
                ]);
            }

            if (slide.Transition?.AdvanceAfter is null)
            {
                return;
            }

            foreach (SlideEffect one in AnimationLintSupport.Effects(slide))
            {
                if (one.Effect.Timing.Repeat.Kind == EffectRepeatKind.UntilEndOfSlide)
                {
                    context.Report(one.Ref, "The effect repeats until the slide ends, which advances by itself.", null,
                        [new SetAnimationTimingOperation { Effect = one.Ref.ToString(), Repeat = JsonElement.Parse("1") }]);
                }
            }
        }
    }
}
