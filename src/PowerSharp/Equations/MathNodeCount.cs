// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// The limit on the nodes of one equation, <c>MathMaxNodesPerItem</c> (spec 19 section 8.2, FR-MTH-230): every path that puts nodes into a zone, or a zone into a math paragraph, checks it before
/// it changes anything. Nodes that are in no zone yet are counted when they enter one.
/// </summary>
/// <remarks>
/// Counting an equation for every node that is added would make building it quadratic. Each <see cref="MathContent"/> therefore keeps an upper bound of its nodes
/// (<see cref="MathContent.NodeBound"/>), which insertions raise and removals leave alone. Only when the bound would exceed the limit are the nodes counted, and the bound becomes exact again.
/// </remarks>
internal static class MathNodeCount
{
    /// <summary>Counts the nodes of a subtree, its root included.</summary>
    /// <param name="node">The root.</param>
    /// <returns>The number of runs, structures and preserved nodes.</returns>
    internal static int Of(MathNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node is MathRun ? 1 : Count(new Stack<MathNode>([node]));
    }

    /// <summary>Counts the nodes of an equation.</summary>
    /// <param name="content">The zone or paragraph.</param>
    /// <returns>The number of runs, structures and preserved nodes.</returns>
    internal static int Of(MathContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var pending = new Stack<MathNode>();
        switch (content)
        {
            case MathZone zone:
                Push(pending, zone.Nodes);
                break;
            case MathParagraph paragraph:
                foreach (MathZone zone in paragraph.Zones)
                {
                    Push(pending, zone.Nodes);
                }

                break;
            default:
                break;
        }

        return Count(pending);
    }

    /// <summary>Checks that nodes fit into the equation that holds <paramref name="owner"/>, and counts nothing yet.</summary>
    /// <param name="owner">The zone, argument or paragraph that receives the nodes.</param>
    /// <param name="added">The number of nodes to insert.</param>
    /// <exception cref="InvalidOperationException">The equation would have more nodes than the limit; the message names the limit.</exception>
    internal static void ThrowIfTooMany(ModelNode owner, int added)
    {
        for (MathContent? content = ContentOf(owner); content is not null; content = content.Parent as MathContent)
        {
            if ((long)content.NodeBound + added <= MathLimits.MaxNodesPerItem)
            {
                continue;
            }

            content.NodeBound = Of(content);
            if ((long)content.NodeBound + added > MathLimits.MaxNodesPerItem)
            {
                throw new InvalidOperationException(
                    "Cannot insert into " + owner.DiagnosticName + ": the equation would have more than " + MathLimits.MaxNodesPerItem + " nodes (MathMaxNodesPerItem).");
            }
        }
    }

    /// <summary>Checks as <see cref="ThrowIfTooMany"/> and raises the bounds of the equation, right before the nodes are inserted.</summary>
    /// <param name="owner">The zone, argument or paragraph that receives the nodes.</param>
    /// <param name="added">The number of nodes to insert.</param>
    /// <exception cref="InvalidOperationException">The equation would have more nodes than the limit; the message names the limit.</exception>
    internal static void Reserve(ModelNode owner, int added)
    {
        ThrowIfTooMany(owner, added);
        for (MathContent? content = ContentOf(owner); content is not null; content = content.Parent as MathContent)
        {
            content.NodeBound += added;
        }
    }

    /// <summary>
    /// Finds out whether an equation counts what enters <paramref name="owner"/>. An argument that is in no zone yet is not counted, and then its nodes need no walk: a structure that is built from the
    /// inside out would otherwise walk everything it holds once for each of its levels.
    /// </summary>
    /// <param name="owner">The zone, argument or paragraph that receives nodes.</param>
    /// <returns><see langword="true"/> when the owner is in a zone or paragraph, or is one.</returns>
    internal static bool IsCounted(ModelNode owner)
    {
        return ContentOf(owner) is not null;
    }

    private static MathContent? ContentOf(ModelNode owner)
    {
        ModelNode? current = owner;
        while (current is not null and not MathContent)
        {
            current = current is MathNode or MathArgument ? current.Parent : null;
        }

        return current as MathContent;
    }

    private static int Count(Stack<MathNode> pending)
    {
        var arguments = new List<MathArgument>();
        int count = 0;
        while (pending.TryPop(out MathNode? node))
        {
            count++;
            arguments.Clear();
            node.CollectArguments(arguments);
            foreach (MathArgument argument in arguments)
            {
                Push(pending, argument.Nodes);
            }
        }

        return count;
    }

    private static void Push(Stack<MathNode> pending, IReadOnlyList<MathNode> nodes)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            pending.Push(nodes[i]);
        }
    }
}
