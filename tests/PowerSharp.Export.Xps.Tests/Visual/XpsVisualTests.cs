// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.Testing.Visual.Pages;

namespace PowerSharp.Export.Xps.Tests.Visual;

/// <summary>
/// Exported pages of both variants in MuPDF at 150 DPI against the managed rasterizer (T28.12.01, RR-XPS-001, TR-XPS-010). Both sides draw with the fonts of the test set. Without MuPDF the
/// tests are inconclusive. The report of every page goes to the test results, with the pictures of the pages below the fifth percentile that the rule asks for.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("RR-XPS-001")]
[Requirement("TR-XPS-010")]
public sealed class XpsVisualTests
{
    // What the tasks T28.04.04, T28.05.01, T28.05.03, T28.06.03, T28.06.04, T28.08.02 and T28.08.03 want to see in a consumer.
    private static readonly string[] s_waiting =
    [
        "paint-image-tile-modes", "paint-image-alignments", "paint-image-scale-transform", "paint-pattern-image",
        "paint-solid-alpha", "composite-nested-opacity", "composite-groups-isolation", "image-opacity",
        "effects-outer-shadow", "effects-inner-shadow", "effects-glow", "effects-soft-edge", "composite-blend-modes",
        "glyph-synthetic-bold-oblique", "glyph-stroked",
        "composite-clip-glyphs-gradient", "glyph-gradient-fill",
        "image-crop-transparent-padding", "image-rotation-skew", "image-interpolation-identity",
        "image-vector",
    ];

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    [DataRow(XpsVariant.MsXps)]
    [DataRow(XpsVariant.OpenXps)]
    public async Task Corpus_LooksLikeTheManagedRasterizer(XpsVariant variant)
    {
        CancellationToken ct = TestContext.CancellationToken;
        var renderer = XpsConsumerRenderers.Require();
        ViewerReport report = Report("Decks of the visual corpus", variant);
        foreach (CorpusFile file in VisualPages.RequireDecks())
        {
            using var deck = Presentation.Load(file.ReadAllBytes());
            await CompareAsync(renderer, report, file.Id, deck, variant, new XpsImageOptions(), ct);
        }

        TestContext.WriteLine(report.Write());
        report.AssertLimits();
    }

    // Runs without the corpus: every paint, stroke, picture, layer and effect of the display list.
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    [DataRow(XpsVariant.MsXps)]
    [DataRow(XpsVariant.OpenXps)]
    public async Task Scenes_LookLikeTheManagedRasterizer(XpsVariant variant)
    {
        CancellationToken ct = TestContext.CancellationToken;
        var renderer = XpsConsumerRenderers.Require();
        ViewerReport report = Report("Conformance scenes", variant);
        foreach ((ConformanceSceneInfo info, SceneView view) in VisualPages.Scenes(report))
        {
            using var blobs = new BlobStore();
            DisplayList scene = VisualPages.Load(info, blobs, view.Enlarge);
            RgbaImage page = (await renderer.RenderAsync(Export(info, variant, view.Enlarge), variant, 1, ct, view.Dpi))[0];
            _ = report.Compare(info.Name, VisualPages.Draw(scene, VisualPages.Pictures(blobs), view.Dpi), page);
        }

        TestContext.WriteLine(report.Write());
        report.AssertLimits();
    }

    // Emoji, text that a picture fills, and metafiles as vectors and as pictures.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(XpsVariant.MsXps)]
    [DataRow(XpsVariant.OpenXps)]
    public async Task Fixture_LooksLikeTheManagedRasterizer(XpsVariant variant)
    {
        CancellationToken ct = TestContext.CancellationToken;
        var renderer = XpsConsumerRenderers.Require();
        ViewerReport report = Report("A deck that the test builds", variant);
        using Presentation deck = VisualPages.CreateFixture();

        await CompareAsync(renderer, report, "vector", deck, variant, new XpsImageOptions(), ct);
        await CompareAsync(renderer, report, "png", deck, variant, new XpsImageOptions { MetafilesAsPng = true }, ct);

        TestContext.WriteLine(report.Write());
        report.AssertLimits();
    }

    // The harness must be able to fail: the consumer gets another scene than the rasterizer.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(XpsVariant.MsXps)]
    [DataRow(XpsVariant.OpenXps)]
    public async Task ChangedPage_IsFound(XpsVariant variant)
    {
        var renderer = XpsConsumerRenderers.Require();
        ViewerReport report = Report("A page that is wrong on purpose", variant);
        using var blobs = new BlobStore();
        DisplayList expected = VisualPages.Load(Info("fill-star-nonzero"), blobs);

        IReadOnlyList<RgbaImage> pages = await renderer.RenderAsync(Export(Info("fill-star-evenodd"), variant), variant, 1, TestContext.CancellationToken);

        _ = report.Compare("changed", VisualPages.Draw(expected, VisualPages.Pictures(blobs)), pages[0]);
        _ = Assert.ThrowsExactly<AssertFailedException>(report.AssertLimits);
    }

    // Needs no consumer: the scenes are in the library, their packages are written, and the reference draws them with something on the page.
    [TestMethod]
    public void ScenesThatWaitedForTheHarness_AreDrawnAndExported()
    {
        foreach (string name in s_waiting)
        {
            ConformanceSceneInfo info = Info(name);
            using var blobs = new BlobStore();
            RgbaImage page = VisualPages.Draw(VisualPages.Load(info, blobs), VisualPages.Pictures(blobs));

            Assert.IsTrue(page.Pixels.AsSpan().ContainsAnyExcept((byte)255), name + " is empty.");
            foreach (XpsVariant variant in (XpsVariant[])[XpsVariant.MsXps, XpsVariant.OpenXps])
            {
                Assert.AreEqual(1, XpsTestPackage.Check(Export(info, variant)), name);
            }
        }
    }

    private static async Task CompareAsync(XpsConsumerRenderers renderer, ViewerReport report, string id, Presentation deck, XpsVariant variant, XpsImageOptions images, CancellationToken ct)
    {
        int[] numbers = VisualPages.Sample(deck.Slides.Count);
        using var output = new MemoryStream();
        var options = new XpsExportOptions { Variant = variant, Pages = ExportPageSelection.FromPositions(numbers) with { IncludeHidden = true }, Images = images };
        _ = deck.SaveAsXps(output, options with { Rendering = VisualPages.Rendering(options.Rendering) }, ct);
        IReadOnlyList<RgbaImage> pages = await renderer.RenderAsync(output.ToArray(), variant, numbers.Length, ct);
        for (int i = 0; i < numbers.Length; i++)
        {
            _ = report.Compare(FormattableString.Invariant($"{id}#slide-{numbers[i]}"), VisualPages.Draw(deck, numbers[i]), pages[i]);
        }
    }

    private static ConformanceSceneInfo Info(string name)
    {
        return ConformanceScenes.All.Single(scene => scene.Name == name);
    }

    private static byte[] Export(ConformanceSceneInfo info, XpsVariant variant, int enlarge = 1)
    {
        using var blobs = new BlobStore();
        List<byte[]> files = [];
        DisplayList scene = VisualPages.Load(info, blobs, enlarge, files);
        using Presentation presentation = XpsTestPackage.Deck(1);
        foreach (byte[] file in files)
        {
            _ = presentation.Images.Add(file);
        }

        using var output = new MemoryStream();
        var options = new XpsExportOptions { Thumbnail = null, Variant = variant };
        _ = XpsExportPipeline.Export(presentation, output, options, variant, extensionMismatch: false, default, _ => scene);
        return output.ToArray();
    }

    private ViewerReport Report(string what, XpsVariant variant)
    {
        string root = TestContext.TestRunResultsDirectory ?? Path.GetTempPath();
        return new ViewerReport($"{what}: {variant} in MuPDF against the managed rasterizer", Path.Combine(root, "visual-xps", $"{TestContext.TestName}-{variant}"));
    }
}
