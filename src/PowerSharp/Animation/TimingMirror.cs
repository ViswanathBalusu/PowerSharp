// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Animation;

/// <summary>Mirrors the effects and the motion paths of a timing (T20.13.07, FR-ANI-237).</summary>
internal static class TimingMirror
{
    // The target of the effects that are made to be compared; it takes no part in that.
    private static readonly ShapeTarget s_target = new(1);

    /// <summary>Mirrors all effects of a timing and those of its templates.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="axis">The axis.</param>
    public static void Mirror(SlideTiming timing, MirrorAxis axis)
    {
        if (timing.RootOrNull is { } root)
        {
            Mirror(root, axis);
        }

        foreach (BuildEntry entry in timing.BuildsOrNull ?? Enumerable.Empty<BuildEntry>())
        {
            foreach (ParagraphBuildTemplate template in (entry as ParagraphBuild)?.Templates ?? Enumerable.Empty<ParagraphBuildTemplate>())
            {
                Mirror(template.Effect, axis);
            }
        }
    }

    private static void Mirror(TimeNode start, MirrorAxis axis)
    {
        foreach (TimeNode node in EffectNodes.NodesOf(start))
        {
            if (node is AnimateMotionBehavior motion)
            {
                MirrorMotion(motion, axis);
            }

            if (node.Timing is { PresetClass: { } effectClass, PresetId: { } id })
            {
                node.Timing.PresetId = EffectPresets.MirrorOf(effectClass, id, axis);
                if (EffectPresets.Find(effectClass, id) is { Template: not null } preset && preset.FindSubtype(node.Timing.PresetSubtype ?? 0) is { HasTemplate: true } subtype
                    && EffectPresets.MirrorOf(preset, subtype, axis) is { HasTemplate: true } mirrored)
                {
                    MirrorEffect(node, preset, subtype, mirrored);
                }
            }
        }
    }

    private static void MirrorMotion(AnimateMotionBehavior motion, MirrorAxis axis)
    {
        motion.Path = motion.Path?.Mirror(axis);
        motion.FromPoint = Flip(motion.FromPoint, axis);
        motion.ToPoint = Flip(motion.ToPoint, axis);
        motion.ByPoint = Flip(motion.ByPoint, axis);
        motion.RotationCenter = Flip(motion.RotationCenter, axis);
        motion.PathRotation = -motion.PathRotation;
    }

    private static SlidePoint? Flip(SlidePoint? point, MirrorAxis axis)
    {
        return point is { } known ? MotionPath.Flip(known, axis) : null;
    }

    // Gives an effect the values that the catalog has for the other subtype. Values that the catalog does not have for this one are the work of somebody, and nothing is changed then.
    private static void MirrorEffect(TimeNode effect, EffectPreset preset, EffectSubtypeInfo subtype, EffectSubtypeInfo mirrored)
    {
        TimeNodeList from = TemplateExpander.Expand(preset, subtype.Id, s_target, new EffectOptions()).Children;
        TimeNodeList to = TemplateExpander.Expand(preset, mirrored.Id, s_target, new EffectOptions()).Children;
        var changes = new List<(TimeNode Behavior, TimeNode Values)>();
        for (int i = 0; i < from.Count; i++)
        {
            if (IsSame(from[i], to[i]))
            {
                continue;
            }

            TimeNode wanted = from[i];
            if (effect.ChildrenOrNull?.FirstOrDefault(child => IsSame(child, wanted) && changes.TrueForAll(change => change.Behavior != child)) is not { } behavior)
            {
                return;
            }

            changes.Add((behavior, to[i]));
        }

        foreach ((TimeNode behavior, TimeNode values) in changes)
        {
            if (behavior is AnimateEffectBehavior filter)
            {
                filter.Filter = ((AnimateEffectBehavior)values).Filter;
            }
            else if (behavior is AnimateBehavior animate)
            {
                KeyframeList frames = ((AnimateBehavior)values).Keyframes;
                for (int i = 0; i < frames.Count; i++)
                {
                    animate.Keyframes.Replace(i, animate.Keyframes[i] with { Value = frames[i].Value });
                }
            }
        }

        effect.Timing.PresetSubtype = mirrored.Id;
    }

    // Whether two behaviors have the same values in what the subtypes of a preset differ in: the filter, or the attribute and its keyframes.
    private static bool IsSame(TimeNode first, TimeNode second)
    {
        return (first, second) switch
        {
            (AnimateEffectBehavior a, AnimateEffectBehavior b) => Equals(a.Filter, b.Filter),
            (AnimateBehavior a, AnimateBehavior b) => a.AttributeNames.SequenceEqual(b.AttributeNames) && a.Keyframes.Select(static frame => (frame.Time, frame.Value)).SequenceEqual(b.Keyframes.Select(static frame => (frame.Time, frame.Value))),
            _ => first.GetType() == second.GetType(),
        };
    }
}
