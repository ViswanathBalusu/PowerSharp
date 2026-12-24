// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// Shapes that go, are grouped or copied (T20.13.03, T20.13.05, FR-ANI-250, FR-ANI-252, FR-ANI-254). What PowerPoint does is in corpus/animation/edits/README.md.
internal static partial class TimingMaintenance
{
    /// <summary>
    /// Takes everything out of the timing of a page that animates shapes which leave it or go into a group, and reports the effects (PS2019). The effects of other shapes that waited for a click on one of
    /// them come to the end of the main sequence, each on a click, as in PowerPoint.
    /// </summary>
    /// <param name="tree">The tree of the shapes.</param>
    /// <param name="shapes">The shapes, still in the tree.</param>
    public static void OnShapesRemoving(ShapeTree tree, IReadOnlyList<Shape> shapes)
    {
        if (tree.Parent is not SlideBase page || SlideTiming.Of(page) is not { IsReadOnly: false } timing || (timing.RootOrNull is null && timing.BuildsOrNull is not { Count: > 0 }))
        {
            return;
        }

        HashSet<uint> ids = [.. shapes.Where(static shape => shape.HasId).Select(static shape => shape.Id)];
        if (!IsNamed(timing, ids))
        {
            return;
        }

        using var batch = ChangeBatch.Begin(timing);
        int count = EffectNodes.Of(timing).Count;
        List<TimeNode> before = timing.RootOrNull is { } old ? EffectNodes.NodesOf(old) : [];
        if (timing.IsCanonical)
        {
            foreach (SequenceTimeNode sequence in before.OfType<SequenceTimeNode>().ToArray())
            {
                RemoveFrom(timing, sequence, ids);
            }
        }

        // What is left are single behaviors of other effects, the players of sounds and videos, and in a timing of another structure the effects.
        foreach (TimeNode node in before)
        {
            bool isGone = EffectNodes.ShapeOf(EffectNodes.TargetOf(node)) is { } shape && ids.Contains(shape);
            if (node is SequenceTimeNode { Timing.NodeType: TimeNodeType.InteractiveSequence } sequence && !timing.IsCanonical)
            {
                isGone = CanonicalNodes.TriggerOf(sequence)?.Target is ElementReference { ShapeId: { } trigger } && ids.Contains(trigger);
            }

            if (isGone && node.FindTiming() == timing)
            {
                RemoveWithEmptied(timing, node);
            }
        }

        foreach (BuildEntry entry in (timing.BuildsOrNull ?? Enumerable.Empty<BuildEntry>()).Where(entry => ids.Contains(entry.ShapeId)).ToArray())
        {
            _ = timing.Builds.Remove(entry);
        }

        RemoveConditions(timing, before, ids);
        ReportRemoved(shapes[0], count - EffectNodes.Of(timing).Count);
    }

    /// <summary>Copies the effects of shapes to the end of the main sequence of the page that got copies of the shapes. What a click on a shape starts is not copied, as in PowerPoint.</summary>
    /// <param name="source">The timing of the page of the originals.</param>
    /// <param name="page">The page of the copies.</param>
    /// <param name="ids">The IDs of the copies by those of the originals.</param>
    /// <param name="prepare">Brings a sound to the presentation of the copies.</param>
    public static void CopyEffects(SlideTiming source, SlideBase page, IReadOnlyDictionary<uint, uint> ids, Action<Primitives.Blobs.BlobId> prepare)
    {
        if (source.IsReadOnly || !source.IsCanonical || CanonicalNodes.FindMainSequence(source) is not { } from)
        {
            return;
        }

        List<GroupBuilder.Entry> entries = [.. new GroupBuilder(from).Entries.Where(entry => EffectNodes.ShapeOf(entry.Effect) is { } shape && ids.ContainsKey(shape))];
        if (entries.Count == 0 || GetOrCreate(page) is not { IsReadOnly: false, IsCanonical: true } timing)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(timing);
        var groups = new Dictionary<(uint Shape, uint Group), uint>();
        var copies = new List<GroupBuilder.Entry>();
        foreach (GroupBuilder.Entry entry in entries)
        {
            ParallelTimeNode copy = TimingWriter.Copy(entry.Effect);
            uint shape = EffectNodes.ShapeOf(copy)!.Value;
            foreach (TimeNode node in EffectNodes.NodesOf(copy))
            {
                if (EffectNodes.ShapeOf(EffectNodes.TargetOf(node)) is not { } target)
                {
                    continue;
                }

                if (ids.TryGetValue(target, out uint id))
                {
                    EffectNodes.SetTargetOf(node, EffectNodes.TargetOf(node) is ShapeTarget old ? old with { ShapeId = id } : new InkTarget(id));
                }
                else
                {
                    EffectNodes.Detach(node);
                }
            }

            if (copy.Timing.GroupId is { } group)
            {
                if (!groups.TryGetValue((shape, group), out uint added))
                {
                    added = BuildListMaintenance.NextGroupId(timing, ids[shape]);
                    groups.Add((shape, group), added);
                    if (source.BuildsOrNull?.Find(shape, group) is { } build && BuildListReader.Read(new TimingElement(Renamed(build, ids[shape], added)), TimingReadContext.Again, deep: false) is { } entryCopy)
                    {
                        entryCopy.ReadSource = default;
                        _ = BuildListMaintenance.GetOrAdd(timing, ids[shape], added, (_, _) => entryCopy);
                    }
                }

                copy.Timing.GroupId = added;
            }

            copies.Add(new GroupBuilder.Entry(copy, entry.Trigger));
        }

        foreach (Primitives.Blobs.BlobId sound in copies.SelectMany(static entry => EffectNodes.NodesOf(entry.Effect)).Select(EffectNodes.TargetOf).OfType<SoundTarget>().Select(static target => target.Sound))
        {
            prepare(sound);
        }

        var main = new GroupBuilder(CanonicalNodes.MainSequence(timing));
        main.Entries.AddRange(copies);
        main.Apply();
    }

    private static System.Xml.Linq.XElement Renamed(BuildEntry build, uint shape, uint group)
    {
        System.Xml.Linq.XElement element = BuildListWriter.Write(build, null);
        element.SetAttributeValue("spid", shape);
        element.SetAttributeValue("grpId", group);
        return element;
    }

    private static SlideTiming? GetOrCreate(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.GetOrCreateTiming(),
            SlideLayout layout => layout.GetOrCreateTiming(),
            SlideMaster master => master.GetOrCreateTiming(),
            _ => null,
        };
    }

    // Whether anything in a timing names one of the shapes.
    private static bool IsNamed(SlideTiming timing, HashSet<uint> ids)
    {
        return (timing.BuildsOrNull ?? Enumerable.Empty<BuildEntry>()).Any(entry => ids.Contains(entry.ShapeId))
            || (timing.RootOrNull is { } root && EffectNodes.NodesOf(root).Exists(node => EffectNodes.ShapeOf(EffectNodes.TargetOf(node)) is { } shape ? ids.Contains(shape) : ConditionsOf(node).Any(list => list.Any(condition => NamesShape(condition, ids)))));
    }

    private static bool NamesShape(TimeCondition condition, HashSet<uint> ids)
    {
        return condition.Target is ElementReference { ShapeId: { } shape } && ids.Contains(shape);
    }

    private static void RemoveFrom(SlideTiming timing, SequenceTimeNode sequence, HashSet<uint> ids)
    {
        if (sequence.Timing.NodeType is not (TimeNodeType.MainSequence or TimeNodeType.InteractiveSequence) || sequence.FindTiming() != timing)
        {
            return;
        }

        var groups = new GroupBuilder(sequence);
        TimeNode[] gone = [.. groups.Entries.Select(static entry => entry.Effect).Where(effect => EffectNodes.ShapeOf(effect) is { } shape && ids.Contains(shape))];
        if (gone.Length > 0)
        {
            EffectNodes.Remove(timing, sequence, gone);
        }

        if (sequence.Timing.NodeType != TimeNodeType.InteractiveSequence || sequence.FindTiming() != timing || CanonicalNodes.TriggerOf(sequence) is not { } trigger || !NamesShape(trigger, ids))
        {
            return;
        }

        groups = new GroupBuilder(sequence);
        List<GroupBuilder.Entry> moved = [.. groups.Entries];
        groups.Entries.Clear();
        groups.Apply();
        var main = new GroupBuilder(CanonicalNodes.MainSequence(timing));
        main.Entries.AddRange(moved);
        main.Apply();
    }

    // Takes a node out, and the nodes around it that held nothing else.
    private static void RemoveWithEmptied(SlideTiming timing, TimeNode node)
    {
        TimeNode? current = node;
        while (current is not null && !ReferenceEquals(current, timing.RootOrNull))
        {
            var container = current.Parent as TimeNode;
            uint? shape = EffectNodes.ShapeOf(current);
            EffectNodes.Detach(current);
            if (shape is { } id && current.Timing.GroupId is { } group)
            {
                _ = BuildListMaintenance.RemoveUnused(timing, id, group);
            }

            current = container?.ChildrenOrNull is null or { Count: 0 } && container?.SubNodesOrNull is null or { Count: 0 } ? container : null;
        }
    }

    // A condition that waits for something that is gone would wait forever.
    private static void RemoveConditions(SlideTiming timing, List<TimeNode> before, HashSet<uint> shapes)
    {
        List<TimeNode> left = timing.RootOrNull is { } root ? EffectNodes.NodesOf(root) : [];
        HashSet<uint> removed = [.. before.Select(static node => node.Timing.Id)];
        removed.ExceptWith(left.Select(static node => node.Timing.Id));
        foreach (ConditionList conditions in left.SelectMany(ConditionsOf))
        {
            for (int i = conditions.Count - 1; i >= 0; i--)
            {
                if (NamesShape(conditions[i], shapes) || (conditions[i].Target is TimeNodeReference reference && removed.Contains(reference.TimeNodeId)))
                {
                    conditions.RemoveAt(i);
                }
            }
        }
    }

    private static IEnumerable<ConditionList> ConditionsOf(TimeNode node)
    {
        ConditionList?[] lists = [node.Timing.StartConditionsOrNull, node.Timing.EndConditionsOrNull, (node as SequenceTimeNode)?.PreviousConditionsOrNull, (node as SequenceTimeNode)?.NextConditionsOrNull];
        return lists.OfType<ConditionList>();
    }
}
