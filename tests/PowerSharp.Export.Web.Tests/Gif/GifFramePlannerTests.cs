// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Gif;

/// <summary>T30.23.02: when the frames of a GIF file start, and how large they are.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-301")]
[Requirement("FR-WEB-302")]
[Requirement("FR-WEB-303")]
public sealed class GifFramePlannerTests
{
    [TestMethod]
    public void Delays_AddUpToTheDuration_AndAreNeverTooShort()
    {
        for (int fps = 1; fps <= 50; fps++)
        {
            var random = new Random(fps);
            var planner = new GifFramePlanner();
            var starts = new List<long>();
            var exact = new List<double>();
            long index = 0;
            TimeSpan end = TimeSpan.Zero;
            for (int i = 0; i < 400; i++)
            {
                // Now and then a slide holds, and the last frame ends at any time.
                long next = index + (random.Next(20) == 0 ? random.Next(1, 100) : 1);
                end = i < 399 ? At(next) : At(index) + TimeSpan.FromMilliseconds(random.Next(20, 500));
                starts.Add(planner.Next(At(index), end - At(index)));
                exact.Add(At(index).TotalMilliseconds / 10);
                index = next;
            }

            starts.Add(planner.End);
            exact.Add(end.TotalMilliseconds / 10);
            for (int i = 0; i < starts.Count; i++)
            {
                Assert.IsLessThan(1, Math.Abs(starts[i] - exact[i]), $"{fps} frames per second, frame {i}");
                Assert.IsTrue(i == 0 ? starts[0] == 0 : starts[i] - starts[i - 1] >= GifFramePlanner.ShortestDelay, $"{fps} frames per second, frame {i}");
            }

            TimeSpan At(long frame)
            {
                return TimeSpan.FromTicks((long)Math.Round(frame * (double)TimeSpan.TicksPerSecond / fps));
            }
        }
    }

    [TestMethod]
    public void AVeryShortLastFrame_TakesTimeFromTheOneBefore()
    {
        var planner = new GifFramePlanner();

        Assert.AreEqual(0, planner.Next(TimeSpan.Zero, TimeSpan.FromMilliseconds(100)));
        Assert.AreEqual(9, planner.Next(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(5)));
        Assert.AreEqual(11, planner.End);

        // At 50 frames per second there is nothing to take, so the file is a little longer.
        planner = new GifFramePlanner();
        _ = planner.Next(TimeSpan.Zero, TimeSpan.FromMilliseconds(20));
        Assert.AreEqual(2, planner.Next(TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(1)));
        Assert.AreEqual(4, planner.End);
    }

    [TestMethod]
    [DataRow(720d, 540d, 960, 720)]
    [DataRow(960d, 540d, 1280, 720)]
    [DataRow(1440d, 1080d, 1280, 960)]
    [DataRow(540d, 1920d, 360, 1280)]
    [DataRow(4000d, 72d, 1280, 23)]
    public void WithoutASize_FramesHaveThatOfTheSlides_UpTo1280Pixels(double width, double height, int expectedWidth, int expectedHeight)
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        deck.SetSlideSize(new SlideSize(Primitives.Length.FromPoints(width), Primitives.Length.FromPoints(height)));

        Assert.AreEqual(new PixelSize(expectedWidth, expectedHeight), GifFramePlanner.GetFrameSize(deck, new GifExportOptions()));
        Assert.AreEqual(new PixelSize(50, 60), GifFramePlanner.GetFrameSize(deck, new GifExportOptions { FrameSize = new PixelSize(50, 60) }));

        // The drawing has this size too, whichever way the sides are rounded.
        using var file = new MemoryStream();
        _ = deck.SaveAsGif(file, new GifExportOptions { Rendering = HtmlDeck.Hermetic() });
        using var image = RasterImage.Decode(file.ToArray());
        Assert.AreEqual((expectedWidth, expectedHeight), (image.Width, image.Height));
    }

    [TestMethod]
    public void TheOptions_GoToTheGenerator()
    {
        var options = new GifExportOptions
        {
            TransitionFramesPerSecond = 12,
            AnimateShapes = true,
            IncludeHiddenSlides = true,
            DefaultSlideDuration = TimeSpan.FromSeconds(3),
            ClickStepDuration = TimeSpan.FromSeconds(4),
            FrameSize = new PixelSize(10, 20),
        };

        FrameGenerationOptions frames = GifFramePlanner.ToFrameOptions(options);

        Assert.AreEqual(12, frames.FramesPerSecond);
        Assert.IsTrue(frames is { AnimateShapes: true, IncludeHiddenSlides: true, IncludeTransitions: true, Content: FrameContent.Images });
        Assert.AreEqual((TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(4)), (frames.DefaultSlideDuration, frames.ClickStepDuration));
        Assert.AreEqual(options.FrameSize, frames.FrameSize);
        Assert.IsFalse(GifFramePlanner.ToFrameOptions(new GifExportOptions()).AnimateShapes);
    }

    [TestMethod]
    public void TheDefaults_AreThoseOfTheSpec_AndWrongValuesAreRefused()
    {
        var options = new GifExportOptions();
        options.Validate();
        Assert.IsTrue(options is
        {
            FrameSize: null, IncludeHiddenSlides: false, TransitionFramesPerSecond: 25, AnimateShapes: false, LoopCount: 0, Palette: GifPalette.PerFrame, Dither: GifDither.FloydSteinberg, OptimizeFrames: true,
        });
        Assert.AreEqual((TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)), (options.DefaultSlideDuration, options.ClickStepDuration));

        (string Name, GifExportOptions Options)[] wrong =
        [
            ("FrameSize", options with { FrameSize = new PixelSize(0, 10) }),
            ("FrameSize", options with { FrameSize = new PixelSize(10, 16_385) }),
            ("FrameSize", options with { FrameSize = new PixelSize(16_384, 4_097) }),
            ("TransitionFramesPerSecond", options with { TransitionFramesPerSecond = 0 }),
            ("TransitionFramesPerSecond", options with { TransitionFramesPerSecond = 51 }),
            ("DefaultSlideDuration", options with { DefaultSlideDuration = TimeSpan.Zero }),
            ("ClickStepDuration", options with { ClickStepDuration = TimeSpan.FromDays(2) }),
            ("LoopCount", options with { LoopCount = -1 }),
            ("LoopCount", options with { LoopCount = 65_536 }),
            ("Palette", options with { Palette = (GifPalette)9 }),
            ("Dither", options with { Dither = (GifDither)9 }),
            ("Pages", options with { Pages = null! }),
            ("Rendering", options with { Rendering = null! }),
            ("Runtime", options with { Runtime = null! }),
        ];
        foreach ((string name, GifExportOptions bad) in wrong)
        {
            Assert.AreEqual(name, Assert.ThrowsExactly<ArgumentException>(bad.Validate).ParamName);
        }
    }
}
