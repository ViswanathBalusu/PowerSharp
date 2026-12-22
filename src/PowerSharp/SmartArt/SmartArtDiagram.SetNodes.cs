// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>Replacement of the whole node tree (FR-SMA-052, spec 18 section 6.2).</summary>
public sealed partial class SmartArtDiagram
{
    /// <summary>
    /// Replaces the node tree. A node named by <see cref="SmartArtNodeSpec.Key"/> is used again, wherever it stood: it keeps its model ID and formats, and its text
    /// when the given one is <see langword="null"/>. The others are created, and the nodes that are not used again are removed. The call records one change and
    /// makes the cached drawing stale.
    /// </summary>
    /// <param name="nodes">The nodes of the top level; an empty list removes every node.</param>
    /// <exception cref="ArgumentNullException"><paramref name="nodes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A node is <see langword="null"/>, a key is there twice or names no node of the diagram, a text holds a character that XML 1.0 does not allow, or there are
    /// more nodes than a diagram may have; nothing changes.
    /// </exception>
    /// <exception cref="InvalidOperationException">The diagram has no document point, or its frame is not part of a presentation.</exception>
    public void SetNodes(IReadOnlyList<SmartArtNodeSpec> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var plan = new List<NodeEditor.PlannedNode>();
        var used = new HashSet<SmartArtNode>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(int Parent, IReadOnlyList<SmartArtNodeSpec> Specs, int Index)>();
        pending.Push((-1, nodes, 0));
        while (pending.TryPop(out (int Parent, IReadOnlyList<SmartArtNodeSpec> Specs, int Index) level))
        {
            if (level.Index == level.Specs.Count)
            {
                continue;
            }

            pending.Push((level.Parent, level.Specs, level.Index + 1));
            SmartArtNodeSpec spec = level.Specs[level.Index] ?? throw new ArgumentException("A node must not be null.", nameof(nodes));

            // Also the end of a list that holds itself.
            if (plan.Count == Limits.MaxSmartArtNodes)
            {
                throw new ArgumentException(FormattableString.Invariant($"A diagram can have at most {Limits.MaxSmartArtNodes} nodes."), nameof(nodes));
            }

            SmartArtNode? existing = null;
            if (spec.Key is { } key)
            {
                existing = FindNode(key) ?? throw new ArgumentException("The diagram has no node with the key " + key + ".", nameof(nodes));
                if (!used.Add(existing))
                {
                    throw new ArgumentException("The key " + key + " is given twice.", nameof(nodes));
                }
            }

            // Refuses a bad text before anything changes.
            _ = NodeFactory.CreateText(spec.Text);
            plan.Add(new NodeEditor.PlannedNode(level.Parent, spec.Text, spec.IsAssistant, existing));
            if (spec.Children is { Count: > 0 } children)
            {
                pending.Push((plan.Count - 1, children, 0));
            }
        }

        NodeEditor.Replace(this, plan);
    }
}
