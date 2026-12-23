// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Speed, the way back, acceleration and the time filter (T20.17.01, FR-ANI-408).</summary>
[TestClass]
public sealed class TimeFilterTests
{
    // The box moves by the whole width of the slide in one second, so that its offset is the progress.
    private static double Progress(string attributes, double time)
    {
        return TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000, "1", attributes), "emph", 0)))).At(1, time).Offset.X;
    }

    [TestMethod]
    [DataRow("spd=\"200000\"", 250, 0.5, DisplayName = "twice as fast")]
    [DataRow("spd=\"50000\"", 250, 0.125, DisplayName = "half as fast")]
    [DataRow("spd=\"-100000\"", 0, 1.0, DisplayName = "backwards from the end")]
    [DataRow("spd=\"-100000\"", 250, 0.75, DisplayName = "backwards")]
    [DataRow("spd=\"-100000\"", 1000, 0.0, DisplayName = "backwards to the start")]
    [DataRow("spd=\"-200000\" repeatCount=\"2000\"", 600, 0.8, DisplayName = "backwards twice, twice as fast")]
    [DataRow("autoRev=\"1\"", 1000, 1.0, DisplayName = "where it turns")]
    [DataRow("autoRev=\"1\"", 1250, 0.75, DisplayName = "on the way back")]
    [DataRow("autoRev=\"1\"", 2000, 0.0, DisplayName = "back")]
    [DataRow("autoRev=\"1\" repeatCount=\"2000\"", 2100, 0.1, DisplayName = "there again")]
    [DataRow("repeatCount=\"3000\"", 1999, 0.999, DisplayName = "before the second pass is over")]
    [DataRow("repeatCount=\"3000\"", 2000, 0.0, DisplayName = "the third pass starts")]
    [DataRow("repeatCount=\"3000\"", 3000, 1.0, DisplayName = "the end of the last pass")]
    [DataRow("repeatCount=\"2500\"", 9000, 0.5, DisplayName = "half a pass at the end")]
    public void Map_SpeedAndTheWayBack(string attributes, double time, double expected)
    {
        Assert.AreEqual(expected, Progress(attributes, time), 1e-9);
    }

    [TestMethod]
    [DataRow(100, 0.0162115514239562)] // (4/3) * (0.1 / 2 - 0.25 * sin(pi * 0.1 / 0.25) / (2 pi))
    [DataRow(250, 0.16666666666666667)] // (4/3) * 0.25 / 2
    [DataRow(500, 0.5)]
    [DataRow(750, 0.83333333333333333)] // (4/3) * (0.75 - 0.125)
    [DataRow(900, 0.9837884485760438)] // 1 less what is done after 100 ms
    [DataRow(1000, 1.0)]
    public void Map_AccelerationAndDeceleration_FollowHalfWaves(double time, double expected)
    {
        Assert.AreEqual(expected, Progress("accel=\"25000\" decel=\"25000\"", time), 1e-9);
    }

    [TestMethod]
    [DataRow("accel=\"100000\"", 500, 0.1816901138162093, DisplayName = "faster all the way: 1/2 - 1/pi")]
    [DataRow("decel=\"100000\"", 500, 0.8183098861837907, DisplayName = "slower all the way: 1/2 + 1/pi")]
    [DataRow("accel=\"100000\" autoRev=\"1\"", 1500, 0.1816901138162093, DisplayName = "the way back runs through the same places")]
    [DataRow("accel=\"100000\" spd=\"200000\"", 250, 0.1816901138162093, DisplayName = "after the speed")]
    public void Map_AccelerationTogetherWithTheRest(string attributes, double time, double expected)
    {
        Assert.AreEqual(expected, Progress(attributes, time), 1e-9);
    }

    [TestMethod]
    public void Map_AccelerationAndDecelerationOfMoreThanThePass_CountInProportion()
    {
        // Both ask for the whole pass and get half of it each: 1/4 - 1/(2 pi).
        Slide slide = TimelineDeck.Load(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000, "1", "accel=\"100000\" decel=\"100000\""), "emph", 0))), expectedCodes: "PS2017");

        Assert.AreEqual(0.09084505690810465, SlideTimeline.Compile(slide).At(1, 250).Offset.X, 1e-12);
    }

    [TestMethod]
    [DataRow("0,0; .5,1; 1,1", 250, 0.5)]
    [DataRow("0,0; .5,1; 1,1", 750, 1.0)]
    [DataRow("0, 0; .2, .5; .8, .5; 1, 0", 100, 0.25)]
    [DataRow("0, 0; .2, .5; .8, .5; 1, 0", 500, 0.5)]
    [DataRow("0, 0; .2, .5; .8, .5; 1, 0", 900, 0.25)]
    [DataRow("0, 0; .2, .5; .8, .5; 1, 0", 1000, 0.0)]
    public void Map_TimeFilter_GoesStraightBetweenItsPoints(string filter, double time, double expected)
    {
        Assert.AreEqual(expected, Progress($"tmFilter=\"{filter}\"", time), 1e-9);
    }

    // The place of a shape that goes over 576 of 960 pixels in 4 seconds, in a video that PowerPoint 16.0 exported at 30 frames per second; the picture is up to a frame late.
    [TestMethod]
    [DataRow("accel=\"100000\"", "800 .0130 1600 .0938 2400 .2908 3200 .5998")]
    [DataRow("decel=\"100000\"", "800 .3844 1600 .6984 2400 .8995 3200 .9868")]
    [DataRow("accel=\"20000\" decel=\"50000\"", "400 .0278 800 .1519 1600 .4549 2400 .7561 3200 .9583")]
    [DataRow("accel=\"50000\" decel=\"50000\"", "400 .0069 800 .0472 1600 .2986 2400 .6832 3200 .9464")]
    [DataRow("tmFilter=\"0,0; .25,.75; 1,1\"", "600 .4470 1000 .7431 2000 .8325 3000 .9158")]
    [DataRow("tmFilter=\"0,0; .25,.75; 1,1\" accel=\"50000\" decel=\"50000\"", "600 .0625 1000 .2665 1400 .6484 2000 .8297 3000 .9677")]
    public void Map_IsWhatAVideoOfPowerPointShows(string attributes, string measured)
    {
        string[] numbers = measured.Split(' ');
        for (int i = 0; i < numbers.Length; i += 2)
        {
            double time = double.Parse(numbers[i], System.Globalization.CultureInfo.InvariantCulture) / 4;
            double place = double.Parse(numbers[i + 1], System.Globalization.CultureInfo.InvariantCulture);
            Assert.IsTrue(place <= Progress(attributes, time) + 0.003 && place >= Progress(attributes, time - (35 / 4.0)) - 0.003, $"{attributes} {numbers[i]}: {place} and not {Progress(attributes, time)}");
        }
    }

    [TestMethod]
    public void Map_TimeFilterThatIsNone_IsReportedAndIgnored()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000, "1", "tmFilter=\"nonsense\""), "emph", 0))), out string[] codes);

        Assert.AreEqual("PS2014", string.Join(" ", codes));
        Assert.AreEqual(0.25, timeline.At(1, 250).Offset.X, 1e-12);
    }

    [TestMethod]
    [DataRow("spd=\"200000\"", 250, 0.5)]
    [DataRow("accel=\"100000\"", 500, 0.1816901138162093)]
    [DataRow("autoRev=\"1\"", 1750, 0.25)]
    [DataRow("repeatCount=\"2000\"", 1250, 0.25)]
    public void Map_OnAnEffect_GivesItsBehaviorsAnotherTime(string attributes, double time, double expected)
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000, "1"), "emph", 0, attributes: attributes))));

        Assert.AreEqual(expected, timeline.At(1, time).Offset.X, 1e-9);
    }

    [TestMethod]
    public void Map_BehaviorsInARepeatedEffect_StartAgainInEachPass()
    {
        // The box goes away for the second half of each of three passes of 400 ms.
        string hide = TimelineDeck.Visibility("hidden", 200).Replace("dur=\"1\" fill=\"hold\"", "dur=\"200\"", StringComparison.Ordinal);
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, hide, "emph", 0, attributes: "repeatCount=\"3000\""))));

        Assert.AreEqual("1 0 1 0 1 0 1", string.Join(" ", Enumerable.Range(0, 7).Select(half => timeline.At(1, 100 + (200 * half)).IsVisible ? 1 : 0)));
    }
}
