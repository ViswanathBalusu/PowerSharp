// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Frames;

/// <summary>T30.22.05: the frames of a show as files.</summary>
[TestClass]
[Requirement("FR-WEB-330")]
public sealed class FramesExportTests
{
    private static readonly string[] s_files =
        ["frames/frame-000000.png", "frames/frame-000020.png", "frames/frame-000021.png", "frames/frame-000022.png", "frames.json"];

    private static readonly FrameGenerationOptions s_options = new() { FramesPerSecond = 10, FrameSize = new PixelSize(64, 36) };

    [TestMethod]
    public void SaveAsFrames_TwoSlides_WritesPicturesAndManifest()
    {
        using Presentation presentation = CreateShow();
        var output = new MemoryExportOutput();

        FramesExportResult result = presentation.SaveAsFrames(output, s_options with { Content = FrameContent.DisplayLists });

        Assert.AreSequenceEqual(s_files, result.Files.ToArray());
        Assert.AreEqual("frames", result.Summary.Format);
        Assert.AreEqual(4, result.Summary.PageCount);
        Assert.AreEqual(result.Files.Sum(path => (long)output.Files[path].Length), result.Summary.BytesWritten);
        using var json = JsonDocument.Parse(output.Files["frames.json"]);
        JsonElement root = json.RootElement;
        Assert.AreEqual(1, root.GetProperty("version").GetInt32());
        Assert.AreEqual(10, root.GetProperty("framesPerSecond").GetDouble());
        Assert.AreEqual((64, 36), (root.GetProperty("width").GetInt32(), root.GetProperty("height").GetInt32()));
        Assert.AreEqual(4200, root.GetProperty("durationMs").GetDecimal());
        string[] frames =
        [
            .. root.GetProperty("frames").EnumerateArray().Select(static frame =>
                $"{frame.GetProperty("index")} {frame.GetProperty("file")} {frame.GetProperty("slideNumber")} {frame.GetProperty("timeMs")} {frame.GetProperty("durationMs")} {frame.GetProperty("phase")} {frame.GetProperty("sameAsPrevious")}"),
        ];
        Assert.AreEqual(
            """
            0 frames/frame-000000.png 1 0 2000 hold False
            20 frames/frame-000020.png 2 2000 100 transition False
            21 frames/frame-000021.png 2 2100 100 transition False
            22 frames/frame-000022.png 2 2200 2000 hold False
            """.ReplaceLineEndings("\n"),
            string.Join('\n', frames));
        Assert.AreEqual(ElementRef.Of(presentation.Slides[1]).ToString(), root.GetProperty("frames")[1].GetProperty("slide").GetString());
    }

    [TestMethod]
    public void SaveAsFrames_Pictures_AreThoseOfTheGenerator()
    {
        using Presentation presentation = CreateShow();
        var output = new MemoryExportOutput();

        _ = presentation.SaveAsFrames(output, s_options);

        foreach (RenderedFrame frame in FrameGenerator.Generate(presentation, s_options))
        {
            using (frame)
            {
                using var expected = new MemoryStream();
                frame.Image!.Encode(expected, new PngEncoderOptions());
                Assert.AreSequenceEqual(expected.ToArray(), output.Files[FormattableString.Invariant($"frames/frame-{frame.Index:D6}.png")].ToArray());
            }
        }
    }

    [TestMethod]
    public void SaveAsFrames_AnyCulture_WritesTheSameManifest()
    {
        using Presentation presentation = CreateShow();
        CultureInfo before = CultureInfo.CurrentCulture;
        string invariant = Manifest(presentation);
        try
        {
            // The tests run without culture data, so the culture is made here.
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            comma.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = comma;
            Assert.AreEqual(invariant, Manifest(presentation));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        // 30 frames per second have no whole milliseconds.
        Assert.Contains("\"timeMs\": 2033.3333", invariant);
        Assert.EndsWith("}\n", invariant);

        static string Manifest(Presentation presentation)
        {
            var output = new MemoryExportOutput();
            _ = presentation.SaveAsFrames(output, s_options with { FramesPerSecond = 30 });
            return Encoding.UTF8.GetString(output.Files["frames.json"].Span);
        }
    }

    [TestMethod]
    public void SaveAsFrames_NoSlideOrTooManyFrames_WritesNothing()
    {
        using Presentation presentation = CreateShow();
        var output = new MemoryExportOutput();
        var sink = new CollectingDiagnosticsSink();
        FrameGenerationOptions options = s_options with { Rendering = new RenderOptions { Diagnostics = sink } };

        PowerSharpException many = Assert.ThrowsExactly<PowerSharpException>(() => _ = presentation.SaveAsFrames(output, options with { MaxFrames = 3 }));
        foreach (Slide slide in presentation.Slides)
        {
            slide.Hidden = true;
        }

        WebExportException none = Assert.ThrowsExactly<WebExportException>(() => _ = presentation.SaveAsFrames(output, options));

        Assert.AreEqual("PS3020", many.Code.ToString());
        Assert.AreEqual("PS3021", none.Code.ToString());
        Assert.AreEqual("PS3020 PS3021", string.Join(' ', sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())));
        Assert.IsEmpty(output.Files);
    }

    // The second slide fades in for 200 ms.
    private static Presentation CreateShow()
    {
        Presentation presentation = HtmlDeck.Create([[], []]);
        SlideTransition transition = presentation.Slides[1].GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.Duration = TimeSpan.FromMilliseconds(200);
        return presentation;
    }
}
