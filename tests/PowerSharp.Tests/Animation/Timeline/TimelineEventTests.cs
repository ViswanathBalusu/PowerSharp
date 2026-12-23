// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Sounds, commands and verbs with their times (T20.19.03, FR-ANI-420, FR-ANI-585).</summary>
[TestClass]
public sealed class TimelineEventTests
{
    private const string Sound = "<p:audio><p:cMediaNode><p:cTn display=\"0\" masterRel=\"sameClick\"><p:stCondLst><p:cond evt=\"begin\" delay=\"0\"><p:tn val=\"10\"/></p:cond></p:stCondLst><p:endCondLst><p:cond evt=\"onStopAudio\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:endCondLst></p:cTn>"
        + "<p:tgtEl><p:sndTgt r:embed=\"rId20\" name=\"click.wav\"/></p:tgtEl></p:cMediaNode></p:audio>";

    private static string Command(string type, string command, int delay = 0)
    {
        return $"<p:cmd type=\"{type}\" cmd=\"{command}\"><p:cBhvr><p:cTn id=\"#\" dur=\"1\" fill=\"hold\"><p:stCondLst><p:cond delay=\"{delay}\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl></p:cBhvr></p:cmd>";
    }

    private static string Describe(SlideTimeline timeline, int step)
    {
        return string.Join(" | ", timeline.GetEvents(step).Select(static found => FormattableString.Invariant($"{found.Kind} {found.Offset.TotalMilliseconds} {found.ShapeId} {found.Command}{found.MediaCommand}{found.Sound?.Name}")));
    }

    [TestMethod]
    public void Events_HaveKindTargetCommandAndTime()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(
            TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Visibility("visible") + TimelineDeck.Filter("fade", 500), delay: 250, subNodes: Sound)),
            TimelineDeck.Click(TimelineDeck.Effect(11, Command("verb", "1", 100), "verb", 0), TimelineDeck.Effect(12, Command("evt", "onstopaudio"), "emph", 0, delay: 50))));

        Assert.AreEqual(string.Empty, Describe(timeline, 0));
        Assert.AreEqual("Sound 250  click.wav", Describe(timeline, 1));
        Assert.AreEqual("StopSounds 50  onstopaudio | OleVerb 100 3 1", Describe(timeline, 2));
        Assert.AreEqual(2, timeline.GetEvents(2)[0].Step);
    }

    [TestMethod]
    public void MediaCommand_IsRead()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, Command("call", "playFrom(1.5)"), "mediacall", 1))));

        TimelineEvent found = timeline.GetEvents(1).Single();
        Assert.AreEqual((TimelineEventKind.MediaCommand, (uint?)3, "playFrom(1.5)"), (found.Kind, found.ShapeId, found.Command));
        Assert.IsNotNull(found.MediaCommand);
    }

    [TestMethod]
    public void RepeatedEffect_GivesItsEventsInEachPass()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, Command("verb", "0", 100) + TimelineDeck.Move(400), "emph", 0, delay: 1000, attributes: "repeatCount=\"3000\" spd=\"200000\""))));

        // A pass of 400 ms takes 200 ms, and the verb comes 50 ms after its start.
        Assert.AreEqual("1050 1250 1450", string.Join(" ", timeline.GetEvents(1).Select(static found => found.Offset.TotalMilliseconds)));
    }

    [TestMethod]
    public void EffectWithoutAnEnd_GivesABoundedNumberOfEvents()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, Command("verb", "0") + TimelineDeck.Move(400), "emph", 0, attributes: "repeatCount=\"indefinite\""))));

        Assert.HasCount(1000, timeline.GetEvents(1));
    }

    [TestMethod]
    public void Media_OfTheSlide_StartsWithTheShow()
    {
        // The node with which PowerPoint lets a video play; the step has settled without it.
        const string Video = "<p:video><p:cMediaNode vol=\"80000\"><p:cTn id=\"70\" fill=\"hold\" display=\"0\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl></p:cMediaNode></p:video>";
        // The shape here is no video, which the reader tells (PS2001); the engine only needs its ID.
        var timeline = SlideTimeline.Compile(TimelineDeck.Load(TimelineDeck.Root(TimelineDeck.MainSequence(TimelineDeck.Click(TimelineDeck.FadeIn(10))), Video), expectedCodes: "PS2001"));

        Assert.AreEqual("MediaStart 0 3 ", Describe(timeline, 0));
        Assert.AreEqual(TimeValue.Zero, timeline.GetStepDuration(0));
    }
}
