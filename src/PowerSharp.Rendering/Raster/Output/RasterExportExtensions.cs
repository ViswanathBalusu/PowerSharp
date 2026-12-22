// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Raster.Output;

namespace PowerSharp.Rendering.Raster;

/// <summary>Saves the slides of a presentation as pictures.</summary>
public static class RasterExportExtensions
{
    /// <summary>Saves every slide as an image file, in slide order (FR-RAS-327).</summary>
    /// <remarks>
    /// Hidden slides are left out unless <see cref="RenderOptions.IncludeHiddenSlides"/> is set. Up to
    /// <see cref="RenderOptions.MaxDegreeOfParallelism"/> slides are rendered ahead, while the streams are asked for and written one after the
    /// other on the calling thread.
    /// </remarks>
    /// <param name="presentation">The presentation. It must not change during the call.</param>
    /// <param name="output">Gives the stream for a page. The stream is written and flushed and stays open: it belongs to the caller.</param>
    /// <param name="options">The size, format and colours of the images, or <see langword="null"/> for PNG files at 96 dots per inch.</param>
    /// <param name="render">How the pages are built, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that stops the export between pages and between the commands of a page.</param>
    /// <example>
    /// <code>presentation.SaveAsImages(page => File.Create($"slide{page.Index + 1}.png"));</code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="FeatureNotSupportedException">The file format cannot be written yet; nothing was rendered.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed during the call, or <paramref name="output"/> gave no stream.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static void SaveAsImages(this Presentation presentation, Func<PageRef, Stream> output, RasterOptions? options = null, RenderOptions? render = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        RasterOptions raster = options ?? new RasterOptions();
        raster.Validate();
        ct.ThrowIfCancellationRequested();
        RenderOptions scene = render ?? new RenderOptions();
        if (RasterSimulation.RequiresGrayscaleScene(raster))
        {
            scene = scene with { ColorMode = OutputColorMode.Grayscale };
        }

        using var session = RenderSession.Create(presentation, scene);
        RasterBackendOptions given = raster.BackendOptions ?? RasterBackendOptions.Default;
        RasterBackendOptions backend = given with
        {
            ImageMaterializer = given.ImageMaterializer ?? session.ImageMaterializer,
            Diagnostics = given.Diagnostics ?? scene.Diagnostics,
        };
        raster = raster with { BackendOptions = backend };
        var diagnostics = new DiagnosticsReporter(backend.Diagnostics ?? DiagnosticsSinks.Null);
        Output.Encoding.RasterEncoder.RequireSupported(raster.Format, diagnostics);
        using IRasterEngine engine = RasterBackendSelector.Select(raster, diagnostics);
        IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides);
        PageScheduler.Run(
            pages.Count,
            scene.MaxDegreeOfParallelism,
            index => RasterPipeline.Render(session.BuildPage(pages[index], ct).DisplayList, raster, engine, backend, session.PresentationVersion, ct),
            (index, image) =>
            {
                using (image)
                {
                    Stream stream = output(pages[index])
                        ?? throw new InvalidOperationException(FormattableString.Invariant($"No stream was given for page {pages[index].Index}."));
                    image.Save(stream, raster.Format);
                    stream.Flush();
                }
            },
            static image => image.Dispose(),
            ct);
    }
}
