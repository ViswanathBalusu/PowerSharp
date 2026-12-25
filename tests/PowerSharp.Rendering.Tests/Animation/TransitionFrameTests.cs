// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>Frames of every transition kind against those of PowerPoint (T20.28.04, TR-ANI-008).</summary>
/// <remarks>
/// The limits are steps, not measured scores. 0.90 is for what is drawn by the same rule. At 0.75 the edges of the slide pictures are off by a few of 320 pixels. At 0.50 the pieces are the same ones in about the same places; the
/// picture of a wrong slide is below that. A kind that is below 0.50 has no limit, because one would prove nothing: it is named as not matching in the table of docs/testing/animation-reference-frames.md and in docs/animation/transitions.md.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-ANI-008")]
public sealed class TransitionFrameTests
{
    private const double Exact = 0.90;
    private const double Approximate = 0.75;
    private const double Least = 0.50;
    private const string Perspective = "pieces turn in space, and the distance of the eye is an approximation";
    private const string Shape = "the form of the bent or broken page and its light are drawn from the public description";
    private const string AtRandom = "PowerPoint chooses pieces or their moments at random";
    private const string NoMatch = "does not match: the pieces, their ways and their number are only known from the public description";

    private static readonly Dictionary<TransitionKind, (double? Limit, string Reason)> s_exceptions = new()
    {
        [TransitionKind.Blinds] = (Least, Perspective),
        [TransitionKind.Doors] = (Least, Perspective),
        [TransitionKind.Window] = (Least, Perspective),
        [TransitionKind.Warp] = (Least, Perspective),
        [TransitionKind.Flythrough] = (Least, Perspective),
        [TransitionKind.Gallery] = (Least, Perspective),
        [TransitionKind.Conveyor] = (Least, Perspective),
        [TransitionKind.Ferris] = (Least, Perspective),
        [TransitionKind.Switch] = (Least, Perspective),
        [TransitionKind.Flip] = (Least, Perspective),
        [TransitionKind.Cube] = (Least, Perspective),
        [TransitionKind.Box] = (Least, Perspective),
        [TransitionKind.Rotate] = (Least, Perspective),
        [TransitionKind.Orbit] = (Least, Perspective),
        [TransitionKind.Airplane] = (Least, Shape),
        [TransitionKind.Origami] = (Least, Shape),
        [TransitionKind.PageCurlDouble] = (Least, Shape),
        [TransitionKind.PeelOff] = (Least, Shape),
        [TransitionKind.FallOver] = (Least, Shape),
        [TransitionKind.Curtains] = (Least, Shape),
        [TransitionKind.PageCurlSingle] = (Least, Shape),
        [TransitionKind.Drape] = (Least, Shape),
        [TransitionKind.Wind] = (null, Shape),
        [TransitionKind.Prestige] = (null, Shape),
        [TransitionKind.Crush] = (Least, Shape),
        [TransitionKind.Checker] = (null, "each square starts to turn at its own moment, by a rule that is not known"),
        [TransitionKind.RandomBar] = (null, AtRandom),
        [TransitionKind.Dissolve] = (null, AtRandom),
        [TransitionKind.Random] = (null, "PowerPoint chooses the kind at random"),
        [TransitionKind.Glitter] = (null, AtRandom),
        [TransitionKind.Fracture] = (null, AtRandom),
        [TransitionKind.Honeycomb] = (null, NoMatch),
        [TransitionKind.Vortex] = (null, NoMatch),
        [TransitionKind.Shred] = (null, NoMatch),
    };

    // One frame of one direction, by the name of its slide and its column.
    private static readonly Dictionary<(string Slide, int Column), string> s_outOfOrder = new()
    {
        [("transition 3917", 0)] = "the video is ahead in this one frame; the three other directions of the cube are not",
    };

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Parts()
    {
        return ReferenceFrames.Parts("frames-transitions", 6);
    }

    [TestMethod]
    [DynamicData(nameof(Parts))]
    [Timeout(240_000)]
    public void Frames_AreThoseOfPowerPoint(string deck, int first, int count)
    {
        FrameSheet sheet = ReferenceFrames.Sheets().Single(sheet => sheet.Deck == deck);
        double[] moments = ReferenceFrames.Moments(sheet);
        using var presentation = Presentation.Load(ReferenceFrames.Read(deck));
        RgbaImage[,] frames = ReferenceFrames.Frames(sheet, moments.Length);
        using var session = RenderSession.Create(presentation, new RenderOptions(), TestFonts.Provider);
        IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides);
        var failures = new List<string>();
        for (int row = first; row < first + count; row++)
        {
            int index = sheet.FirstSlide - 1 + row;
            DisplayList before = session.BuildPage(pages[index - 1]).DisplayList;
            DisplayList after = session.BuildPage(pages[index]).DisplayList;
            EffectiveTransition transition = presentation.Slides[index].GetEffectiveTransition();
            string slide = presentation.Slides[index].Name!;
            double? limit = s_exceptions.TryGetValue(transition.Kind, out (double? Limit, string Reason) exception) ? exception.Limit
                : TransitionComposer.GetFidelity(transition.Kind) == TransitionFidelity.Exact ? Exact : Approximate;
            double[] scores = [.. moments.Select((moment, column) => ReferenceFrames.Score(frames[row, column], moment, limit ?? 0, at => ReferenceFrames.Draw(TransitionComposer.Compose(transition, at, before, after))))];
            double[] fades = [.. moments.Select((moment, column) => ReferenceFrames.Score(frames[row, column], moment, 0, at => ReferenceFrames.Draw(TransitionComposer.Compose(TransitionKind.Fade, new ThroughBlackOptions(false), at, before, after))))];
            string name = transition.Kind + " " + transition.Options;
            ReferenceFrames.Record(deck, name, scores, fades);
            string line = slide + " " + name + ": " + string.Join(' ', scores.Concat(fades).Select(static score => score.ToString("F3", CultureInfo.InvariantCulture)));
            TestContext.WriteLine(line + (exception.Reason is { } reason ? " (" + reason + ")" : string.Empty));
            if (scores.Where((_, column) => !s_outOfOrder.ContainsKey((slide, column))).Min() < limit)
            {
                failures.Add(line);
            }
        }

        Assert.AreEqual(string.Empty, string.Join('\n', failures));
    }

    [TestMethod]
    [Timeout(120_000)]
    public void AWrongDirectionOrMomentOrSlide_IsBelowTheLimit()
    {
        FrameSheet sheet = ReferenceFrames.Sheets().First(static sheet => sheet.Deck.EndsWith("transitions-1", StringComparison.Ordinal));
        double[] moments = ReferenceFrames.Moments(sheet);
        using var presentation = Presentation.Load(ReferenceFrames.Read(sheet.Deck));
        RgbaImage[,] frames = ReferenceFrames.Frames(sheet, moments.Length);
        using var session = RenderSession.Create(presentation, new RenderOptions(), TestFonts.Provider);
        IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides);
        int index = presentation.Slides.IndexOf(presentation.Slides.First(static slide => slide.GetEffectiveTransition() is { Kind: TransitionKind.Cover, Options: EightDirectionOptions { Direction: EightDirection.Left } }));
        int row = index - (sheet.FirstSlide - 1);
        DisplayList before = session.BuildPage(pages[index - 1]).DisplayList;
        DisplayList after = session.BuildPage(pages[index]).DisplayList;

        Assert.IsLessThan(Exact, Worst(EightDirection.Right, 0));
        Assert.IsLessThan(Exact, Worst(EightDirection.Left, 0.1));

        // The new slide where PowerPoint still shows the old one.
        Assert.IsLessThan(Least, ReferenceFrames.Score(frames[row, 0], 1, 0, at => ReferenceFrames.Draw(after)));

        double Worst(EightDirection direction, double late)
        {
            return moments.Select((moment, column) => ReferenceFrames.Score(frames[row, column], moment + late, Exact, at => ReferenceFrames.Draw(TransitionComposer.Compose(TransitionKind.Cover, new EightDirectionOptions(direction), at, before, after)))).Min();
        }
    }
}
