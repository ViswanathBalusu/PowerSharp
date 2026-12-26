// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Svg.Tests.Visual;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>
/// The slides of static pages in Chromium, Firefox and WebKit beside the managed rasterizer (T30.27.02), with a report for each slide. The pictures are the ones of the SVG export, which the
/// tests of that export compare over the whole visual corpus; here is what the page does with them: how they are embedded, their size and their fonts.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-WEB-005")]
[Requirement("RR-WEB-001")]
public sealed class WebVisualTests
{
    private const int Width = 960;
    private const int Height = 540;

    // RR-SVG-001: text as text, and pictures that have no text.
    private static readonly Thresholds s_text = new() { TruthMedian = 0.97, TruthFifthPercentile = 0.93 };
    private static readonly Thresholds s_bitmap = new() { TruthMedian = 0.98 };

    public required TestContext TestContext { get; set; }

    private static (string Name, HtmlExportOptions Options, Thresholds Thresholds)[] Variants =>
    [
        ("svg inline", new HtmlExportOptions(), s_text),
        ("svg beside", new HtmlExportOptions { SlideEmbedding = HtmlSlideEmbedding.External }, s_text),
        ("svg slide show", new HtmlExportOptions { Layout = HtmlLayout.SlideShow }, s_text),
        ("svg file each", new HtmlExportOptions { Layout = HtmlLayout.SlidePerFile }, s_text),
        ("bitmap", new HtmlExportOptions { SlideImages = SlideImageFormat.Bitmap(), SlideEmbedding = HtmlSlideEmbedding.External }, s_bitmap),
    ];

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task Slides_LookLikeTheManagedRasterizer(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);
        using Presentation deck = CreateDeck();
        var rendering = new RenderOptions { Fonts = TestFonts.Options, Time = new TestClock() };
        RgbaImage[] expected = [.. Enumerable.Range(0, deck.Slides.Count).Select(i => Draw(deck, i, rendering))];
        var report = new StringBuilder("# Static pages in " + engine + " against the managed rasterizer\n\n| Page | Slide | SSIM |\n|---|---|---|\n");
        var failures = new List<string>();
        foreach ((string name, HtmlExportOptions options, Thresholds thresholds) in Variants)
        {
            using var export = OpenedExport.Write(output => deck.SaveAsHtml(output, options with { Rendering = rendering }));
            var scores = new List<double>();
            for (int i = 0; i < expected.Length; i++)
            {
                string number = (i + 1).ToString(CultureInfo.InvariantCulture);
                string page = options.Layout == HtmlLayout.SlidePerFile ? export.Pages.Single(file => file.EndsWith("slide-" + number + ".html", StringComparison.Ordinal)) : "index.html";
                RgbaImage actual = await ShootAsync(browser, export.AddressOf(page), number, ct);
                double ssim = ImageComparer.Compare(expected[i], actual).Ssim;
                scores.Add(ssim);
                _ = report.Append(CultureInfo.InvariantCulture, $"| {name} | {number} | {ssim:F4} |\n");
                if (ssim < thresholds.TruthFifthPercentile)
                {
                    await File.WriteAllBytesAsync(Path.Combine(Output(engine), name.Replace(' ', '-') + "-" + number + ".png"), TestPng.Write(SideBySide.Compose(expected[i], actual, Heatmap.Draw(expected[i], actual))), ct);
                }
            }

            double median = Thresholds.Median(scores);
            double fifth = Thresholds.FifthPercentile(scores);
            if (median < thresholds.TruthMedian || fifth < thresholds.TruthFifthPercentile)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{engine} {name}: median {median:F4}, fifth percentile {fifth:F4}"));
            }
        }

        await File.WriteAllTextAsync(Path.Combine(Output(engine), "ssim.md"), report.ToString(), ct);
        TestContext.WriteLine(report.ToString());
        Assert.IsEmpty(failures, string.Join('\n', failures) + "\n" + report);
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task ASlideThatChanged_IsFound(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);
        using Presentation deck = CreateDeck();
        var rendering = new RenderOptions { Fonts = TestFonts.Options, Time = new TestClock() };
        RgbaImage expected = Draw(deck, 0, rendering);
        deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, HtmlDeck.Box(100, 40, 700, 460)).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(120, 20, 20));
        using var export = OpenedExport.Write(output => deck.SaveAsHtml(output, new HtmlExportOptions { Rendering = rendering }));

        RgbaImage actual = await ShootAsync(browser, export.AddressOf("index.html"), "1", ct);

        Assert.IsLessThan(s_text.TruthFifthPercentile!.Value, ImageComparer.Compare(expected, actual).Ssim);
    }

    // The slide at its own size, without the rest of the page. The size of the box is that of the page; only its place changes.
    private static async Task<RgbaImage> ShootAsync(BrowserRenderer browser, string address, string slide, CancellationToken ct)
    {
        await browser.GoAsync("about:blank", Width, Height, ct);
        await browser.GoAsync(address + "#slide-" + slide, Width, Height, ct);
        string size = await browser.AskAsync(
            """
            (async () => {
              const box = document.querySelector('#slide-NUMBER .ps-slide-box') ?? document.querySelector('.ps-slide-box');
              for (let parent = box.parentElement; parent; parent = parent.parentElement) { parent.style.transform = 'none'; parent.style.contain = 'none'; parent.style.overflow = 'visible'; parent.hidden = false; }
              for (const [name, value] of Object.entries({ position: 'fixed', inset: '0 auto auto 0', width: '960px', 'max-width': 'none', margin: '0', border: '0', 'box-shadow': 'none', 'border-radius': '0', 'z-index': '2147483647' })) {
                box.style.setProperty(name, value, 'important');
              }
              await Promise.all([...box.querySelectorAll('img')].map(image => image.decode()));
              await new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)));
              const place = box.getBoundingClientRect();
              return [place.x, place.y, place.width, Math.round(place.height)].join(' ');
            })()
            """.Replace("NUMBER", slide, StringComparison.Ordinal), ct);
        Assert.AreEqual("0 0 960 540", size);
        return await browser.ShootAsync(Width, Height, ct);
    }

    private static RgbaImage Draw(Presentation deck, int slide, RenderOptions rendering)
    {
        using RenderedImage image = deck.RenderPages(PageSelection.Slides(slide), new RasterOptions { Width = Width }, rendering).Single();
        return Html5.Html5Deck.ToRgba(image.Pixels);
    }

    private string Output(BrowserEngine engine)
    {
        return Directory.CreateDirectory(Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "visual-web", TestContext.TestName + "-" + engine)).FullName;
    }

    // Shapes with fills and lines, texts, and the figures and the table of the accessibility deck.
    private static Presentation CreateDeck()
    {
        Presentation deck = AccessibleDeck.Create();
        Slide slide = deck.Slides.Insert(0, deck.Layouts[^1]);
        slide.Shapes.Shapes.Clear();
        AutoShape first = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, HtmlDeck.Box(60, 60, 300, 160));
        first.Format.Fill = new GradientFill(
            [new GradientStop(Ratio.FromPercent(0), ColorSpec.FromHex("204080")), new GradientStop(Ratio.FromPercent(100), ColorSpec.FromHex("80C0F0"))], null, null, TileFlip.None, null);
        slide.Shapes.Shapes.AddAutoShape(PresetShape.Star5, HtmlDeck.Box(420, 60, 180, 180)).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(220, 150, 30));
        AutoShape turned = slide.Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, HtmlDeck.Box(640, 80, 220, 120));
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(20) };
        turned.EnsureTextBody().SetText("Turned");
        _ = slide.Shapes.Shapes.AddTextBox(HtmlDeck.Box(60, 300, 800, 120), "The quick brown fox jumps over the lazy dog, and the page shows it at the same place.");
        return deck;
    }
}
