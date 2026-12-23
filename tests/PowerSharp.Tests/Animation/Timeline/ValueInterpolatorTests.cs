// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Numbers between from, to and by and between keyframes (T20.18.01, FR-ANI-412, FR-ANI-413).</summary>
[TestClass]
public sealed class ValueInterpolatorTests
{
    // The declared center of the box is at 0.2.
    private static double X(string attributes, string frames, double time, string mode = "lin")
    {
        string node = $"<p:anim calcmode=\"{mode}\" valueType=\"num\" {attributes}><p:cBhvr><p:cTn id=\"#\" dur=\"1000\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName></p:attrNameLst></p:cBhvr>"
            + (frames.Length == 0 ? string.Empty : "<p:tavLst>" + frames + "</p:tavLst>") + "</p:anim>";
        return 0.2 + TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, node, "emph", 0)))).At(1, time).Offset.X;
    }

    private static string Frame(string time, string? value, string formula = "")
    {
        return $"<p:tav tm=\"{time}\"" + (formula.Length == 0 ? string.Empty : $" fmla=\"{formula}\"") + (value is null ? "/>" : $"><p:val><p:strVal val=\"{value}\"/></p:val></p:tav>");
    }

    [TestMethod]
    [DataRow("from=\"0.1\" to=\"0.5\"", 0, 0.1, DisplayName = "from the first value")]
    [DataRow("from=\"0.1\" to=\"0.5\"", 250, 0.2, DisplayName = "from-to")]
    [DataRow("from=\"0.1\" to=\"0.5\"", 1000, 0.5, DisplayName = "to the last value")]
    [DataRow("from=\"0.1\" by=\"0.4\"", 500, 0.3, DisplayName = "from-by")]
    [DataRow("by=\"0.4\"", 500, 0.4, DisplayName = "by adds to the value below")]
    [DataRow("to=\"0.6\"", 500, 0.4, DisplayName = "to starts at the value below")]
    [DataRow("from=\"#ppt_x-0.1\" to=\"#ppt_x+0.1\"", 500, 0.2, DisplayName = "formulas")]
    public void FromToBy(string attributes, double time, double expected)
    {
        Assert.AreEqual(expected, X(attributes, string.Empty, time), 1e-12);
    }

    [TestMethod]
    public void Discrete_FromTo_ChangesInTheMiddle()
    {
        Assert.AreEqual(0.1, X("from=\"0.1\" to=\"0.5\"", string.Empty, 499, "discrete"), 1e-12);
        Assert.AreEqual(0.5, X("from=\"0.1\" to=\"0.5\"", string.Empty, 500, "discrete"), 1e-12);
    }

    [TestMethod]
    [DataRow(0, 0.1)]
    [DataRow(100, 0.2)] // half of the way to the second one
    [DataRow(200, 0.3)]
    [DataRow(600, 0.6)] // half of the way to the third one
    [DataRow(1000, 0.9)]
    public void Keyframes_Linear(double time, double expected)
    {
        Assert.AreEqual(expected, X(string.Empty, Frame("0", "0.1") + Frame("20000", "0.3") + Frame("100000", "0.9"), time), 1e-12);
    }

    [TestMethod]
    [DataRow(0, 0.1)]
    [DataRow(199, 0.1)]
    [DataRow(200, 0.3)]
    [DataRow(999, 0.3)]
    [DataRow(1000, 0.9)]
    public void Keyframes_Discrete_HoldUntilTheNext(double time, double expected)
    {
        Assert.AreEqual(expected, X(string.Empty, Frame("0", "0.1") + Frame("20000", "0.3") + Frame("100000", "0.9"), time, "discrete"), 1e-12);
    }

    [TestMethod]
    [DataRow(250, 0.25)]
    [DataRow(1000, 0.4)]
    public void Keyframes_FormulaWithoutValues_GetsTheProgress(double time, double expected)
    {
        Assert.AreEqual(expected, X(string.Empty, Frame("0", null, "#ppt_x+$*0.2") + Frame("100000", null, "#ppt_x+$*0.2"), time, "fmla"), 1e-12);
    }

    [TestMethod]
    [DataRow(0, 0.7)]
    [DataRow(500, 0.45)]
    [DataRow(1000, 0.2)]
    public void Keyframes_FormulaWithValues_GetsTheValueBetweenThem(double time, double expected)
    {
        // As PowerPoint writes it: $ goes from 1 to 0, and the formula stands at the first keyframe only.
        Assert.AreEqual(expected, X(string.Empty, Frame("0", "1", "#ppt_x+$*0.5") + Frame("100000", "0"), time), 1e-12);
    }

    [TestMethod]
    public void Keyframes_IndefiniteTime_HoldsTheValueBefore()
    {
        string frames = Frame("0", "0.2") + Frame("50000", "0.4") + Frame("indefinite", "0.9");

        Assert.AreEqual(0.3, X(string.Empty, frames, 250), 1e-12);
        Assert.AreEqual(0.4, X(string.Empty, frames, 800), 1e-12);
        Assert.AreEqual(0.4, X(string.Empty, frames, 1000), 1e-12);
    }

    [TestMethod]
    public void Keyframes_AtTheSameTime_JumpToTheLast()
    {
        string frames = Frame("0", "0.2") + Frame("50000", "0.4") + Frame("50000", "0.8") + Frame("100000", "0.8");

        Assert.AreEqual(0.2 + (0.2 * 499 / 500), X(string.Empty, frames, 499), 1e-12);
        Assert.AreEqual(0.8, X(string.Empty, frames, 500), 1e-12);
    }
}
