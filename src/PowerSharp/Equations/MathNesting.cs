// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// The nesting limit of the math model (spec 19 section 3.2 invariant 4, FR-MTH-008): every path that puts nodes into a zone or an
/// argument checks that the equation stays within <c>Math.MaxNestingDepth</c> levels before it changes anything.
/// </summary>
/// <remarks>
/// <para>
/// The depth of a node is the number of structures that enclose it, itself included; a run adds no level, so a run lies at the depth of
/// the structure that holds it. A structure and a preserved node count one level each. The limit holds for every tree, attached or
/// not: an owner's depth is counted up to the root of its tree, so building a tree bottom-up or top-down refuses the same insertion.
/// </para>
/// <para>
/// No walk is recursive: the ancestors are followed in a loop and the subtree that is inserted is walked with an explicit stack, which
/// stops as soon as the budget is spent. The cost of a check is therefore bounded by the limit and the width of the subtree, however deep
/// a document asks the model to go.
/// </para>
/// </remarks>
internal static class MathNesting
{
    /// <summary>Counts the structures that enclose a position in a tree: the structures among <paramref name="owner"/> and its ancestors.</summary>
    /// <param name="owner">The zone or argument that holds the position.</param>
    /// <returns>The depth, 0 for a zone.</returns>
    internal static int DepthOf(ModelNode owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        int depth = 0;
        for (ModelNode? current = owner; current is not null and not MathContent; current = current.Parent)
        {
            if (current is MathNode)
            {
                depth++;
            }
        }

        return depth;
    }

    /// <summary>Counts the levels of a subtree: 0 for a run, otherwise 1 plus the levels of its deepest structure.</summary>
    /// <param name="node">The root of the subtree.</param>
    /// <returns>The height.</returns>
    internal static int HeightOf(MathNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return Walk(node, int.MaxValue);
    }

    /// <summary>
    /// Checks that a detached node fits into <paramref name="owner"/> without exceeding <c>Math.MaxNestingDepth</c> (FR-MTH-008).
    /// </summary>
    /// <param name="owner">The zone or argument that receives the node.</param>
    /// <param name="node">The node to insert; it may be the root of a deep subtree.</param>
    /// <exception cref="InvalidOperationException">The insertion would nest the equation deeper than the limit; the message names the limit.</exception>
    internal static void ThrowIfTooDeep(ModelNode owner, MathNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        // A run adds no level, and the owner is within the limit by this very check, so only a structure needs a walk.
        if (node is MathRun)
        {
            return;
        }

        int budget = MathLimits.MaxNestingDepth - DepthOf(owner);
        if (Walk(node, budget) > budget)
        {
            throw TooDeep(owner, node);
        }
    }

    /// <summary>Checks that every node of a list fits into <paramref name="owner"/>; nothing is inserted by the check.</summary>
    /// <param name="owner">The zone or argument that receives the nodes.</param>
    /// <param name="nodes">The detached nodes to insert.</param>
    /// <exception cref="InvalidOperationException">An insertion would nest the equation deeper than the limit; the message names the limit.</exception>
    internal static void ThrowIfTooDeep(ModelNode owner, IReadOnlyList<MathNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        for (int i = 0; i < nodes.Count; i++)
        {
            ThrowIfTooDeep(owner, nodes[i]);
        }
    }

    private static InvalidOperationException TooDeep(ModelNode owner, MathNode node)
    {
        return new InvalidOperationException(
            "Cannot insert " + node.DiagnosticName + " into " + owner.DiagnosticName + ": the equation would nest more than "
            + MathLimits.MaxNestingDepth + " levels (Math.MaxNestingDepth).");
    }

    // The height of the subtree, found without recursion. The walk stops once a level beyond the budget is seen, and then returns that level.
    private static int Walk(MathNode root, int budget)
    {
        if (root is MathRun)
        {
            return 0;
        }

        var arguments = new List<MathArgument>();
        var pending = new Stack<(MathNode Node, int Level)>();
        pending.Push((root, 1));
        int height = 0;
        while (pending.Count > 0)
        {
            (MathNode node, int level) = pending.Pop();
            if (level > height)
            {
                height = level;
                if (height > budget)
                {
                    return height;
                }
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            foreach (MathArgument argument in arguments)
            {
                IReadOnlyList<MathNode> children = argument.Nodes;
                for (int i = 0; i < children.Count; i++)
                {
                    if (children[i] is not MathRun)
                    {
                        pending.Push((children[i], level + 1));
                    }
                }
            }
        }

        return height;
    }
}
