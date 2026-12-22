// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>
/// The transition between two nodes, which a layout can draw as an arrow or a line (spec 18 section 3.4, FR-SMA-028): the one from a node to its
/// parent (<c>parTrans</c>) or to its next sibling (<c>sibTrans</c>).
/// </summary>
/// <remarks>The object stays the same for the life of the transition.</remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class SmartArtTransition
{
    private readonly SmartArtPoint _point;

    internal SmartArtTransition(SmartArtPoint point)
    {
        _point = point;
    }

    /// <summary>Gets the model ID as written, an integer or a GUID.</summary>
    public string ModelId => _point.ModelId;

    /// <summary>Gets the text; an empty body when there is none. Changing it adds the text to the diagram.</summary>
    public TextBody Text => _point.TextOrEmpty;

    /// <summary>Gets the shape properties of the point (<c>dgm:spPr</c>), or <see langword="null"/> when the element is absent. What a layout draws for the transition is formatted on its presentation points.</summary>
    public SmartArtShapeProperties? ShapeProperties => _point.ShapeProperties;

    /// <summary>Returns the shapes of the cached drawing that show the transition, in z-order.</summary>
    /// <returns>The shapes; empty when there is no drawing.</returns>
    public IReadOnlyList<SmartArtDrawingShape> GetDrawingShapes()
    {
        return _point.FindAncestor<SmartArtDiagram>()?.GetDrawingShapes(_point) ?? [];
    }
}
