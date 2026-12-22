// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>
/// Is told about the nodes that a clone of a shape is made of (spec 09 section 6.15, FR-SHP-253, T09.08.06). What a file format keeps beside the model, keyed by the node, does not travel with a clone by
/// itself: the owner of such a table registers a listener with <see cref="Presentation.RegisterShapeCloneListener"/> and copies its entries. It is the counterpart of <see cref="IShapeRemovalListener"/>.
/// </summary>
internal interface IShapeCloneListener
{
    /// <summary>
    /// Gets the relationship of the target page that leads where a relationship of the source page leads. It is asked before the model changes, for the preserved content and the content parts of the shape.
    /// </summary>
    /// <param name="source">The page of the original, or <see langword="null"/> when the original is in no tree.</param>
    /// <param name="target">The page that receives the clone; it may be the page of the original.</param>
    /// <param name="relationshipId">The relationship identifier in the part of the source page.</param>
    /// <returns>The identifier in the part of the target page, or <see langword="null"/> when the listener does not know it.</returns>
    string? MapRelationship(SlideBase? source, SlideBase? target, string relationshipId);

    /// <summary>
    /// Copies what is kept for a node to its clone. It is called once for every pair of nodes, a shape before the nodes inside it, when the clone is in its tree and has its ID; the payloads of the two nodes
    /// correspond by index.
    /// </summary>
    /// <param name="source">A node of the original: a shape, its formatting, or a node of its text or table.</param>
    /// <param name="clone">The node that was made from it.</param>
    void OnNodeCloned(ModelNode source, ModelNode clone);

    /// <summary>Is called once after the last node of a clone, so that a listener can let go of what it held between the calls.</summary>
    void OnCompleted()
    {
    }
}
