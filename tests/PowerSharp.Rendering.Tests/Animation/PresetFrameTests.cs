// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>Frames of the P0 presets against those of PowerPoint (T20.28.03, TR-ANI-008).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-ANI-008")]
public sealed class PresetFrameTests
{
    private const double Limit = 0.90;

    // Why a preset cannot reach the limit. The table of docs/testing/animation-reference-frames.md has the same reasons.
    private static readonly Dictionary<string, (double? Limit, string Reason)> s_exceptions = new(StringComparer.Ordinal)
    {
        ["randombars-16"] = (null, "PowerPoint chooses the bars at random"),
        ["randombars-17"] = (null, "PowerPoint chooses the bars at random"),
        ["zoom-20"] = (0.70, "the font of the tests has wider letters than Arial, and they are enlarged up to fourfold"),
        ["zoom-out-19"] = (0.70, "the font of the tests has wider letters than Arial, and they are enlarged up to fourfold"),
        ["turn-down"] = (0.70, "the frame 18 of the video is out of order: the shape is farther there than in the frame 21; the mirrored turn-up runs evenly"),
    };

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Parts()
    {
        return ReferenceFrames.Parts("frames-presets", 10);
    }

    [TestMethod]
    [DynamicData(nameof(Parts))]
    [Timeout(120_000)]
    public void Frames_AreThoseOfPowerPoint(string deck, int first, int count)
    {
        FrameSheet sheet = ReferenceFrames.Sheets().Single(sheet => sheet.Deck == deck);
        double[] moments = ReferenceFrames.Moments(sheet);
        using var presentation = Presentation.Load(ReferenceFrames.Read(deck));
        RgbaImage[,] frames = ReferenceFrames.Frames(sheet, moments.Length);
        var failures = new List<string>();
        for (int row = first; row < first + count; row++)
        {
            Slide slide = presentation.Slides[sheet.FirstSlide - 1 + row];
            var timeline = SlideTimeline.Compile(slide);
            double? limit = s_exceptions.TryGetValue(slide.Name!, out (double? Limit, string Reason) exception) ? exception.Limit : Limit;
            double[] scores = [.. moments.Select((moment, column) => ReferenceFrames.Score(frames[row, column], moment, limit ?? 0, at => Draw(presentation, slide, timeline, at)))];
            ReferenceFrames.Record(deck, slide.Name!, scores);
            string line = slide.Name + ": " + string.Join(' ', scores.Select(static score => score.ToString("F3", CultureInfo.InvariantCulture)));
            TestContext.WriteLine(line + (exception.Reason is { } reason ? " (" + reason + ")" : string.Empty));
            if (scores.Min() < limit)
            {
                failures.Add(line);
            }
        }

        Assert.AreEqual(string.Empty, string.Join('\n', failures));
    }

    [TestMethod]
    [Timeout(120_000)]
    public void AWrongEffectOrMoment_IsBelowTheLimit()
    {
        FrameSheet sheet = ReferenceFrames.Sheets()[0];
        double[] moments = ReferenceFrames.Moments(sheet);
        using var presentation = Presentation.Load(ReferenceFrames.Read(sheet.Deck));
        RgbaImage[,] frames = ReferenceFrames.Frames(sheet, moments.Length);

        // The frames of a wipe from below against a wipe from the left, and those of a movement against the same one 0.12 seconds later.
        Assert.IsLessThan(Limit, Worst("wipe-3", "wipe-1", 0));
        Assert.IsLessThan(Limit, Worst("line-right", "line-right", 0.1));

        double Worst(string expected, string drawn, double late)
        {
            int row = presentation.Slides.IndexOf(presentation.Slides.Single(slide => slide.Name == expected)) - (sheet.FirstSlide - 1);
            Slide slide = presentation.Slides.Single(slide => slide.Name == drawn);
            var timeline = SlideTimeline.Compile(slide);
            return moments.Select((moment, column) => ReferenceFrames.Score(frames[row, column], moment + late, Limit, at => Draw(presentation, slide, timeline, at))).Min();
        }
    }

    private static RgbaImage Draw(Presentation presentation, Slide slide, SlideTimeline timeline, double moment)
    {
        SlideAnimationState state = timeline.Evaluate(new TimelinePosition(0, ReferenceFrames.Duration * moment));
        using var session = RenderSession.Create(presentation, new RenderOptions { AnimationState = state }, TestFonts.Provider);
        return ReferenceFrames.Draw(session.BuildPage(session.GetPages(PageSelection.AllSlides)[presentation.Slides.IndexOf(slide)]).DisplayList);
    }
}
