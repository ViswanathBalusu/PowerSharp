// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Scene;

/// <summary>What a node of an <see cref="EffectDagGraph"/> gives.</summary>
internal enum EffectDagNodeKind
{
    /// <summary>The shape, or the part of it that the reference names: <c>fill</c>, <c>line</c>, <c>fillLine</c> or <c>children</c>.</summary>
    Source,

    /// <summary>One effect on the input.</summary>
    Effect,

    /// <summary>A container of siblings: the outputs of its children, the first one lowest.</summary>
    Siblings,

    /// <summary>A tree: the output of its last child.</summary>
    Tree,

    /// <summary>The output of the container that the reference names.</summary>
    Reference,
}

/// <summary>A node of an <see cref="EffectDagGraph"/>.</summary>
/// <param name="Kind">What the node gives.</param>
/// <param name="Effect">The effect or reference of the file; <see langword="null"/> for the shape as the input of the graph, and for a container.</param>
/// <param name="Container">The container of the file, for a node of one and for an effect that has one.</param>
/// <param name="IsSupported">Whether an effect stack has the node; the input of a blend or of a changed opacity cannot be drawn in one.</param>
internal sealed record EffectDagNode(EffectDagNodeKind Kind, DagEffect? Effect, EffectContainer? Container, bool IsSupported)
{
    /// <summary>Gets the nodes whose outputs the node takes, as places in <see cref="EffectDagGraph.Nodes"/>. A blend and a modulated opacity take what they change first and what their container gives second.</summary>
    internal IReadOnlyList<int> Inputs { get; init; } = [];
}

/// <summary>
/// The effects of an <c>a:effectDag</c> as a graph (T24.24.01, FR-SCN-183): nodes, what each of them takes, and the root, whose output is drawn.
/// </summary>
/// <remarks>
/// The children of a container of siblings all work on the input of the container; in a tree each child works on the output of the one before it. The input of the
/// outermost container is the shape. A child that is a source or a reference ignores its input (spec 10 section 6.13).
/// </remarks>
internal sealed class EffectDagGraph
{
    private readonly List<EffectDagNode> _nodes = [];
    private readonly Dictionary<string, int> _names = new(StringComparer.Ordinal);

    private EffectDagGraph()
    {
    }

    /// <summary>Gets the nodes. The first one is the shape, which is the input of the graph; the others follow in document order, a container after its children.</summary>
    internal IReadOnlyList<EffectDagNode> Nodes => _nodes;

    /// <summary>Gets the place of the node whose output is drawn.</summary>
    internal int Root { get; private set; }

    /// <summary>Gets a value indicating whether a node needs its own output, through a reference to a container around it or to one that refers back.</summary>
    internal bool HasCycle { get; private set; }

    /// <summary>Gets a value indicating whether a node is no part of an effect stack: an effect of another kind, or a reference to nothing.</summary>
    internal bool HasUnsupportedNodes { get; private set; }

    /// <summary>Makes the graph of the effects of a file.</summary>
    /// <param name="effects">The effects.</param>
    internal static EffectDagGraph Create(EffectDag effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        var graph = new EffectDagGraph();
        int shape = graph.Add(new EffectDagNode(EffectDagNodeKind.Source, null, null, true));
        graph.Root = graph.AddContainer(effects.Root, shape);
        graph.Link();

        // The reader left something out of a graph that is not complete.
        graph.HasUnsupportedNodes = !effects.IsComplete || graph._nodes.Exists(static node => !node.IsSupported);
        graph.HasCycle = graph.FindCycle();
        return graph;
    }

    private int Add(EffectDagNode node)
    {
        _nodes.Add(node);
        return _nodes.Count - 1;
    }

    // Containers nest at most 32 deep, which EffectContainer checks.
    private int AddContainer(EffectContainer container, int input)
    {
        bool isTree = container.Type == EffectContainerType.Tree;
        var outputs = new List<int>(container.Children.Count);
        int current = input;
        foreach (DagEffect child in container.Children)
        {
            int output = AddChild(child, current);
            outputs.Add(output);
            current = isTree ? output : input;
        }

        // A tree without children gives what it gets; siblings without children give nothing.
        int node = Add(new EffectDagNode(isTree ? EffectDagNodeKind.Tree : EffectDagNodeKind.Siblings, null, container, true) { Inputs = isTree ? [current] : outputs });
        if (container.Name is { Length: > 0 } name)
        {
            // Names are unique in a valid file; the first one counts.
            _ = _names.TryAdd(name, node);
        }

        return node;
    }

    private int AddChild(DagEffect child, int input)
    {
        return child switch
        {
            DagContainer nested => AddContainer(nested.Container, input),
            DagEffectReference { Reference: "fill" or "line" or "fillLine" or "children" } => Add(new EffectDagNode(EffectDagNodeKind.Source, child, null, true)),
            DagEffectReference => Add(new EffectDagNode(EffectDagNodeKind.Reference, child, null, true)),
            DagListEffect => Add(new EffectDagNode(EffectDagNodeKind.Effect, child, null, true) { Inputs = [input] }),
            DagBlend blend => AddWithContainer(child, blend.Container, input),
            DagImageEffect { Effect: AlphaModulateEffect modulate } => AddWithContainer(child, modulate.Container, input),
            _ => Add(new EffectDagNode(EffectDagNodeKind.Effect, child, null, false) { Inputs = [input] }),
        };
    }

    private int AddWithContainer(DagEffect effect, EffectContainer container, int input)
    {
        int inner = AddContainer(container, input);
        return Add(new EffectDagNode(EffectDagNodeKind.Effect, effect, container, false) { Inputs = [input, inner] });
    }

    // A reference can come before the container that it names.
    private void Link()
    {
        for (int i = 0; i < _nodes.Count; i++)
        {
            if (_nodes[i] is { Kind: EffectDagNodeKind.Reference, Effect: DagEffectReference { Reference: var name } } node)
            {
                _nodes[i] = name is not null && _names.TryGetValue(name, out int container) ? node with { Inputs = [container] } : node with { IsSupported = false };
            }
        }
    }

    private bool FindCycle()
    {
        // 0: not seen, 1: on the way from the start, 2: done. A stack of its own, because references can make long ways.
        byte[] states = new byte[_nodes.Count];
        var way = new Stack<(int Node, int Next)>();
        for (int start = 0; start < _nodes.Count; start++)
        {
            if (states[start] != 0)
            {
                continue;
            }

            states[start] = 1;
            way.Push((start, 0));
            while (way.TryPop(out (int Node, int Next) at))
            {
                IReadOnlyList<int> inputs = _nodes[at.Node].Inputs;
                if (at.Next == inputs.Count)
                {
                    states[at.Node] = 2;
                    continue;
                }

                way.Push((at.Node, at.Next + 1));
                int input = inputs[at.Next];
                if (states[input] == 1)
                {
                    return true;
                }

                if (states[input] == 0)
                {
                    states[input] = 1;
                    way.Push((input, 0));
                }
            }
        }

        return false;
    }
}
