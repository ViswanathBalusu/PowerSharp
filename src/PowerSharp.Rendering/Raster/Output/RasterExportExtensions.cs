// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Rendering.Raster.Output.Tiff;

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
        using var export = new Export(presentation, raster, render ?? new RenderOptions());
        IReadOnlyList<PageRef> pages = export.Session.GetPages(PageSelection.AllSlides);
        PageScheduler.Run(
            pages.Count,
            export.Session.Options.MaxDegreeOfParallelism,
            index => export.Render(pages[index], ct),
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

    /// <summary>Saves pages of the presentation as one TIFF file with a page for each of them (FR-RAS-325, FR-RAS-326).</summary>
    /// <remarks>
    /// Up to <see cref="RenderOptions.MaxDegreeOfParallelism"/> pages are rendered ahead and no more are held in memory. Each page keeps its
    /// own size and resolution. An exception leaves an incomplete file in the stream.
    /// </remarks>
    /// <param name="presentation">The presentation. It must not change during the call.</param>
    /// <param name="output">The stream, which is flushed and stays open. When it cannot seek, the file is built in memory.</param>
    /// <param name="options">The size, colours and compression, or <see langword="null"/> for 24-bit pages with LZW at 96 dots per inch.</param>
    /// <param name="pages">The slides, or <see langword="null"/> for all. Hidden slides need <see cref="PageSelection.IncludeHidden"/> or <see cref="RenderOptions.IncludeHiddenSlides"/>.</param>
    /// <param name="ct">The token that stops the export between pages and between the commands of a page.</param>
    /// <example>
    /// <code>presentation.SaveAsTiff(stream, new TiffOptions { Compression = TiffOutputCompression.CcittGroup4 });</code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid, or the stream cannot be written.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pages"/> names a slide that does not exist.</exception>
    /// <exception cref="InvalidOperationException">The selection has no page, or the presentation changed during the call.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static void SaveAsTiff(this Presentation presentation, Stream output, TiffOptions? options = null, PageSelection? pages = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        TiffOptions tiff = options ?? new TiffOptions();
        var raster = tiff.ToRasterOptions();
        ct.ThrowIfCancellationRequested();
        using var export = new Export(presentation, raster, tiff.Render);
        IReadOnlyList<PageRef> selected = export.Session.GetPages(pages ?? PageSelection.AllSlides);
        if (selected.Count == 0)
        {
            throw new InvalidOperationException("The selection has no page, and a TIFF file needs one.");
        }

        string?[] names = new string?[selected.Count];
        for (int i = 0; tiff.WritePageNames && i < names.Length; i++)
        {
            names[i] = TiffPageEncoder.PageName((selected[i].Source.Resolve(presentation).Node as SlideBase)?.GetTitle());
        }

        MultiPageTiffExporter.Write(
            selected.Count,
            tiff.Render.MaxDegreeOfParallelism,
            index => new TiffSourcePage(export.Render(selected[index], ct), names[index]),
            raster,
            output,
            ct);
    }

    // What both exports share: the session that builds the pages and the engine that draws them.
    private sealed class Export : IDisposable
    {
        private readonly RasterOptions _raster;
        private readonly RasterBackendOptions _backend;
        private readonly IRasterEngine _engine;

        internal Export(Presentation presentation, RasterOptions raster, RenderOptions scene)
        {
            if (RasterSimulation.RequiresGrayscaleScene(raster))
            {
                scene = scene with { ColorMode = OutputColorMode.Grayscale };
            }

            RasterBackendOptions given = raster.BackendOptions ?? RasterBackendOptions.Default;
            var diagnostics = new DiagnosticsReporter(given.Diagnostics ?? scene.Diagnostics ?? DiagnosticsSinks.Null);
            RasterEncoder.RequireSupported(raster.Format, diagnostics);
            Session = RenderSession.Create(presentation, scene);
            try
            {
                _backend = given with
                {
                    ImageMaterializer = given.ImageMaterializer ?? Session.ImageMaterializer,
                    Diagnostics = given.Diagnostics ?? scene.Diagnostics,
                };
                _raster = raster with { BackendOptions = _backend };
                _engine = RasterBackendSelector.Select(_raster, diagnostics);
            }
            catch
            {
                Session.Dispose();
                throw;
            }
        }

        internal RenderSession Session { get; }

        public void Dispose()
        {
            _engine.Dispose();
            Session.Dispose();
        }

        internal RenderedImage Render(PageRef page, CancellationToken ct)
        {
            return RasterPipeline.Render(Session.BuildPage(page, ct).DisplayList, _raster, _engine, _backend, Session.PresentationVersion, ct);
        }
    }
}
