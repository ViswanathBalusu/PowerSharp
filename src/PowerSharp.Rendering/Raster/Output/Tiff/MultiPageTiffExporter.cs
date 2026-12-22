// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Output.Tiff;

/// <summary>A page to write: its size and pixels, and its name.</summary>
internal readonly record struct TiffSourcePage(RenderedImage Image, string? Name);

/// <summary>Writes rendered pages as one TIFF file (spec 25 section 6.9, FR-RAS-325, FR-RAS-326, T25.07.06).</summary>
internal static class MultiPageTiffExporter
{
    /// <summary>Renders and writes the pages. An exception leaves the stream with an incomplete file.</summary>
    /// <param name="pageCount">The number of pages, at least 1.</param>
    /// <param name="maxDegreeOfParallelism">How many pages are rendered ahead, or <see langword="null"/> for the default.</param>
    /// <param name="render">Renders a page, possibly on another thread.</param>
    /// <param name="options">The options that the pages are rendered with.</param>
    /// <param name="output">The stream, which stays open.</param>
    /// <param name="ct">The token that stops the export.</param>
    internal static void Write(int pageCount, int? maxDegreeOfParallelism, Func<int, TiffSourcePage> render, RasterOptions options, Stream output, CancellationToken ct)
    {
        using var writer = new TiffWriter(output);
        PageScheduler.Run(
            pageCount,
            maxDegreeOfParallelism,
            render,
            (_, page) =>
            {
                using (page.Image)
                {
                    Add(writer, page, options, ct);
                }
            },
            static page => page.Image.Dispose(),
            ct);
        writer.Complete();
    }

    private static void Add(TiffWriter writer, TiffSourcePage page, RasterOptions options, CancellationToken ct)
    {
        RenderedImage image = page.Image;
        TiffEncoderOptions encoder = TiffPageEncoder.CreateOptions(new ConvertedPixels(image.Pixels, image.Palette), image.Format, image.Dpi, options);
        writer.AddPage(image.Pixels, encoder, new TiffPageInfo(page.Name), ct);
    }
}
