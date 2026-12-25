// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.Testing.Visual.Pages;

namespace PowerSharp.Export.Pdf.Tests.Visual;

/// <summary>The viewers of TR-PDF-010 that have a command line (D-067). Adobe Acrobat Reader is checked by hand.</summary>
public enum PdfViewer
{
    /// <summary>PDFium: <c>pdfium_test</c>, the sample program of its source tree.</summary>
    Pdfium,

    /// <summary>Poppler: <c>pdftoppm</c>.</summary>
    Poppler,

    /// <summary>MuPDF: <c>mutool draw</c>.</summary>
    MuPdf,
}

/// <summary>Draws the pages of a PDF file with a viewer that is not ours (T27.24.01). <c>POWERSHARP_PDFIUM</c>, <c>POWERSHARP_PDFTOPPM</c> and <c>POWERSHARP_MUTOOL</c> name the programs; without them <c>PATH</c> is searched.</summary>
internal sealed class PdfViewerRenderers
{
    private readonly PdfViewer _viewer;
    private readonly ViewerProgram _program;

    private PdfViewerRenderers(PdfViewer viewer, ViewerProgram program)
    {
        _viewer = viewer;
        _program = program;
    }

    /// <summary>Gets the renderer of a viewer; the test is inconclusive when it is not installed.</summary>
    public static PdfViewerRenderers Require(PdfViewer viewer)
    {
        return new PdfViewerRenderers(viewer, viewer switch
        {
            PdfViewer.Pdfium => ViewerProgram.Require("POWERSHARP_PDFIUM", "pdfium_test"),
            PdfViewer.Poppler => ViewerProgram.Require("POWERSHARP_PDFTOPPM", "pdftoppm"),
            _ => ViewerProgram.Require("POWERSHARP_MUTOOL", "mutool"),
        });
    }

    /// <summary>Draws every page, by default at the resolution of RR-PDF-001.</summary>
    /// <param name="file">The PDF file.</param>
    /// <param name="pages">The number of pages that it has.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The pages in order.</returns>
    public async Task<IReadOnlyList<RgbaImage>> RenderAsync(byte[] file, int pages, CancellationToken ct, int dpi = VisualPages.Dpi)
    {
        using var folder = new TestTempDirectory();
        string input = Path.Combine(folder.Path, "file.pdf");
        await File.WriteAllBytesAsync(input, file, ct);
        string resolution = dpi.ToString(CultureInfo.InvariantCulture);
        _ = await _program.RunAsync(
            _viewer switch
            {
                PdfViewer.Pdfium => ["--png", "--scale=" + (dpi / 72d).ToString("R", CultureInfo.InvariantCulture), input],
                PdfViewer.Poppler => ["-png", "-r", resolution, input, Path.Combine(folder.Path, "page")],
                _ => ["draw", "-q", "-r", resolution, "-c", "rgb", "-o", Path.Combine(folder.Path, "page-%d.png"), input],
            },
            ct);

        // The names hold the number of the page: file.pdf.0.png, page-01.png (as many digits as the last number has) and page-1.png.
        string[] pictures = [.. Directory.EnumerateFiles(folder.Path, "*.png").OrderBy(static path => Number(path))];
        Assert.HasCount(pages, pictures, _viewer + " drew another number of pages.");
        var images = new List<RgbaImage>(pages);
        foreach (string picture in pictures)
        {
            images.Add(TestPng.Read(await File.ReadAllBytesAsync(picture, ct)).Over(255));
        }

        return images;
    }

    private static int Number(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        return int.Parse(name[(name.LastIndexOfAny(['-', '.']) + 1)..], NumberStyles.None, CultureInfo.InvariantCulture);
    }
}
