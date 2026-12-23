// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>When nodes start (T20.16.02, FR-ANI-401, FR-ANI-402).</summary>
[TestClass]
public sealed class BeginResolverTests
{
    // Effect 10 starts 100 ms after the click and takes 1000 ms. Effect 20 lets the button appear when the conditions say so.
    private const string Hidden = "Never";

    [TestMethod]
    [DataRow("<p:cond delay=\"300\"/>", "300", DisplayName = "a delay counts from the container")]
    [DataRow("<p:cond delay=\"0\"/>", "0", DisplayName = "no delay")]
    [DataRow("<p:cond evt=\"begin\" delay=\"50\"><p:tn val=\"10\"/></p:cond>", "150", DisplayName = "begin of a node")]
    [DataRow("<p:cond evt=\"onBegin\" delay=\"0\"><p:tn val=\"10\"/></p:cond>", "100", DisplayName = "onBegin of a node")]
    [DataRow("<p:cond evt=\"end\" delay=\"25\"><p:tn val=\"10\"/></p:cond>", "1125", DisplayName = "end of a node")]
    [DataRow("<p:cond evt=\"onEnd\" delay=\"0\"><p:tn val=\"10\"/></p:cond>", "1100", DisplayName = "onEnd of a node")]
    [DataRow("<p:cond delay=\"2000\"/><p:cond evt=\"end\" delay=\"0\"><p:tn val=\"10\"/></p:cond>", "1100", DisplayName = "the event is earlier than the delay")]
    [DataRow("<p:cond delay=\"700\"/><p:cond evt=\"end\" delay=\"0\"><p:tn val=\"10\"/></p:cond>", "700", DisplayName = "the delay is earlier than the event")]
    [DataRow("<p:cond delay=\"indefinite\"/>", Hidden, DisplayName = "indefinite never comes by itself")]
    [DataRow("<p:cond delay=\"indefinite\"/><p:cond evt=\"begin\" delay=\"0\"><p:tn val=\"10\"/></p:cond>", "100", DisplayName = "an event starts what is indefinite")]
    [DataRow("<p:cond evt=\"onDblClick\" delay=\"0\"/>", Hidden, DisplayName = "an event that no input gives")]
    public void Begin_ByCondition(string conditions, string expected)
    {
        string effect = TimelineDeck.FadeIn(20, 500, shape: TimelineDeck.Button).Replace("nodeType=\"withEffect\" ><p:stCondLst><p:cond delay=\"0\"/>", "nodeType=\"withEffect\" ><p:stCondLst>" + conditions, StringComparison.Ordinal);
        StringAssert.Contains(effect, conditions);
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0, delay: 100), effect)));

        if (expected == Hidden)
        {
            Assert.IsFalse(timeline.At(1, 60_000, TimelineDeck.Button).IsVisible);
            return;
        }

        int begin = int.Parse(expected, System.Globalization.CultureInfo.InvariantCulture);
        if (begin > 0)
        {
            Assert.IsFalse(timeline.At(1, begin - 1, TimelineDeck.Button).IsVisible);
        }

        Assert.IsTrue(timeline.At(1, begin, TimelineDeck.Button).IsVisible);
    }

    [TestMethod]
    public void Begin_IndefiniteChildrenOfASequence_WaitForItsNextAction()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10)), TimelineDeck.Click(TimelineDeck.FadeIn(11, shape: TimelineDeck.Button))));

        Assert.IsFalse(timeline.At(0, 60_000).IsVisible);
        Assert.IsTrue(timeline.At(1, 0).IsVisible);
        Assert.IsFalse(timeline.At(1, 60_000, TimelineDeck.Button).IsVisible);
        Assert.IsTrue(timeline.At(2, 0, TimelineDeck.Button).IsVisible);
    }

    [TestMethod]
    public void Begin_FirstEffectAfterPrevious_StartsWithTheSlide()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, delay: 200)), TimelineDeck.Click(TimelineDeck.FadeIn(11, shape: TimelineDeck.Button))));

        Assert.AreEqual(1, timeline.ClickCount);
        Assert.IsFalse(timeline.At(0, 199).IsVisible);
        Assert.IsTrue(timeline.At(0, 200).IsVisible);
        Assert.AreEqual(TimeValue.FromMilliseconds(700), timeline.GetStepDuration(0));
    }

    [TestMethod]
    public void Begin_NodeThatIsNotThere_IsReported()
    {
        string effect = TimelineDeck.FadeIn(20).Replace("nodeType=\"withEffect\" ><p:stCondLst><p:cond delay=\"0\"/>", "nodeType=\"withEffect\" ><p:stCondLst><p:cond evt=\"end\" delay=\"0\"><p:tn val=\"777\"/></p:cond>", StringComparison.Ordinal);
        PowerSharp.Slide slide = AddedCondition(effect);
        var sink = new PowerSharp.Primitives.Diagnostics.CollectingDiagnosticsSink();

        var timeline = SlideTimeline.Compile(slide, new TimelineOptions { Diagnostics = new PowerSharp.Primitives.Diagnostics.DiagnosticsOptions { Sink = sink } });

        Assert.IsFalse(timeline.At(1, 60_000).IsVisible);
        Assert.AreEqual("PS2016", sink.Diagnostics.Single().Code.ToString());
    }

    private static PowerSharp.Slide AddedCondition(string effect)
    {
        // The reader reports the missing node too, which the helper would refuse.
        return Formats.Pptx.Animation.AnimationDeck.Load(Formats.Pptx.Animation.AnimationDeck.Build(TimelineDeck.Timing(TimelineDeck.Click(effect)), shapes: TimelineDeck.Shapes), []).Slides[0];
    }
}
