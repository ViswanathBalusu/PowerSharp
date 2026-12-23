// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// Paragraphs that come into a build of the text (T20.12.06, FR-ANI-093).
internal sealed partial class TextTargets
{
    /// <summary>
    /// Gives a paragraph an effect in each build by paragraph that has none for it: that of the paragraph behind it, or of the one before it at the end, as PowerPoint does. It gets none when that paragraph
    /// has none, and an empty paragraph gets none.
    /// </summary>
    /// <param name="paragraph">The index of the paragraph.</param>
    /// <param name="end">The index behind the last paragraph that is as new as this one, and has no effect to copy yet.</param>
    public void AddToBuilds(int paragraph, int end)
    {
        ForEachBuild((uint)paragraph, (entry, sequence, effects, plan) =>
        {
            int place = plan.FindIndex(part => part.Sub is ParagraphRangeSubTarget range && range.Start == paragraph);
            if (place < 0 || effects.Exists(effect => Covers(effect, paragraph)))
            {
                return;
            }

            int[] others = [.. plan.Select(static part => part.Sub).OfType<ParagraphRangeSubTarget>().Select(static range => (int)range.Start).Where(other => other < paragraph || other >= end).Order()];
            bool hasNext = others.Length > 0 && others[^1] > paragraph;
            int neighbor = others.Length == 0 ? -1 : hasNext ? others.First(other => other > paragraph) : others[^1];
            if (neighbor < 0 || effects.Find(effect => Covers(effect, neighbor)) is not { } source)
            {
                return;
            }

            var groups = new GroupBuilder(sequence);
            int at = groups.IndexOf(source);
            if (at < 0)
            {
                return;
            }

            ParallelTimeNode added = TimingWriter.Copy(source);
            var target = new ParagraphRangeSubTarget((uint)paragraph, (uint)paragraph);
            EffectNodes.SetTarget(added, _shapeId, new ShapeTarget(_shapeId, target));
            bool isBefore = hasNext != (entry.Reverse == true);
            EffectTrigger trigger = groups.Entries[at].Trigger;
            bool isFirst = isBefore && ReferenceEquals(source, effects[0]);
            groups.Entries.Insert(isBefore ? at : at + 1, new(added, isFirst && plan[place].IsHead ? trigger : TriggerOf(entry, trigger, plan[place].IsHead)));
            groups.Apply();
        });
    }

    /// <summary>Lets a paragraph start by itself or with the one before it, by its new level.</summary>
    /// <param name="paragraph">The index of the paragraph.</param>
    public void ChangeLevel(int paragraph)
    {
        ForEachBuild((uint)paragraph, (entry, sequence, effects, plan) =>
        {
            int place = plan.FindIndex(part => part.Sub is ParagraphRangeSubTarget range && range.Start == paragraph);
            var groups = new GroupBuilder(sequence);
            if (place < 0 || effects.Find(effect => IndexOf(effect) == paragraph) is not { } effect || ReferenceEquals(effect, effects[0]))
            {
                return;
            }

            int at = groups.IndexOf(effect);
            if (at < 0)
            {
                return;
            }

            EffectTrigger old = groups.Entries[at].Trigger;
            EffectTrigger trigger = TriggerOf(entry, old, plan[place].IsHead);
            if (trigger != old)
            {
                groups.Entries[at] = new(effect, trigger);
                groups.Apply();
            }
        });
    }

    private static EffectTrigger TriggerOf(ParagraphBuild entry, EffectTrigger old, bool isHead)
    {
        return !isHead ? EffectTrigger.WithPrevious
            : old != EffectTrigger.WithPrevious ? old
            : entry.AutoAdvance is null ? EffectTrigger.OnClick
            : EffectTrigger.AfterPrevious;
    }

    private static bool Covers(TimeNode effect, int paragraph)
    {
        return BehaviorTargets.Resolve(effect) is ShapeTarget { Sub: ParagraphRangeSubTarget range } && range.Start <= paragraph && range.End >= paragraph;
    }

    // The paragraph that an effect animates, or -1.
    private static long IndexOf(TimeNode effect)
    {
        return BehaviorTargets.Resolve(effect) is ShapeTarget { Sub: ParagraphRangeSubTarget range } ? range.Start : -1;
    }

    private void ForEachBuild(uint paragraph, Action<ParagraphBuild, SequenceTimeNode, List<ParallelTimeNode>, List<(ShapeSubTarget? Sub, bool IsHead)>> edit)
    {
        if (_shape is not AutoShape { TextBody: { } body } shape || paragraph >= body.Paragraphs.Count || !_timing.IsCanonical)
        {
            return;
        }

        foreach (ParagraphBuild entry in (_timing.BuildsOrNull ?? Enumerable.Empty<BuildEntry>()).OfType<ParagraphBuild>().ToArray())
        {
            if (entry.ShapeId == _shapeId && entry.Build is ParagraphBuildKind.AllAtOnce or ParagraphBuildKind.Paragraph && EffectNodes.OfGroup(_timing, _shapeId, entry.GroupId) is { Count: > 0 } effects
                && new AnimationEffect(_timing, effects[0]).SequenceNode() is { } sequence)
            {
                bool hasBackground = effects.Exists(static effect => BehaviorTargets.Resolve(effect) is ShapeTarget { Sub: BackgroundSubTarget });
                TextBuildKind kind = entry.Build == ParagraphBuildKind.AllAtOnce ? TextBuildKind.AllParagraphsAtOnce : TextBuildKind.ByLevel;
                edit(entry, sequence, effects, ShapeTextBuild.Plan(shape, kind, (int)Math.Clamp(entry.Level ?? 1, 1, 9), entry.Reverse == true, hasBackground, effects[0].Timing.PresetClass == EffectClass.Exit));
            }
        }
    }
}
