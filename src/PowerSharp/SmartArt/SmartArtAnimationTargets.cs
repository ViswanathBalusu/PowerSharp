// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Shapes;

namespace PowerSharp.SmartArt;

/// <summary>
/// Removes what animates single elements of a diagram (<c>a:dgm</c>) when these elements go: with their nodes (FR-SMA-245), or with the diagram (FR-SMA-225). Animations of the whole frame stay. The caller holds the change batch.
/// </summary>
internal static class SmartArtAnimationTargets
{
    /// <summary>Removes the animations of deleted points.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="modelIds">The model IDs of the data and presentation points that go.</param>
    internal static void OnPointsRemoved(SmartArtDiagram diagram, IEnumerable<string> modelIds)
    {
        if (diagram.Parent is SmartArtFrame frame && FindTiming(frame) is { } timing)
        {
            HashSet<Guid> removed = [.. modelIds.Select(static id => Guid.TryParse(id, out Guid value) ? value : Guid.Empty)];
            _ = removed.Remove(Guid.Empty);
            Remove(timing, frame, target => removed.Contains(target.ModelId), isConverted: false);
        }
    }

    /// <summary>Removes the animations of all elements of a frame that becomes a group.</summary>
    /// <param name="frame">The frame, which is still on its page.</param>
    internal static void OnConverted(SmartArtFrame frame)
    {
        if (FindTiming(frame) is { } timing)
        {
            Remove(timing, frame, static _ => true, isConverted: true);
        }
    }

    /// <summary>Removes what animates paragraphs or characters of a text shape that a diagram takes the place of; animations of the whole shape stay.</summary>
    /// <param name="shape">The shape, which is still on its page.</param>
    internal static void OnTextShapeReplaced(Shape shape)
    {
        if (FindTiming(shape) is not { } timing)
        {
            return;
        }

        uint shapeId = shape.Id;
        foreach (TimeNode node in ListNodes(timing.RootOrNull).Where(node => TargetOf(node) is ShapeTarget { Sub: ParagraphRangeSubTarget or CharacterRangeSubTarget } target && target.ShapeId == shapeId).ToArray())
        {
            if (node.FindTiming() == timing)
            {
                RemoveWithEmptied(timing, node);
            }
        }

        RemoveBuilds(timing, entry => entry.ShapeId == shapeId && entry is ParagraphBuild);
    }

    private static SlideTiming? FindTiming(Shape frame)
    {
        return frame.HasId && frame.Tree?.Parent is SlideBase page && PageAnimationMapper.TimingOf(page) is { IsReadOnly: false } timing ? timing : null;
    }

    private static void Remove(SlideTiming timing, SmartArtFrame frame, Func<DiagramElementSubTarget, bool> isGone, bool isConverted)
    {
        uint shapeId = frame.Id;
        List<TimeNode> nodes = ListNodes(timing.RootOrNull);
        TimeNode[] targeting = [.. nodes.Where(node => TargetOf(node) is ShapeTarget { Sub: DiagramElementSubTarget element } target && target.ShapeId == shapeId && isGone(element))];
        if (targeting.Length > 0)
        {
            HashSet<uint> groups = [.. targeting.Select(GroupOf).OfType<uint>()];
            if (timing.IsCanonical)
            {
                // The effects that are left keep their triggers (FR-ANI-255).
                foreach (TimeNode effect in EffectNodes.Of(timing).Where(effect => effect.ChildrenOrNull is { Count: > 0 } children && children.All(targeting.Contains)).ToArray())
                {
                    EffectNodes.Remove(timing, effect);
                }
            }

            foreach (TimeNode node in targeting.Where(node => node.FindTiming() == timing))
            {
                RemoveWithEmptied(timing, node);
            }

            List<TimeNode> left = ListNodes(timing.RootOrNull);
            RemoveConditions(left, nodes);
            groups.ExceptWith(left.Where(node => TargetOf(node) is ShapeTarget target && target.ShapeId == shapeId).Select(GroupOf).OfType<uint>());
            RemoveBuilds(timing, entry => entry.ShapeId == shapeId && entry is GraphicBuild or LegacyDiagramBuild && groups.Contains(entry.GroupId));
            frame.Presentation?.EditDiagnostics?.Report(DiagnosticDescriptors.AnimationTargetsOfDeletedOrConverted, elementRef: HyperlinkQuery.FormatRef(frame));
        }

        if (isConverted)
        {
            // A group is not built in steps.
            RemoveBuilds(timing, entry => entry.ShapeId == shapeId && entry is GraphicBuild or LegacyDiagramBuild);
        }
    }

    private static void RemoveBuilds(SlideTiming timing, Func<BuildEntry, bool> isGone)
    {
        foreach (BuildEntry entry in (timing.BuildsOrNull ?? Enumerable.Empty<BuildEntry>()).Where(isGone).ToArray())
        {
            _ = timing.Builds.Remove(entry);
        }
    }

    // Takes a node out, and the containers around it that held nothing else, up to the root.
    private static void RemoveWithEmptied(SlideTiming timing, TimeNode node)
    {
        TimeNode? current = node;
        while (current is not null)
        {
            if (current.Parent is not TimeNode container)
            {
                if (ReferenceEquals(current, timing.RootOrNull))
                {
                    timing.SetRoot(null);
                }

                return;
            }

            _ = container.ChildrenOrNull?.Remove(current) == true || container.SubNodesOrNull?.Remove(current) == true;
            current = container.ChildrenOrNull is null or { Count: 0 } && container.SubNodesOrNull is null or { Count: 0 } ? container : null;
        }
    }

    // A condition that waits for a removed node would wait forever.
    private static void RemoveConditions(List<TimeNode> left, List<TimeNode> before)
    {
        HashSet<uint> removed = [.. before.Select(static node => node.Timing.Id)];
        removed.ExceptWith(left.Select(static node => node.Timing.Id));
        foreach (TimeNode node in left)
        {
            Clean(node.Timing.StartConditionsOrNull);
            Clean(node.Timing.EndConditionsOrNull);
            if (node is SequenceTimeNode sequence)
            {
                Clean(sequence.PreviousConditionsOrNull);
                Clean(sequence.NextConditionsOrNull);
            }
        }

        void Clean(ConditionList? conditions)
        {
            for (int i = (conditions?.Count ?? 0) - 1; i >= 0; i--)
            {
                if (conditions![i].Target is TimeNodeReference reference && removed.Contains(reference.TimeNodeId))
                {
                    conditions.RemoveAt(i);
                }
            }
        }
    }

    private static AnimationTarget? TargetOf(TimeNode node)
    {
        return node switch
        {
            BehaviorNode behavior => behavior.Target,
            MediaTimeNode media => media.Target,
            _ => null,
        };
    }

    // The build group of the effect that a node belongs to.
    private static uint? GroupOf(TimeNode node)
    {
        for (TimeNode? current = node; current is not null; current = current.Parent as TimeNode)
        {
            if (current.Timing.GroupId is { } group)
            {
                return group;
            }
        }

        return null;
    }

    private static List<TimeNode> ListNodes(TimeNode? root)
    {
        var nodes = new List<TimeNode>();
        var pending = new Stack<TimeNode>();
        if (root is not null)
        {
            pending.Push(root);
        }

        while (pending.TryPop(out TimeNode? node))
        {
            nodes.Add(node);
            foreach (TimeNode child in (node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>()).Concat(node.SubNodesOrNull ?? Enumerable.Empty<TimeNode>()))
            {
                pending.Push(child);
            }
        }

        return nodes;
    }
}
