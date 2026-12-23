// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The animation and transition fields of a DeckView (spec 20 section 12.1, FR-ANI-900 to FR-ANI-905). Effects are named by the preset
/// catalog; text of the document appears only through refs, and the names of sounds come as data (FR-ANI-902).
/// </summary>
internal static partial class AnimationViewBuilder
{
    internal static IDeckViewContributor[] All { get; } = [new SlideContributor(), new ShapeContributor()];

    private static readonly ConditionalWeakTable<DeckViewNodeBuilder, ConditionalWeakTable<Slide, Dictionary<uint, AnimationSteps>>> s_steps = new();

    private static DeckViewValue Milliseconds(TimeSpan time)
    {
        return DeckViewValue.FromInteger((long)Math.Round(time.TotalMilliseconds, MidpointRounding.ToEven));
    }

    private static KeyValuePair<string, DeckViewValue> Member(string name, DeckViewValue value)
    {
        return new(name, value);
    }

    private static DeckViewValue Object(List<KeyValuePair<string, DeckViewValue>> members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    /// <summary>The fields of the main and the interactive sequences, or <see langword="null"/> when the slide has no effects.</summary>
    private static DeckViewValue? Animation(Slide slide, SlideTiming timing)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(2);
        IReadOnlyList<AnimationEffect> main = timing.MainSequence.Effects;
        if (main.Count > 0)
        {
            members.Add(Member("mainSequence", Effects(slide, timing, timing.MainSequence, main)));
        }

        var interactive = new List<DeckViewValue>();
        foreach (InteractiveSequence sequence in timing.InteractiveSequences)
        {
            var one = new List<KeyValuePair<string, DeckViewValue>> { Member("ref", DeckViewValue.FromRef(AnimationRefSteps.Of(sequence, timing))) };
            if (sequence.TriggerShape is { } trigger)
            {
                var on = new List<KeyValuePair<string, DeckViewValue>> { Member("shape", DeckViewValue.FromRef(ElementRef.Of(trigger))) };
                if (sequence.TriggerBookmark is { } bookmark)
                {
                    on.Add(Member("bookmark", DeckViewValue.FromText(bookmark)));
                }

                one.Add(Member("trigger", Object(on)));
            }

            one.Add(Member("effects", Effects(slide, timing, sequence, sequence.Effects)));
            interactive.Add(Object(one));
        }

        if (interactive.Count > 0)
        {
            members.Add(Member("interactive", DeckViewValue.FromArray(interactive)));
        }

        return members.Count == 0 ? null : Object(members);
    }

    private static DeckViewValue Effects(Slide slide, SlideTiming timing, AnimationSequence sequence, IReadOnlyList<AnimationEffect> effects)
    {
        ElementRef root = AnimationRefSteps.Of(sequence, timing);
        var values = new List<DeckViewValue>(effects.Count);
        for (int i = 0; i < effects.Count; i++)
        {
            values.Add(Effect(slide, root.Append(RefStep.WithIndex(RefStepKind.Effect, i)), effects[i]));
        }

        return DeckViewValue.FromArray(values);
    }

    private static DeckViewValue Effect(Slide slide, ElementRef reference, AnimationEffect effect)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>> { Member("ref", DeckViewValue.FromRef(reference)) };
        Target(slide, effect.Target, members);
        EffectPresetKey key = effect.Preset;
        EffectPreset? preset = effect.PresetInfo;
        EffectSubtypeInfo? subtype = preset?.FindSubtype(key.Subtype);
        if (preset is not null)
        {
            members.Add(Member("preset", DeckViewValue.FromToken(preset.Name)));
        }

        members.Add(Member("class", Token(key.Class)));
        if (subtype is { Name: not EffectSubtype.None })
        {
            members.Add(Member("subtype", Token(subtype.Name)));
        }

        members.Add(Member("trigger", Token(effect.Trigger)));
        EffectTiming timing = effect.Timing;
        if (timing.Delay != TimeSpan.Zero)
        {
            members.Add(Member("delayMs", Milliseconds(timing.Delay)));
        }

        if (timing.Duration is { } duration)
        {
            members.Add(Member("durationMs", Milliseconds(duration)));
        }

        EffectRepeat repeat = timing.Repeat;
        if (repeat.Kind != EffectRepeatKind.None && repeat != EffectRepeat.Count(1))
        {
            members.Add(Member("repeat", repeat.Kind switch
            {
                EffectRepeatKind.Count => DeckViewValue.FromNumber(repeat.Times),
                EffectRepeatKind.Time => Object([Member("forMs", Milliseconds(repeat.Time))]),
                _ => Token(repeat.Kind),
            }));
        }

        if (timing.AutoReverse)
        {
            members.Add(Member("autoReverse", DeckViewValue.FromBoolean(true)));
        }

        if (timing.Rewind)
        {
            members.Add(Member("rewind", DeckViewValue.FromBoolean(true)));
        }

        TextBuild(effect, members);
        if (effect.AfterAnimation is { Kind: not AfterAnimationKind.None } after)
        {
            var value = new List<KeyValuePair<string, DeckViewValue>> { Member("kind", Token(after.Kind)) };
            if (after.Color is { } color)
            {
                value.Add(Member("color", DeckViewValue.FromToken(ColorValueJson.FromColor(color).ToString())));
            }

            members.Add(Member("afterAnimation", Object(value)));
        }

        if (effect.Sound is { } sound)
        {
            members.Add(Member("sound", Object(sound is StartEffectSound start
                ? [Member("name", DeckViewValue.FromText(start.Name)), Member("builtIn", DeckViewValue.FromBoolean(start.BuiltIn))]
                : [Member("stopPrevious", DeckViewValue.FromBoolean(true))])));
        }

        // An effect that the catalog cannot make is not told apart from one that only has its number.
        if (preset is null || subtype is null || (preset.Template is not null && subtype.HasTemplate && !effect.MatchesTemplate))
        {
            members.Add(Member("custom", DeckViewValue.FromBoolean(true)));
            members.Add(Member("presetId", DeckViewValue.FromInteger(key.PresetId)));
            members.Add(Member("presetSubtype", DeckViewValue.FromInteger(key.Subtype)));
        }

        return Object(members);
    }

    private static void Target(Slide slide, AnimationTarget? target, List<KeyValuePair<string, DeckViewValue>> members)
    {
        if (target is not ShapeTarget { ShapeId: var id, Sub: var part } || slide.Shapes.FindById(id) is not { } shape)
        {
            if (target is not null)
            {
                members.Add(Member("targetKind", DeckViewValue.FromToken(target is ShapeTarget ? "missingShape" : "other")));
            }

            return;
        }

        var reference = ElementRef.Of(shape);
        switch (part)
        {
            case ParagraphRangeSubTarget range when shape is AutoShape { TextBody: { } body } && range.Start < body.Paragraphs.Count:
                reference = ElementRef.Of(body.Paragraphs[(int)range.Start]);
                if (range.End > range.Start)
                {
                    members.Add(Member("lastParagraph", DeckViewValue.FromInteger(range.End)));
                }

                break;
            case CharacterRangeSubTarget range:
                members.Add(Member("characters", DeckViewValue.FromArray(DeckViewValue.FromInteger(range.Start), DeckViewValue.FromInteger(range.End))));
                break;
            case BackgroundSubTarget:
                members.Add(Member("part", DeckViewValue.FromToken("background")));
                break;
            case ChartElementSubTarget element:
                members.Add(Member("part", DeckViewValue.FromToken("chartElement")));
                if (element.SeriesIndex is { } series)
                {
                    members.Add(Member("series", DeckViewValue.FromInteger(series)));
                }

                if (element.CategoryIndex is { } category)
                {
                    members.Add(Member("category", DeckViewValue.FromInteger(category)));
                }

                break;
            case DiagramElementSubTarget:
                members.Add(Member("part", DeckViewValue.FromToken("diagramElement")));
                break;
            case not null:
                members.Add(Member("part", DeckViewValue.FromToken("other")));
                break;
            default:
                break;
        }

        members.Insert(1, Member("target", DeckViewValue.FromRef(reference)));
    }

    private static void TextBuild(AnimationEffect effect, List<KeyValuePair<string, DeckViewValue>> members)
    {
        ShapeTextBuild? build = effect.TextBuild;
        TextIteration? iteration = effect.TextIteration;
        if (build is null or { Kind: TextBuildKind.AsOneObject } && iteration is null or { Unit: IterationUnit.Element })
        {
            return;
        }

        var value = new List<KeyValuePair<string, DeckViewValue>>();
        if (build is not null)
        {
            value.Add(Member("build", Token(build.Kind)));
            if (build.Level is { } level)
            {
                value.Add(Member("level", DeckViewValue.FromInteger(level)));
            }

            if (build.Reverse)
            {
                value.Add(Member("reverse", DeckViewValue.FromBoolean(true)));
            }

            if (build.AnimateBackground)
            {
                value.Add(Member("animateBackground", DeckViewValue.FromBoolean(true)));
            }
        }

        if (iteration is { Unit: not IterationUnit.Element })
        {
            value.Add(Member("unit", Token(iteration.Unit)));
            if (iteration.IntervalFraction is { } fraction)
            {
                value.Add(Member("intervalPercent", DeckViewValue.FromNumber((double)fraction.Units / Primitives.Ratio.UnitsPerWhole * 100)));
            }
            else if (iteration.IntervalTime is { } time && time.Milliseconds is { } milliseconds)
            {
                value.Add(Member("intervalMs", DeckViewValue.FromInteger(milliseconds)));
            }
        }

        members.Add(Member("textBuild", Object(value)));
    }

    private sealed class SlideContributor : DeckViewContributor<Slide>
    {
        public override IReadOnlyList<DeckViewField> Fields { get; } = [AnimationViewContracts.TransitionField, AnimationViewContracts.EffectCountField, AnimationViewContracts.AnimationField, AnimationViewContracts.CanonicalField];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            if (node.Transition is { } transition)
            {
                if (builder.Detail == DetailLevel.Full)
                {
                    _ = builder.Set(AnimationViewContracts.TransitionField, Transition(transition));
                }
                else if (transition.Kind != TransitionKind.None)
                {
                    _ = builder.Set(AnimationViewContracts.TransitionField, Token(transition.Kind));
                }
            }

            if (node.Timing is not { } timing)
            {
                return;
            }

            int count = timing.MainSequence.Effects.Count;
            foreach (InteractiveSequence sequence in timing.InteractiveSequences)
            {
                count += sequence.Effects.Count;
            }

            if (count > 0)
            {
                _ = builder.Set(AnimationViewContracts.EffectCountField, DeckViewValue.FromInteger(count));
            }

            if (builder.Includes(AnimationViewContracts.AnimationField) && Animation(node, timing) is { } animation)
            {
                _ = builder.Set(AnimationViewContracts.AnimationField, animation);
            }

            if (timing.IsReadOnly)
            {
                _ = builder.Set(AnimationViewContracts.CanonicalField, DeckViewValue.FromBoolean(false));
            }
        }
    }

    private sealed class ShapeContributor : DeckViewContributor<Shape>
    {
        public override IReadOnlyList<DeckViewField> Fields { get; } = [AnimationViewContracts.AppearsAtStepField, AnimationViewContracts.HiddenAtStepField];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            if (!node.HasId || node.FindAncestor<SlideBase>() is not Slide { Timing: { } timing } slide)
            {
                return;
            }

            Dictionary<uint, AnimationSteps> steps = s_steps.GetOrCreateValue(builder).GetValue(slide, _ => AnimationStepSummary.Of(timing));
            if (steps.TryGetValue(node.Id, out AnimationSteps found))
            {
                _ = builder.Set(AnimationViewContracts.AppearsAtStepField, DeckViewValue.FromInteger(found.AppearsAt));
                if (found.HiddenAt is { } hidden)
                {
                    _ = builder.Set(AnimationViewContracts.HiddenAtStepField, DeckViewValue.FromInteger(hidden));
                }
            }
        }
    }
}
