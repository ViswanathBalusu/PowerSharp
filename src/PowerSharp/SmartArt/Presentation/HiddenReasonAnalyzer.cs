// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats.Pptx.SmartArt;

namespace PowerSharp.SmartArt;

/// <summary>What the presentation tree builder asked of the data, recorded when an explanation is wanted.</summary>
internal sealed class BuildRecord
{
    /// <summary>Gets the iterations that were run: the <c>forEach</c> or <c>presOf</c>, its iteration and its context.</summary>
    internal List<(LayoutElement Element, Iteration Iteration, SmartArtPoint Context)> Selections { get; } = [];

    /// <summary>Gets the conditions that were decided: the <c>choose</c>, the children that were taken and the context.</summary>
    internal List<(ChooseElement Choose, IReadOnlyList<LayoutElement>? Taken, SmartArtPoint Context)> Choices { get; } = [];
}

/// <content>Why nodes are hidden (spec 18 section 6.16).</content>
public sealed partial class SmartArtDiagram
{
    /// <summary>
    /// Says why each hidden node is not shown (FR-SMA-281), from the layout definition and without a layout engine. When several iterations leave a node out,
    /// the reason is the condition before the count, and the count before the filter. Nothing in the diagram changes.
    /// </summary>
    /// <param name="cancellationToken">Stops the build.</param>
    /// <returns>The hidden nodes in pre-order; empty when none is hidden.</returns>
    public IReadOnlyList<HiddenNodeExplanation> ExplainHiddenNodes(CancellationToken cancellationToken = default)
    {
        SmartArtNode[] hidden = [.. GetAllNodes().Where(static node => node.IsHidden)];
        if (hidden.Length == 0)
        {
            return [];
        }

        return HiddenReasonAnalyzer.Explain(this, hidden, cancellationToken);
    }
}

/// <summary>Finds the reasons from what a build recorded.</summary>
internal static class HiddenReasonAnalyzer
{
    // The elements of branches that were not taken that are walked at most; definitions can be hostile.
    private const int MaxSteps = 10_000;

    internal static IReadOnlyList<HiddenNodeExplanation> Explain(SmartArtDiagram diagram, IReadOnlyList<SmartArtNode> hidden, CancellationToken cancellationToken)
    {
        var record = new BuildRecord();
        LayoutDefinition? layout = diagram.Definitions?.Layout;
        if (layout is null || PresentationTreeBuilder.Build(diagram.Data, layout, diagram.Limits, record, cancellationToken).Root is null)
        {
            return [.. hidden.Select(static node => new HiddenNodeExplanation(node.Key, HiddenReason.DepthNotShown, string.Empty))];
        }

        var paths = new DefinitionPaths(layout.Root);
        var navigator = new DataNavigator(diagram.Data);
        var found = new Dictionary<SmartArtPoint, (HiddenReason Reason, string Path)>(ReferenceEqualityComparer.Instance);

        // The first iteration that selected a node: where the build stops below it.
        var reached = new Dictionary<SmartArtPoint, string>(ReferenceEqualityComparer.Instance);
        var selector = new IterationSelector(navigator, diagram.Limits, cancellationToken);
        string current = string.Empty;
        selector.Excluded = (point, reason) => Note(point, reason, current);
        foreach ((LayoutElement element, Iteration iteration, SmartArtPoint context) in record.Selections)
        {
            current = paths.Of(element);
            foreach (SmartArtPoint point in selector.Select(context, iteration) ?? [])
            {
                _ = reached.TryAdd(point, current);
            }
        }

        // What the branches that were not taken would have selected.
        selector.Excluded = null;
        int steps = 0;
        var pending = new Stack<(LayoutElement Element, SmartArtPoint Context, string Branch)>();
        foreach ((ChooseElement choose, IReadOnlyList<LayoutElement>? taken, SmartArtPoint context) in record.Choices)
        {
            foreach (IfElement branch in choose.Branches.Where(branch => !ReferenceEquals(branch.Children, taken)))
            {
                Push(branch.Children, context, paths.Of(branch));
            }

            if (choose.Else is { } otherwise && !ReferenceEquals(otherwise.Children, taken))
            {
                Push(otherwise.Children, context, paths.Of(choose) + "/else");
            }
        }

        while (steps++ < MaxSteps && pending.TryPop(out (LayoutElement Element, SmartArtPoint Context, string Branch) next))
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (next.Element)
            {
                case LayoutNode node:
                    Push(node.Children, next.Context, next.Branch);
                    break;
                case PresentationOfElement presentationOf:
                    foreach (SmartArtPoint point in selector.Select(next.Context, presentationOf.Iteration) ?? [])
                    {
                        Note(point, HiddenReason.ConditionExcluded, next.Branch);
                    }

                    break;
                case ForEachElement loop:
                    foreach (SmartArtPoint point in selector.Select(next.Context, loop.Iteration) ?? [])
                    {
                        Note(point, HiddenReason.ConditionExcluded, next.Branch);
                        if (pending.Count < MaxSteps)
                        {
                            Push(loop.Children, point, next.Branch);
                        }
                    }

                    break;
                case ChooseElement choose:
                    foreach (IfElement branch in choose.Branches)
                    {
                        Push(branch.Children, next.Context, next.Branch);
                    }

                    Push(choose.Else?.Children ?? [], next.Context, next.Branch);
                    break;
            }
        }

        return [.. hidden.Select(node =>
        {
            if (found.TryGetValue(node.Point, out (HiddenReason Reason, string Path) why))
            {
                return new HiddenNodeExplanation(node.Key, why.Reason, why.Path);
            }

            SmartArtNode? above = node.ParentNode;
            string? path = null;
            while (above is not null && !reached.TryGetValue(above.Point, out path))
            {
                above = above.ParentNode;
            }

            return new HiddenNodeExplanation(node.Key, HiddenReason.DepthNotShown, path ?? paths.Of(layout.Root));
        })];

        void Push(IReadOnlyList<LayoutElement> elements, SmartArtPoint context, string branch)
        {
            foreach (LayoutElement element in elements)
            {
                pending.Push((element, context, branch));
            }
        }

        // The stronger reason stays.
        void Note(SmartArtPoint point, HiddenReason reason, string path)
        {
            if (!found.TryGetValue(point, out (HiddenReason Reason, string Path) old) || old.Reason < reason)
            {
                found[point] = (reason, path);
            }
        }
    }
}
