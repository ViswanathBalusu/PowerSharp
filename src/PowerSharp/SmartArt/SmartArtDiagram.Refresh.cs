// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.SmartArt;

/// <summary>Replaces the cached drawing with one of the layout service (FR-SMA-209, spec 18 section 6.9).</summary>
public sealed partial class SmartArtDiagram
{
    private bool _isPlaceStale;

    // Whether the frame has another size, or the theme other fonts, than the drawing was made for.
    internal bool IsPlaceStale => _isPlaceStale;

    /// <summary>
    /// Lays the diagram out now and keeps the result as its drawing, which is <see cref="SmartArtDrawingState.Fresh"/> afterwards. The presentation points are brought up to date first. The call records one change,
    /// also when the drawing was fresh.
    /// </summary>
    /// <param name="service">The layout service, for example that of <c>PowerSharp.Rendering</c>.</param>
    /// <param name="ct">Cancels the layout; nothing changes then.</param>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The frame of the diagram is not part of a presentation, or its layout definition cannot be evaluated (PS1805). The drawing stays as it is.
    /// </exception>
    public void RefreshDrawing(ISmartArtLayoutService service, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (Presentation is not { } presentation)
        {
            throw new InvalidOperationException("The diagram is not part of a presentation, whose theme and fonts its drawing needs. Add its frame to a slide first.");
        }

        bool isDone = TryRefreshDrawing(service, out IReadOnlyList<Diagnostic> diagnostics, ct);
        foreach (Diagnostic diagnostic in diagnostics)
        {
            presentation.EditDiagnostics?.Report(diagnostic);
        }

        if (!isDone)
        {
            throw new InvalidOperationException("The layout definition of the diagram could not be evaluated (PS1805), so it has no new drawing.");
        }
    }

    // False when the layout gives no drawing; then the diagram keeps the one that it has. The frame is part of a presentation.
    internal bool TryRefreshDrawing(ISmartArtLayoutService service, out IReadOnlyList<Diagnostic> diagnostics, CancellationToken ct)
    {
        diagnostics = [];
        if (Parent is not SmartArtFrame frame)
        {
            return false;
        }

        ct.ThrowIfCancellationRequested();

        // What an undo brings back is the drawing of the file, so it is read before it goes.
        _ = Drawing;
        using var batch = ChangeBatch.Begin(this);
        _ = RebuildPresentation(cancellationToken: ct);
        SmartArtLayoutResult result = service.Layout(frame, new SmartArtLayoutRequest(ProduceDrawing: true, ReportFit: false), ct);
        diagnostics = result.Diagnostics;
        if (IsFailure(result))
        {
            return false;
        }

        _ = SetChild(ref _drawing, result.Drawing);
        if (_isPlaceStale)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _isPlaceStale);
            _isPlaceStale = false;
        }

        if (_drawingState != SmartArtDrawingState.Fresh)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _drawingState);
            _drawingState = SmartArtDrawingState.Fresh;
        }

        return true;
    }

    // An empty drawing alone is no failure: a diagram without nodes has one.
    internal static bool IsFailure(SmartArtLayoutResult result)
    {
        return result.Drawing.Shapes.Count == 0 && result.Diagnostics.Any(static diagnostic => diagnostic.Code == DiagnosticDescriptors.LayoutDefinitionCouldNotBeEvaluated.Code);
    }
}
