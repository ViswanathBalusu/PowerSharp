// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>A node of a SmartArt diagram: one item of its content (spec 18 section 3.4, FR-SMA-022).</summary>
/// <remarks>
/// The object stays the same for the life of the node, wherever it moves in the tree. A node that was removed from its diagram has no parent, no
/// children and no shapes.
/// </remarks>
public sealed class SmartArtNode
{
    internal SmartArtNode(SmartArtPoint point)
    {
        Point = point;
    }

    /// <summary>Gets the model ID as written, an integer or a GUID.</summary>
    public string ModelId => Point.ModelId;

    /// <summary>Gets what the node is.</summary>
    public SmartArtNodeKind Kind => Point.Type switch
    {
        PointType.Document => SmartArtNodeKind.Document,
        PointType.Assistant => SmartArtNodeKind.Assistant,
        _ => SmartArtNodeKind.Node,
    };

    /// <summary>Gets a value indicating whether the node is an assistant.</summary>
    public bool IsAssistant => Kind == SmartArtNodeKind.Assistant;

    /// <summary>Gets the diagram of the node.</summary>
    /// <exception cref="InvalidOperationException">The node was removed from its diagram.</exception>
    public SmartArtDiagram Diagram => Point.FindAncestor<SmartArtDiagram>()
        ?? throw new InvalidOperationException("The node " + ModelId + " was removed from its diagram.");

    /// <summary>Gets the parent, or <see langword="null"/> for the document node.</summary>
    public SmartArtNode? ParentNode => Place?.Parent;

    /// <summary>Gets the children in sibling order, assistants included.</summary>
    public IReadOnlyList<SmartArtNode> Children => Place?.Children ?? [];

    /// <summary>Gets the depth: 0 for the document node, 1 for the top level.</summary>
    public int Level => Place?.Level ?? 0;

    /// <summary>Gets the zero-based position among the siblings.</summary>
    public int Position => Place?.Position ?? 0;

    internal SmartArtPoint Point { get; }

    private NodeTreeIndex.NodePlace? Place => Point.DataModel?.Tree.Find(this);

    /// <summary>
    /// Returns the shapes of the cached drawing that show the node, in z-order (FR-SMA-029). They may be out of date: see
    /// <see cref="SmartArtDiagram.DrawingState"/>.
    /// </summary>
    /// <returns>The shapes; empty when there is no drawing.</returns>
    public IReadOnlyList<SmartArtDrawingShape> GetDrawingShapes()
    {
        return Point.FindAncestor<SmartArtDiagram>()?.GetDrawingShapes(Point) ?? [];
    }
}
