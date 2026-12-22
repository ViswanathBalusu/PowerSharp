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
/// <remarks>
/// The shapes of the drawing have their place, geometry and font sizes. Colors, line styles, effects and pictures follow with the drawing generator (T18.22.01).
/// </remarks>
internal sealed class SmartArtLayoutService : ISmartArtLayoutService
{
    private readonly IFontProvider? _fonts;

    /// <summary>Creates the service.</summary>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those of <see cref="SharedFonts"/>, which are looked for at the first use.</param>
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
        SmartArtLayoutEngine.Result result = SmartArtLayoutEngine.Run(frame.Diagram, size.Width, size.Height, () => _fonts ?? SharedFonts.Provider, diagnostics, ct);
        _ = diagnostics.Complete();
        return new SmartArtLayoutResult(
            new SmartArtDrawing(request.ProduceDrawing ? result.Shapes.Select(DrawingShapeWriter.Create) : []),
            request.ReportFit ? result.Fit : [],
            [.. sink.Diagnostics]);
    }
}
