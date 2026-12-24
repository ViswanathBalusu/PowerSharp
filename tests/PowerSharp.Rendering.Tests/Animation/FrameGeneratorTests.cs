// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>T30.22.01: which frames a show has.</summary>
[TestClass]
public sealed class FrameGeneratorTests
{
    private static readonly int[] s_all = [1, 2, 3];
    private static readonly int[] s_shown = [1, 2];
    private static readonly int[] s_second = [2];
    private static readonly string[] s_still = ["0 slide 1 at 0+0 for 2000 Hold", "20 slide 2 at 2000+0 for 2000 Hold", "40 slide 3 at 4000+0 for 3000 Hold"];

    // 25 slides take 250 ms; the frames at 0, 100 and 200 ms see the slides 1, 11 and 21, and the last slide is seen at the end.
    private static readonly string[] s_short = ["0 slide 1 at 0+0 for 100 Hold", "1 slide 11 at 100+0 for 100 Hold", "2 slide 21 at 200+0 for 100 Hold", "3 slide 25 at 300+60 for 100 Hold"];

    [TestMethod]
    [Requirement("FR-WEB-320")]
    [Requirement("FR-WEB-324")]
    public void Generate_ThreeSlides_HasTheFramesOfEachAndOneForTheRest()
    {
        using TestSceneEnvironment scene = FrameShow.Create();

        string[] frames = Describe(scene.Presentation, FrameShow.Lists);

        string[] expected =
        [
            "0 slide 1 at 0+0 for 2000 Hold",
            .. Enumerable.Range(0, 5).Select(static i => Line(20 + i, i * 100, 100, "Transition")),
            .. Enumerable.Range(5, 10).Select(static i => Line(20 + i, i * 100, 100, "Hold")),
            .. Enumerable.Range(15, 10).Select(static i => Line(20 + i, i * 100, 100, "Animation")),
            Line(45, 2500, 1000, "Hold"),
            "55 slide 3 at 5500+0 for 3000 Hold",
        ];
        Assert.AreSequenceEqual(expected, frames);

        static string Line(int index, int slideTime, int duration, string phase)
        {
            return FormattableString.Invariant($"{index} slide 2 at {2000 + slideTime}+{slideTime} for {duration} {phase}");
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-321")]
    [DataRow(1.0)]
    [DataRow(24.0)]
    [DataRow(29.97)]
    [DataRow(30.0)]
    [DataRow(120.0)]
    public void Generate_AnyRate_HasTimesWithoutDriftAndNoGaps(double rate)
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        FrameGenerationOptions options = FrameShow.Lists with { FramesPerSecond = rate };

        RenderedFrame[] frames = [.. FrameGenerator.Generate(scene.Presentation, options)];

        for (int i = 0; i < frames.Length; i++)
        {
            Assert.AreEqual((long)Math.Round(frames[i].Index * (double)TimeSpan.TicksPerSecond / rate), frames[i].Time.Ticks, 1);
            Assert.IsGreaterThan(TimeSpan.Zero, frames[i].Duration);
            if (i > 0)
            {
                Assert.AreEqual(frames[i].Time, frames[i - 1].Time + frames[i - 1].Duration);
                Assert.IsGreaterThan(frames[i - 1].Index, frames[i].Index);
            }
        }

        Assert.AreEqual(TimeSpan.FromSeconds(8.5), frames[^1].Time + frames[^1].Duration);
        Assert.AreSequenceEqual(s_all, frames.Select(static frame => frame.SlideNumber).Distinct().ToArray());
    }

    [TestMethod]
    [Requirement("FR-WEB-321")]
    public void Generate_AnimatedSlide_HasTheFramesOfTheTimeline()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        scene.Presentation.Slides.RemoveAt(0);
        var enumeration = new FrameEnumerationOptions { FramesPerSecond = 10, Advance = AdvancePolicy.ClickAfterDelay, ClickDelay = TimeSpan.FromSeconds(1) };
        AnimationFrame[] timeline = [.. PresentationTimeline.EnumerateFrames(scene.Presentation.Slides, enumeration).Take(25).Select(static frame => frame.Frame)];

        AnimationFrame[] frames = [.. FrameGenerator.Generate(scene.Presentation, FrameShow.Lists).Take(25).Select(static frame => frame.State)];

        for (int i = 0; i < timeline.Length; i++)
        {
            Assert.AreEqual(timeline[i].Index, frames[i].Index);
            Assert.AreEqual(timeline[i].Time, frames[i].Time);
            Assert.AreEqual(timeline[i].TransitionProgress, frames[i].TransitionProgress);
            Assert.AreEqual(timeline[i].SameAsPrevious, frames[i].SameAsPrevious);
            Assert.AreEqual(timeline[i].Position, frames[i].Position);
            Assert.IsTrue(timeline[i].State.LooksLike(frames[i].State));
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-324")]
    public void Generate_NothingMoves_IsMarkedAsTheSame()
    {
        using TestSceneEnvironment scene = FrameShow.Create();

        RenderedFrame[] frames = [.. FrameGenerator.Generate(scene.Presentation, FrameShow.Lists)];

        Assert.AreSequenceEqual(Enumerable.Range(26, 9).Select(static index => (long)index).ToArray(), frames.Where(static frame => frame.SameAsPrevious).Select(static frame => frame.Index).ToArray());
        Assert.IsTrue(frames.All(frame => frame.Slide == ElementRef.Of(scene.Presentation.Slides[frame.SlideNumber - 1])));
        Assert.IsTrue(frames.All(static frame => frame.DisplayList is not null && frame.Image is null));
    }

    [TestMethod]
    [Requirement("FR-WEB-320")]
    public void Generate_WithoutAnimations_ShowsTheSlidesAsDeclared()
    {
        using TestSceneEnvironment scene = FrameShow.Create();

        string[] frames = Describe(scene.Presentation, FrameShow.Lists with { AnimateShapes = false, IncludeTransitions = false });
        string[] transitions = Describe(scene.Presentation, FrameShow.Lists with { AnimateShapes = false });

        Assert.AreSequenceEqual(s_still, frames);
        Assert.HasCount(8, transitions);
        Assert.AreEqual("25 slide 2 at 2500+500 for 2000 Hold", transitions[6]);
    }

    [TestMethod]
    [Requirement("FR-WEB-320")]
    public void Generate_AdvanceAfterShorterThanTheAnimations_DoesNotCutThem()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        scene.Presentation.Slides[1].GetOrCreateTransition().AdvanceAfter = TimeSpan.FromMilliseconds(200);

        RenderedFrame last = FrameGenerator.Generate(scene.Presentation, FrameShow.Lists).Last(static frame => frame.SlideNumber == 2);

        Assert.AreEqual(45, last.Index);
        Assert.AreEqual(TimeSpan.FromSeconds(1), last.Duration);
    }

    [TestMethod]
    [Requirement("FR-WEB-320")]
    public void Generate_SlidesShorterThanAFrame_AreSkippedExceptTheLast()
    {
        using var scene = new TestSceneEnvironment(slides: 25);

        string[] frames = Describe(scene.Presentation, FrameShow.Lists with { DefaultSlideDuration = TimeSpan.FromMilliseconds(10) });

        Assert.AreSequenceEqual(s_short, frames);
    }

    [TestMethod]
    [Requirement("FR-WEB-320")]
    public void Generate_SelectionAndHiddenSlides_ShowsWhatIsSelected()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        scene.Presentation.Slides[2].Hidden = true;

        Assert.AreSequenceEqual(s_shown, Slides(FrameShow.Lists));
        Assert.AreSequenceEqual(s_all, Slides(FrameShow.Lists with { IncludeHiddenSlides = true }));
        Assert.AreSequenceEqual(s_second, Slides(FrameShow.Lists with { Pages = ExportPageSelection.Parse("2") }));

        int[] Slides(FrameGenerationOptions options)
        {
            return [.. FrameGenerator.Generate(scene.Presentation, options).Select(static frame => frame.SlideNumber).Distinct()];
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-325")]
    public void Generate_MoreFramesThanAllowed_FailsBeforeTheFirst()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        FrameGenerationOptions options = FrameShow.Lists with { Rendering = FrameShow.Lists.Rendering with { Diagnostics = scene.Sink } };

        Assert.HasCount(28, FrameGenerator.Generate(scene.Presentation, options with { MaxFrames = 28 }).ToArray());
        Assert.IsEmpty(scene.Sink.Diagnostics);
        PowerSharpException sync = Assert.ThrowsExactly<PowerSharpException>(() => _ = FrameGenerator.Generate(scene.Presentation, options with { MaxFrames = 27 }));
        PowerSharpException async = Assert.ThrowsExactly<PowerSharpException>(() => _ = FrameGenerator.GenerateAsync(scene.Presentation, options with { MaxFrames = 27 }));

        Assert.AreEqual("PS3020", sync.Code.ToString());
        Assert.AreEqual("PS3020", async.Code.ToString());
        Assert.Contains("28", sync.Message);
        Assert.AreEqual("PS3020 PS3020", string.Join(' ', scene.Sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())));
    }

    [TestMethod]
    [Requirement("FR-WEB-325")]
    public void Generate_LongestShow_IsRefusedWithoutEnumeratingIt()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AutoShape shape = AnimatedSceneProbe.AddFilled(slide.Shapes.Shapes, 0, 0, 100, 100);
        for (int i = 0; i < 20; i++)
        {
            FrameShow.Animate(slide, shape, EffectType.Fade);
        }

        FrameGenerationOptions options = FrameShow.Lists with { FramesPerSecond = 120, ClickStepDuration = TimeSpan.FromDays(1), MaxFrames = FrameGenerationOptions.LargestMaxFrames };

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => _ = FrameGenerator.Generate(scene.Presentation, options));

        Assert.AreEqual("PS3020", exception.Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-WEB-320")]
    public void Options_OutOfRange_NameTheProperty()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        (string Name, FrameGenerationOptions Options)[] cases =
        [
            ("FramesPerSecond", new() { FramesPerSecond = 0.5 }),
            ("FramesPerSecond", new() { FramesPerSecond = 121 }),
            ("FramesPerSecond", new() { FramesPerSecond = double.NaN }),
            ("FrameSize", new() { FrameSize = new PixelSize(0, 10) }),
            ("DefaultSlideDuration", new() { DefaultSlideDuration = TimeSpan.Zero }),
            ("DefaultSlideDuration", new() { DefaultSlideDuration = TimeSpan.MaxValue }),
            ("ClickStepDuration", new() { ClickStepDuration = TimeSpan.FromTicks(-1) }),
            ("Content", new() { Content = (FrameContent)2 }),
            ("Pages", new() { Pages = null! }),
            ("MaxFrames", new() { MaxFrames = 0 }),
            ("MaxFrames", new() { MaxFrames = 1_000_001 }),
            ("Rendering", new() { Rendering = null! }),
        ];

        foreach ((string name, FrameGenerationOptions options) in cases)
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(() => _ = FrameGenerator.Generate(scene.Presentation, options));
            Assert.AreEqual(name, exception.ParamName);
        }

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => _ = FrameGenerator.Generate(null!));
    }

    private static string[] Describe(Presentation presentation, FrameGenerationOptions options)
    {
        return
        [
            .. FrameGenerator.Generate(presentation, options).Select(static frame => string.Create(
                CultureInfo.InvariantCulture,
                $"{frame.Index} slide {frame.SlideNumber} at {frame.Time.TotalMilliseconds}+{frame.SlideTime.TotalMilliseconds} for {frame.Duration.TotalMilliseconds} {frame.Phase}")),
        ];
    }
}
