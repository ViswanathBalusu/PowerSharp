// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Filters, and behaviors that the engine leaves out (T20.18.06, FR-ANI-419, FR-ANI-425).</summary>
[TestClass]
public sealed class FilterStateTests
{
    // Compiles without the reports of the load.
    private static SlideTimeline Compile(string behaviors, out string[] codes)
    {
        Slide slide = AnimationDeck.Load(AnimationDeck.Build(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, behaviors))), shapes: TimelineDeck.Shapes), []).Slides[0];
        var sink = new CollectingDiagnosticsSink();
        var timeline = SlideTimeline.Compile(slide, new TimelineOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())];
        return timeline;
    }

    [TestMethod]
    [DataRow("wipe(left)", "in", FilterKind.Wipe, 0.25)]
    [DataRow("wipe(left)", "out", FilterKind.Wipe, 0.75)]
    [DataRow("fade", "in", FilterKind.Fade, 0.25)]
    [DataRow("barn(inVertical)", "out", FilterKind.Barn, 0.75)]
    public void Progress_IsHowMuchShows(string filter, string transition, FilterKind kind, double expected)
    {
        SlideTimeline timeline = Compile(TimelineDeck.Filter(filter, 1000, transition), out string[] codes);
        FilterState state = timeline.At(1, 250).Filter!;

        Assert.IsEmpty(codes);
        Assert.AreEqual((kind, expected, transition == "out"), (state.Kind, state.Progress, state.IsOut));
        Assert.AreEqual(FilterSpec.Parse(filter).Parameter, state.Parameter);
        Assert.IsNull(timeline.At(1, 1000).Filter);
    }

    [TestMethod]
    public void Spokes_OfAWheel_AreInTheState()
    {
        Assert.AreEqual(4, Compile(TimelineDeck.Filter("wheel(4)", 1000), out _).At(1, 100).Filter!.Spokes);
    }

    [TestMethod]
    public void Seed_IsTheSameForAllFramesOfAnEffectAndAnotherForTheNext()
    {
        string other = TimelineDeck.Filter("dissolve", 1000, target: "<p:spTgt spid=\"3\"/>");
        SlideTimeline timeline = Compile(TimelineDeck.Filter("dissolve", 1000) + other, out _);

        Assert.AreEqual(timeline.At(1, 100).Filter!.Seed, timeline.At(1, 900).Filter!.Seed);
        Assert.AreNotEqual(timeline.At(1, 100).Filter!.Seed, timeline.At(1, 100, TimelineDeck.Button).Filter!.Seed);
    }

    [TestMethod]
    public void GivenProgress_TakesThePlaceOfTheTime()
    {
        string still = TimelineDeck.Filter("wipe(up)", 1000).Replace("</p:cBhvr>", "</p:cBhvr><p:progress><p:fltVal val=\"0.3\"/></p:progress>", StringComparison.Ordinal);
        SlideTimeline timeline = Compile(still, out _);

        Assert.AreEqual(0.3, timeline.At(1, 0).Filter!.Progress, 1e-12);
        Assert.AreEqual(0.3, timeline.At(1, 900).Filter!.Progress, 1e-12);
    }

    [TestMethod]
    public void UnknownFilter_IsAFadeAndReported()
    {
        SlideTimeline timeline = Compile(TimelineDeck.Filter("sparkle(big)", 1000), out string[] codes);

        Assert.AreEqual("PS2016", string.Join(" ", codes));
        Assert.AreEqual(FilterKind.Fade, timeline.At(1, 500).Filter!.Kind);
    }

    [TestMethod]
    public void BehaviorsThatCannotBeEvaluated_AreReportedOnceEachAndTheOthersRun()
    {
        string two = TimelineDeck.Anim("some.thing", 1000, frames: [(0, "0"), (100000, "1")]).Replace("</p:attrNameLst>", "<p:attrName>other.thing</p:attrName></p:attrNameLst>", StringComparison.Ordinal);
        string formula = TimelineDeck.Anim("ppt_y", 1000, frames: [(0, "nofunction(1)"), (100000, "1")]);
        string target = TimelineDeck.Move(1000, target: "<p:spTgt spid=\"99\"/>");
        SlideTimeline timeline = Compile(two + formula + target + TimelineDeck.Move(1000), out string[] codes);

        Assert.AreEqual("PS2016 PS2016 PS2016", string.Join(" ", codes));
        Assert.AreEqual(0.2, timeline.At(1, 500).Offset.X, 1e-12);
        Assert.AreEqual(0, timeline.At(1, 500).Offset.Y);
        Assert.IsFalse(timeline.Evaluate(default).Shapes.ContainsKey(99));
    }

    [TestMethod]
    public void BehaviorForABrowser_IsLeftOutWithoutAReport()
    {
        SlideTimeline timeline = Compile(TimelineDeck.Move(1000).Replace("<p:cBhvr ", "<p:cBhvr rctx=\"IE\" ", StringComparison.Ordinal) + TimelineDeck.Visibility("visible"), out string[] codes);

        Assert.IsEmpty(codes);
        Assert.AreEqual(0, timeline.At(1, 500).Offset.X);
    }
}
