// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Visual;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>
/// The visual suite of the managed raster backend (T25.15.01, FR-TST-140): every deck of the corpus that has PowerPoint's pictures of its slides against them, and a deck that the test builds
/// against its own approved pictures. PowerPoint's pictures are the only truth: a page without them, or with fonts that are not here, is not compared, and the test is inconclusive and says why.
/// The corpus takes minutes on every core, so the class does not run beside others, whose time limits it would use up.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-TST-140")]
[Requirement("FR-TST-144")]
public sealed class RasterVisualSuite
{
    private const string FeatureTag = "feature:";
    private const string ReferenceSuffix = "-reference";
    private const string FixtureDeck = "powersharp-generated/raster-visual-fixture";

    private static readonly VisualPage s_boxes = new(FixtureDeck, "slide", 1);
    private static readonly VisualPage s_text = new(FixtureDeck, "slide", 2);

    public TestContext TestContext { get; set; } = null!;

    /// <summary>The decks that the corpus manifests list with PowerPoint's pictures, whether they are in the cache or not.</summary>
    private static string[] Features => [.. CorpusApi.Default.Files
        .SelectMany(static file => file.Tags)
        .Where(static tag => tag.StartsWith(FeatureTag, StringComparison.Ordinal) && tag.EndsWith(ReferenceSuffix, StringComparison.Ordinal))
        .Select(static tag => tag[FeatureTag.Length..^ReferenceSuffix.Length])
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)];

    /// <summary>
    /// All slides with a picture of PowerPoint in one run, so that the median is that of the subset. The report of the scores and the SARIF log go to the test results, which the nightly
    /// workflow keeps. PowerPoint drew with the fonts of its computer, so this test uses the installed ones and not those of the test set.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void CorpusDecks_ReachTheThresholdsAgainstPowerPoint()
    {
        using var folder = new TestTempDirectory();
        var baselines = BaselineStore.Open(folder.Path, Path.Combine(folder.Path, "store"));
        Dictionary<string, Presentation> decks = new(StringComparer.Ordinal);
        List<VisualPage> pages = [];
        List<string> notCompared = [];
        try
        {
            foreach (string feature in Features)
            {
                CorpusFile? deck = Cached(feature);
                CorpusFile? reference = Cached(feature + ReferenceSuffix);
                if (deck is null || reference is null)
                {
                    notCompared.Add($"{feature}: no reference, the {(deck is null ? "deck" : "archive of the pictures")} is not in the corpus cache.");
                    continue;
                }

                decks.Add(deck.Id, Presentation.Load(deck.ReadAllBytes()));
                pages.AddRange(Record(baselines, deck.Id, decks[deck.Id].Slides.Count, reference));
            }

            string output = Path.Combine(TestContext.TestRunResultsDirectory ?? folder.Path, "visual-raster");
            var harness = new VisualHarness(baselines, [new ManagedRasterVisualRenderer(decks.GetValueOrDefault, new RenderOptions())], new VisualHarnessOptions { OutputDirectory = output });

            VisualResults results = harness.Run(pages);

            string report = Report(results, notCompared);
            File.WriteAllText(Path.Combine(output, "ssim.md"), report);
            var invocation = new HarnessInvocation(nameof(RasterVisualSuite), new Dictionary<string, string>());
            File.WriteAllText(Path.Combine(output, "visual-raster.sarif"), SarifLog.Create(harness.ToSarif(results).WithInvocation(invocation).Build()).ToJson());
            TestContext.WriteLine(report);
            Assert.IsFalse(results.Failed, report);
            if (!results.Passed || notCompared.Count > 0)
            {
                Assert.Inconclusive(report);
            }
        }
        finally
        {
            foreach (Presentation deck in decks.Values)
            {
                deck.Dispose();
            }
        }
    }

    // The suite must be able to fail: one shape gets another color, and the result names the page, the scene change and the shape.
    [TestMethod]
    [Requirement("FR-TST-149")]
    [Requirement("FR-TST-151")]
    public void ChangedColor_FailsAndNamesTheFixture()
    {
        using var folder = new TestTempDirectory();
        var baselines = BaselineStore.Open(folder.Path);
        using Presentation deck = Fixture();
        Approve(baselines, deck, s_boxes, s_text);
        Assert.IsTrue(Run(baselines, deck).Passed);

        var changed = (AutoShape)deck.Slides[0].Shapes.Shapes[1];
        changed.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x30, 0xA0, 0x60));
        VisualResults results = Run(baselines, deck);

        Assert.IsTrue(results.Failed);
        PageResult failing = results.Pages.Single(static page => page.Failed);
        Assert.AreEqual(s_boxes.ToString(), failing.Page);
        Assert.AreEqual((1, 1), (failing.DisplayListChange!.Added, failing.DisplayListChange.Removed));
        Assert.AreEqual(PowerSharp.AgentInterface.ElementRef.Of(changed).ToString(), string.Join(' ', failing.Difference!.Elements));
    }

    // Without an approved or a PowerPoint picture nothing is compared, and that is not a pass.
    [TestMethod]
    public void PageWithoutReference_IsInconclusive()
    {
        using var folder = new TestTempDirectory();
        using Presentation deck = Fixture();

        VisualResults results = Run(BaselineStore.Open(folder.Path), deck);

        Assert.IsFalse(results.Passed);
        Assert.IsFalse(results.Failed);
        Assert.IsTrue(results.Pages.All(static page => page.Inconclusive && page.Message!.StartsWith("no reference", StringComparison.Ordinal)));
    }

    // The fixture asks for a font that no test font set has. PowerPoint's picture would have it.
    [TestMethod]
    [Requirement("RR-TST-001")]
    public void MissingFont_IsNotComparedWithPowerPoint()
    {
        using Presentation deck = Fixture();
        var renderer = new ManagedRasterVisualRenderer(_ => deck, new RenderOptions { Fonts = TestFonts.Options });

        Assert.IsEmpty(renderer.GetMissingFonts(s_boxes, VisualSettings.Default));
        Assert.Contains("PowerSharp Missing Sans", renderer.GetMissingFonts(s_text, VisualSettings.Default));
    }

    [TestMethod]
    [Requirement("RR-TST-003")]
    public void Degrees_OfParallelism_GiveTheSameBytes()
    {
        using Presentation deck = Fixture();
        RenderOptions options = new() { Fonts = TestFonts.Options, Time = new TestClock() };

        byte[][] one = Render(options with { MaxDegreeOfParallelism = 1 });
        byte[][] standard = Render(options);

        Assert.HasCount(2, one);
        for (int i = 0; i < one.Length; i++)
        {
            Assert.IsTrue(one[i].AsSpan().SequenceEqual(standard[i]), $"Slide {i + 1} differs.");
        }

        byte[][] Render(RenderOptions render)
        {
            List<byte[]> images = [];
            foreach (RenderedImage image in deck.RenderPages(PageSelection.AllSlides, new RasterOptions { Width = VisualSettings.Default.Width }, render))
            {
                using (image)
                {
                    images.Add(ManagedRasterVisualRenderer.Copy(image.Pixels).Pixels);
                }
            }

            return [.. images];
        }
    }

    private static CorpusFile? Cached(string feature)
    {
        return CorpusApi.Query(FeatureTag + feature).FirstOrDefault(static file => file.IsCached);
    }

    // PowerPoint's pictures of the slides of a deck as truth baselines. The archives say neither the version nor the build; the scripts that made them name them.
    private static IEnumerable<VisualPage> Record(BaselineStore baselines, string corpus, int slides, CorpusFile reference)
    {
        using var zip = new ZipArchive(new MemoryStream(reference.ReadAllBytes()), ZipArchiveMode.Read);
        for (int number = 1; number <= slides; number++)
        {
            var page = new VisualPage(corpus, "slide", number);
            yield return page;
            if (zip.GetEntry(string.Create(CultureInfo.InvariantCulture, $"slide{number}.png")) is not { } entry)
            {
                continue;
            }

            using var png = new MemoryStream();
            using (Stream content = entry.Open())
            {
                content.CopyTo(png);
            }

            baselines.Record(new BaselineEntry
            {
                Corpus = page.Corpus,
                PageKind = page.PageKind,
                PageIndex = page.PageIndex,
                Renderer = BaselineManifest.PowerPoint,
                RendererVersion = "16.0",
                RendererBuild = "20625",
                Settings = new VisualSettings(PowerPointRenders.Width, 96, "color"),
                Sha256 = baselines.PutImage(png.ToArray()),
            });
        }
    }

    private static string Report(VisualResults results, IReadOnlyList<string> notCompared)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        PageResult[] compared = [.. results.Pages.Where(static page => !page.Inconclusive)];
        StringBuilder text = new();
        _ = text.Append(invariant, $"# Managed raster backend against PowerPoint\n\n{compared.Length} of {results.Pages.Count} slides compared");
        if (results.TruthMedian is { } median)
        {
            _ = text.Append(invariant, $", median SSIM {median:F4}");
        }

        _ = text.Append(".\n\n");
        foreach (string failure in results.SubsetFailures)
        {
            _ = text.Append(invariant, $"- {failure}\n");
        }

        _ = text.Append("\n| Page | SSIM |\n|---|---|\n");
        foreach (PageResult page in compared.OrderBy(static page => page.Baselines is [{ Metrics: { } metrics }, ..] ? metrics.Ssim : 0))
        {
            _ = text.Append(invariant, $"| {page.Page} | {(page.Baselines is [{ Metrics: { } metrics }, ..] ? metrics.Ssim.ToString("F4", invariant) : page.Message ?? page.Baselines[0].Message)} |\n");
        }

        _ = text.Append("\nNot compared:\n\n");
        foreach (string reason in notCompared.Concat(results.Pages.Where(static page => page.Inconclusive)
            .GroupBy(static page => (VisualPage.Parse(page.Page).Corpus, Reason: page.Message ?? page.Baselines[0].Message))
            .Select(group => string.Create(invariant, $"{group.Key.Corpus}, {group.Count()} slides: {group.Key.Reason}"))))
        {
            _ = text.Append(invariant, $"- {reason}\n");
        }

        return text.ToString();
    }

    private static VisualResults Run(BaselineStore baselines, Presentation deck)
    {
        var renderer = new ManagedRasterVisualRenderer(corpus => corpus == FixtureDeck ? deck : null, new RenderOptions { Fonts = TestFonts.Options });
        return new VisualHarness(baselines, [renderer], new VisualHarnessOptions()).Run([s_boxes, s_text]);
    }

    // The pictures of this run as regression baselines, as `tools/visual approve` stores them. They are PowerSharp's own.
    private static void Approve(BaselineStore baselines, Presentation deck, params VisualPage[] pages)
    {
        var renderer = new ManagedRasterVisualRenderer(_ => deck, new RenderOptions { Fonts = TestFonts.Options });
        foreach (VisualPage page in pages)
        {
            baselines.Record(new BaselineEntry
            {
                Corpus = page.Corpus,
                PageKind = page.PageKind,
                PageIndex = page.PageIndex,
                Renderer = BaselineManifest.PowerSharp,
                RendererVersion = "test",
                RendererBuild = "test",
                Settings = VisualSettings.Default,
                Sha256 = baselines.PutImage(TestPng.Write(renderer.Render(page, VisualSettings.Default))),
                DisplayListSha256 = baselines.PutDisplayList(renderer.GetDisplayList(page, VisualSettings.Default)!),
                Approval = new BaselineApproval("RasterVisualSuite", "2026-12-24", "The state before the change.", "T25.15.01"),
            });
        }
    }

    /// <summary>A slide with three boxes and one with a line of text in a font that does not exist.</summary>
    private static Presentation Fixture()
    {
        var deck = Presentation.Create();
        Slide boxes = deck.Slides.Add(deck.Layouts[^1]);
        Slide text = deck.Slides.Add(deck.Layouts[^1]);
        foreach (Slide slide in new[] { boxes, text })
        {
            slide.Shapes.Shapes.Clear();
        }

        (PresetShape Preset, byte Red, byte Green, byte Blue)[] shapes = [(PresetShape.Rectangle, 0x20, 0x60, 0xC0), (PresetShape.Ellipse, 0xC0, 0x30, 0x30), (PresetShape.Star5, 0xE0, 0xA0, 0x20)];
        for (int i = 0; i < shapes.Length; i++)
        {
            AutoShape shape = boxes.Shapes.Shapes.AddAutoShape(shapes[i].Preset, Bounds(60 + (280 * i), 150, 240, 200));
            shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(shapes[i].Red, shapes[i].Green, shapes[i].Blue));
        }

        AutoShape line = text.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Bounds(60, 200, 800, 120), "Text in a font that is not here");
        line.TextBody!.Paragraphs[0].Runs.First().Properties.Latin = new RichText.TextFont("PowerSharp Missing Sans");
        return deck;
    }

    private static Rect2D Bounds(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }
}
