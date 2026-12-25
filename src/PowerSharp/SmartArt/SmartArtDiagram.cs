// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>The diagram of a <see cref="SmartArtFrame"/> (<c>dgm:relIds</c>, spec 18 section 3.4).</summary>
public sealed partial class SmartArtDiagram : ModelNode
{
    private SmartArtDrawingState _drawingState = SmartArtDrawingState.Absent;
    private readonly Lock _drawingGate = new();
    private SmartArtDrawing? _drawing;

    // Reads the drawing part on first use; null when it was read or there is none.
    private Func<SmartArtDrawing?>? _readDrawing;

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
    public SmartArtDrawing? Drawing => Volatile.Read(ref _readDrawing) is null ? _drawing : ReadDrawing();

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

    // A drawing part that is read when somebody asks for the drawing (NFR-SMA-001).
    internal void LoadLater(Func<SmartArtDrawing?> readDrawing)
    {
        _readDrawing = readDrawing;
        _drawingState = SmartArtDrawingState.Fresh;
    }

    // The drawing without reading its part.
    internal SmartArtDrawing? DrawingIfRead => Volatile.Read(ref _readDrawing) is null ? _drawing : null;

    // The content of the drawing part. Reading it is no change of the diagram.
    internal void LoadDrawing(SmartArtDrawing drawing)
    {
        _drawing = Adopt(drawing);
    }

    // The shapes that show a data point, in z-order: those of the presentation points that presOf leads to (FR-SMA-029).
    internal IReadOnlyList<SmartArtDrawingShape> GetDrawingShapes(SmartArtPoint point)
    {
        return Drawing is { } drawing ? DrawingLinker.FindShapes(Data, drawing, point) : [];
    }

    // Derived from the change that calls it, which records itself; a transaction still restores it, so a change that is undone or redone must not derive it again.
    internal void MarkStale(SmartArtStaleReason reason)
    {
        ModelProperty.ThrowIfUndefined(reason, nameof(reason));
        if (PresentationVersion.Find(this) is { IsReplaying: true })
        {
            return;
        }

        if (reason is SmartArtStaleReason.NodeTree or SmartArtStaleReason.Text or SmartArtStaleReason.NodeFormatting or SmartArtStaleReason.Definition or SmartArtStaleReason.Reversal or SmartArtStaleReason.BranchStyle)
        {
            MarkPresentationStale();
        }

        // The file does not show these two in the parts of the diagram, so a save cannot find them by comparing.
        if (reason is SmartArtStaleReason.FrameSize or SmartArtStaleReason.ThemeFonts && !_isPlaceStale)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _isPlaceStale);
            _isPlaceStale = true;
        }

        if (_drawingState == SmartArtDrawingState.Fresh)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _drawingState);
            _drawingState = SmartArtDrawingState.Stale;
        }
    }

    /// <summary>Drops the cached drawing, which can show texts that the data does not hold any more. The next save writes the diagram without one, or with a new one that the layout service made.</summary>
    internal void RemoveDrawing()
    {
        // What was not read yet is read, so that no reader can bring it back, and the undo has something to restore.
        _ = Drawing;
        using var batch = ChangeBatch.Begin(this);
        _ = SetChild(ref _drawing, null);
        if (_drawingState != SmartArtDrawingState.Absent)
        {
            ModelJournal.FieldChanging(this, ref _drawingState);
            _drawingState = SmartArtDrawingState.Absent;
            OnChanged(ChangeKind.Property);
        }

        if (!_isPlaceStale)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _isPlaceStale);
            _isPlaceStale = true;
        }
    }

    internal SmartArtDiagram Copy(TextCloneMap? map = null)
    {
        // The copy can outlive the package, so what was not read yet is read now. That can also tell that the drawing is unreadable, which changes the state.
        SmartArtDrawing? drawing = Drawing;
        var copy = new SmartArtDiagram(Data.Copy(map))
        {
            _drawingState = _drawingState,
            _isPresentationStale = _isPresentationStale,
            _isPlaceStale = _isPlaceStale,
            Limits = Limits,
            Definitions = Definitions?.Detach(),
        };
        if (drawing is not null)
        {
            copy.LoadDrawing(drawing.Copy(map));
        }

        return copy;
    }

    private SmartArtDrawing? ReadDrawing()
    {
        lock (_drawingGate)
        {
            if (_readDrawing is { } read)
            {
                if (read() is { } drawing)
                {
                    LoadDrawing(drawing);
                }
                else
                {
                    _drawingState = SmartArtDrawingState.Absent;
                }

                Volatile.Write(ref _readDrawing, null);
            }

            return _drawing;
        }
    }
}
