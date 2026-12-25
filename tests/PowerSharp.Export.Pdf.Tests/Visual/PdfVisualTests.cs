// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.Testing.Visual.Pages;

namespace PowerSharp.Export.Pdf.Tests.Visual;

/// <summary>
/// Exported pages in the viewers of the conformance set at 150 DPI against the managed rasterizer (T27.24.01, RR-PDF-001, TR-PDF-010). Both sides draw with the fonts of the test set, so the
/// result does not depend on the computer. A viewer that is not installed is not compared, and its test is inconclusive. The report of every page goes to the test results, with the pictures of
/// the pages below the fifth percentile that the rule asks for.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("RR-PDF-001")]
[Requirement("TR-PDF-010")]
public sealed class PdfVisualTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    [DataRow(PdfViewer.Pdfium)]
    [DataRow(PdfViewer.Poppler)]
    [DataRow(PdfViewer.MuPdf)]
    public async Task Corpus_LooksLikeTheManagedRasterizer(PdfViewer viewer)
    {
        CancellationToken ct = TestContext.CancellationToken;
        var renderer = PdfViewerRenderers.Require(viewer);
        ViewerReport report = Report("Decks of the visual corpus", viewer);
        foreach (CorpusFile file in VisualPages.RequireDecks())
        {
            using var deck = Presentation.Load(file.ReadAllBytes());
            await CompareAsync(renderer, report, file.Id, deck, new PdfImageOptions(), ct);
        }

        TestContext.WriteLine(report.Write());
        report.AssertLimits();
    }

    // Runs without the corpus: every paint, stroke, picture, layer and effect of the display list. SceneViews says which scenes are drawn at more than 150 DPI, and why.
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    [DataRow(PdfViewer.Pdfium)]
    [DataRow(PdfViewer.Poppler)]
    [DataRow(PdfViewer.MuPdf)]
    public async Task Scenes_LookLikeTheManagedRasterizer(PdfViewer viewer)
    {
        CancellationToken ct = TestContext.CancellationToken;
        var renderer = PdfViewerRenderers.Require(viewer);
        ViewerReport report = Report("Conformance scenes", viewer);
        foreach ((ConformanceSceneInfo info, SceneView view) in VisualPages.Scenes(report))
        {
            using var blobs = new BlobStore();
            DisplayList scene = VisualPages.Load(info, blobs, view.Enlarge);
            ImageMaterializer pictures = VisualPages.Pictures(blobs);
            byte[] file = ExportedPdf.Export([scene], ExportedPdf.Packed with { ImageMaterializer = pictures });
            _ = report.Compare(info.Name, VisualPages.Draw(scene, pictures, view.Dpi), (await renderer.RenderAsync(file, 1, ct, view.Dpi))[0]);
        }

        TestContext.WriteLine(report.Write());
        report.AssertLimits();
    }

    // Emoji, text that a picture fills, and metafiles as vectors and as pictures.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(PdfViewer.Pdfium)]
    [DataRow(PdfViewer.Poppler)]
    [DataRow(PdfViewer.MuPdf)]
    public async Task Fixture_LooksLikeTheManagedRasterizer(PdfViewer viewer)
    {
        CancellationToken ct = TestContext.CancellationToken;
        var renderer = PdfViewerRenderers.Require(viewer);
        ViewerReport report = Report("A deck that the test builds", viewer);
        using Presentation deck = VisualPages.CreateFixture();

        await CompareAsync(renderer, report, "vector", deck, new PdfImageOptions(), ct);
        await CompareAsync(renderer, report, "png", deck, new PdfImageOptions { MetafilesAsPng = true }, ct);

        TestContext.WriteLine(report.Write());
        report.AssertLimits();
    }

    // The harness must be able to fail: the viewer gets another scene than the rasterizer.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(PdfViewer.Pdfium, 150)]
    [DataRow(PdfViewer.Pdfium, 600)]
    [DataRow(PdfViewer.Poppler, 150)]
    [DataRow(PdfViewer.Poppler, 600)]
    [DataRow(PdfViewer.MuPdf, 150)]
    [DataRow(PdfViewer.MuPdf, 600)]
    public async Task ChangedPage_IsFound(PdfViewer viewer, int dpi)
    {
        var renderer = PdfViewerRenderers.Require(viewer);
        ViewerReport report = Report("A page that is wrong on purpose", viewer);
        using var blobs = new BlobStore();
        DisplayList expected = VisualPages.Load(ConformanceScenes.All.Single(static scene => scene.Name == "fill-star-nonzero"), blobs);
        DisplayList drawn = VisualPages.Load(ConformanceScenes.All.Single(static scene => scene.Name == "fill-star-evenodd"), blobs);
        ImageMaterializer pictures = VisualPages.Pictures(blobs);

        IReadOnlyList<RgbaImage> pages = await renderer.RenderAsync(ExportedPdf.Export([drawn], ExportedPdf.Packed), 1, TestContext.CancellationToken, dpi);

        _ = report.Compare("changed", VisualPages.Draw(expected, pictures, dpi), pages[0]);
        _ = Assert.ThrowsExactly<AssertFailedException>(report.AssertLimits);
    }

    // The table of the scenes that are drawn at another resolution may not name a scene that is gone, and faults stay visible there: half a point is four pixels at 600 DPI.
    [TestMethod]
    public void SceneViews_NameScenesAndSayWhy()
    {
        string[] scenes = [.. ConformanceScenes.All.Select(static scene => scene.Name)];
        foreach (string name in SceneViews.Names)
        {
            Assert.Contains(name, scenes);
            Assert.IsGreaterThan(40, SceneViews.Of(name).Reason.Length);
        }

        Assert.AreEqual(new SceneView(VisualPages.Dpi, 1, string.Empty), SceneViews.Of("fill-star-nonzero"));
    }

    private static async Task CompareAsync(PdfViewerRenderers renderer, ViewerReport report, string id, Presentation deck, PdfImageOptions images, CancellationToken ct)
    {
        int[] numbers = VisualPages.Sample(deck.Slides.Count);
        using var output = new MemoryStream();
        var options = new PdfExportOptions { Pages = ExportPageSelection.FromPositions(numbers) with { IncludeHidden = true }, Images = images };
        _ = deck.SaveAsPdf(output, options with { Rendering = VisualPages.Rendering(options.Rendering) }, ct);
        IReadOnlyList<RgbaImage> pages = await renderer.RenderAsync(output.ToArray(), numbers.Length, ct);
        for (int i = 0; i < numbers.Length; i++)
        {
            _ = report.Compare(FormattableString.Invariant($"{id}#slide-{numbers[i]}"), VisualPages.Draw(deck, numbers[i]), pages[i]);
        }
    }

    private ViewerReport Report(string what, PdfViewer viewer)
    {
        string root = TestContext.TestRunResultsDirectory ?? Path.GetTempPath();
        return new ViewerReport($"{what}: PDF in {viewer} against the managed rasterizer", Path.Combine(root, "visual-pdf", $"{TestContext.TestName}-{viewer}"));
    }
}
