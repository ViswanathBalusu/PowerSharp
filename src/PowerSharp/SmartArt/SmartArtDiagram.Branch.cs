// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>Where a diagram keeps the branch styles of its nodes (spec 18 section 6.10).</summary>
public sealed partial class SmartArtDiagram
{
    /// <summary>Finds the hierarchy-root presentation point of a node: that whose layout node runs <c>hierRoot</c>; without one, its primary presentation point.</summary>
    /// <param name="node">The data point of the node.</param>
    /// <returns>The point, or <see langword="null"/> when the diagram has none for the node yet.</returns>
    internal SmartArtPoint? FindBranchPoint(SmartArtPoint node)
    {
        if (Definitions?.Layout is { } layout)
        {
            HashSet<string> names = NamesOf(layout.Root, static shown => shown.Algorithm == AlgorithmType.HierarchyRoot);
            foreach (SmartArtPoint point in Data.GetPresentationPoints(node.ModelId))
            {
                if (point.PropertySet?.PresentationName is { } name && names.Contains(name))
                {
                    return point;
                }
            }
        }

        return SmartArtShapePoints.Primary(this, node, SmartArtShapePoints.OfNode(Data, node));
    }

    /// <summary>Gets the variables that the layout node with a name declares.</summary>
    internal LayoutVariables? FindVariablesOf(string? name)
    {
        return name is not null && Definitions?.Layout is { } layout
            ? Find(layout.Root, node => string.Equals(node.Name, name, StringComparison.Ordinal) ? VariablesOf(node) : null)
            : null;
    }

    /// <summary>Gets the first variables of a definition that declare a branch style.</summary>
    internal static LayoutVariables? FindBranchVariables(LayoutNode root)
    {
        return Find(root, static node => VariablesOf(node) is { HierarchyBranch: not null } variables ? variables : null);
    }

    private static LayoutVariables? VariablesOf(LayoutNode node)
    {
        return node.Children.OfType<VariableListElement>().LastOrDefault()?.Variables;
    }

    // Looks through the layout nodes in document order.
    private static LayoutVariables? Find(LayoutNode root, Func<LayoutNode, LayoutVariables?> select)
    {
        var pending = new Stack<LayoutElement>();
        pending.Push(root);
        while (pending.TryPop(out LayoutElement? element))
        {
            if (element is LayoutNode node && select(node) is { } found)
            {
                return found;
            }

            IReadOnlyList<LayoutElement> children = element switch
            {
                LayoutNode parent => parent.Children,
                ForEachElement loop => loop.Children,
                ChooseElement choose => [.. choose.Branches.SelectMany(static branch => branch.Children), .. choose.Else?.Children ?? []],
                _ => [],
            };
            for (int i = children.Count - 1; i >= 0; i--)
            {
                pending.Push(children[i]);
            }
        }

        return null;
    }
}
