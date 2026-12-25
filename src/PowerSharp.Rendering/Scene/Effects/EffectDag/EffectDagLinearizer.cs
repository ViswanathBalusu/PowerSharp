// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Scene;

/// <summary>A graph of effects as a list.</summary>
/// <param name="Effects">The effects.</param>
/// <param name="IsLinear">Whether the list has every effect of the graph; otherwise it has the first supported effect of each kind (<c>PS2404</c>).</param>
/// <param name="IsExact">Whether PowerPoint draws the list as it does the graph (<c>PS1004</c> otherwise).</param>
internal readonly record struct LinearizedEffects(EffectList Effects, bool IsLinear, bool IsExact);

/// <summary>Makes one list of effects of an <see cref="EffectDagGraph"/> (T24.24.02, FR-SCN-183, FR-FMT-130).</summary>
/// <remarks>
/// <para>
/// A graph is linear when it is a chain, in which each effect works on the output of the one before it, or siblings that each have one effect of the shape, with the shape itself
/// above them or nowhere. Containers around one thing and references to named containers do not count. The list composes its effects in the order of spec 03 section 4.5.
/// </para>
/// <para>
/// Measured: in PowerPoint every effect of a graph draws only its own output, and the shape is seen only where the graph refers to it. So the list is exact when one effect lies below
/// the shape and, above it, is a reference to the shape. The list always shows the shape.
/// </para>
/// </remarks>
internal static class EffectDagLinearizer
{
    /// <summary>Makes the list of a graph.</summary>
    /// <param name="effects">The effects of a file.</param>
    internal static LinearizedEffects Linearize(EffectDag effects)
    {
        var graph = EffectDagGraph.Create(effects);
        if (!graph.HasCycle && !graph.HasUnsupportedNodes && GetLinear(graph) is { } linear)
        {
            return linear;
        }

        EffectList first = EffectList.Empty;
        AddFirst(ref first, effects.Root);
        return new LinearizedEffects(first, IsLinear: false, IsExact: false);
    }

    private static LinearizedEffects? GetLinear(EffectDagGraph graph)
    {
        var used = new HashSet<int>();
        EffectList list = EffectList.Empty;
        int top = Unwrap(graph, graph.Root);
        bool isExact = false;
        if (graph.Nodes[top] is { Kind: EffectDagNodeKind.Siblings } siblings)
        {
            IReadOnlyList<int> inputs = siblings.Inputs;
            bool hasShape = inputs.Count > 0 && IsShape(graph.Nodes[Unwrap(graph, inputs[^1])]);
            int count = hasShape ? inputs.Count - 1 : inputs.Count;
            for (int i = 0; i < count; i++)
            {
                int child = Unwrap(graph, inputs[i]);
                if (graph.Nodes[child].Kind != EffectDagNodeKind.Effect || !IsShape(graph.Nodes[Unwrap(graph, graph.Nodes[child].Inputs[0])]) || !TryAdd(graph, child, used, ref list))
                {
                    return null;
                }
            }

            // The other effects change the shape, which the graph shows unchanged above them.
            isExact = hasShape && count == 1 && list is { Blur: null, FillOverlay: null, InnerShadow: null, SoftEdge: null };
        }
        else
        {
            int node = top;
            while (graph.Nodes[node].Kind == EffectDagNodeKind.Effect)
            {
                if (!TryAdd(graph, node, used, ref list))
                {
                    return null;
                }

                node = Unwrap(graph, graph.Nodes[node].Inputs[0]);
            }

            if (!IsShape(graph.Nodes[node]))
            {
                return null;
            }
        }

        // An effect that a later child of a tree does not take is no part of the picture.
        for (int i = 0; i < graph.Nodes.Count; i++)
        {
            if (graph.Nodes[i].Kind == EffectDagNodeKind.Effect && !used.Contains(i))
            {
                return null;
            }
        }

        return new LinearizedEffects(list, IsLinear: true, isExact);
    }

    /// <summary>Gets the node that gives the output of a node: goes through trees, references and siblings with one child. The graph has no cycle.</summary>
    private static int Unwrap(EffectDagGraph graph, int node)
    {
        while (graph.Nodes[node] is { Kind: EffectDagNodeKind.Tree or EffectDagNodeKind.Reference or EffectDagNodeKind.Siblings, Inputs: [var input] })
        {
            node = input;
        }

        return node;
    }

    private static bool IsShape(EffectDagNode node)
    {
        return node.Kind == EffectDagNodeKind.Source && node.Effect is null or DagEffectReference { Reference: "fillLine" };
    }

    /// <summary>Adds an effect whose kind the list does not have yet.</summary>
    private static bool TryAdd(EffectDagGraph graph, int node, HashSet<int> used, ref EffectList list)
    {
        if (graph.Nodes[node].Effect is not DagListEffect { Effect: var effect })
        {
            return false;
        }

        EffectList before = list;
        list = Add(list, effect);
        return used.Add(node) && !list.Equals(before);
    }

    /// <summary>Adds the effects of a container and of those inside it in document order. What a blend or a changed opacity takes from its own container is left out.</summary>
    private static void AddFirst(ref EffectList list, EffectContainer container)
    {
        foreach (DagEffect child in container.Children)
        {
            if (child is DagListEffect effect)
            {
                list = Add(list, effect.Effect);
            }
            else if (child is DagContainer nested)
            {
                AddFirst(ref list, nested.Container);
            }
        }
    }

    /// <summary>Adds an effect to a list, which has one of every kind; the first one stays.</summary>
    private static EffectList Add(EffectList list, EffectList effect)
    {
        return new EffectList(
            list.Blur ?? effect.Blur,
            list.FillOverlay ?? effect.FillOverlay,
            list.Glow ?? effect.Glow,
            list.InnerShadow ?? effect.InnerShadow,
            list.OuterShadow ?? effect.OuterShadow,
            list.PresetShadow ?? effect.PresetShadow,
            list.Reflection ?? effect.Reflection,
            list.SoftEdge ?? effect.SoftEdge);
    }
}
