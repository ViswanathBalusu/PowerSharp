// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Gif;

/// <summary>T30.23.04: whole GIF files, with and without what does not change.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-300")]
[Requirement("FR-WEB-301")]
[Requirement("FR-WEB-303")]
[Requirement("FR-WEB-305")]
[Requirement("FR-WEB-307")]
[Requirement("TR-WEB-010")]
public sealed class GifFrameOptimizerTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DataRow(GifPalette.PerFrame, GifDither.FloydSteinberg)]
    [DataRow(GifPalette.PerFrame, GifDither.None)]
    [DataRow(GifPalette.Global, GifDither.FloydSteinberg)]
    [DataRow(GifPalette.Global, GifDither.None)]
    public void OptimizedFrames_ShowTheSamePictures(GifPalette palette, GifDither dither)
    {
        using Presentation deck = GifShow.Create();
        GifExportOptions options = GifShow.s_options with { Palette = palette, Dither = dither };

        byte[] optimized = GifShow.Export(deck, options, out GifExportResult small);
        byte[] whole = GifShow.Export(deck, options with { OptimizeFrames = false }, out GifExportResult large);

        List<(long Start, byte[] Pixels)> expected = GifShow.Play(whole);
        List<(long Start, byte[] Pixels)> actual = GifShow.Play(optimized);
        Assert.AreSequenceEqual(expected.Select(static frame => frame.Start).ToArray(), actual.Select(static frame => frame.Start).ToArray());
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.AreSequenceEqual(expected[i].Pixels, actual[i].Pixels);
        }

        Assert.IsGreaterThan(5, expected.Count);
        Assert.IsLessThan(whole.Length, optimized.Length);
        Assert.IsLessThanOrEqualTo(large.FrameCount, small.FrameCount);
        Assert.AreEqual(large.TotalDuration, small.TotalDuration);
        Assert.AreSequenceEqual(optimized, GifShow.Export(deck, options, out _));
    }

    [TestMethod]
    public void TheShow_HasItsTimesLoopsAndSummary()
    {
        using Presentation deck = GifShow.Create();
        var progress = new List<string>();
        GifExportOptions options = GifShow.s_options with { LoopCount = 3, Runtime = new ExportRuntimeOptions { Progress = new Reports(progress) } };

        byte[] file = GifShow.Export(deck, options, out GifExportResult result);

        // The first slide: 200 ms, a click that fades for 300 ms, 200 ms. The second one: a push of 400 ms and 500 ms.
        using var image = RasterImage.Decode(file);
        Assert.AreEqual((96, 54, 3), (image.Width, image.Height, image.Metadata.LoopCount));
        Assert.AreEqual(1600d, result.TotalDuration.TotalMilliseconds);
        Assert.AreEqual(1600d, image.Metadata.FrameDelays.Sum(static delay => delay.TotalMilliseconds));
        Assert.HasCount(result.FrameCount, image.Metadata.FrameDelays);
        Assert.AreEqual("gif 2", result.Summary.Format + " " + result.Summary.PageCount);
        Assert.AreEqual("1/2 write, 2/2 write", string.Join(", ", progress));

        // The push begins with the picture of the first slide, which is not written again.
        _ = GifShow.Export(deck, options with { AnimateShapes = false }, out result);
        Assert.AreEqual((5, 1400d), (result.FrameCount, result.TotalDuration.TotalMilliseconds));
        _ = GifShow.Export(deck, options with { AnimateShapes = false, OptimizeFrames = false }, out result);
        Assert.AreEqual((6, 1400d), (result.FrameCount, result.TotalDuration.TotalMilliseconds));
    }

    [TestMethod]
    public void SlidesThatLookTheSame_AreOneFrame_AndLongTimesStay()
    {
        using Presentation deck = HtmlDeck.Create([], [], []);
        deck.Slides[1].Hidden = true;
        GifExportOptions options = GifShow.s_options with { DefaultSlideDuration = TimeSpan.FromMinutes(6) };

        byte[] file = GifShow.Export(deck, options, out GifExportResult result);

        // 720 s are more than one delay can hold.
        Assert.AreEqual((2, 720d), (result.FrameCount, result.TotalDuration.TotalSeconds));
        Assert.HasCount(1, GifShow.Play(file));

        _ = GifShow.Export(deck, options with { IncludeHiddenSlides = true, OptimizeFrames = false }, out result);
        Assert.AreEqual((3, 1080d), (result.FrameCount, result.TotalDuration.TotalSeconds));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BesideTheSlide_IsTheColorOfItsBackground(bool isTransition)
    {
        using Presentation deck = HtmlDeck.Create([], []);
        deck.Slides[1].Background.SetFill(Fill.Solid(ColorSpec.FromSrgb(10, 120, 60)));
        if (isTransition)
        {
            SlideTransition transition = deck.Slides[1].GetOrCreateTransition();
            transition.Set(TransitionKind.Push);
            transition.Duration = TimeSpan.FromMilliseconds(400);
        }

        List<(long Start, byte[] Pixels)> frames = GifShow.Play(GifShow.Export(deck, GifShow.s_options with { FrameSize = new PixelSize(60, 60) }, out _));

        Assert.AreSequenceEqual(new byte[] { 255, 255, 255, 255 }, frames[0].Pixels[..4]);
        Assert.AreSequenceEqual(new byte[] { 10, 120, 60, 255 }, frames[1].Pixels[..4]);
        Assert.AreSequenceEqual(new byte[] { 10, 120, 60, 255 }, frames[^1].Pixels[^4..]);
        Assert.HasCount(isTransition ? 6 : 2, frames);
    }

    [TestMethod]
    [DataRow(GifPalette.PerFrame)]
    [DataRow(GifPalette.Global)]
    public void AFileOverTheLimit_Fails(GifPalette palette)
    {
        using Presentation deck = GifShow.Create();
        var sink = new CollectingDiagnosticsSink();
        GifExportOptions options = GifShow.s_options with { Palette = palette, Runtime = new ExportRuntimeOptions { Diagnostics = sink } };
        byte[] file = GifShow.Export(deck, options, out _);
        using var output = new MemoryStream();

        Assert.AreEqual(file.Length, deck.SaveAsGif(output, WithLimit(file.Length)).Summary.BytesWritten);
        output.SetLength(0);
        WebExportException exception = Assert.ThrowsExactly<WebExportException>(() => _ = deck.SaveAsGif(output, WithLimit(file.Length - 1)));

        Assert.AreEqual("PS3019", exception.Code.ToString());
        Assert.AreEqual("PS3019", string.Join(' ', sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())));
        Assert.IsLessThan(file.Length, output.Length);

        GifExportOptions WithLimit(long bytes)
        {
            return options with { Runtime = options.Runtime with { Limits = ResourceLimits.Server with { MaxExportBytes = bytes } } };
        }
    }

    [TestMethod]
    [DataRow(GifPalette.PerFrame)]
    [DataRow(GifPalette.Global)]
    public void ShowsThatCannotBeWritten_WriteNothing_AndSaySoOnce(GifPalette palette)
    {
        using Presentation deck = GifShow.Create();
        var sink = new CollectingDiagnosticsSink();
        GifExportOptions options = GifShow.s_options with { Palette = palette, Rendering = HtmlDeck.Hermetic() with { Diagnostics = sink } };
        using var output = new MemoryStream();

        using Presentation film = HtmlDeck.Create([.. Enumerable.Repeat(Array.Empty<string>(), 40)]);
        foreach (Slide slide in film.Slides)
        {
            slide.GetOrCreateTransition().Set(TransitionKind.Fade);
            slide.GetOrCreateTransition().Duration = TimeSpan.FromSeconds(59);
        }

        PowerSharpException many = Assert.ThrowsExactly<PowerSharpException>(() => _ = film.SaveAsGif(output, options with { TransitionFramesPerSecond = 50 }));
        using var source = new CancellationTokenSource();
        source.Cancel();
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => _ = deck.SaveAsGif(output, options, source.Token));
        foreach (Slide slide in deck.Slides)
        {
            slide.Hidden = true;
        }

        WebExportException none = Assert.ThrowsExactly<WebExportException>(() => _ = deck.SaveAsGif(output, options));

        Assert.AreEqual("PS3020 PS3021", many.Code + " " + none.Code);
        Assert.AreEqual("PS3020 PS3021", string.Join(' ', sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void AChangeDuringTheExport_IsReported()
    {
        using Presentation deck = GifShow.Create();
        var progress = new Action(() => deck.Slides[1].Hidden = true);
        GifExportOptions options = GifShow.s_options with { Runtime = new ExportRuntimeOptions { Progress = new Changes(progress) } };

        WebExportException exception = Assert.ThrowsExactly<WebExportException>(() => _ = deck.SaveAsGif(new MemoryStream(), options));

        Assert.AreEqual("PS3001", exception.Code.ToString());
    }

    private sealed class Reports(List<string> reports) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            reports.Add($"{value.PagesDone}/{value.PageCount} {value.Phase}");
        }
    }

    private sealed class Changes(Action change) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            change();
        }
    }
}
