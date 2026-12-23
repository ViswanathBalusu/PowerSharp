// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Colors between colors, and texts that change in steps (T20.18.02, FR-ANI-414).</summary>
[TestClass]
public sealed class ColorInterpolatorTests
{
    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Blue = "<a:srgbClr val=\"0000FF\"/>";

    private static string Fill(string attributes, string content, double time, string attribute = "fillcolor")
    {
        string node = $"<p:animClr {attributes}><p:cBhvr><p:cTn id=\"#\" dur=\"1000\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>{attribute}</p:attrName></p:attrNameLst></p:cBhvr>{content}</p:animClr>";
        AnimatedColors colors = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, node, "emph", 0)))).At(1, time).Colors!;
        Rgba32 color = (colors.Fill ?? colors.Line ?? colors.Dim)!.Value;
        return $"{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    [TestMethod]
    [DataRow(0, "FF0000")]
    [DataRow(200, "CC0033")]
    [DataRow(600, "660099")]
    [DataRow(1000, "0000FF")]
    public void Rgb_EachChannelGoesStraight(double time, string expected)
    {
        Assert.AreEqual(expected, Fill("clrSpc=\"rgb\"", $"<p:from>{Red}</p:from><p:to>{Blue}</p:to>", time));
    }

    [TestMethod]
    [DataRow("cw", Red, Blue, "00FF00", DisplayName = "with the hours from red at 0 to blue at 240: green at 120")]
    [DataRow("ccw", Red, Blue, "FF00FF", DisplayName = "against the hours over the wrap: magenta at 300")]
    [DataRow("cw", Blue, Red, "FF00FF", DisplayName = "with the hours over the wrap: magenta at 300")]
    [DataRow("ccw", Blue, Red, "00FF00", DisplayName = "against the hours from blue to red: green at 120")]
    public void Hsl_GoesAroundTheCircleInTheDirection(string direction, string from, string to, string expected)
    {
        Assert.AreEqual(expected, Fill($"clrSpc=\"hsl\" dir=\"{direction}\"", $"<p:from>{from}</p:from><p:to>{to}</p:to>", 500));
    }

    [TestMethod]
    public void Hsl_GrayTakesTheHueOfTheOtherColor()
    {
        // From white over pink: hue 0 all the way, half the saturation of nothing and everything, lightness 0.75.
        Assert.AreEqual("DF9F9F", Fill("clrSpc=\"hsl\" dir=\"cw\"", $"<p:from><a:srgbClr val=\"FFFFFF\"/></p:from><p:to>{Red}</p:to>", 500));
    }

    [TestMethod]
    public void WithoutFrom_StartsAtTheDeclaredColor()
    {
        Assert.AreEqual("CC0033", Fill("clrSpc=\"rgb\"", $"<p:to>{Blue}</p:to>", 200));
    }

    [TestMethod]
    [DataRow("<p:by><p:rgb r=\"-60000\" g=\"60000\" b=\"0\"/></p:by>", 1000, "669900")]
    [DataRow("<p:by><p:rgb r=\"-60000\" g=\"60000\" b=\"0\"/></p:by>", 250, "D92600")]
    [DataRow("<p:by><p:hsl h=\"7200000\" s=\"0\" l=\"0\"/></p:by>", 1000, "00FF00")]
    [DataRow("<p:by><p:hsl h=\"7200000\" s=\"0\" l=\"0\"/></p:by>", 500, "FFFF00")]
    [DataRow("<p:by><p:hsl h=\"0\" s=\"0\" l=\"-30000\"/></p:by>", 1000, "660000")]
    public void By_IsAddedInItsSpace(string by, double time, string expected)
    {
        Assert.AreEqual(expected, Fill("clrSpc=\"rgb\"", by, time));
    }

    [TestMethod]
    public void ThemeColors_GoThroughTheColorMapOfTheSlide()
    {
        // In the deck bg1 is lt1, which is white, and accent1 is 102040.
        Assert.AreEqual("FFFFFF", Fill("clrSpc=\"rgb\"", "<p:to><a:schemeClr val=\"bg1\"/></p:to>", 1000));
        Assert.AreEqual("102040", Fill("clrSpc=\"rgb\"", "<p:to><a:schemeClr val=\"accent1\"/></p:to>", 1000));
    }

    [TestMethod]
    public void OtherColors_LandInTheirProperty()
    {
        Assert.AreEqual("0000FF", Fill("clrSpc=\"rgb\"", $"<p:to>{Blue}</p:to>", 1000, "stroke.color"));
        Assert.AreEqual("0000FF", Fill("clrSpc=\"rgb\"", $"<p:to>{Blue}</p:to>", 1000, "ppt_c"));
    }

    [TestMethod]
    public void Texts_ChangeInSteps()
    {
        string frames = "<p:tav tm=\"0\"><p:val><p:strVal val=\"hidden\"/></p:val></p:tav><p:tav tm=\"50000\"><p:val><p:strVal val=\"visible\"/></p:val></p:tav>";
        string blink = "<p:anim calcmode=\"discrete\" valueType=\"str\"><p:cBhvr><p:cTn id=\"#\" dur=\"1000\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:tavLst>" + frames + "</p:tavLst></p:anim>";
        string bold = "<p:set><p:cBhvr><p:cTn id=\"#\" dur=\"400\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>style.fontWeight</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"bold\"/></p:to></p:set>";
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, blink + bold, "emph", 35))));

        Assert.IsFalse(timeline.At(1, 499).IsVisible);
        Assert.IsTrue(timeline.At(1, 500).IsVisible);
        Assert.AreEqual("bold", timeline.At(1, 399).OtherAttributes["style.fontWeight"].Text);
        Assert.IsEmpty(timeline.At(1, 400).OtherAttributes);
    }
}
