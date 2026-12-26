// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Animation;
using PowerSharp.Export.Svg.Tests.Visual;
using PowerSharp.Export.Web;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Transitions;

namespace PowerSharp.Conformance.Web;

/// <summary>GIF files and frames of whole decks: what the decoder of chapter 14 and a browser read from them, and the times, counts and determinism of the frames (T30.27.04).</summary>
[TestClass]
public sealed class GifConformanceTests
{
    // Made at the first use and not when the class is loaded: without the cached fonts the test itself has to say what is missing.
    private static GifExportOptions GifOptions => field ??= new()
    {
        FrameSize = new PixelSize(320, 180),
        TransitionFramesPerSecond = 10,
        DefaultSlideDuration = TimeSpan.FromMilliseconds(400),
        ClickStepDuration = TimeSpan.FromMilliseconds(200),
        AnimateShapes = true,
        LoopCount = 3,
        Rendering = WebCorpus.Rendering,
    };

    private static FrameGenerationOptions FrameOptions => field ??= new()
    {
        FrameSize = GifOptions.FrameSize,
        FramesPerSecond = GifOptions.TransitionFramesPerSecond,
        DefaultSlideDuration = GifOptions.DefaultSlideDuration,
        ClickStepDuration = GifOptions.ClickStepDuration,
        AnimateShapes = true,
        Rendering = WebCorpus.Rendering,
    };

    public static IEnumerable<object[]> Decks => [["accessible"], ["animated"], ["builds"]];

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Requirement("TR-WEB-010")]
    [DynamicData(nameof(Decks))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void TheDecoder_ReadsTheTimesAndLoops(string name)
    {
        using Presentation deck = Create(name);
        byte[] file = Export(deck, GifOptions, out GifExportResult result);

        using var image = RasterImage.Decode(file);

        Assert.AreEqual((320, 180, 3), (image.Width, image.Height, image.Metadata.LoopCount));
        Assert.HasCount(result.FrameCount, image.Metadata.FrameDelays);
        Assert.AreEqual(result.TotalDuration.TotalMilliseconds, image.Metadata.FrameDelays.Sum(static delay => delay.TotalMilliseconds));

        // The show is as long as its frames, to the hundredths of a second that the format has.
        double frames = Generate(deck).Sum(static frame => frame.Duration.TotalMilliseconds);
        Assert.AreEqual(frames, result.TotalDuration.TotalMilliseconds, 10);
        Assert.IsGreaterThan(0, frames);
    }

    [TestMethod]
    [TestCategory(TestCategories.Visual)]
    [Requirement("RR-WEB-004")]
    [DataRow("accessible", GifDither.FloydSteinberg, 0.95)]
    [DataRow("animated", GifDither.FloydSteinberg, 0.95)]
    [DataRow("animated", GifDither.None, 0.90)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void DecodedFrames_LookLikeThoseOfTheGenerator(string name, GifDither dither, double least)
    {
        using Presentation deck = Create(name);
        byte[] file = Export(deck, GifOptions with { Dither = dither }, out GifExportResult result);
        var shown = new List<(double End, RgbaImage Image)>();
        double end = 0;
        for (int i = 0; i < result.FrameCount; i++)
        {
            using var image = RasterImage.Decode(file, new DecodeOptions { FrameIndex = i });
            end += image.Metadata.FrameDelays[i].TotalMilliseconds;
            shown.Add((end, ToRgba(image)));
        }

        double worst = 1;
        foreach (RenderedFrame frame in FrameGenerator.Generate(deck, FrameOptions, TestContext.CancellationToken))
        {
            using (frame)
            {
                double middle = (frame.Time + (frame.Duration / 2)).TotalMilliseconds;
                worst = Math.Min(worst, Ssim.Compute(ToRgba(frame.Image!), shown.First(item => item.End > middle).Image));
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{name} {dither}: {worst:F4}"));
        Assert.IsGreaterThanOrEqualTo(least, worst);
    }

    [TestMethod]
    [DoNotParallelize]
    [TestCategory(TestCategories.Visual)]
    [Requirement("TR-WEB-010")]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task ABrowser_ReadsTheTimesAndLoops(BrowserEngine engine)
    {
        // The interface that browsers have for the frames of a picture, and the picture on a canvas for an engine without it.
        const string Read = """
            (async () => {
              const bytes = Uint8Array.from(atob('FILE'), c => c.charCodeAt(0));
              const picture = new Image();
              picture.src = 'data:image/gif;base64,FILE';
              await picture.decode();
              const canvas = document.createElement('canvas');
              canvas.width = picture.naturalWidth; canvas.height = picture.naturalHeight;
              const place = canvas.getContext('2d');
              place.drawImage(picture, 0, 0);
              const first = [...place.getImageData(5, 5, 1, 1).data];
              const result = { size: picture.naturalWidth + 'x' + picture.naturalHeight, first, hasDecoder: 'ImageDecoder' in window };
              if (result.hasDecoder) {
                const decoder = new ImageDecoder({ data: bytes, type: 'image/gif' });
                await decoder.completed; await decoder.tracks.ready;
                const track = decoder.tracks.selectedTrack;
                result.frames = track.frameCount; result.loops = track.repetitionCount; result.ms = 0;
                for (let i = 0; i < track.frameCount; i++) { const { image } = await decoder.decode({ frameIndex: i }); result.ms += image.duration / 1000; image.close(); }
              }
              return JSON.stringify(result);
            })()
            """;
        CancellationToken ct = TestContext.CancellationToken;
        if (BrowserRenderer.Find(engine) is not { } program)
        {
            Assert.Inconclusive(engine + " is not installed. Set PLAYWRIGHT_BROWSERS_PATH to the browsers of Playwright.");
            return;
        }

        using var folder = new TestTempDirectory();
        string page = Path.Combine(folder.Path, "page.html");
        await File.WriteAllTextAsync(page, "<!DOCTYPE html><title>x</title>", ct);
        await using BrowserRenderer browser = await BrowserRenderer.StartAsync(engine, program, ct);
        await browser.GoAsync(new Uri(page).AbsoluteUri, 400, 300, ct);
        foreach (object[] row in Decks)
        {
            using Presentation deck = Create((string)row[0]);
            byte[] file = Export(deck, GifOptions, out GifExportResult result);
            using var image = RasterImage.Decode(file);

            JsonNode read = JsonNode.Parse(await browser.AskAsync(Read.Replace("FILE", Convert.ToBase64String(file), StringComparison.Ordinal), ct))!;

            string what = engine + " " + row[0] + " " + read.ToJsonString();
            TestContext.WriteLine(what);
            Assert.AreEqual("320x180", read["size"]!.GetValue<string>(), what);
            byte[] expected = ToRgba(image).Pixels.AsSpan(((5 * 320) + 5) * 4, 4).ToArray();
            Assert.AreSequenceEqual(expected, read["first"]!.AsArray().Select(static part => part!.GetValue<byte>()).ToArray(), what);
            if (read["hasDecoder"]!.GetValue<bool>())
            {
                Assert.AreEqual(result.FrameCount, read["frames"]!.GetValue<int>(), what);
                Assert.AreEqual(result.TotalDuration.TotalMilliseconds, read["ms"]!.GetValue<double>(), 0.5, what);

                // Chromium and Firefox count what comes after the first time, as the file does; WebKit counts all times.
                Assert.AreEqual(engine == BrowserEngine.WebKit ? GifOptions.LoopCount : GifOptions.LoopCount - 1, read["loops"]!.GetValue<double>(), what);
            }
            else
            {
                Assert.AreNotEqual(BrowserEngine.Chromium, engine, what);
            }
        }
    }

    // TR-WEB-011: a frame begins where the one before ends, at a tick of the clock of the show, and nothing differs the second time.
    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    [Requirement("TR-WEB-011")]
    [DynamicData(nameof(Decks))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Frames_HaveTheirTimesAndCount_AndAreTheSameAgain(string name)
    {
        using Presentation deck = Create(name);
        List<Frame> frames = Generate(deck);

        TimeSpan time = TimeSpan.Zero;
        long index = -1;
        int slide = 0;
        foreach (Frame frame in frames)
        {
            string what = name + " " + frame;
            Assert.AreEqual(time.TotalMilliseconds, frame.Time.TotalMilliseconds, 0.01, what);
            Assert.IsGreaterThan(index, frame.Index, what);
            Assert.AreEqual(frame.Time.TotalSeconds * FrameOptions.FramesPerSecond, frame.Index, 1, what);
            Assert.IsGreaterThan(TimeSpan.Zero, frame.Duration, what);
            Assert.IsInRange(slide, slide + 1, frame.Slide, what);
            Assert.IsTrue(frame.Phase == FramePhase.Hold || frame.Duration.TotalSeconds <= (1 / FrameOptions.FramesPerSecond) + 1e-6, what);
            (time, index, slide) = (time + frame.Duration, frame.Index, frame.Slide);
        }

        Assert.AreEqual(deck.Slides.Count, slide);
        Assert.AreSequenceEqual(frames, Generate(deck));

        // The export of the frames has the same ones.
        var output = new MemoryExportOutput();
        _ = deck.SaveAsFrames(output, FrameOptions);
        using var manifest = JsonDocument.Parse(output.Files["frames.json"]);
        JsonElement[] written = [.. manifest.RootElement.GetProperty("frames").EnumerateArray()];
        Assert.AreSequenceEqual(frames.Select(static frame => frame.Index).ToArray(), written.Select(static frame => frame.GetProperty("index").GetInt64()).ToArray());
        Assert.AreEqual(time.TotalMilliseconds, manifest.RootElement.GetProperty("durationMs").GetDouble(), 0.01);
        var again = new MemoryExportOutput();
        _ = deck.SaveAsFrames(again, FrameOptions);
        Assert.AreSequenceEqual(output.Files.Keys.ToArray(), again.Files.Keys.ToArray());
        foreach ((string path, ReadOnlyMemory<byte> bytes) in output.Files)
        {
            Assert.IsTrue(bytes.Span.SequenceEqual(again.Files[path].Span), path);
        }

        Assert.AreSequenceEqual(Export(deck, GifOptions, out _), Export(deck, GifOptions, out _));
    }

    private static List<Frame> Generate(Presentation deck)
    {
        var frames = new List<Frame>();
        foreach (RenderedFrame frame in FrameGenerator.Generate(deck, FrameOptions))
        {
            using (frame)
            {
                frames.Add(new Frame(frame.Index, frame.Time, frame.Duration, frame.Phase, frame.SlideNumber, Convert.ToHexString(SHA256.HashData(ToRgba(frame.Image!).Pixels))));
            }
        }

        return frames;
    }

    private static byte[] Export(Presentation deck, GifExportOptions options, out GifExportResult result)
    {
        using var file = new MemoryStream();
        result = deck.SaveAsGif(file, options);
        return file.ToArray();
    }

    private static Presentation Create(string name)
    {
        return name switch
        {
            "accessible" => AccessibleDeck.Create(),
            "builds" => Builds(),
            _ => Animated(),
        };
    }

    // The first slides of the deck whose builds PowerPoint was asked about.
    private static Presentation Builds()
    {
        Presentation deck = PowerSharp.Integration.Tests.Animation.CheckDecks.Builds();
        while (deck.Slides.Count > 4)
        {
            deck.Slides.RemoveAt(deck.Slides.Count - 1);
        }

        return deck;
    }

    // A shape that flies over a gradient, and a slide that is pushed in.
    private static Presentation Animated()
    {
        var deck = Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            Slide slide = deck.Slides.Add(deck.Layouts[^1]);
            slide.Shapes.Shapes.Clear();
            slide.Background.SetFill(new GradientFill(
                [new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(250, 60, 20)), new GradientStop(Ratio.FromPercent(100), ColorSpec.FromSrgb(20, 40, 240))], new LinearShading(Angle.FromDegrees(30 + (90 * i)), null), null, TileFlip.None, null));
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(200), Length.FromPoints(150), Length.FromPoints(300), Length.FromPoints(200)));
            shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 255, 255));
            _ = slide.GetOrCreateTiming().MainSequence.AddEffect(
                shape, EffectPresets.Resolve(i == 0 ? EffectType.Fly : EffectType.Fade, effectClass: EffectClass.Entrance), EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromMilliseconds(500) });
        }

        SlideTransition transition = deck.Slides[1].GetOrCreateTransition();
        transition.Set(TransitionKind.Push);
        transition.Duration = TimeSpan.FromMilliseconds(400);
        return deck;
    }

    private static RgbaImage ToRgba(RasterImage image)
    {
        int bytes = image.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        Assert.IsTrue(image.PixelFormat is PixelFormat.Rgb24 or PixelFormat.Rgba32 or PixelFormat.Rgba32Premultiplied, image.PixelFormat.ToString());
        var copy = new RgbaImage(image.Width, image.Height);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                // The slides have no transparent places.
                Span<byte> pixel = copy.Pixels.AsSpan(((y * image.Width) + x) * 4, 4);
                pixel[3] = 255;
                row.Slice(x * bytes, 3).CopyTo(pixel);
            }
        }

        return copy;
    }

    private sealed record Frame(long Index, TimeSpan Time, TimeSpan Duration, FramePhase Phase, int Slide, string Hash);
}
