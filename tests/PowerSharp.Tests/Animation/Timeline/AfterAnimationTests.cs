// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>When what comes after an effect happens (FR-ANI-211), and the colors from which an animation starts (FR-ANI-414), as a video of PowerPoint 16.0 (build 20625) shows them.</summary>
[TestClass]
public sealed class AfterAnimationTests
{
    private const string Dim = "<p:animClr clrSpc=\"rgb\" dir=\"cw\"><p:cBhvr override=\"childStyle\"><p:cTn dur=\"1\" fill=\"hold\" display=\"0\" masterRel=\"nextClick\" afterEffect=\"1\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl>"
        + "<p:attrNameLst><p:attrName>ppt_c</p:attrName></p:attrNameLst></p:cBhvr><p:to><a:srgbClr val=\"0000FF\"/></p:to></p:animClr>";

    private const string Hide = "<p:set><p:cBhvr><p:cTn dur=\"1\" fill=\"hold\" display=\"0\" masterRel=\"nextClick\" afterEffect=\"1\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr>"
        + "<p:to><p:strVal val=\"hidden\"/></p:to></p:set>";

    private static string First(int duration, string after)
    {
        return AfterPrevious(TimelineDeck.Effect(10, TimelineDeck.Visibility("visible") + TimelineDeck.Filter("fade", duration), subNodes: after));
    }

    private static string AfterPrevious(string effect)
    {
        return effect.Replace("withEffect", "afterEffect", StringComparison.Ordinal);
    }

    private static string Timing(string structure, string after = Dim)
    {
        string with = TimelineDeck.FadeIn(20, 500, structure == "with" ? 1000 : 0, TimelineDeck.Button);
        string later = AfterPrevious(TimelineDeck.FadeIn(30, 500, structure == "delay" ? 1000 : 0, TimelineDeck.Text));
        return TimelineDeck.Timing(
            structure switch
            {
                // The next effect has a delay of its own in a group that starts at 500 ms.
                "delay" => TimelineDeck.ClickGroups(TimelineDeck.After(0, First(500, after)), TimelineDeck.After(500, later)),

                // An effect with the previous one starts at 1000 ms, and the next one after it at 1500 ms.
                "with" => TimelineDeck.ClickGroups(TimelineDeck.After(0, First(500, after), with), TimelineDeck.After(1500, later)),

                // Nothing runs for a while before the next group.
                "gap" => TimelineDeck.ClickGroups(TimelineDeck.After(0, First(500, after)), TimelineDeck.After(1200, later)),

                // The next group starts while the first effect still runs.
                "overlap" => TimelineDeck.ClickGroups(TimelineDeck.After(0, First(1000, after)), TimelineDeck.After(500, later)),
                _ => TimelineDeck.ClickGroups(TimelineDeck.After(0, First(500, after), with)),
            },
            TimelineDeck.Click(TimelineDeck.FadeIn(40, 100, shape: TimelineDeck.Button)));
    }

    [TestMethod]
    [DataRow("delay", 1500)]
    [DataRow("with", 1500)]
    [DataRow("gap", 1200)]
    [DataRow("overlap", 500)]
    public void AfterTheEffect_HappensWhenTheNextEffectAfterItStarts(string structure, int start)
    {
        SlideTimeline dims = TimelineDeck.Compile(Timing(structure));
        SlideTimeline hides = TimelineDeck.Compile(Timing(structure, Hide));

        Assert.IsNull(dims.At(1, start - 10).Colors?.Dim);
        Assert.AreEqual(new Rgba32(0, 0, 255, 255), dims.At(1, start + 10).Colors?.Dim);
        Assert.IsTrue(hides.At(1, start - 10).IsVisible);
        Assert.IsFalse(hides.At(1, start + 10).IsVisible);

        // It takes no click.
        Assert.AreEqual(2, dims.ClickCount);
    }

    [TestMethod]
    public void AfterTheEffect_WaitsForTheClickWhenNothingComesAfterIt()
    {
        SlideTimeline timeline = TimelineDeck.Compile(Timing("alone"));

        Assert.IsNull(timeline.At(1, 60_000).Colors?.Dim);
        Assert.AreEqual(new Rgba32(0, 0, 255, 255), timeline.At(2, 10).Colors?.Dim);
    }

    [TestMethod]
    public void AfterTheEffect_IsNotStartedByAnotherSequence()
    {
        string trigger = TimelineDeck.Interactive(TimelineDeck.Button, TimelineDeck.First(AfterPrevious(TimelineDeck.FadeIn(30, 500, shape: TimelineDeck.Text))));
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Root(TimelineDeck.MainSequence(TimelineDeck.Click(First(500, Dim))), trigger));
        var input = new TimelineInput { Triggers = [new SimulatedTrigger(1, TimeSpan.FromMilliseconds(800), TimelineDeck.Button)] };

        Assert.IsNull(timeline.At(1, 2000, input: input).Colors?.Dim);
        Assert.IsTrue(timeline.At(1, 2000, TimelineDeck.Text, input).IsVisible);
    }

    // The colors read from the video: the box without a fill, with and without a color that the file remembers for it.
    [TestMethod]
    [DataRow("fillcolor", true, 165, 212, 212, 255)]
    [DataRow("fillcolor", true, 330, 170, 170, 254)]
    [DataRow("fillcolor", true, 660, 86, 86, 254)]
    [DataRow("fillcolor", false, 330, 170, 170, 254)]
    [DataRow("fillcolor", false, 825, 44, 43, 255)]
    public void Color_StartsFromWhiteWithoutAFill(string attribute, bool isRemembered, int time, int red, int green, int blue)
    {
        Rgba32 color = ColorAt(attribute, isRemembered, time).Fill!.Value;

        Assert.AreEqual(red, color.R, 2);
        Assert.AreEqual(green, color.G, 2);
        Assert.AreEqual(blue, color.B, 2);
    }

    // The line of the video is too thin to read its color, but it has no red or green at any time and its blue grows evenly.
    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(250, 64)]
    [DataRow(500, 128)]
    [DataRow(1000, 255)]
    public void Color_StartsFromBlackWithoutALine(int time, int blue)
    {
        Rgba32 color = ColorAt("stroke.color", isRemembered: false, time).Line!.Value;

        Assert.AreEqual(0, color.R);
        Assert.AreEqual(0, color.G);
        Assert.AreEqual(blue, color.B, 1);
    }

    private static AnimatedColors ColorAt(string attribute, bool isRemembered, int time)
    {
        string color = $"<p:animClr clrSpc=\"rgb\" dir=\"cw\"><p:cBhvr><p:cTn id=\"#\" dur=\"1000\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>{attribute}</p:attrName></p:attrNameLst></p:cBhvr><p:to><a:srgbClr val=\"0000FF\"/></p:to></p:animClr>";
        string hidden = isRemembered
            ? "<a:extLst><a:ext uri=\"{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}\"><a14:hiddenFill xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a14:hiddenFill></a:ext></a:extLst>"
            : string.Empty;
        string shapes = TimelineDeck.Shapes.Replace("<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>", "<a:noFill/><a:ln><a:noFill/></a:ln>" + hidden, StringComparison.Ordinal);
        Assert.AreNotEqual(TimelineDeck.Shapes, shapes);
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, color, "emph", 1))), shapes: shapes);
        return timeline.At(1, time).Colors ?? throw new InvalidOperationException("The box has no color at " + time.ToString(CultureInfo.InvariantCulture) + " ms.");
    }
}
