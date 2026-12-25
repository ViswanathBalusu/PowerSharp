// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Export.Svg.Tests.Visual;

/// <summary>
/// Exported slides in Chromium, Firefox and WebKit at 150 DPI against the managed rasterizer (T29.16.01, RR-SVG-001, TR-SVG-004), for each profile, preset and text mode. Both sides draw with the
/// fonts of the test set, so the result does not depend on the computer. An engine that is not installed is not compared, and its test is inconclusive. The report of every slide goes to the test
/// results, with the pictures of the slides below the fifth percentile that the rule asks for.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("RR-SVG-001")]
[Requirement("TR-SVG-004")]
public sealed class SvgVisualTests
{
    private const float Dpi = 150f;

    // The corpus has thousands of slides and there are 18 combinations of engine and options, so each deck gives a few, evenly spread.
    private const int SlidesPerDeck = 3;
    private const string ReferenceSuffix = "-reference";
    private const string FeatureTag = "feature:";

    // RR-SVG-001. It names a fifth percentile for the text mode only.
    private static readonly Thresholds s_text = new() { TruthMedian = 0.97, TruthFifthPercentile = 0.93 };
    private static readonly Thresholds s_outlines = new() { TruthMedian = 0.98 };

    public required TestContext TestContext { get; set; }

    // The preset Simple names the fonts of the viewer, which a browser does not take from the test set: its text is not comparable, everything else of it is.
    private static (string Name, SvgExportOptions Options)[] Variants =>
    [
        ("svg11 text", SvgExportOptions.Default),
        ("svg2 text", SvgExportOptions.Default with { Profile = SvgProfile.Svg2 }),
        ("svg11 outlines", SvgExportOptions.Default with { Text = SvgTextMode.Outlines }),
        ("svg2 outlines", SvgExportOptions.Default with { Profile = SvgProfile.Svg2, Text = SvgTextMode.Outlines }),
        ("wysiwyg", SvgExportOptions.Wysiwyg),
        ("simple outlines", SvgExportOptions.Simple with { Text = SvgTextMode.Outlines }),
    ];

    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task Corpus_LooksLikeTheManagedRasterizer(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        string program = Require(engine);
        string[] features = [.. Corpus.Default.Files.SelectMany(static file => file.Tags)
            .Where(static tag => tag.StartsWith(FeatureTag, StringComparison.Ordinal) && tag.EndsWith(ReferenceSuffix, StringComparison.Ordinal))
            .Select(static tag => tag[..^ReferenceSuffix.Length]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        CorpusFile[] files = [.. features.Select(static feature => Corpus.Query(feature).FirstOrDefault(static file => file.IsCached && file.Format == "pptx")).OfType<CorpusFile>().DistinctBy(static file => file.Id)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache has no deck of the visual corpus. Run: " + Corpus.FetchCommand);
        }

        var scores = new List<Score>();
        await using BrowserRenderer browser = await BrowserRenderer.StartAsync(engine, program, ct);
        foreach (CorpusFile file in files)
        {
            using var deck = Presentation.Load(file.ReadAllBytes());
            await CompareAsync(browser, engine, file.Id, deck, Sample(deck.Slides.Count), scores, ct);
        }

        Judge(engine, scores, FormattableString.Invariant($"{files.Length} of {features.Length} decks of the visual corpus are in the cache; up to {SlidesPerDeck} slides of each."));
    }

    // Runs without the corpus.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task Fixture_LooksLikeTheManagedRasterizer(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        string program = Require(engine);
        using Presentation deck = Fixture();
        var scores = new List<Score>();
        await using BrowserRenderer browser = await BrowserRenderer.StartAsync(engine, program, ct);

        await CompareAsync(browser, engine, "powersharp-generated/svg-visual-fixture", deck, Sample(deck.Slides.Count), scores, ct);

        Judge(engine, scores, "A deck that the test builds.");
    }

    // The harness must be able to fail: the browser shows another color than the rasterizer.
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task ChangedPicture_IsFound(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        string program = Require(engine);
        using Presentation deck = Fixture();
        using var folder = new TestTempDirectory();
        RgbaImage expected = Draw(deck, 1);
        string svg = Export(deck.Slides[0], SvgExportOptions.Default);
        Assert.Contains("#2060c0", svg, "The fixture has another color.");
        string path = Path.Combine(folder.Path, "changed.svg");
        await File.WriteAllTextAsync(path, svg.Replace("#2060c0", "#ffffff", StringComparison.Ordinal), ct);
        await using BrowserRenderer browser = await BrowserRenderer.StartAsync(engine, program, ct);

        RgbaImage actual = await browser.RenderAsync(path, expected.Width, expected.Height, ct);

        double ssim = ImageComparer.Compare(expected, actual).Ssim;
        _ = Assert.ThrowsExactly<AssertFailedException>(() => Judge(engine, [new Score("changed", "svg11 text", SvgTextMode.Text, ssim)], "A picture that is wrong on purpose."));
    }

    [TestMethod]
    public void MissingBrowser_IsInconclusive()
    {
        _ = Assert.ThrowsExactly<AssertInconclusiveException>(static () => Require(BrowserEngine.WebKit, null));
    }

    [TestMethod]
    [DataRow("firefox", BrowserEngine.Firefox)]
    [DataRow("chrome-headless-shell", BrowserEngine.Chromium)]
    [DataRow("Google Chrome", BrowserEngine.Chromium)]
    [DataRow("msedge.exe", BrowserEngine.Chromium)]
    [DataRow("pw_run.sh", BrowserEngine.WebKit)]
    public void EngineOfAProgram_ComesFromItsName(string program, BrowserEngine engine)
    {
        Assert.AreEqual(engine, BrowserRenderer.EngineOf(Path.Combine("browsers", program)));
    }

    [TestMethod]
    [DataRow(1, "1")]
    [DataRow(3, "1 2 3")]
    [DataRow(9, "1 5 9")]
    public void Sample_IsSpreadOverTheDeck(int slides, string expected)
    {
        Assert.AreEqual(expected, string.Join(' ', Sample(slides)));
    }

    private static string Require(BrowserEngine engine)
    {
        return Require(engine, BrowserRenderer.Find(engine));
    }

    private static string Require(BrowserEngine engine, string? program)
    {
        if (program is null)
        {
            Assert.Inconclusive($"{engine} is not installed. Set POWERSHARP_BROWSER to a program of this engine, or PLAYWRIGHT_BROWSERS_PATH to the browsers of Playwright.");
        }

        return program!;
    }

    // One-based numbers, with the first and the last slide.
    private static int[] Sample(int slides)
    {
        return slides <= SlidesPerDeck ? [.. Enumerable.Range(1, slides)] : [.. Enumerable.Range(0, SlidesPerDeck).Select(i => 1 + (i * (slides - 1) / (SlidesPerDeck - 1)))];
    }

    private async Task CompareAsync(BrowserRenderer browser, BrowserEngine engine, string id, Presentation deck, int[] numbers, List<Score> scores, CancellationToken ct)
    {
        using var folder = new TestTempDirectory();
        string path = Path.Combine(folder.Path, "slide.svg");
        foreach (int number in numbers)
        {
            RgbaImage expected = Draw(deck, number);
            foreach ((string name, SvgExportOptions options) in Variants)
            {
                await File.WriteAllTextAsync(path, Export(deck.Slides[number - 1], options), ct);
                RgbaImage actual = await browser.RenderAsync(path, expected.Width, expected.Height, ct);
                string page = FormattableString.Invariant($"{id}#slide-{number}");
                Assert.AreEqual((expected.Width, expected.Height), (actual.Width, actual.Height), $"{engine} {name} {page}");
                double ssim = ImageComparer.Compare(expected, actual).Ssim;
                scores.Add(new Score(page, name, options.Text, ssim));
                if (ssim < s_text.TruthFifthPercentile)
                {
                    string file = FormattableString.Invariant($"{page}-{name}.png").Replace('/', '_').Replace('#', '_').Replace(' ', '-');
                    await File.WriteAllBytesAsync(Path.Combine(Output(engine), file), TestPng.Write(SideBySide.Compose(expected, actual, Heatmap.Draw(expected, actual))), ct);
                }
            }
        }
    }

    private void Judge(BrowserEngine engine, List<Score> scores, string what)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        var failures = new List<string>();
        var report = new StringBuilder();
        _ = report.Append(invariant, $"# SVG in {engine} against the managed rasterizer\n\n{what}\n\n| Options | Slides | Median | Fifth percentile |\n|---|---|---|---|\n");
        foreach (IGrouping<string, Score> variant in scores.GroupBy(static score => score.Variant))
        {
            Thresholds thresholds = variant.First().Mode == SvgTextMode.Text ? s_text : s_outlines;
            double median = Thresholds.Median(variant.Select(static score => score.Ssim));
            double fifth = Thresholds.FifthPercentile(variant.Select(static score => score.Ssim));
            _ = report.Append(invariant, $"| {variant.Key} | {variant.Count()} | {median:F4} | {fifth:F4} |\n");
            if (median < thresholds.TruthMedian)
            {
                failures.Add(string.Create(invariant, $"{engine} {variant.Key}: the median is {median:F4}, below {thresholds.TruthMedian}."));
            }

            if (fifth < thresholds.TruthFifthPercentile)
            {
                failures.Add(string.Create(invariant, $"{engine} {variant.Key}: the fifth percentile is {fifth:F4}, below {thresholds.TruthFifthPercentile}."));
            }
        }

        _ = report.Append("\n| Slide | Options | SSIM |\n|---|---|---|\n");
        foreach (Score score in scores.OrderBy(static score => score.Ssim))
        {
            _ = report.Append(invariant, $"| {score.Page} | {score.Variant} | {score.Ssim:F4} |\n");
        }

        File.WriteAllText(Path.Combine(Output(engine), "ssim.md"), report.ToString());
        TestContext.WriteLine(report.ToString());
        Assert.IsNotEmpty(scores);
        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    private string Output(BrowserEngine engine)
    {
        string root = TestContext.TestRunResultsDirectory ?? Path.GetTempPath();
        return Directory.CreateDirectory(Path.Combine(root, "visual-svg", FormattableString.Invariant($"{TestContext.TestName}-{engine}"))).FullName;
    }

    private static string Export(Slide slide, SvgExportOptions options)
    {
        using var output = new MemoryStream();
        _ = slide.SaveAsSvg(output, options with
        {
            Size = new SvgSizing(SvgUnit.Pixel, PixelsPerInch: Dpi),
            Rendering = options.Rendering with { Fonts = TestFonts.Options, Time = new TestClock() },
        });
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static RgbaImage Draw(Presentation deck, int number)
    {
        var options = new RenderOptions { Fonts = TestFonts.Options, Time = new TestClock() };
        int width = (int)Math.Round(deck.SlideSize.Width.ToPoints() * Dpi / 72);
        using RenderedImage image = deck.RenderPages(PageSelection.Slides(number - 1), new RasterOptions { Width = width }, options).Single();
        RasterImage pixels = image.Pixels;
        Assert.AreEqual(PixelFormat.Rgba32, pixels.PixelFormat);
        var copy = new RgbaImage(pixels.Width, pixels.Height);
        for (int y = 0; y < pixels.Height; y++)
        {
            pixels.GetRowSpan(y)[..(4 * pixels.Width)].CopyTo(copy.Pixels.AsSpan(4 * pixels.Width * y));
        }

        return copy;
    }

    /// <summary>A slide of shapes, one of text and one of a gradient under transparent shapes.</summary>
    private static Presentation Fixture()
    {
        var deck = Presentation.Create();
        for (int i = 0; i < 3; i++)
        {
            deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.Clear();
        }

        (PresetShape Preset, byte Red, byte Green, byte Blue)[] shapes = [(PresetShape.Rectangle, 0x20, 0x60, 0xC0), (PresetShape.Ellipse, 0xC0, 0x30, 0x30), (PresetShape.Star5, 0xE0, 0xA0, 0x20)];
        for (int i = 0; i < shapes.Length; i++)
        {
            AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(shapes[i].Preset, ExportDecks.Box(60 + (280 * i), 150, 240, 200));
            shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(shapes[i].Red, shapes[i].Green, shapes[i].Blue));
            AutoShape faint = deck.Slides[2].Shapes.Shapes.AddAutoShape(shapes[i].Preset, ExportDecks.Box(100 + (200 * i), 120, 320, 300));
            faint.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(shapes[i].Red, shapes[i].Green, shapes[i].Blue).WithAlpha(Ratio.FromPercent(50)));
        }

        _ = deck.Slides[1].Shapes.Shapes.AddTextBox(ExportDecks.Box(60, 60, 840, 400), "Quarterly results of the northern region\nRevenue rose by 12 % to 48.3 million, mostly from new contracts.\nCosts stayed flat.");
        return deck;
    }

    private sealed record Score(string Page, string Variant, SvgTextMode Mode, double Ssim);
}
