

using System;

namespace PowerSharp.SmartArt;

/// <summary>The diagram of a <see cref="SmartArtFrame"/> (<c>dgm:relIds</c>, spec 18 section 3.4).</summary>
public sealed class SmartArtDiagram : ModelNode
{
    private SmartArtDrawingState _drawingState = SmartArtDrawingState.Absent;

    internal SmartArtDiagram()
    {
    }

    /// <summary>Gets whether the cached drawing is current, stale or absent (FR-SMA-006).</summary>
    public SmartArtDrawingState DrawingState => _drawingState;

    internal PreservedPayload? DataPart { get; private set; }

    internal PreservedPayload? LayoutPart { get; private set; }

    internal PreservedPayload? QuickStylePart { get; private set; }

    internal PreservedPayload? ColorsPart { get; private set; }

    internal PreservedPayload? DrawingPart { get; private set; }

    // What the reader found. A diagram with a drawing part is fresh, one without has none.
    internal void Load(PreservedPayload data, PreservedPayload layout, PreservedPayload quickStyle, PreservedPayload colors, PreservedPayload? drawing)
    {
        DataPart = data;
        LayoutPart = layout;
        QuickStylePart = quickStyle;
        ColorsPart = colors;
        DrawingPart = drawing;
        _drawingState = drawing is null ? SmartArtDrawingState.Absent : SmartArtDrawingState.Fresh;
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

    internal SmartArtDiagram Copy(Func<PreservedPayload, PreservedPayload> remap)
    {
        return new SmartArtDiagram
        {
            _drawingState = _drawingState,
            DataPart = Remap(DataPart),
            LayoutPart = Remap(LayoutPart),
            QuickStylePart = Remap(QuickStylePart),
            ColorsPart = Remap(ColorsPart),
            DrawingPart = Remap(DrawingPart),
        };

        PreservedPayload? Remap(PreservedPayload? payload)
        {
            return payload is null ? null : remap(payload);
        }
    }
}
