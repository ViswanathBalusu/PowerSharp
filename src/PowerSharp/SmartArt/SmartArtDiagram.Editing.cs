// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.SmartArt;

/// <summary>Editing of the top level of the node tree (spec 18 section 6.2).</summary>
public sealed partial class SmartArtDiagram
{
    /// <summary>Adds a node at the end of the top level (FR-SMA-040). The call records one change and makes the cached drawing stale.</summary>
    /// <param name="text">The text, or <see langword="null"/> for a node without text. A line break starts a new paragraph.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentException"><paramref name="text"/> holds a character that XML 1.0 does not allow or an unpaired surrogate; nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The diagram has no document point, or its frame is not part of a presentation.</exception>
    public SmartArtNode AddNode(string? text = null)
    {
        return InsertNode(Nodes.Count, text);
    }

    /// <summary>Inserts a node into the top level (FR-SMA-040). The call records one change and makes the cached drawing stale.</summary>
    /// <param name="position">The zero-based position of the new node, from 0 to the number of <see cref="Nodes"/>.</param>
    /// <param name="text">The text, or <see langword="null"/> for a node without text. A line break starts a new paragraph.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentException"><paramref name="text"/> holds a character that XML 1.0 does not allow or an unpaired surrogate; nothing changes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside its range; nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The diagram has no document point, or its frame is not part of a presentation.</exception>
    public SmartArtNode InsertNode(int position, string? text = null)
    {
        return NodeFactory.Insert(this, Document, position, text);
    }

    /// <summary>Removes a node of the diagram, as <see cref="SmartArtNode.Remove"/> does (FR-SMA-042, FR-SMA-043).</summary>
    /// <param name="node">The node.</param>
    /// <param name="removal">What happens to the children.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="removal"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">The node is the document node or is not a node of this diagram.</exception>
    public void RemoveNode(SmartArtNode node, NodeRemoval removal = NodeRemoval.DeleteSubtree)
    {
        ArgumentNullException.ThrowIfNull(node);
        NodeEditor.Remove(this, node, removal);
    }
}
