// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>The comparison itself: what is equal passes, and every kind of difference is found at the right shape.</summary>
[TestClass]
[Requirement("TR-SMA-005")]
public sealed class LayoutOracleSelfTests
{
    private const double Frame = 1000;

    private static readonly OracleShape[] s_drawing =
    [
        new OracleShape("back", "rect", 0, 0, 1000, 500, Fill: new Rgb24(200, 30, 30)),
        new OracleShape("node", "roundRect", 100, 100, 200, 100, 359.8, 20, 16, new Rgb24(30, 30, 200)),
    ];

    [TestMethod]
    public void EqualDrawings_Pass()
    {
        OracleReport report = LayoutOracle.Compare(s_drawing, [.. s_drawing], Frame);
        Assert.IsTrue(report.Passes, report.ToString());
        Assert.AreEqual((0d, 0d), (report.LargestShift, report.LargestFontDifference));
    }

    [TestMethod]
    public void DifferencesWithinTheTolerances_Pass()
    {
        OracleShape near = s_drawing[1] with { X = 114, Rotation = 0.2, FirstSize = 21, BulletSize = 15 };
        OracleReport report = LayoutOracle.Compare(s_drawing, [s_drawing[0], near], Frame);
        Assert.IsTrue(report.Passes, report.ToString());
        Assert.AreEqual(0.014, report.LargestShift, 1e-12);
    }

    [TestMethod]
    [DataRow("left")]
    [DataRow("top")]
    [DataRow("right")]
    [DataRow("bottom")]
    [DataRow("geometry")]
    [DataRow("rotation")]
    [DataRow("font size")]
    [DataRow("font size of bullets")]
    [DataRow("fill")]
    public void ChangedShape_IsNamed(string what)
    {
        OracleShape node = s_drawing[1];
        OracleShape changed = what switch
        {
            "left" => node with { X = 84, Width = 216 },
            "top" => node with { Y = 84, Height = 116 },
            "right" => node with { Width = 216 },
            "bottom" => node with { Height = 116 },
            "geometry" => node with { Geometry = "rect" },
            "rotation" => node with { Rotation = 0.4 },
            "font size" => node with { FirstSize = 18.5 },
            "font size of bullets" => node with { BulletSize = null },
            _ => node with { Fill = new Rgb24(30, 60, 200) },
        };
        string difference = LayoutOracle.Compare(s_drawing, [s_drawing[0], changed], Frame).Differences.Single();
        Assert.StartsWith("shape 2 (node): " + what + " is ", difference);
    }

    [TestMethod]
    public void MissingShape_IsReported()
    {
        Assert.AreEqual("drawing: shape count is 1 and should be 2", LayoutOracle.Compare(s_drawing, s_drawing[..1], Frame).Differences.Single());
    }
}
