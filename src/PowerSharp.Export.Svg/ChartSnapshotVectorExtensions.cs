// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Export.Svg;

/// <summary>Adds the EMF and SVG formats to the service that makes pictures of charts (T17.23.03, SR-CHR-061, SR-CHR-062).</summary>
public static class ChartSnapshotVectorExtensions
{
    /// <summary>Gets a service that makes EMF and SVG pictures too.</summary>
    /// <param name="service">The service.</param>
    /// <returns>The new service. Its EMF and SVG pictures use the fonts of the request, or else those of the system.</returns>
    /// <remarks>The picture frame of an EMF picture and the <c>viewBox</c> of an SVG picture, in points, are as large as the frame of the chart. Text is written as the options of the two exports say by default.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is <see langword="null"/>.</exception>
    /// <example>
    /// <code>ChartSnapshotService service = new ChartSnapshotService().WithVectorFormats();
    /// ChartSnapshot picture = service.Render(frame, new ChartSnapshotRequest(ChartSnapshotFormat.Svg));</code>
    /// </example>
    public static ChartSnapshotService WithVectorFormats(this ChartSnapshotService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        return service.With(Write);
    }

    private static byte[] Write(ChartFrame frame, ChartSnapshotRequest request, CancellationToken ct)
    {
        var shape = new SvgShapeExportOptions(UseFrameSize: true, UseFrameRotation: false);
        var rendering = new RenderOptions { Fonts = request.Fonts ?? FontOptions.Default, ChartLimits = request.Limits };
        using var output = new MemoryStream();
        if (request.Format == ChartSnapshotFormat.Emf)
        {
            _ = frame.SaveAsEmf(output, new EmfExportOptions { ShapeExport = shape, Rendering = rendering }, ct);
        }
        else
        {
            _ = frame.SaveAsSvg(output, new SvgExportOptions { ShapeExport = shape, Rendering = rendering }, ct);
        }

        return output.ToArray();
    }
}
