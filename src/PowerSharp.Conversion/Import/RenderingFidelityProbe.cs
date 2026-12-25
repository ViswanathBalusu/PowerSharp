// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Conversion;

/// <summary>
/// Compares imported slides with their pages for <see cref="ImportedUnitReport.FidelityScore"/> (T31.20.04, spec 31 FR-IMP-282): it draws the slide with the renderer of PowerSharp and
/// computes the structural similarity (SSIM) of the two pictures.
/// </summary>
/// <param name="render">The options that slides are drawn with; <see langword="null"/> for the default ones. They should have the fonts of the import.</param>
/// <example>
/// <code>
/// var options = new PdfImportOptions { Rasterizer = CreateRasterizer, FidelityProbe = new RenderingFidelityProbe() };
/// PdfImportResult result = PdfImporter.ImportPages(presentation, "report.pdf", options);
/// double? score = result.Report.Units[0].FidelityScore;
/// </code>
/// </example>
public sealed class RenderingFidelityProbe(RenderOptions? render = null) : IImportFidelityProbe
{
    // The side of the window of the comparison is the least size of a picture.
    private const int LeastPixels = StructuralSimilarity.WindowSize;
    private const double PointsPerInch = 72;

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slide"/> is in no presentation.</exception>
    /// <exception cref="OperationCanceledException">The comparison was canceled.</exception>
    public double? Measure(Slide slide, ReadOnlyMemory<byte> pagePng, RectangleF area, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (!(area.Width > 0 && area.Height > 0))
        {
            return null;
        }

        using var page = RasterImage.Decode(pagePng.Span, null, ct);

        // The slide gets the resolution of the page, and the part of it that shows the page is compared. The width of the picture is a whole number of pixels, so the resolution that was
        // meant is the whole number next to it, unless the page has another width then.
        double resolution = Math.Round(page.Width * PointsPerInch / area.Width);
        double scale = Math.Abs((area.Width * resolution / PointsPerInch) - page.Width) < 1 ? resolution / PointsPerInch : page.Width / (double)area.Width;
        using RenderedImage drawn = slide.RenderToImage(new RasterOptions { Dpi = (float)(scale * PointsPerInch) }, render, ct);
        int left = (int)Math.Clamp(Math.Round(area.X * scale), 0, drawn.Width);
        int top = (int)Math.Clamp(Math.Round(area.Y * scale), 0, drawn.Height);
        int width = Math.Min(page.Width, drawn.Width - left);
        int height = Math.Min(page.Height, drawn.Height - top);
        if (width < LeastPixels || height < LeastPixels)
        {
            return null;
        }

        ct.ThrowIfCancellationRequested();
        return StructuralSimilarity.Compute(GetLuma(page, 0, 0, width, height), GetLuma(drawn.Pixels, left, top, width, height), width, height);
    }

    // BT.709 luma of the gamma-encoded values, over white.
    private static double[] GetLuma(RasterImage image, int left, int top, int width, int height)
    {
        int samples = image.PixelFormat switch
        {
            PixelFormat.Gray8 => 1,
            PixelFormat.Rgb24 => 3,
            PixelFormat.Rgba32 => 4,
            _ => throw new ArgumentException("The picture has no samples of 8 bits.", nameof(image)),
        };
        double[] luma = new double[width * height];
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(top + y).Slice(left * samples, width * samples);
            for (int x = 0; x < width; x++)
            {
                ReadOnlySpan<byte> pixel = row.Slice(x * samples, samples);
                double value = samples == 1 ? pixel[0] : (0.2126 * pixel[0]) + (0.7152 * pixel[1]) + (0.0722 * pixel[2]);
                double opacity = samples == 4 ? pixel[3] / 255.0 : 1;
                luma[(y * width) + x] = (value * opacity) + (255 * (1 - opacity));
            }
        }

        return luma;
    }
}
