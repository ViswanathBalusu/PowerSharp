// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Animation;

/// <content>The compilation.</content>
internal sealed partial class TimeGraph
{
    // Files are read to a depth of 64 (FR-ANI-800). A tree that was built deeper in memory is cut off here, because the walks over the graph are recursive.
    private const int MaxDepth = 256;

    // The preset that picks another entrance each time it runs.
    private const int RandomEffects = 24;

    /// <summary>Compiles the timing of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="reducedMotion">Whether motion is taken out (FR-ANI-587).</param>
    /// <param name="reporter">Reports what the engine leaves out.</param>
    /// <returns>The graph; it has no nodes when the slide has no timing.</returns>
    public static TimeGraph Compile(Slide slide, bool reducedMotion, DiagnosticsReporter reporter)
    {
        if (slide.Timing?.RootOrNull is not { } root)
        {
            return new TimeGraph([], [], slide.Id);
        }

        var compiler = new Compiler(slide, reducedMotion, reporter);
        return compiler.Run(root);
    }

    /// <summary>A node of the tree on its way into the graph.</summary>
    /// <param name="Model">The node, or <see langword="null"/> for the fade that stands for an effect with reduced motion.</param>
    /// <param name="Parent">The index of the container or master.</param>
    /// <param name="IsSubNode">Whether the node is a sub node.</param>
    /// <param name="Ordinal">The position among the children.</param>
    /// <param name="Effect">The position of the effect that holds the node, or -1.</param>
    private readonly record struct Entry(TimeNode? Model, int Parent, bool IsSubNode, int Ordinal, int Effect);

    private sealed class Compiler(Slide slide, bool reducedMotion, DiagnosticsReporter reporter)
    {
        private readonly List<Entry> _entries = [];
        private readonly List<int> _ends = [];
        private readonly List<(TimeNode Model, int Node)> _effects = [];
        private readonly Dictionary<uint, int> _indexOf = [];
        private readonly HashSet<uint> _reported = [];
        private readonly ElementRef? _timing = ElementRef.Of(slide).Append(RefStep.Create(RefStepKind.Timing));

        public TimeGraph Run(TimeNode root)
        {
            Collect(root, -1, isSubNode: false, 0, -1, 0);
            var nodes = new TimeGraphNode[_entries.Count];
            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i] = Create(i);
            }

            Link(nodes);
            var graph = new TimeGraph(nodes, [.. _effects.Select(EffectOf)], slide.Id);
            EffectiveTheme theme = slide.GetEffectiveTheme();
            var targets = new TargetTable(slide);
            CompileBehaviors(nodes, targets, theme);
            if (reducedMotion)
            {
                graph.Substitutions = ReducedMotion.Apply(graph);
            }

            Expand(nodes, targets);
            targets.Freeze(theme);
            graph.Slots = targets.Slots;
            AssignSlots(nodes, targets);
            Listen(graph);
            for (int i = nodes.Length - 1; i >= 0; i--)
            {
                TimeGraphNode node = nodes[i];
                node.HasTransitionFill |= FillResolver.OutlivesContainer(node.Fill);
                if (node.Parent >= 0)
                {
                    nodes[node.Parent].HasTransitionFill |= node.HasTransitionFill;
                }

                if (node.HasOwnTime && i > 0)
                {
                    // The passes of the nodes inside were played before, because they come later in the document.
                    node.OwnSchedule = ContainerScheduler.PlayPass(graph, i);
                    ReportCut(node, node.OwnSchedule);
                }
            }

            InitialStateResolver.Resolve(graph);
            return graph;
        }

        private static double Milliseconds(TimeValue? value)
        {
            return value is { } time ? time.Milliseconds ?? double.PositiveInfinity : double.NaN;
        }

        private static double Fraction(Ratio ratio)
        {
            return ratio.Units / (double)Ratio.UnitsPerWhole;
        }

        // PowerPoint marks an effect on a placeholder without content so that it ends when it starts; it does nothing, not even hide the placeholder.
        private static bool DoesNothing(TimeNode node)
        {
            return node.Timing.IsPlaceholderNode == true
                && node.Timing.EndConditionsOrNull is { } ends
                && ends.Any(end => end.Event is TriggerEvent.Begin or TriggerEvent.OnBegin && end.Target is TimeNodeReference reference && reference.TimeNodeId == node.Timing.Id);
        }

        private void Collect(TimeNode node, int parent, bool isSubNode, int ordinal, int effect, int depth)
        {
            int index = _entries.Count;
            if (BehaviorTargets.IsEffect(node))
            {
                effect = _effects.Count;
                _effects.Add((node, index));
            }

            _entries.Add(new Entry(node, parent, isSubNode, ordinal, effect));
            _ends.Add(index + 1);
            if (node.Timing.Id != 0)
            {
                _ = _indexOf.TryAdd(node.Timing.Id, index);
            }

            if (depth >= MaxDepth)
            {
                Report(node.Timing.Id);
                return;
            }

            int position = 0;
            foreach (TimeNode child in ChildrenOf(node))
            {
                if (!DoesNothing(child))
                {
                    Collect(child, index, isSubNode: false, position++, effect, depth + 1);
                }
            }

            if (reducedMotion && effect >= 0 && ReferenceEquals(_effects[effect].Model, node) && node.Timing.PresetClass is EffectClass.Entrance or EffectClass.Exit)
            {
                _entries.Add(new Entry(null, index, IsSubNode: false, position, effect));
                _ends.Add(_entries.Count);
            }

            foreach (TimeNode sub in node.SubNodesOrNull ?? Enumerable.Empty<TimeNode>())
            {
                Collect(sub, index, isSubNode: true, 0, effect, depth + 1);
            }

            _ends[index] = _entries.Count;
        }

        // The behaviors of Random Effects name no attribute: PowerPoint picks an entrance when the effect runs. Here the pick depends on the IDs only (FR-ANI-286).
        private IEnumerable<TimeNode> ChildrenOf(TimeNode node)
        {
            IEnumerable<TimeNode> children = node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>();
            return node.Timing.PresetClass is EffectClass.Entrance or EffectClass.Exit && node.Timing.PresetId == RandomEffects && BehaviorTargets.Resolve(node) is { } target
                ? AnimationRandom.PickEffect(slide.Id, node.Timing.Id, node.Timing.PresetClass.Value, target).ChildrenOrNull ?? children
                : children;
        }

        private TimeGraphNode Create(int index)
        {
            Entry entry = _entries[index];
            if (entry.Model is not { } model)
            {
                TimeNode effect = _entries[entry.Parent].Model!;
                return new TimeGraphNode
                {
                    Index = index,
                    Id = effect.Timing.Id,
                    Kind = TimeGraphKind.Behavior,
                    Parent = entry.Parent,
                    Ordinal = entry.Ordinal,
                    Effect = entry.Effect,
                    End = _ends[index],
                    Duration = EffectDurations.Of(effect) ?? 0,
                    IsFadePlace = true,
                };
            }

            CommonTimeNode timing = model.Timing;
            EffectiveTimeNode values = timing.GetEffective();
            var sequence = model as SequenceTimeNode;
            string? problem = null;
            TimeGraphCondition[] next = BeginResolver.Compile(sequence?.NextConditionsOrNull, index, entry.Parent, _indexOf, ref problem);
            TimeGraphCondition[] begin = BeginResolver.Compile(timing.StartConditionsOrNull, index, entry.Parent, _indexOf, ref problem);
            TimeGraphCondition[] end = BeginResolver.Compile(timing.EndConditionsOrNull, index, entry.Parent, _indexOf, ref problem);
            if (!TimeFilter.TryRead(timing.TimeFilter, out (double Time, double Value)[]? points) || timing.EventFilter is not (null or "" or "cancelBubble"))
            {
                reporter.Report(DiagnosticDescriptors.UnsupportedTmFilterOrEvtFilterIgnored, deduplicationKey: "timelineFilter:" + timing.Id.ToString(CultureInfo.InvariantCulture), elementRef: RefOf(timing.Id)?.ToString());
            }

            if (problem is not null)
            {
                Report(timing.Id);
            }

            double accelerate = Fraction(values.Accelerate.Value);
            double decelerate = Fraction(values.Decelerate.Value);
            double both = Math.Max(1, accelerate + decelerate);
            double speed = Fraction(values.Speed.Value);
            return new TimeGraphNode
            {
                Index = index,
                Id = timing.Id,
                Kind = model switch
                {
                    SequenceTimeNode => TimeGraphKind.Sequence,
                    ExclusiveTimeNode => TimeGraphKind.Exclusive,
                    BehaviorNode => TimeGraphKind.Behavior,
                    MediaTimeNode => TimeGraphKind.Media,
                    _ => TimeGraphKind.Parallel,
                },
                Parent = entry.Parent,
                IsSubNode = entry.IsSubNode,
                Ordinal = entry.Ordinal,
                Effect = entry.Effect,
                End = _ends[index],
                Begin = begin,
                EndConditions = end,
                EndSync = (timing.EndSync?.Target as RuntimeNodeReference)?.Node ?? RuntimeNode.Last,
                EndSyncNode = timing.EndSync?.Target is TimeNodeReference sync && _indexOf.TryGetValue(sync.TimeNodeId, out int syncNode) ? syncNode : -1,
                Duration = Milliseconds(values.Duration.Value),
                HasRepeatCount = values.RepeatCount.IsDeclared,
                RepeatCount = values.RepeatCount.Value.Count ?? double.PositiveInfinity,
                RepeatDuration = Milliseconds(values.RepeatDuration.Value),
                Speed = speed == 0 ? 1 : speed,
                Accelerate = accelerate / both,
                Decelerate = decelerate / both,
                AutoReverse = values.AutoReverse.Value,
                FilterPoints = points,
                Restart = values.Restart.Value,
                Fill = values.Fill.Value,
                MasterRelation = values.MasterRelation.Value,
                IsAfterEffect = timing.NodeType == TimeNodeType.AfterEffect && !entry.IsSubNode,
                IsConcurrent = sequence?.Concurrent == true,
                SeeksOnNext = sequence?.NextAction == NextAction.Seek,
                Next = next,
                AdvancesOnClick = sequence is not null && (next.Length == 0 ? timing.NodeType == TimeNodeType.MainSequence : Array.Exists(next, static condition => condition.Event == TimeGraphEvent.Next)),
                Event = TimelineEventSource.Of(model),
            };
        }

        private static void Link(TimeGraphNode[] nodes)
        {
            var children = new List<int>?[nodes.Length];
            var subNodes = new List<int>?[nodes.Length];
            foreach (TimeGraphNode node in nodes.AsSpan(1))
            {
                (node.IsSubNode ? ref subNodes[node.Parent] : ref children[node.Parent]) ??= [];
                (node.IsSubNode ? subNodes : children)[node.Parent]!.Add(node.Index);
            }

            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i].Children = children[i] is { } inner ? [.. inner] : [];
                nodes[i].SubNodes = subNodes[i] is { } subs ? [.. subs] : [];
            }
        }

        private void CompileBehaviors(TimeGraphNode[] nodes, TargetTable targets, EffectiveTheme theme)
        {
            var compiler = new BehaviorCompiler(theme);
            foreach (TimeGraphNode node in nodes)
            {
                if (_entries[node.Index].Model is null)
                {
                    node.Key = _effects[node.Effect].Model is { } effect ? targets.Add(BehaviorTargets.Resolve(effect), out _) : null;
                    continue;
                }

                if (_entries[node.Index].Model is not BehaviorNode behavior || behavior is CommandBehavior)
                {
                    continue;
                }

                node.Program = compiler.Compile(behavior, out string? problem);
                if (node.Program is not null)
                {
                    // The behaviors of a pick out of the catalog have the target in them.
                    node.Key = targets.Add(behavior.GetEffectiveTarget(), out string? missing);
                    problem ??= missing;
                    if (node.Key is not { } key)
                    {
                        node.Program = null;
                    }
                    else if (node.Program is ColorProgram)
                    {
                        targets.NeedColors(key);
                    }
                }

                if (problem is not null)
                {
                    Report(node.Id);
                }
            }
        }

        private void Expand(TimeGraphNode[] nodes, TargetTable targets)
        {
            int instances = 0;
            foreach (TimeGraphNode node in nodes)
            {
                if (_entries[node.Index].Model is not { } model || !node.IsContainer || model.Timing.Iterate is null)
                {
                    continue;
                }

                IterationPlan? plan = IterationExpander.Expand(model, slide, ref instances, out bool isTooMuch);
                if (isTooMuch)
                {
                    Report(node.Id);
                }

                if (plan is null || targets.Add(BehaviorTargets.Resolve(model), out _) is not { } key)
                {
                    continue;
                }

                node.Iteration = plan;
                node.Key = key;
                targets.Add(key, plan);
                for (int i = node.Index + 1; i < node.End; i++)
                {
                    if (nodes[i].Key == key)
                    {
                        nodes[i].PlanNode = node.Index;
                    }
                }
            }
        }

        private static void AssignSlots(TimeGraphNode[] nodes, TargetTable targets)
        {
            foreach (TimeGraphNode node in nodes)
            {
                if (node.Key is not { } key)
                {
                    continue;
                }

                if (node.Iteration is { } plan)
                {
                    plan.Parts = targets.SlotsOf(key, plan);
                }
                else if (node.Program is not null && node.PlanNode < 0)
                {
                    node.Slots = targets.SlotsOf(key);
                }
            }
        }

        private static void Listen(TimeGraph graph)
        {
            var begins = new Dictionary<int, List<TimeGraphListener>>();
            var ends = new Dictionary<int, List<TimeGraphListener>>();
            List<TimeGraphListener> clicks = [];
            List<TimeGraphListener> sounds = [];
            List<TimeGraphTrigger> triggers = [];
            foreach (TimeGraphNode node in graph.Nodes)
            {
                foreach (TimeGraphCondition condition in node.Begin)
                {
                    Add(condition, new TimeGraphListener(node.Index, IsEnd: false, condition.Delay));
                }

                foreach (TimeGraphCondition condition in node.EndConditions)
                {
                    Add(condition, new TimeGraphListener(node.Index, IsEnd: true, condition.Delay));
                }

                if (node.EndSyncNode >= 0)
                {
                    Add(new TimeGraphCondition(TimeGraphEvent.End, 0, node.EndSyncNode), new TimeGraphListener(node.Index, IsEnd: true, 0, IsSync: true));
                }
            }

            foreach ((int node, List<TimeGraphListener> list) in begins)
            {
                graph._beginListeners[node] = [.. list];
            }

            foreach ((int node, List<TimeGraphListener> list) in ends)
            {
                graph._endListeners[node] = [.. list];
            }

            graph.ClickListeners = [.. clicks];
            graph.SoundListeners = [.. sounds];
            graph.Triggers = [.. triggers];
            graph.ClickSequences = [.. graph.Nodes.Where(static node => node.AdvancesOnClick).Select(static node => node.Index)];
            graph.TriggerSequences = [.. graph.Nodes.Where(static node => Array.Exists(node.Next, static next => next.Event is TimeGraphEvent.Shape or TimeGraphEvent.Bookmark)).Select(static node => node.Index)];

            void Add(TimeGraphCondition condition, TimeGraphListener listener)
            {
                switch (condition.Event)
                {
                    case TimeGraphEvent.Begin:
                        AddTo(begins, condition.Node, listener);
                        break;
                    case TimeGraphEvent.End:
                        AddTo(ends, condition.Node, listener);
                        break;
                    case TimeGraphEvent.Next:
                        clicks.Add(listener);
                        break;
                    case TimeGraphEvent.StopSounds:
                        sounds.Add(listener);
                        break;
                    case TimeGraphEvent.Shape or TimeGraphEvent.Bookmark:
                        triggers.Add(new TimeGraphTrigger(condition, listener));
                        break;
                }
            }

            static void AddTo(Dictionary<int, List<TimeGraphListener>> map, int node, TimeGraphListener listener)
            {
                if (!map.TryGetValue(node, out List<TimeGraphListener>? list))
                {
                    list = [];
                    map.Add(node, list);
                }

                list.Add(listener);
            }
        }

        private TimeGraphEffect EffectOf((TimeNode Model, int Node) effect)
        {
            CommonTimeNode timing = effect.Model.Timing;
            return new TimeGraphEffect(effect.Node, EffectNodes.ShapeOf(effect.Model), timing.PresetClass, timing.PresetId, RefOf(timing.Id));
        }

        private ElementRef? RefOf(uint id)
        {
            return id == 0 ? null : _timing?.Append(RefStep.WithKey(RefStepKind.Node, id.ToString(CultureInfo.InvariantCulture)));
        }

        private void ReportCut(TimeGraphNode node, TimelineSchedule schedule)
        {
            if (schedule.WasCut)
            {
                Report(node.Id);
            }
        }

        private void Report(uint id)
        {
            if (_reported.Add(id))
            {
                reporter.Report(DiagnosticDescriptors.BehaviorSkippedByEngine, deduplicationKey: "timelineNode:" + id.ToString(CultureInfo.InvariantCulture), elementRef: RefOf(id)?.ToString());
            }
        }
    }
}
