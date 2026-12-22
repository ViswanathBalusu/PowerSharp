// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.SmartArt;

/// <summary>Editing of the children of a node (spec 18 section 6.2).</summary>
public sealed partial class SmartArtNode
{
    /// <summary>Adds a node at the end of the children (FR-SMA-040). The call records one change and makes the cached drawing stale.</summary>
    /// <param name="text">The text, or <see langword="null"/> for a node without text. A line break starts a new paragraph.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentException"><paramref name="text"/> holds a character that XML 1.0 does not allow or an unpaired surrogate; nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The node was removed from its diagram, or the frame of the diagram is not part of a presentation.</exception>
    public SmartArtNode AddChild(string? text = null)
    {
        return InsertChild(Children.Count, text);
    }

    /// <summary>Inserts a node into the children (FR-SMA-040). The call records one change and makes the cached drawing stale.</summary>
    /// <param name="position">The zero-based position of the new node, from 0 to the number of <see cref="Children"/>.</param>
    /// <param name="text">The text, or <see langword="null"/> for a node without text. A line break starts a new paragraph.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentException"><paramref name="text"/> holds a character that XML 1.0 does not allow or an unpaired surrogate; nothing changes.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside its range; nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The node was removed from its diagram, or the frame of the diagram is not part of a presentation.</exception>
    public SmartArtNode InsertChild(int position, string? text = null)
    {
        return NodeFactory.Insert(Diagram, this, position, text);
    }

    /// <summary>Removes the node (FR-SMA-042, FR-SMA-043). The call records one change and makes the cached drawing stale.</summary>
    /// <param name="removal">What happens to the children.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="removal"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">The node is the document node or was removed from its diagram.</exception>
    public void Remove(NodeRemoval removal = NodeRemoval.DeleteSubtree)
    {
        NodeEditor.Remove(Diagram, this, removal);
    }

    /// <summary>Moves the node with its subtree (FR-SMA-044). Keys and model IDs do not change.</summary>
    /// <param name="newParent">The new parent, or <see langword="null"/> for the top level.</param>
    /// <param name="position">The zero-based position that the node has afterwards among the children of the new parent.</param>
    /// <exception cref="ArgumentException"><paramref name="newParent"/> is not a node of the same diagram.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside its range; nothing changes.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="newParent"/> is the node or one of its descendants, or the node is the document node or was removed.</exception>
    public void MoveTo(SmartArtNode? newParent, int position)
    {
        NodeEditor.Move(Diagram, this, newParent, position);
    }

    /// <summary>Swaps the node with its previous sibling (FR-SMA-045).</summary>
    /// <returns><see langword="false"/> when the node is the first one, which changes nothing.</returns>
    /// <exception cref="InvalidOperationException">The node is the document node or was removed from its diagram.</exception>
    public bool MoveUp()
    {
        return Shift(-1);
    }

    /// <summary>Swaps the node with its next sibling (FR-SMA-045).</summary>
    /// <returns><see langword="false"/> when the node is the last one, which changes nothing.</returns>
    /// <exception cref="InvalidOperationException">The node is the document node or was removed from its diagram.</exception>
    public bool MoveDown()
    {
        return Shift(1);
    }

    /// <summary>
    /// Moves the node up one level, directly after its parent; the siblings that followed it become its last children (FR-SMA-046, spec 18
    /// section 6.2).
    /// </summary>
    /// <exception cref="InvalidOperationException">The node is on the top level, is the document node or was removed from its diagram.</exception>
    public void Promote()
    {
        NodeEditor.Promote(Diagram, this);
    }

    /// <summary>Makes the node, with its subtree, the last child of its previous sibling (FR-SMA-047).</summary>
    /// <exception cref="InvalidOperationException">The node has no previous sibling, is the document node or was removed from its diagram.</exception>
    public void Demote()
    {
        NodeEditor.Demote(Diagram, this);
    }

    private bool Shift(int by)
    {
        SmartArtDiagram diagram = Diagram;
        SmartArtNode parent = ParentNode ?? throw new InvalidOperationException("The node " + ModelId + " has no siblings: it is the document node or is not in the node tree.");
        int position = Position + by;
        if (position < 0 || position >= parent.Children.Count)
        {
            return false;
        }

        NodeEditor.Move(diagram, this, parent, position);
        return true;
    }
}
