// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Makes pictures of single charts (T17.23.01, spec 17 section 3.3): for the fallback pictures of a save, and for programs that show a chart without its slide. The
/// chart is laid out and drawn as on its slide, without its surroundings.
/// </summary>
/// <remarks>
/// The same version of the presentation, request and fonts give the same bytes. A service can be used by several threads. EMF and SVG need the package
/// PowerSharp.Export.Svg: <c>new ChartSnapshotService().WithVectorFormats()</c>.
/// </remarks>
/// <example>
/// <code>ChartSnapshot picture = new ChartSnapshotService().Render(frame, new ChartSnapshotRequest(Dpi: 144));
/// File.WriteAllBytes("chart.png", picture.Bytes.ToArray());</code>
/// </example>
public sealed class ChartSnapshotService : IChartSnapshotService
{
    private readonly IFontProvider? _fonts;
    private readonly Func<ChartFrame, ChartSnapshotRequest, CancellationToken, byte[]>? _vectors;

    /// <summary>Initializes the service with the fonts that each presentation was loaded with (<see cref="LoadOptions.Fonts"/>), by default those of the system.</summary>
    public ChartSnapshotService()
    {
    }

    internal ChartSnapshotService(IFontProvider? fonts, Func<ChartFrame, ChartSnapshotRequest, CancellationToken, byte[]>? vectors = null)
    {
        _fonts = fonts;
        _vectors = vectors;
    }

    /// <summary>Gets the same service with a writer of vector pictures.</summary>
    internal ChartSnapshotService With(Func<ChartFrame, ChartSnapshotRequest, CancellationToken, byte[]> vectors)
    {
        return new ChartSnapshotService(_fonts, vectors);
    }

    /// <summary>Makes a picture of a chart.</summary>
    /// <param name="frame">The frame of the chart, on a slide, layout or master of a presentation.</param>
    /// <param name="request">What to make, or <see langword="null"/> for a PNG picture with 192 pixels per inch.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The picture. It is as large as the frame; a rotation of the frame, which PowerPoint ignores, has no effect.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The frame is in no presentation or has no area.</exception>
    /// <exception cref="NotSupportedException">The format is a vector format, and the service has no writer for it.</exception>
    /// <exception cref="ResourceLimitExceededException">The chart has more content than the limits of the request, or the picture too many pixels.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public ChartSnapshot Render(ChartFrame frame, ChartSnapshotRequest? request = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        request ??= new ChartSnapshotRequest();
        if (request.Format != ChartSnapshotFormat.Png && _vectors is null)
        {
            throw new NotSupportedException("EMF and SVG pictures need the package PowerSharp.Export.Svg: use new ChartSnapshotService().WithVectorFormats().");
        }

        return ChartSnapshotRenderer.Render(frame, request, _fonts, _vectors, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>The picture is transparent where the chart draws nothing, because the slide shows through there. It is empty also for a chart with more content than the limits.</remarks>
    ReadOnlyMemory<byte> IChartSnapshotService.RenderPicture(ChartFrame frame, int dotsPerInch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var request = new ChartSnapshotRequest(Dpi: dotsPerInch, TransparentBackground: true);
        if (!ChartSnapshotRenderer.CanRender(frame, cancellationToken))
        {
            return default;
        }

        try
        {
            return Render(frame, request, cancellationToken).Bytes;
        }
        catch (ResourceLimitExceededException)
        {
            return default;
        }
    }
}
