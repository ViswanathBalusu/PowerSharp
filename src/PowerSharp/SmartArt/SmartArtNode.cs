// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>A node of a SmartArt diagram: one item of its content (spec 18 section 3.4, FR-SMA-022).</summary>
/// <remarks>
/// The object stays the same for the life of the node, wherever it moves in the tree. A node that was removed from its diagram has no parent, no
/// children and no shapes.
/// </remarks>
public sealed partial class SmartArtNode
{
    internal SmartArtNode(SmartArtPoint point)
    {
        Point = point;
    }

    /// <summary>Gets the model ID as written, an integer or a GUID.</summary>
    public string ModelId => Point.ModelId;

    /// <summary>Gets the key that names the node in its diagram.</summary>
    /// <exception cref="InvalidOperationException">The node is the document node, which is addressed by its frame, or was removed from its diagram.</exception>
    public SmartArtNodeKey Key => Point.DataModel?.FindKey(this)
        ?? throw new InvalidOperationException("The node " + ModelId + " has no key: it is the document node or was removed from its diagram.");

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

    /// <summary>Gets the text; an empty body when the file has none. Changing it adds the text to the node (FR-SMA-024).</summary>
    public TextBody Text => Point.TextOrEmpty;

    /// <summary>
    /// Gets a value indicating whether the layout shows no text of the node, as below the last level that a layout has (FR-SMA-137). A hidden node keeps its
    /// text and formats, and another layout can show it. After a change the first call builds the presentation points again without storing them.
    /// </summary>
    /// <remarks>The document node and a node that was removed from its diagram are not hidden.</remarks>
    public bool IsHidden => Place is { Parent: not null } && Point.DataModel is { } data && Point.FindAncestor<SmartArtDiagram>() is { } diagram && !data.IsShown(Point, diagram);

    /// <summary>
    /// Gets the picture that the layout shows for the node, or <see langword="null"/> when it shows none or its picture shape is empty
    /// (FR-SMA-030).
    /// </summary>
    public SmartArtNodePicture? Picture => Point.DataModel?.FindPicture(Point);

    /// <summary>Gets the transition to the parent, or <see langword="null"/> when the file has none, as for the document node.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public SmartArtTransition? ParentTransition => Place?.Connection?.ParentTransition?.Transition;

    /// <summary>Gets the transition to the next sibling, or <see langword="null"/> when the file has none, as for the document node.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public SmartArtTransition? SiblingTransition => Place?.Connection?.SiblingTransition?.Transition;

    internal SmartArtPoint Point { get; }

    private NodeTreeIndex.NodePlace? Place => Point.DataModel?.Tree.Find(this);

    /// <summary>Gets the formatting overrides of the node on its presentation points.</summary>
    public SmartArtNodeFormat Format => new(this);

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
