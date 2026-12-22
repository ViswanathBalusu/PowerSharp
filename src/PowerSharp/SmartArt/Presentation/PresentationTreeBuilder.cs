// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.SmartArt;

/// <summary>
/// Instantiates a layout definition over a data model (FR-SMA-130 to FR-SMA-132, FR-SMA-139, spec 18 section 6.3). The model is not
/// changed, so a build that stops leaves the presentation tree of the diagram as it was.
/// </summary>
/// <remarks>
/// The expansion uses its own stack, because a definition can recurse as deep as the data goes. A <c>forEach</c> that is expanded again for
/// the point it is already being expanded for never ends, and is a cycle (PS1811); every other recursion walks on to other points and ends
/// with the data or at a limit.
/// </remarks>
internal sealed class PresentationTreeBuilder
{
    /// <summary>The most presentation points of one diagram (<c>SmartArtMaxPresentationPoints</c>, spec 18 section 8.3).</summary>
    internal const int MaxInstances = 100_000;

    /// <summary>The most elements, loop passes and <c>presOf</c> links, and the most constraints and rules, of one build.</summary>
    internal const int MaxSteps = 1_000_000;

    private readonly SmartArtDataModel _data;
    private readonly Func<IfElement, SmartArtPoint, PresentationInstance, bool>? _condition;
    private readonly CancellationToken _cancellationToken;
    private readonly IterationSelector _selector;
    private readonly Dictionary<string, ForEachElement> _loops = new(StringComparer.Ordinal);
    private readonly Stack<Frame> _frames = new();
    private readonly HashSet<(ForEachElement, SmartArtPoint)> _active = [];
    private readonly HashSet<ForEachElement> _cycles = [];
    private int _instances;
    private int _steps;
    private int _attached;

    private PresentationTreeBuilder(
        SmartArtDataModel data, Func<IfElement, SmartArtPoint, PresentationInstance, bool>? condition, CancellationToken cancellationToken)
    {
        _data = data;
        _condition = condition;
        _cancellationToken = cancellationToken;
        _selector = new IterationSelector(new DataNavigator(data), cancellationToken);
    }

    /// <summary>Builds the presentation tree.</summary>
    /// <param name="data">The data model, repaired.</param>
    /// <param name="layout">The layout definition.</param>
    /// <param name="condition">Evaluates an <c>if</c> for its context point at the current instance (FR-SMA-136, T18.10.04). Without it every <c>choose</c> takes its <c>else</c>.</param>
    /// <param name="cancellationToken">Stops the build.</param>
    /// <returns>The tree, or no root when a limit was broken.</returns>
    internal static PresentationBuild Build(
        SmartArtDataModel data,
        LayoutDefinition layout,
        Func<IfElement, SmartArtPoint, PresentationInstance, bool>? condition = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(layout);
        return new PresentationTreeBuilder(data, condition, cancellationToken).Run(layout.Root);
    }

    private PresentationBuild Run(LayoutNode layoutRoot)
    {
        SmartArtPoint? document = null;
        foreach (SmartArtPoint point in _data.Points)
        {
            if (point.Type == PointType.Document)
            {
                document = point;
                break;
            }
        }

        if (document is null)
        {
            return new PresentationBuild(null, null, 0);
        }

        CollectLoops(layoutRoot);
        PresentationInstance root = Instantiate(layoutRoot, document, null);
        DiagramLimit? limit = null;
        while (limit is null && _frames.TryPeek(out Frame? frame))
        {
            _cancellationToken.ThrowIfCancellationRequested();
            limit = Advance(frame);
        }

        return new PresentationBuild(limit is null ? root : null, limit, _cycles.Count);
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
        var instance = new PresentationInstance(layoutNode, context, parent);
        parent?.Children.Add(instance);
        _instances++;
        _frames.Push(new Frame(layoutNode.Children, context, instance));
        return instance;
    }

    private DiagramLimit? Advance(Frame frame)
    {
        if (frame.Loop is { } loop)
        {
            return NextPass(frame, loop);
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
            case VariableListElement variables:
                instance.Variables = variables.Variables;
                break;
            case PresentationOfElement presentationOf:
                return AddPresentationOf(presentationOf.Iteration, frame.Context, instance);
            case LayoutNode layoutNode:
                if (_instances == MaxInstances)
                {
                    return new DiagramLimit("SmartArtMaxPresentationPoints", MaxInstances);
                }

                _ = Instantiate(layoutNode, frame.Context, instance);
                break;
            case ForEachElement forEach:
                return Expand(forEach, frame.Context, instance);
            case ChooseElement choose:
                IReadOnlyList<LayoutElement>? chosen = choose.Else?.Children;
                foreach (IfElement branch in choose.Branches)
                {
                    if (_condition?.Invoke(branch, frame.Context, instance) == true)
                    {
                        chosen = branch.Children;
                        break;
                    }
                }

                if (chosen is not null)
                {
                    _frames.Push(new Frame(chosen, frame.Context, instance));
                }

                return Count(1 + choose.Branches.Count);
        }

        return Count(1);
    }

    // The next pass of a forEach; the pass before it is over.
    private DiagramLimit? NextPass(Frame frame, ForEachElement loop)
    {
        if (frame.Running is { } finished)
        {
            _ = _active.Remove((loop, finished));
            frame.Running = null;
        }

        while (frame.Index < frame.Points!.Count)
        {
            SmartArtPoint point = frame.Points[frame.Index++];
            if (_active.Add((loop, point)))
            {
                frame.Running = point;
                _frames.Push(new Frame(loop.Children, point, frame.Instance));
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

    // A forEach@ref stands for the named forEach, iteration and children, as PowerPoint reads it; its own iteration is not used.
    private DiagramLimit? Expand(ForEachElement forEach, SmartArtPoint context, PresentationInstance instance)
    {
        ForEachElement target = !string.IsNullOrEmpty(forEach.Ref) && _loops.TryGetValue(forEach.Ref, out ForEachElement? named) ? named : forEach;
        IReadOnlyList<SmartArtPoint>? points = _selector.Select(context, target.Iteration);
        if (points is null)
        {
            return _selector.Limit;
        }

        _frames.Push(new Frame([], context, instance) { Loop = target, Points = points });
        return Count(1);
    }

    // PowerPoint links nothing for a presOf without an axis, except the document point to the root.
    private DiagramLimit? AddPresentationOf(Iteration iteration, SmartArtPoint context, PresentationInstance instance)
    {
        bool navigates = false;
        foreach (AxisType axis in iteration.Axis)
        {
            navigates |= axis != AxisType.None;
        }

        if (!navigates && instance.Parent is not null)
        {
            return Count(1);
        }

        IReadOnlyList<SmartArtPoint>? points = _selector.Select(context, iteration);
        if (points is null)
        {
            return _selector.Limit;
        }

        // Several presOf of one node, say in the branches of two choose elements, link a point once.
        HashSet<SmartArtPoint>? linked = instance.PresentationOf.Count == 0 ? null : new HashSet<SmartArtPoint>(instance.PresentationOf, ReferenceEqualityComparer.Instance);
        foreach (SmartArtPoint point in points)
        {
            if (linked?.Contains(point) != true)
            {
                instance.PresentationOf.Add(point);
            }
        }

        return Count(1 + points.Count + (linked?.Count ?? 0));
    }

    private DiagramLimit? Attach<T>(List<T> to, IReadOnlyList<T> items)
    {
        // Instances times list length can be far more than either limit, so the items are counted before they are copied.
        if (items.Count > MaxSteps - _attached)
        {
            return new DiagramLimit("SmartArtMaxPresentationPoints", MaxSteps);
        }

        _attached += items.Count;
        to.AddRange(items);
        return Count(1);
    }

    private DiagramLimit? Count(int steps)
    {
        _steps += steps;
        return _steps > MaxSteps ? new DiagramLimit("SmartArtMaxPresentationPoints", MaxSteps) : null;
    }

    private sealed class Frame(IReadOnlyList<LayoutElement> elements, SmartArtPoint context, PresentationInstance instance)
    {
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
