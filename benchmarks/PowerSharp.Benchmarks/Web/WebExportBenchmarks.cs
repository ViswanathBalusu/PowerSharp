// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;

namespace PowerSharp.Benchmarks.Web;

/// <summary>
/// T30.28.01: static HTML and HTML5 of a 50-slide deck (NFR-WEB-001: under 2 s; NFR-WEB-002: under 3 s), Markdown with text only (NFR-WEB-004:
/// under 200 ms), the frames of a slide at 1280 x 720 (NFR-WEB-005: at least 30 a second), 300 GIF frames at 960 x 540 (NFR-WEB-006: under
/// 10 s) and the weight of a single HTML page against the SVG of its slides (NFR-WEB-009). The export of HTML is also the measure of how fast
/// the built-in templates render (NFR-WEB-008): the engine alone has no public entry.
/// </summary>
internal static class WebExportBudgetBenchmarks
{
    private const int GifFrames = 300;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Deck("web.html.50", static p => _ = p.SaveAsHtml(Stream.Null), "NFR-WEB-001", "NFR-WEB-008");
        yield return Deck("web.html5.50", static p => _ = p.SaveAsHtml5(Stream.Null), "NFR-WEB-002");
        yield return Deck("web.markdown.textonly.50", static p => _ = p.ToMarkdown(new MarkdownExportOptions { ExportType = MarkdownExportType.TextOnly }), "NFR-WEB-004");

        yield return Micro.Of("web.frames.slide.720p", "export", static () => BenchmarkDeck.Create(1, seed: 1), static presentation =>
        {
            int frames = 0;
            foreach (RenderedFrame frame in FrameGenerator.Generate(presentation, new FrameGenerationOptions { FrameSize = new PixelSize(1280, 720) }))
            {
                frame.Dispose();
                frames++;
            }

            if (frames == 0)
            {
                throw new InvalidOperationException("No frame was made.");
            }
        }, "NFR-WEB-005");

        yield return Micro.Of("web.gif.encode300.540p", "export", static () => new Frames(), static frames =>
        {
            using var writer = new GifWriter(Stream.Null, new PixelSize(960, 540), new GifEncoderOptions());
            for (int i = 0; i < GifFrames; i++)
            {
                writer.AddFrame(frames.Images[i % frames.Images.Length], TimeSpan.FromMilliseconds(40));
            }

            writer.Complete();
        }, "NFR-WEB-006");

        yield return Weight();
    }

    private static IBenchmark Deck(string id, Action<Presentation> export, params string[] budgets)
    {
        return Micro.Of(id, "export", static () => BenchmarkDeck.Create(50, seed: 1), export, budgets);
    }

    // The bytes of the single page and of the SVG of the slides are in the input ID of the result. The pictures and fonts that the page carries
    // are counted only as far as a slide SVG carries them, so the ratio is an upper bound.
    private static Case<Presentation> Weight()
    {
        long page = -1;
        long svg = -1;
        return new Case<Presentation>(
            () => new BenchmarkDescriptor(
                "web.html.weight.10", "export", "none", string.Create(CultureInfo.InvariantCulture, $"built:10-slides;page={page};slide-svg={svg}"), "not-hashed", ["NFR-WEB-009"]),
            () =>
            {
                Presentation presentation = BenchmarkDeck.Create(10, seed: 1);
                using var single = new MemoryStream();
                _ = presentation.SaveAsHtml(single);
                page = single.Length;
                svg = 0;
                foreach (Slide slide in presentation.Slides)
                {
                    using var picture = new MemoryStream();
                    _ = slide.SaveAsSvg(picture);
                    svg += picture.Length;
                }

                return presentation;
            },
            static presentation => _ = presentation.SaveAsHtml(Stream.Null));
    }

    // Thirty frames that differ in a moving bar, so that the frame differences of the encoder have something to find.
    private sealed class Frames : IDisposable
    {
        public Frames()
        {
            Images = new RasterImage[30];
            for (int f = 0; f < Images.Length; f++)
            {
                var image = RasterImage.Create(960, 540, PixelFormat.Rgba32);
                for (int y = 0; y < 540; y++)
                {
                    Span<byte> row = image.GetRowSpan(y);
                    for (int x = 0; x < 960; x++)
                    {
                        bool bar = x >= f * 30 && x < (f * 30) + 60;
                        row[4 * x] = (byte)(bar ? 200 : x / 4);
                        row[(4 * x) + 1] = (byte)(bar ? 60 : y / 3);
                        row[(4 * x) + 2] = (byte)(bar ? 40 : 128);
                        row[(4 * x) + 3] = 255;
                    }
                }

                Images[f] = image;
            }
        }

        public RasterImage[] Images { get; }

        public void Dispose()
        {
            foreach (RasterImage image in Images)
            {
                image.Dispose();
            }
        }
    }
}
