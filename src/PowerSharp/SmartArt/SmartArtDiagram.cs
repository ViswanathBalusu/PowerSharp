// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>The diagram of a <see cref="SmartArtFrame"/> (<c>dgm:relIds</c>, spec 18 section 3.4).</summary>
public sealed class SmartArtDiagram : ModelNode
{
    private SmartArtDrawingState _drawingState = SmartArtDrawingState.Absent;
    private SmartArtDrawing? _drawing;

    internal SmartArtDiagram()
        : this(new SmartArtDataModel())
    {
    }

    private SmartArtDiagram(SmartArtDataModel data)
    {
        Data = Adopt(data);
    }

    /// <summary>Gets whether the cached drawing is current, stale or absent (FR-SMA-006).</summary>
    public SmartArtDrawingState DrawingState => _drawingState;

    /// <summary>Gets the document node, the root of the node tree; it stands for the diagram and cannot be removed.</summary>
    /// <exception cref="InvalidOperationException">The data model has no document point.</exception>
    public SmartArtNode Document => Data.Tree.Document ?? throw new InvalidOperationException("The data model of the diagram has no document point.");

    /// <summary>Gets the nodes of the top level in sibling order.</summary>
    public IReadOnlyList<SmartArtNode> Nodes => Data.Tree.Document?.Children ?? [];

    /// <summary>Gets the formatting of the whole diagram (FR-SMA-005).</summary>
    public SmartArtBackground Background => Data.Background;

    /// <summary>Gets the cached drawing, or <see langword="null"/> when there is none or it was not read.</summary>
    public SmartArtDrawing? Drawing => _drawing;

    /// <summary>Gets the raw points and connections (FR-SMA-020).</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public SmartArtDataModel Data { get; }

    /// <summary>Returns every node, assistants included, a parent before its children and siblings in order, without <see cref="Document"/> (FR-SMA-023).</summary>
    /// <returns>The nodes.</returns>
    public IReadOnlyList<SmartArtNode> GetAllNodes()
    {
        return Data.Tree.All;
    }

    /// <summary>Returns the node with a key.</summary>
    /// <param name="key">The key (<see cref="SmartArtNode.Key"/>).</param>
    /// <returns>The node, or <see langword="null"/> when there is none. The document node has no key.</returns>
    public SmartArtNode? FindNode(SmartArtNodeKey key)
    {
        return Data.FindNode(key);
    }

    /// <summary>Returns the node with a model ID, the document node included.</summary>
    /// <param name="modelId">The model ID, compared without regard to case.</param>
    /// <returns>The node, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelId"/> is <see langword="null"/>.</exception>
    public SmartArtNode? FindNodeByModelId(string modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        return Data.FindNode(modelId);
    }

    // What the reader found. A diagram with a drawing is fresh, one without has none.
    internal void Load(SmartArtDrawing? drawing)
    {
        if (drawing is not null)
        {
            LoadDrawing(drawing);
        }

        _drawingState = drawing is null ? SmartArtDrawingState.Absent : SmartArtDrawingState.Fresh;
    }

    // The content of the drawing part. Reading it is no change of the diagram.
    internal void LoadDrawing(SmartArtDrawing drawing)
    {
        _drawing = Adopt(drawing);
    }

    // The shapes that show a data point, in z-order: those of the presentation points that presOf leads to (FR-SMA-029).
    internal IReadOnlyList<SmartArtDrawingShape> GetDrawingShapes(SmartArtPoint point)
    {
        return _drawing is null
            ? []
            : _drawing.FindShapes(Data.GetConnectionsFrom(point.ModelId)
                .Where(static connection => connection.Type == ConnectionType.PresentationOf)
                .Select(static connection => connection.DestinationId));
    }

    // Derived from the change that calls it, which records itself; a transaction still restores it.
    internal void MarkStale(SmartArtStaleReason reason)
    {
        ModelProperty.ThrowIfUndefined(reason, nameof(reason));
        if (_drawingState == SmartArtDrawingState.Fresh)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _drawingState);
            _drawingState = SmartArtDrawingState.Stale;
        }
    }

    internal SmartArtDiagram Copy(TextCloneMap? map = null)
    {
        var copy = new SmartArtDiagram(Data.Copy(map))
        {
            _drawingState = _drawingState,
        };
        if (_drawing is not null)
        {
            copy.LoadDrawing(_drawing.Copy(map));
        }

        return copy;
    }
}
