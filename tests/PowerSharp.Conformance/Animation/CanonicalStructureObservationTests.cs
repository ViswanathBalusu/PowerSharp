// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Animation;

/// <summary>What PowerSharp reads from the animation decks of PowerPoint against the observations in <c>corpus/animation/structure/README.md</c> and <c>corpus/animation/timing/README.md</c> (T20.09.06, T20.06.05).</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("FR-ANI-113")]
[Requirement("FR-ANI-260")]
[Requirement("FR-ANI-261")]
[Requirement("FR-ANI-262")]
[Requirement("FR-ANI-263")]
[Requirement("FR-ANI-264")]
public sealed class CanonicalStructureObservationTests
{
    [TestMethod]
    [DataRow("animations-sequences", 7)]
    [DataRow("animations-playback", 34)]
    [DataRow("animations-paragraphs", 6)]
    [DataRow("animations-repeats", 9)]
    [DataRow("animations-chart-builds", 5)]
    [DataRow("animations-effects", 1)]
    [DataRow("animations-structures", 3)]
    public void EveryTiming_IsCanonical(string deck, int atLeast)
    {
        var sink = new CollectingSink();
        using Presentation presentation = Load(deck, sink);
        SlideTiming[] timings = [.. presentation.Slides.Select(static slide => slide.Timing).OfType<SlideTiming>()];

        Assert.IsGreaterThanOrEqualTo(atLeast, timings.Length);
        foreach (SlideTiming timing in timings)
        {
            Assert.IsTrue(timing.IsCanonical, timing.GetCanonicalReport().Reason);
        }

        Assert.AreEqual(string.Empty, sink.Codes);
    }

    [TestMethod]
    public void EffectTypesAndDelays_AreAsObserved()
    {
        // A group is its delay and its effects with theirs; a bar is between click groups, a slash between sequences. A fade takes 500 ms; the first effects of the second slide take 1 and 2 seconds.
        string[] expected =
        [
            "0: ClickEffect0 | 0: ClickEffect0 | 0: ClickEffect0",
            "0: ClickEffect0 WithEffect500, 2500: AfterEffect0 WithEffect1250, 4250: AfterEffect0 | 0: ClickEffect0",
            "slide: 0: WithEffect0, 500: AfterEffect0 | 0: ClickEffect0",
            "slide: 0: AfterEffect0 WithEffect0, 500: AfterEffect0",
            "0: ClickEffect0, 500: AfterEffect0, 1000: AfterEffect0 | 0: ClickEffect0",
            "0: ClickEffect0 WithEffect0 / 0: ClickEffect0 | 0: ClickEffect0, 500: AfterEffect0 / 0: ClickEffect0",
            "0: ClickEffect0, 1500: AfterEffect0, 2500: AfterEffect0",
        ];
        using Presentation presentation = Load("animations-sequences", null);

        CollectionAssert.AreEqual(expected, presentation.Slides.Select(static slide => Describe(slide.Timing!)).ToArray());
    }

    [TestMethod]
    public void Playback_IsReadAsPowerPointReportsIt()
    {
        MediaPlayback clicked = MediaPlayback.Default with { Start = MediaStart.WhenClicked, Volume = new MediaVolume(Primitives.Ratio.FromPercent(80), false) };
        MediaPlayback entry = clicked with { Start = MediaStart.InClickSequence };
        MediaPlayback automatic = clicked with { Start = MediaStart.Automatically };

        // In the order of the settings in New-PlaybackDecks.ps1. PowerPoint wrote no timing for the second and the sixth.
        MediaPlayback[] expected =
        [
            clicked, MediaPlayback.Default, entry, clicked with { Loop = true }, clicked with { Rewind = true }, MediaPlayback.Default,
            entry with { Loop = true }, entry with { Rewind = true }, entry with { HideWhenNotPlaying = true }, entry with { PlayAcrossSlides = 3 }, entry with { PlayAcrossSlides = int.MaxValue },
            clicked with { Volume = new MediaVolume(Primitives.Ratio.FromPercent(25), false) }, clicked with { Volume = clicked.Volume with { Muted = true } },
            entry, automatic, automatic, clicked, clicked,
            entry with { Loop = true, Rewind = true, HideWhenNotPlaying = true, PlayAcrossSlides = 5, Volume = new MediaVolume(Primitives.Ratio.FromPercent(75), false) },
        ];
        using Presentation presentation = Load("animations-playback", null);
        Assert.HasCount(2 * expected.Length, presentation.Slides);
        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            MediaFrame frame = presentation.Slides[i].Shapes.Shapes.OfType<MediaFrame>().Single();
            Assert.AreEqual(expected[i % expected.Length], frame.Playback, "Slide " + (i + 1));

            // Setting what is there changes nothing, and what is set comes back.
            long version = presentation.Version;
            frame.Playback = frame.Playback;
            Assert.AreEqual(i % expected.Length is 1 or 5 ? version + 1 : version, presentation.Version, "Slide " + (i + 1));
            foreach (MediaPlayback other in expected)
            {
                frame.Playback = other;
                Assert.AreEqual(other, frame.Playback);
                Assert.IsTrue(presentation.Slides[i].Timing!.IsCanonical);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-ANI-093")]
    public void ParagraphsThatComeAndGo_LeaveTheRangesThatPowerPointLeaves()
    {
        using Presentation presentation = Load("animations-paragraphs", null);
        Assert.AreEqual("0 1 2 3", Ranges(presentation.Slides[0]));
        Assert.AreEqual("0 1 2", Ranges(presentation.Slides[1]));

        var shape = (AutoShape)presentation.Slides[0].Shapes.Shapes[0];
        shape.TextBody!.RemoveParagraphAt(1);
        Assert.AreEqual(Ranges(presentation.Slides[1]), Ranges(presentation.Slides[0]));

        // A new paragraph gets an effect of its own, as on slide 4, where PowerPoint put one into the four of slide 1.
        _ = shape.TextBody.InsertParagraph(0, "Zero");
        Assert.AreEqual("0 1 2 3", Ranges(presentation.Slides[0]));
        Assert.AreEqual("0 1 2 3 4", Ranges(presentation.Slides[3]));
    }

    [TestMethod]
    [Requirement("FR-ANI-094")]
    public void TheElementsOfAChart_AreFound()
    {
        using Presentation presentation = Load("animations-chart-builds", null);
        int found = 0;
        foreach (Slide slide in presentation.Slides)
        {
            foreach (AnimationTarget target in Behaviors(slide.Timing!.Root).Select(static behavior => behavior.Target).OfType<AnimationTarget>())
            {
                TargetResolution resolution = target.Resolve(slide);
                Assert.IsTrue(resolution.IsResolved, resolution.Problem);
                found += target is ShapeTarget { Sub: ChartElementSubTarget } ? 1 : 0;
            }
        }

        Assert.AreEqual(20, found);
    }

    private static string Describe(SlideTiming timing)
    {
        return string.Join(" / ", timing.Root.Timing.Children.OfType<SequenceTimeNode>().Select(static sequence => string.Join(" | ", sequence.Timing.Children.Select(static click =>
            (click.Timing.StartConditions.Count > 1 && click.Timing.StartConditions[1] is { Event: TriggerEvent.OnBegin, Target: TimeNodeReference { TimeNodeId: 2 } } ? "slide: " : string.Empty)
            + string.Join(", ", click.Timing.Children.Select(static group => Delay(group) + ": " + string.Join(' ', group.Timing.Children.Select(static effect => effect.Timing.NodeType + Delay(effect)))))))));
    }

    private static string Delay(TimeNode node)
    {
        return node.Timing.StartConditions[0].Delay.ToString()!;
    }

    private static string Ranges(Slide slide)
    {
        return string.Join(' ', Behaviors(slide.Timing!.Root).OfType<SetBehavior>().Select(static behavior => behavior.Target).OfType<ShapeTarget>().Select(static target => target.Sub).OfType<ParagraphRangeSubTarget>().Select(static range => range.Start));
    }

    private static IEnumerable<BehaviorNode> Behaviors(TimeNode node)
    {
        return node.Timing.Children.SelectMany(static child => child is BehaviorNode behavior ? [behavior] : Behaviors(child));
    }

    private static Presentation Load(string name, CollectingSink? sink)
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        var options = new LoadOptions { Format = DocumentFormat.Pptx };
        return Presentation.Load(file.ReadAllBytes(), sink is null ? options : options with { Diagnostics = new Primitives.Diagnostics.DiagnosticsOptions { Sink = sink.Inner } });
    }

    private sealed class CollectingSink
    {
        public Primitives.Diagnostics.CollectingDiagnosticsSink Inner { get; } = new();

        public string Codes => string.Join(' ', Inner.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Where(static code => code.StartsWith("PS20", StringComparison.Ordinal)));
    }
}
