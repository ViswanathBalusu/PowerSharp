// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.SmartArt;

/// <summary>
/// Instantiates a layout definition over a data model (FR-SMA-130 to FR-SMA-132, FR-SMA-136 to FR-SMA-140, spec 18 section 6.3). The model is not
/// changed, so a build that stops leaves the presentation tree of the diagram as it was.
/// </summary>
/// <remarks>
/// <para>
/// A layout node has one instance per data point at most. When a loop comes to a pair of the two that exists, PowerPoint gives up the loop, and
/// <see cref="Abandon"/> does the same: this is what ends the recursion of a <c>forEach@ref</c> in the layouts that use one.
/// </para>
/// <para>
/// The expansion uses its own stack, because a definition can recurse as deep as the data goes. A <c>forEach</c> that is expanded again for the point and
/// the instance it is already being expanded for never ends, and is a cycle (PS1811).
/// </para>
/// </remarks>
internal sealed class PresentationTreeBuilder
{
    private const long StepsPerInstance = 10;

    private readonly SmartArtDataModel _data;
    private readonly CancellationToken _cancellationToken;
    private readonly DataNavigator _navigator;
    private readonly IterationSelector _selector;
    private readonly ConditionEvaluator _conditions;
    private readonly PresentationPointIndex _existing;
    private readonly int _maxInstances;
    private readonly long _maxSteps;
    private readonly Dictionary<string, ForEachElement> _loops = new(StringComparer.Ordinal);
    private readonly Stack<Frame> _frames = new();
    private readonly HashSet<(LayoutNode, SmartArtPoint)> _built = [];
    private readonly HashSet<(ForEachElement, SmartArtPoint, PresentationInstance)> _active = [];
    private readonly HashSet<ForEachElement> _cycles = [];

    // Every instance, a parent before its children and siblings in order once the build is over.
    private readonly List<PresentationInstance> _instances = [];
    private long _steps;
    private long _attached;

    // What the iterations and conditions were asked, for an explanation; null otherwise.
    private BuildRecord? _record;

    private PresentationTreeBuilder(SmartArtDataModel data, ResourceLimits limits, CancellationToken cancellationToken)
    {
        _data = data;
        _cancellationToken = cancellationToken;
        _navigator = new DataNavigator(data);
        _selector = new IterationSelector(_navigator, limits, cancellationToken);
        _conditions = new ConditionEvaluator(_navigator, _selector);
        _existing = new PresentationPointIndex(data);
        _maxInstances = limits.SmartArtMaxPresentationPoints;
        _maxSteps = _maxInstances * StepsPerInstance;
    }

    /// <summary>Builds the presentation tree.</summary>
    /// <param name="data">The data model, repaired.</param>
    /// <param name="layout">The layout definition.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for the default ones.</param>
    /// <param name="record">Hears what the iterations and conditions were asked, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Stops the build.</param>
    /// <returns>The tree, or no root when a limit was broken.</returns>
    internal static PresentationBuild Build(SmartArtDataModel data, LayoutDefinition layout, ResourceLimits? limits = null, BuildRecord? record = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(layout);
        return new PresentationTreeBuilder(data, limits ?? ResourceLimits.Server, cancellationToken) { _record = record }.Run(layout.Root);
    }

    private PresentationBuild Run(LayoutNode layoutRoot)
    {
        if (_data.Tree.Document?.Point is not { } document)
        {
            return new PresentationBuild(null, null, 0, 0);
        }

        CollectLoops(layoutRoot);
        _ = _built.Add((layoutRoot, document));
        PresentationInstance root = Instantiate(layoutRoot, document, null);
        DiagramLimit? limit = null;
        while (limit is null && _frames.TryPeek(out Frame? frame))
        {
            _cancellationToken.ThrowIfCancellationRequested();
            limit = Advance(frame) ?? _selector.Limit;
        }

        limit ??= Link(root);
        if (limit is null)
        {
            new StyleLabeler(_navigator).Label(_instances);
        }

        return new PresentationBuild(limit is null ? root : null, limit, _cycles.Count, _conditions.UnreadableCount) { Instances = limit is null ? _instances : [] };
    }

    // The named forEach elements of the whole layout; the first of a name wins. The definition is a finite tree, walked without recursion.
    private void CollectLoops(LayoutNode root)
    {
        var pending = new Stack<LayoutElement>();
        pending.Push(root);
        while (pending.TryPop(out LayoutElement? element))
        {
            switch (element)
            {
                case LayoutNode node:
                    Push(node.Children);
                    break;
                case ForEachElement loop:
                    if (!string.IsNullOrEmpty(loop.Name) && string.IsNullOrEmpty(loop.Ref))
                    {
                        _ = _loops.TryAdd(loop.Name, loop);
                    }

                    Push(loop.Children);
                    break;
                case ChooseElement choose:
                    Push(choose.Else?.Children ?? []);
                    for (int i = choose.Branches.Count - 1; i >= 0; i--)
                    {
                        Push(choose.Branches[i].Children);
                    }

                    break;
            }
        }

        // In reverse, so that the elements are met in document order.
        void Push(IReadOnlyList<LayoutElement> children)
        {
            for (int i = children.Count - 1; i >= 0; i--)
            {
                pending.Push(children[i]);
            }
        }
    }

    private PresentationInstance Instantiate(LayoutNode layoutNode, SmartArtPoint context, PresentationInstance? parent)
    {
        var instance = new PresentationInstance(layoutNode, context, parent) { Existing = _existing.Find(layoutNode, context) };

        // The variables apply to the whole node, also to a choose that stands before them.
        foreach (LayoutElement element in layoutNode.Children)
        {
            if (element is VariableListElement variables)
            {
                instance.Variables = variables.Variables;
            }
        }

        parent?.Children.Add(instance);
        _instances.Add(instance);
        _frames.Push(new Frame(FrameKind.Node, layoutNode.Children, context, instance));
        return instance;
    }

    private DiagramLimit? Advance(Frame frame)
    {
        if (frame.Kind == FrameKind.Loop)
        {
            return NextPass(frame, frame.Loop!);
        }

        if (frame.Index == frame.Elements.Count)
        {
            _ = _frames.Pop();
            return null;
        }

        PresentationInstance instance = frame.Instance;
        switch (frame.Elements[frame.Index++])
        {
            case AlgorithmElement algorithm:
                instance.Algorithm = algorithm;
                break;
            case ShapeElement shape:
                instance.Shape = shape;
                break;
            case ConstraintListElement constraints:
                return Attach(instance.Constraints, constraints.Constraints);
            case RuleListElement rules:
                return Attach(instance.Rules, rules.Rules);
            case PresentationOfElement presentationOf:
                // The last one counts, even when it selects nothing.
                instance.Selection = (presentationOf.Iteration, frame.Context);
                _record?.Selections.Add((presentationOf, presentationOf.Iteration, frame.Context));
                break;
            case LayoutNode layoutNode:
                if (!_built.Add((layoutNode, frame.Context)))
                {
                    Abandon();
                    break;
                }

                if (_instances.Count == _maxInstances)
                {
                    return new DiagramLimit(nameof(ResourceLimits.SmartArtMaxPresentationPoints), _maxInstances);
                }

                _ = Instantiate(layoutNode, frame.Context, instance);
                break;
            case ForEachElement forEach:
                return Expand(forEach, frame.Context, instance);
            case ChooseElement choose:
                IReadOnlyList<LayoutElement>? chosen = choose.Else?.Children;
                foreach (IfElement branch in choose.Branches)
                {
                    if (_conditions.Evaluate(branch, frame.Context, instance))
                    {
                        chosen = branch.Children;
                        break;
                    }
                }

                _record?.Choices.Add((choose, chosen, frame.Context));
                if (chosen is not null)
                {
                    _frames.Push(new Frame(FrameKind.Branch, chosen, frame.Context, instance));
                }

                return Count(1 + choose.Branches.Count);
        }

        return Count(1);
    }

    // The next pass of a forEach; the pass before it is over.
    private DiagramLimit? NextPass(Frame frame, ForEachElement loop)
    {
        EndPass(frame);
        while (frame.Index < frame.Points!.Count)
        {
            SmartArtPoint point = frame.Points[frame.Index++];
            if (_active.Add((loop, point, frame.Instance)))
            {
                frame.Running = point;
                _frames.Push(new Frame(FrameKind.Pass, loop.Children, point, frame.Instance));
                return Count(1);
            }

            _ = _cycles.Add(loop);
            if (Count(1) is { } limit)
            {
                return limit;
            }
        }

        _ = _frames.Pop();
        return null;
    }

    private void EndPass(Frame loop)
    {
        if (loop.Running is { } finished)
        {
            _ = _active.Remove((loop.Loop!, finished, loop.Instance));
            loop.Running = null;
        }
    }

    // Gives up what led to a layout node that exists for its point: the pass and its loop, and the loops directly around it. The children of a layout node go
    // on with the next element. So does a branch, but only when a loop inside it was given up; the node itself takes the branch it stands in with it.
    private void Abandon()
    {
        bool leftLoop = false;
        while (_frames.TryPeek(out Frame? frame) && frame.Kind != FrameKind.Node && !(leftLoop && frame.Kind == FrameKind.Branch))
        {
            _ = _frames.Pop();
            if (frame.Kind == FrameKind.Loop)
            {
                EndPass(frame);
                leftLoop = true;
            }
        }
    }

    // A forEach@ref stands for the named forEach, iteration and children, as PowerPoint reads it; its own iteration is not used.
    private DiagramLimit? Expand(ForEachElement forEach, SmartArtPoint context, PresentationInstance instance)
    {
        ForEachElement target = !string.IsNullOrEmpty(forEach.Ref) && _loops.TryGetValue(forEach.Ref, out ForEachElement? named) ? named : forEach;
        IReadOnlyList<SmartArtPoint>? points = _selector.Select(context, target.Iteration);
        if (points is null)
        {
            return _selector.Limit;
        }

        _record?.Selections.Add((target, target.Iteration, context));
        _frames.Push(new Frame(FrameKind.Loop, [], context, instance) { Loop = target, Points = points });
        return Count(1);
    }

    // The presOf links. The root shows the document point, whatever its definition says. Another instance shows something only when it has an output shape: what
    // its last presOf selects, or without one its own data point.
    private DiagramLimit? Link(PresentationInstance root)
    {
        root.PresentationOf = [root.Context];
        foreach (PresentationInstance instance in _instances)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (!instance.HasShape)
            {
                continue;
            }

            if (instance.Selection is not { } selection)
            {
                // For the root that is the document point as well.
                instance.PresentationOf = [instance.Context];
                continue;
            }

            IReadOnlyList<SmartArtPoint>? points = _selector.Select(selection.Context, selection.Iteration);
            if (points is null)
            {
                return _selector.Limit;
            }

            points = points.Count > 1 ? [.. points.Distinct(ReferenceEqualityComparer.Instance).Cast<SmartArtPoint>()] : points;
            if (ReferenceEquals(instance, root))
            {
                root.Superseded = [.. points.Where(point => !ReferenceEquals(point, root.Context))];
            }
            else
            {
                instance.PresentationOf = points;
            }

            if (Count(1 + points.Count) is { } limit)
            {
                return limit;
            }
        }

        return null;
    }

    private DiagramLimit? Attach<T>(List<T> to, IReadOnlyList<T> items)
    {
        // Instances times list length can be far more than either limit, so the items are counted before they are copied.
        if (items.Count > _maxSteps - _attached)
        {
            return new DiagramLimit(nameof(ResourceLimits.SmartArtMaxPresentationPoints), _maxSteps);
        }

        _attached += items.Count;
        to.AddRange(items);
        return Count(1);
    }

    private DiagramLimit? Count(int steps)
    {
        _steps += steps;
        return _steps > _maxSteps ? new DiagramLimit(nameof(ResourceLimits.SmartArtMaxPresentationPoints), _maxSteps) : null;
    }

    private enum FrameKind
    {
        /// <summary>The children of a layout node.</summary>
        Node,

        /// <summary>A loop, whose passes run in frames of their own.</summary>
        Loop,

        /// <summary>The children of a loop for one point.</summary>
        Pass,

        /// <summary>The children of the branch that a choose took.</summary>
        Branch,
    }

    private sealed class Frame(FrameKind kind, IReadOnlyList<LayoutElement> elements, SmartArtPoint context, PresentationInstance instance)
    {
        internal FrameKind Kind { get; } = kind;

        internal IReadOnlyList<LayoutElement> Elements { get; } = elements;

        internal SmartArtPoint Context { get; } = context;

        internal PresentationInstance Instance { get; } = instance;

        /// <summary>Gets or sets the next element, or for a loop the next point.</summary>
        internal int Index { get; set; }

        internal ForEachElement? Loop { get; init; }

        internal IReadOnlyList<SmartArtPoint>? Points { get; init; }

        /// <summary>Gets or sets the point of the pass of a loop that is running.</summary>
        internal SmartArtPoint? Running { get; set; }
    }
}
