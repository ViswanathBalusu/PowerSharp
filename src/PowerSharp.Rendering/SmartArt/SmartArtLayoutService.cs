// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>Lays out SmartArt diagrams (FR-SMA-150). It keeps no state between calls.</summary>
internal sealed class SmartArtLayoutService : ISmartArtLayoutService
{
    private readonly IFontProvider? _fonts;

    /// <summary>Creates the service.</summary>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="SharedFonts"/>), which are looked for at the first use.</param>
    internal SmartArtLayoutService(IFontProvider? fonts = null)
    {
        _fonts = fonts;
    }

    /// <inheritdoc/>
    public SmartArtLayoutResult Layout(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        var sink = new CollectingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);
        Size2D size = frame.GetLocalToSlideTransform().LocalSize;
        SmartArtLayoutEngine.Result result = SmartArtLayoutEngine.Run(frame.Diagram, size.Width, size.Height, () => _fonts ?? SharedFonts.Of(frame.Presentation), diagnostics, ct, request.Trace);
        _ = diagnostics.Complete();
        SmartArtLayoutTrace? trace = null;
        if (request.Trace)
        {
            // What was done in another way than the definition says is told by the diagnostics.
            IEnumerable<SmartArtTraceEntry> fallbacks = sink.Diagnostics.Select(static found =>
                new SmartArtTraceEntry(string.Empty, null, TraceStep.Fallback, string.Empty, found.Code + ": " + found.Message));
            trace = new SmartArtLayoutTrace([.. result.Trace, .. fallbacks], frame.Diagram.ExplainHiddenNodes(ct));
        }

        return new SmartArtLayoutResult(
            DrawingGenerator.Create(frame.Diagram, request.ProduceDrawing ? result.Shapes : []),
            request.ReportFit ? result.Fit : [],
            [.. sink.Diagnostics])
        {
            Trace = trace,
        };
    }
}
